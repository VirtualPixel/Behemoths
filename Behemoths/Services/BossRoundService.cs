using System.Collections.Generic;
using Behemoths.Configuration;
using Behemoths.Services.Shop;
using Photon.Pun;
using ScalerCore;
using UnityEngine;

namespace Behemoths.Services
{
    /// <summary>
    /// The brain for boss levels. The host decides once per level whether it is a boss level
    /// (climbing chance, map odds, a cooldown), turns its monsters into bosses, and tracks
    /// which monsters are bosses so the damage patches can find them.
    ///
    /// The decision is the host's alone, but it does not stay there: it goes out over
    /// <see cref="BehemothsNet"/>, along with each monster the host crowns, so every
    /// player gets the boss screen, the orb glow, the tremors and a boss list of
    /// their own, and so does one who joins halfway through. The cash and damage changes ride
    /// vanilla RPCs. Size is the one piece Behemoths
    /// does not carry: ScalerCore owns the enemy body and only the host may drive it, so the
    /// size travels over ScalerCore's own sync. Both ends say in the log whether it arrived.
    /// </summary>
    internal static class BossRoundService
    {
        /// <summary>
        /// Run stat holding the level number of the last boss level (0 = none yet). It
        /// lives in the game's own run stats, so it is saved with the run and cleared by
        /// the game when a new run starts.
        /// </summary>
        private const string LastBossStat = "behemothsLastBossLevel";

        /// <summary>True while the current level is a boss level. True on every machine that runs the mod.</summary>
        public static bool IsBossLevel { get; private set; }

        /// <summary>
        /// The numbers this level was rolled at. The host's own config on the host, what the
        /// host sent on everyone else.
        /// </summary>
        public static BossTuning Tuning { get; private set; } = BossTuning.Vanilla;

        // The monsters promoted to bosses this level (for the damage patches).
        private static readonly HashSet<Enemy> _bosses = new();
        // EnemyParent view id -> the level it was named on. The host fills it as it promotes,
        // everyone else from the messages; on both it answers "have we handled this one yet",
        // and elsewhere it also holds monsters whose objects are not in the scene yet, which is
        // what a late joiner gets. Stamping each one means the two messages can arrive in any
        // order, which they do: a retune re-sends the level and the room hands a joiner the
        // standing copy last.
        private static readonly Dictionary<int, long> _bossViews = new();
        // Counts the levels this host has rolled. It rides along with the verdict so everyone
        // else can tell a new level from the same level with retuned numbers, without leaning
        // on a run stat that may not have reached them yet.
        private static int _levelSerial;
        // The level everyone else is showing: who rolled it in the high half, their counter in
        // the low half. Two hosts in one session (a migration, or the next lobby) both start
        // counting at one, so the counter alone would let one host's level pass for another's.
        private static long _seenLevel;
        private static int VerdictHost => (int)(_seenLevel >> 32);
        // Health is boosted once per monster; scaling is re-applied on every spawn
        // because ScalerCore restores enemy scale when a monster despawns.
        private static readonly HashSet<EnemyParent> _healthBoosted = new();
        // Vanilla max health per boss, so a retune multiplies the base and never compounds.
        private static readonly Dictionary<EnemyParent, int> _baseHealth = new();
        /// <summary>
        /// True once the placed valuables of this boss level have been boosted. A valuable
        /// that sets its value after that point is boosted at set time instead.
        /// </summary>
        public static bool LootBoosted { get; private set; }

        /// <summary>
        /// Forget the last level. Runs on every machine at each level start, so a boss level
        /// never leaks into the next scene, even one that never rolls, like the arena.
        /// </summary>
        public static void ResetLevel()
        {
            Patches.ReachPatch.Forget();
            BossKit.ForgetLevel();
            BossShop.ForgetLevel();
            // Holds destroyed objects from the level just left, so it goes on every machine.
            _bosses.Clear();
            _healthBoosted.Clear();
            _baseHealth.Clear();
            LootBoosted = false;

            // The host owns the verdict and the boss list for every machine, and sends one
            // message per level. A client that cleared them here would throw away a message
            // that landed while it was still loading the scene, which is the common case: the
            // host rolls a level before anyone else has finished opening it. It clears them
            // when the host's next level arrives instead.
            if (!SemiFunc.IsMasterClientOrSingleplayer())
            {
                // The exception is a verdict from a host who is no longer the host, or a room
                // we have left. Nobody is going to correct that one, and left standing it puts
                // BOSS LEVEL on every level for the rest of the session.
                if (_seenLevel != 0 && !VerdictHostStillHosts()) ForgetLevel();
                return;
            }

            ForgetLevel();
        }

        private static void ForgetLevel()
        {
            _bossViews.Clear();
            _seenLevel = 0;
            IsBossLevel = false;
            Tuning = BossTuning.Vanilla;
        }

        private static bool VerdictHostStillHosts()
        {
            if (!PhotonNetwork.InRoom) return false;
            var master = PhotonNetwork.MasterClient;
            return master != null && master.ActorNumber == VerdictHost;
        }

        /// <summary>Who rolled a level, and their count of it, in one comparable number.</summary>
        private static long Stamp(int hostActor, int levelSerial) => ((long)hostActor << 32) | (uint)levelSerial;

        public static int LevelSerial => _levelSerial;

        /// <summary>Whether something the host sent is about the level this machine is showing.</summary>
        public static bool IsThisLevel(int hostActor, int levelSerial) => Stamp(hostActor, levelSerial) == _seenLevel;

        private static long ThisLevel() =>
            Stamp(PhotonNetwork.InRoom ? PhotonNetwork.LocalPlayer.ActorNumber : 0, _levelSerial);

        /// <summary>
        /// Roll the current level and tell the room. Called once per level on the host, after
        /// ResetLevel. The message goes out either way, so a client that was told about the
        /// last level is told this one is normal instead of assuming it.
        /// </summary>
        public static void DecideForLevel()
        {
            if (!SemiFunc.RunIsLevel()) return;

            BehemothsNet.ClearBosses();
            _levelSerial++;
            IsBossLevel = Roll();
            Tuning = IsBossLevel ? BossTuning.FromConfig(LevelNumber, BossShop.Visit()) : BossTuning.Vanilla;
            if (IsBossLevel)
                Plugin.LogAlways($"[Decide] level {LevelNumber}: health x{Tuning.Health:0.##}, damage x{Tuning.Damage:0.##}, hit cap {Tuning.HitCap:0.#}%, orbs x{Tuning.OrbValue:0.##}, loot x{Tuning.ValuableValue:0.##}");
            BehemothsNet.SendLevel(_levelSerial, IsBossLevel, Tuning);
        }

        // levelsCompleted is 0 on the first level.
        private static int LevelNumber => RunManager.instance.levelsCompleted + 1;

        private static bool Roll()
        {
            if (!PluginConfig.Enabled.Value)
            {
                Plugin.LogAlways("[Decide] mod disabled, normal level");
                return false;
            }

            var rm = RunManager.instance;
            int levelNumber = LevelNumber;
            string map = BossOdds.MapName(rm.levelCurrent);

            if (levelNumber < PluginConfig.EarliestLevel.Value)
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) below earliest ({PluginConfig.EarliestLevel.Value}), normal level");
                return false;
            }

            if (PluginConfig.MoonLevelsOnly.Value)
            {
                if (!IsMoonLevel(rm))
                {
                    Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) is not a moon level, normal level");
                    return false;
                }
                if (BossOdds.MapWeight(rm.levelCurrent) <= 0f)
                {
                    Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) is a moon level but the map's odds are 0, normal level");
                    return false;
                }
                MarkBossLevel(levelNumber);
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) is a BOSS LEVEL (moon level)");
                return true;
            }

            int lastBoss = LastBossLevel();
            int cooldown = PluginConfig.CooldownLevels.Value;
            if (lastBoss > 0 && levelNumber - lastBoss <= cooldown)
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) on cooldown ({levelNumber - lastBoss} since the boss on level {lastBoss}, cooldown {cooldown}), normal level");
                return false;
            }

            float chance = BossOdds.ChanceFor(rm.levelCurrent);
            float roll = Random.Range(0f, 100f);

            if (roll >= chance)
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) normal (rolled {roll:F1} >= {chance:F1})");
                return false;
            }

            MarkBossLevel(levelNumber);
            Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) is a BOSS LEVEL (rolled {roll:F1} < {chance:F1})");
            return true;
        }

        /// <summary>
        /// A level the moon phase steps up on, by the game's own formula. Past the last moon
        /// the phase keeps counting, so every 5th level still qualifies.
        /// </summary>
        private static bool IsMoonLevel(RunManager rm) =>
            rm.CalculateMoonLevel(rm.levelsCompleted) > rm.CalculateMoonLevel(rm.levelsCompleted - 1);

        private static void MarkBossLevel(int levelNumber)
        {
            // Written straight into the dictionary: PunManager's stat setter reads a
            // field it only fills in Start, and this runs from an Awake in the same
            // scene load. The cooldown is the host's own bookkeeping, so it stays here.
            StatsManager.instance.runStats[LastBossStat] = levelNumber;
        }

        /// <summary>
        /// The host's verdict for this level, arriving on everyone else. Sent at every level
        /// start and buffered, so it also reaches a player who joins mid-level.
        /// </summary>
        public static void ClientLevel(int hostActor, int levelSerial, bool isBossLevel, BossTuning tuning)
        {
            // A new level, rather than the same one with its numbers retuned, is where the
            // monsters of the last one are forgotten.
            long level = Stamp(hostActor, levelSerial);
            if (level != _seenLevel)
            {
                _seenLevel = level;
                _bosses.Clear();
                Prune();
                Shop.WallHoles.LevelNamed();
            }

            IsBossLevel = isBossLevel;
            Tuning = tuning;
            Plugin.LogAlways(isBossLevel
                ? $"[Net] host rolled a BOSS LEVEL: size {tuning.Size:0.##}x, health {tuning.Health:0.##}x, damage {tuning.Damage:0.##}x"
                : "[Net] host rolled a normal level");

            // The monsters may have been named before this landed, so catch up on any whose
            // objects are already here.
            if (!isBossLevel) return;
            foreach (int viewID in _bossViews.Keys)
                ClientPromote(Resolve(viewID));
        }

        /// <summary>
        /// A monster the host has crowned, arriving on everyone else. The message and the
        /// monster's own spawn arrive in either order (a late joiner is told about monsters
        /// whose objects are not in its scene yet), so the id is remembered and the work is
        /// done by whichever of the two comes second.
        /// </summary>
        public static void ClientBoss(int hostActor, int levelSerial, int enemyParentViewID)
        {
            long level = Stamp(hostActor, levelSerial);
            _bossViews[enemyParentViewID] = level;
            if (level == _seenLevel)
                ClientPromote(Resolve(enemyParentViewID));
        }

        /// <summary>
        /// Treat a monster as a Behemoth on this machine: it joins the boss list the reach and
        /// hit code reads, and it gets the tremor so every player feels it coming, not just the
        /// host. No-op for a monster the host never named on this level.
        /// </summary>
        public static void ClientPromote(EnemyParent? parent)
        {
            if (!IsBossLevel || parent == null || parent.photonView == null) return;
            if (!_bossViews.TryGetValue(parent.photonView.ViewID, out long level) || level != _seenLevel) return;

            Enemy? enemy = parent.Enemy;
            if (enemy == null || !_bosses.Add(enemy)) return;

            ApplyTremor(parent, enemy);
            ScaleBodiless(enemy);
            BossKit.Equip(parent, enemy);
            // The size rides ScalerCore's own sync, which can land after this message, so the
            // note says how far it has got rather than passing judgement on it. The host says
            // the authoritative word when ScalerCore turns a monster down.
            Plugin.LogInfo($"[Net] {parent.enemyName} is a Behemoth here too, size {(SizeApplied(enemy) ? "here" : "not here yet")}");
        }

        private static EnemyParent? Resolve(int viewID)
        {
            PhotonView? view = PhotonNetwork.GetPhotonView(viewID);
            return view != null ? view.GetComponent<EnemyParent>() : null;
        }

        /// <summary>Drop the monsters named on a level other than the one now running.</summary>
        private static void Prune()
        {
            var stale = new List<int>();
            foreach (KeyValuePair<int, long> pair in _bossViews)
                if (pair.Value != _seenLevel) stale.Add(pair.Key);
            foreach (int viewID in stale) _bossViews.Remove(viewID);
        }

        /// <summary>
        /// Whether ScalerCore has this monster at boss size on this machine. Size is the one
        /// part of a Behemoth that Behemoths does not carry itself, so both ends log what they
        /// got instead of letting a missing size pass in silence.
        /// </summary>
        private static bool SizeApplied(Enemy enemy) =>
            enemy.HasRigidbody && enemy.Rigidbody != null && ScaleManager.IsScaled(enemy.Rigidbody.gameObject);

        private static int LastBossLevel()
        {
            var stats = StatsManager.instance;
            if (stats == null) return 0;
            return stats.runStats.TryGetValue(LastBossStat, out int level) ? level : 0;
        }

        /// <summary>
        /// Make a monster a boss. Scaling is re-applied every spawn (a despawn restores
        /// the monster to normal size), while health is boosted only the first time so
        /// it never compounds across respawns.
        /// </summary>
        public static void Promote(EnemyParent parent)
        {
            if (!IsBossLevel || parent == null) return;

            Enemy? enemy = parent.Enemy;
            if (enemy == null) return;

            ApplyScale(enemy);
            ApplyResistance(enemy);

            if (_healthBoosted.Add(parent))
            {
                if (enemy.HasHealth && enemy.Health != null)
                    _baseHealth[parent] = enemy.Health.health;
                ApplyHealth(enemy);
                ApplyTremor(parent, enemy);
                Plugin.LogInfo($"[Promote] {parent.enemyName} is now a boss");
            }

            _bosses.Add(enemy);
            BossKit.Equip(parent, enemy);

            // Name it to the room once. A respawn re-applies size and resistance here, but the
            // room already knows, and the call is buffered, so sending it again would only
            // grow the buffer a late joiner has to chew through.
            if (parent.photonView != null && !_bossViews.ContainsKey(parent.photonView.ViewID))
            {
                _bossViews[parent.photonView.ViewID] = ThisLevel();
                BehemothsNet.SendBoss(_levelSerial, parent);
            }
        }

        /// <summary>True if this monster was promoted to a boss this level.</summary>
        public static bool IsBoss(Enemy enemy) => enemy != null && _bosses.Contains(enemy);

        /// <summary>
        /// Push the current config onto every boss that is alive right now. Size goes through
        /// ScalerCore's rescale path, the body caps are re-read by its per-frame clamp, health
        /// is rebuilt from the vanilla base so it never compounds, and resistance is re-set.
        /// Damage and the hit cap come off Tuning at hit time and reach reads the config, so neither
        /// needs anything here.
        /// </summary>
        public static void Retune()
        {
            if (!IsBossLevel || !SemiFunc.IsMasterClientOrSingleplayer()) return;

            // The boss screen has already been and gone, but the numbers are what a player
            // joining later is shown, so the room gets the new ones.
            Tuning = BossTuning.FromConfig(LevelNumber, Tuning.Shop);
            BehemothsNet.SendLevel(_levelSerial, true, Tuning);

            int touched = 0;
            foreach (KeyValuePair<EnemyParent, int> pair in _baseHealth)
            {
                EnemyParent parent = pair.Key;
                if (parent == null) continue;
                Enemy? enemy = parent.Enemy;
                if (enemy == null) continue;

                // A despawned boss gets its size and resistance back from Promote when it
                // respawns, but not its health, so the pool is retuned either way.
                RetuneHealth(enemy, pair.Value);
                if (!enemy.gameObject.activeInHierarchy) continue;
                RetuneScale(enemy);
                ApplyResistance(enemy);
                touched++;
            }
            Plugin.LogAlways($"[Tune] size {PluginConfig.BossSizeMultiplier.Value:0.##} collider {PluginConfig.BossColliderCap.Value:0.##} height {PluginConfig.BossHeightCap.Value:0.##} width {PluginConfig.BossWidthCap.Value:0.##} health x{Tuning.Health:0.##} resist {PluginConfig.BossDamageResistance.Value:0.##} damage x{Tuning.Damage:0.##}: {touched} live boss(es) updated");
        }

        private static void RetuneScale(Enemy enemy)
        {
            if (!enemy.HasRigidbody || enemy.Rigidbody == null)
            {
                ScaleBodiless(enemy);
                return;
            }

            GameObject body = enemy.Rigidbody.gameObject;
            ScaleController? ctrl = ScaleManager.GetController(body);
            if (ctrl == null) return;

            ScaleOptions options = BuildOptions();
            if (options.Factor <= 1f)
            {
                if (ctrl.IsScaled) ScaleManager.ForceRestore(body);
                return;
            }
            if (!ctrl.IsScaled)
            {
                ScaleManager.ApplyIfNotScaled(body, options);
                return;
            }
            // Same factor through Apply is ScalerCore's toggle and would shrink the boss, so a
            // cap-only change just swaps the options; the per-frame clamp picks the caps up.
            if (Mathf.Approximately(ctrl.CurrentOptions.Factor, options.Factor))
                ScaleManager.ForceUpdateOptions(body, options);
            else
                ScaleManager.ForceApply(body, options);
        }

        private static void RetuneHealth(Enemy enemy, int baseHealth)
        {
            if (!enemy.HasHealth || enemy.Health == null || baseHealth <= 0) return;
            if (KeepsNormalHealth(enemy) || enemy.Health.dead) return;

            EnemyHealth health = enemy.Health;
            int newMax = BossMaxHealth(baseHealth);
            if (newMax == health.health) return;

            // Keep the same fraction of the pool, so a wounded boss stays wounded.
            float fraction = health.health > 0 ? (float)health.healthCurrent / health.health : 1f;
            health.health = newMax;
            health.healthCurrent = Mathf.Clamp(Mathf.RoundToInt(newMax * fraction), 1, newMax);
        }

        /// <summary>
        /// A boss hit, after the damage multiplier and the fairness cap. The cap keeps a
        /// hit that was survivable at full health survivable at full health: a boosted hit
        /// never exceeds HitCap percent of the victim's max health unless the vanilla hit
        /// already did.
        /// </summary>
        public static int BoostHit(int damage, int maxHealth) =>
            LevelGrowth.Hit(damage, Tuning.Damage, maxHealth, Tuning.HitCap);

        /// <summary>
        /// Boost the cash value of every placed valuable in a boss level. Runs after the
        /// extraction goal is locked, so it is pure profit: it does not feed the value
        /// budget that decides how many valuables spawn, nor the goal you have to hit.
        /// Boss orbs are handled separately, on spawn.
        /// </summary>
        public static void BoostLevelValuables()
        {
            if (!IsBossLevel || LootBoosted) return;
            LootBoosted = true;

            float mult = Tuning.ValuableValue;
            if (mult == 1f) return;

            int boosted = 0;
            float added = 0f;
            foreach (var valuable in Object.FindObjectsOfType<ValuableObject>())
            {
                if (valuable == null || IsEnemyOrb(valuable)) continue;
                // A valuable still waiting on its own value roll (its coroutine polls the
                // level state and the view id) has nothing to multiply yet. Writing a value
                // now would also flip dollarValueSet and skip its roll, leaving it at the
                // placeholder 100. It gets boosted when it sets its value.
                if (!valuable.dollarValueSet) continue;
                float before = valuable.dollarValueCurrent;
                float after = LevelGrowth.Value(before, mult);
                SetValue(valuable, after);
                added += after - before;
                boosted++;
            }

            // Fold the extra value into the level's running total so map-value trackers
            // and the truck reflect the real haul. The extraction goal was already locked
            // in StartRoundLogic before this runs, so the goal itself stays put.
            if (added != 0f && RoundDirector.instance != null)
                RoundDirector.instance.haulGoalMax += (int)added;

            Plugin.LogAlways($"[Loot] boosted {boosted} valuable(s) x{mult} (+{added:F0})");
        }

        /// <summary>
        /// Boost a placed valuable that set its value after the level sweep ran. Called from
        /// inside its own DollarValueSetLogic, so the game's coroutine still adds the boosted
        /// value to the running total itself; nothing to fold in here.
        /// </summary>
        public static void BoostLateValuable(ValuableObject valuable)
        {
            if (!IsBossLevel || !LootBoosted) return;

            float mult = Tuning.ValuableValue;
            if (mult == 1f) return;

            float after = LevelGrowth.Value(valuable.dollarValueCurrent, mult);
            SetValue(valuable, after);
            Plugin.LogInfo($"[Loot] late valuable {valuable.name} x{mult} -> {after}");
        }

        /// <summary>
        /// Set a valuable's value and sync it to other players. Mirrors the game's own
        /// DollarValueSet path so the truck total and extraction tracking stay correct.
        /// </summary>
        public static void SetValue(ValuableObject valuable, float value)
        {
            // Route through DollarValueSetRPC (locally too) so value-tracking mods that
            // hook it see the new price on the host, not just on remote clients. The
            // game's own RPC sets the fields; in singleplayer we call it directly.
            if (SemiFunc.IsMultiplayer())
            {
                if (valuable.photonView != null && valuable.photonView.ViewID != 0)
                    valuable.photonView.RPC("DollarValueSetRPC", RpcTarget.All, value);
            }
            else
            {
                valuable.DollarValueSetRPC(value, default);
            }
        }

        public static bool IsEnemyOrb(ValuableObject valuable) => OrbOf(valuable) != null;

        private static EnemyValuable? OrbOf(ValuableObject valuable) =>
            valuable.GetComponentInParent<EnemyValuable>() ?? valuable.GetComponentInChildren<EnemyValuable>();

        // Amber so the big prizes read at a glance.
        private static readonly Color OrbColor = new(1f, 0.55f, 0.05f);

        /// <summary>
        /// Tint a boss orb's fresnel glow so it stands out. A local visual, painted by every
        /// machine that runs the mod on a boss level, and each player's own OrbGlow setting
        /// decides whether theirs is painted.
        /// </summary>
        public static void TintOrb(EnemyValuable ev)
        {
            if (!PluginConfig.OrbGlow.Value || ev == null) return;

            // Set both the default and indestructible colors so the startup lerp lands
            // on our color instead of fading back to the vanilla glow.
            ev.fresnelColorDefault = OrbColor;
            ev.fresnelColorIndestructible = OrbColor;
            if (ev.outerMaterial != null)
                ev.outerMaterial.SetColor("_FresnelColor", OrbColor);
        }

        /// <summary>
        /// The Peeper has no physics body, so ScalerCore has nothing to hold on to. It never moves
        /// off its spot on the ceiling and it hangs from its own origin, so growing it right there
        /// is all it takes. Every machine does it for itself.
        /// </summary>
        private static void ScaleBodiless(Enemy enemy)
        {
            if (!enemy.TryGetComponent(out EnemyCeilingEye _)) return;
            enemy.transform.localScale = Vector3.one * Mathf.Max(1f, Tuning.Size);
        }

        private static void ApplyScale(Enemy enemy)
        {
            if (!enemy.HasRigidbody || enemy.Rigidbody == null)
            {
                ScaleBodiless(enemy);
                return;
            }

            ScaleOptions options = BuildOptions();
            if (options.Factor <= 1f) return;

            // A despawn restores the scale (ScaleController.OnDisable), so a respawn needs
            // a fresh apply. If the controller is somehow still scaled, leave it: a second
            // apply at the same factor is ScalerCore's toggle and would shrink the boss.
            GameObject body = enemy.Rigidbody.gameObject;
            ScaleManager.ApplyIfNotScaled(body, options);

            // ScalerCore turns a target it will not take into a quiet no-op, and the size is
            // the one part of a Behemoth that travels on its sync rather than ours. Say so:
            // a boss that stays vanilla-sized stays vanilla-sized for the whole lobby.
            if (!ScaleManager.IsScaled(body))
            {
                // No name at the normal log level. The console would tell you who is here.
                Plugin.LogAlways("[Promote] ScalerCore did not take the size on one of them, it stays vanilla-sized for everyone");
                Plugin.LogInfo($"[Promote] that was {enemy.name}");
            }
        }

        private static ScaleOptions BuildOptions()
        {
            ScaleOptions options = ScaleOptions.Growth;
            options.Factor = PluginConfig.BossSizeMultiplier.Value;
            options.AllowedTargets = ScaleTargets.Enemies;
            // The body scales with the look unless ColliderCap holds it back, so hits, grabs and
            // the monster's own reach line up with the mesh. The nav agent keeps vanilla width so
            // it still fits the doorways the navmesh was baked for.
            options.EnemyPhysicalFactorCap = PluginConfig.BossColliderCap.Value;
            options.EnemyWidthFactorCap = PluginConfig.BossWidthCap.Value;
            options.EnemyHeightFactorCap = PluginConfig.BossHeightCap.Value;
            options.EnemyNavRadiusFactorCap = 1f;
            // A boss stays a boss: a shrink ray can't shrink it and taking a hit
            // doesn't snap it back to normal size.
            options.RejectExternalApply = true;
            options.IgnoreBonkExpand = true;
            return options;
        }

        private static void ApplyResistance(Enemy enemy)
        {
            if (!enemy.HasHealth || enemy.Health == null) return;

            float resist = Mathf.Clamp(PluginConfig.BossDamageResistance.Value, 0f, 0.9f);
            // Long timer because the game zeroes resistance once it lapses; re-applied
            // every spawn, so a respawned boss stays tough. Zero with no timer clears it.
            enemy.Health.OverrideDamageResistance(resist, resist > 0f ? 1e9f : 0f);
        }

        private static void ApplyHealth(Enemy enemy)
        {
            if (!enemy.HasHealth || enemy.Health == null) return;

            if (Tuning.Health <= 1f || KeepsNormalHealth(enemy)) return;

            int newMax = BossMaxHealth(enemy.Health.health);
            enemy.Health.health = newMax;
            // OnSpawn ran just before this (sets healthCurrent = health), so lift the
            // live pool to match the new maximum.
            enemy.Health.healthCurrent = newMax;
            Plugin.LogVerbose($"[Promote] health -> {newMax}");
        }

        private static int BossMaxHealth(int baseHealth) => LevelGrowth.Health(baseHealth, Tuning.Health);

        // The Tick keeps its normal pool. Its health is its hunger: it only bites while below
        // the full mark its animator holds, and that mark is not networked, so a bigger pool
        // would leave it either never biting or looking full forever to everyone else. Size,
        // resistance, and damage still apply to it.
        private static bool KeepsNormalHealth(Enemy enemy) => enemy.GetComponentInChildren<EnemyTick>(true) != null;

        /// <summary>
        /// How wide a boss's body is compared to vanilla, worked out the way ScalerCore clamps
        /// it: WidthCap when it is below the size, else ColliderCap when that is, else the size.
        /// </summary>
        public static float BodyWidth()
        {
            float size = PluginConfig.BossSizeMultiplier.Value;
            float width = PluginConfig.BossWidthCap.Value;
            float collider = PluginConfig.BossColliderCap.Value;
            if (width > 0f && size > width) return Mathf.Max(1f, width);
            if (collider > 0f && size > collider) return Mathf.Max(1f, collider);
            return Mathf.Max(1f, size);
        }

        private static void ApplyTremor(EnemyParent parent, Enemy enemy)
        {
            if (!enemy.HasRigidbody || enemy.Rigidbody == null) return;

            var body = enemy.Rigidbody.gameObject;
            if (body.GetComponent<BehemothTremor>() != null) return;
            body.AddComponent<BehemothTremor>().Setup(parent, enemy.Rigidbody.rb);
        }
    }
}
