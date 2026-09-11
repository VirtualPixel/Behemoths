using System.Collections.Generic;
using Behemoths.Configuration;
using Photon.Pun;
using ScalerCore;
using UnityEngine;

namespace Behemoths.Services
{
    /// <summary>
    /// Host-side brain for boss levels. Decides once per level whether it is a boss
    /// level (climbing chance, map odds, a cooldown), turns its monsters into bosses,
    /// and tracks which monsters are bosses so the damage patches can find them.
    ///
    /// Everything here runs on the master client only. ScalerCore syncs the visual
    /// scaling down to other ScalerCore clients; the cash and damage changes ride
    /// vanilla RPCs that reach every player, modded or not.
    /// </summary>
    internal static class BossRoundService
    {
        /// <summary>
        /// Run stat holding the level number of the last boss level (0 = none yet). It
        /// lives in the game's own run stats, so it is saved with the run and cleared by
        /// the game when a new run starts.
        /// </summary>
        private const string LastBossStat = "behemothsLastBossLevel";

        /// <summary>True while the current level is a boss level.</summary>
        public static bool IsBossLevel { get; private set; }

        // The monsters promoted to bosses this level (for the damage patches).
        private static readonly HashSet<Enemy> _bosses = new();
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
            IsBossLevel = false;
            _bosses.Clear();
            _healthBoosted.Clear();
            _baseHealth.Clear();
            LootBoosted = false;
        }

        /// <summary>
        /// Roll the current level. Called once per level on the host, after ResetLevel.
        /// </summary>
        public static void DecideForLevel()
        {
            if (!SemiFunc.RunIsLevel()) return;

            if (!PluginConfig.Enabled.Value)
            {
                Plugin.LogAlways("[Decide] mod disabled, normal level");
                return;
            }

            var rm = RunManager.instance;
            int levelNumber = rm.levelsCompleted + 1; // levelsCompleted is 0 on the first level
            string map = BossOdds.MapName(rm.levelCurrent);

            if (levelNumber < PluginConfig.EarliestLevel.Value)
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) below earliest ({PluginConfig.EarliestLevel.Value}), normal level");
                return;
            }

            int lastBoss = LastBossLevel();
            int cooldown = PluginConfig.CooldownLevels.Value;
            if (lastBoss > 0 && levelNumber - lastBoss <= cooldown)
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) on cooldown ({levelNumber - lastBoss} since the boss on level {lastBoss}, cooldown {cooldown}), normal level");
                return;
            }

            float chance = BossOdds.ChanceFor(rm.levelCurrent);
            float roll = Random.Range(0f, 100f);

            if (roll < chance)
            {
                IsBossLevel = true;
                // Written straight into the dictionary: PunManager's stat setter reads a
                // field it only fills in Start, and this runs from an Awake in the same
                // scene load. Only the host decides, so nothing needs to reach clients.
                StatsManager.instance.runStats[LastBossStat] = levelNumber;
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) is a BOSS LEVEL (rolled {roll:F1} < {chance:F1})");
            }
            else
            {
                Plugin.LogAlways($"[Decide] level {levelNumber} ({map}) normal (rolled {roll:F1} >= {chance:F1})");
            }
        }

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
        }

        /// <summary>True if this monster was promoted to a boss this level.</summary>
        public static bool IsBoss(Enemy enemy) => enemy != null && _bosses.Contains(enemy);

        /// <summary>
        /// Push the current config onto every boss that is alive right now. Size goes through
        /// ScalerCore's rescale path, the body caps are re-read by its per-frame clamp, health
        /// is rebuilt from the vanilla base so it never compounds, and resistance is re-set.
        /// Damage, hit cap, and reach read the config at hit time and need nothing here.
        /// </summary>
        public static void Retune()
        {
            if (!IsBossLevel || !SemiFunc.IsMasterClientOrSingleplayer()) return;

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
            Plugin.LogAlways($"[Tune] size {PluginConfig.BossSizeMultiplier.Value:0.##} collider {PluginConfig.BossColliderCap.Value:0.##} height {PluginConfig.BossHeightCap.Value:0.##} width {PluginConfig.BossWidthCap.Value:0.##} health x{PluginConfig.BossHealthMultiplier.Value:0.##} resist {PluginConfig.BossDamageResistance.Value:0.##} damage x{PluginConfig.BossDamageMultiplier.Value:0.##}: {touched} live boss(es) updated");
        }

        private static void RetuneScale(Enemy enemy)
        {
            if (!enemy.HasRigidbody || enemy.Rigidbody == null) return;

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
        public static int BoostHit(int damage, int maxHealth)
        {
            float mult = PluginConfig.BossDamageMultiplier.Value;
            if (damage <= 0 || mult <= 1f) return damage;

            int boosted = Mathf.RoundToInt(damage * mult);
            float capPercent = PluginConfig.BossHitCap.Value;
            if (capPercent < 100f)
            {
                int cap = Mathf.RoundToInt(maxHealth * capPercent / 100f);
                boosted = Mathf.Min(boosted, Mathf.Max(damage, cap));
            }
            return boosted;
        }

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

            float mult = PluginConfig.ValuableValueMultiplier.Value;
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
                float after = Mathf.Round(before * mult);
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

            float mult = PluginConfig.ValuableValueMultiplier.Value;
            if (mult == 1f) return;

            float after = Mathf.Round(valuable.dollarValueCurrent * mult);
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

        /// <summary>Tint a boss orb's fresnel glow so it stands out. Host-local visual.</summary>
        public static void TintOrb(ValuableObject valuable)
        {
            if (!PluginConfig.OrbGlow.Value) return;
            EnemyValuable? ev = OrbOf(valuable);
            if (ev == null) return;

            // Set both the default and indestructible colors so the startup lerp lands
            // on our color instead of fading back to the vanilla glow.
            ev.fresnelColorDefault = OrbColor;
            ev.fresnelColorIndestructible = OrbColor;
            if (ev.outerMaterial != null)
                ev.outerMaterial.SetColor("_FresnelColor", OrbColor);
        }

        private static void ApplyScale(Enemy enemy)
        {
            if (!enemy.HasRigidbody || enemy.Rigidbody == null) return;

            ScaleOptions options = BuildOptions();
            if (options.Factor <= 1f) return;

            // A despawn restores the scale (ScaleController.OnDisable), so a respawn needs
            // a fresh apply. If the controller is somehow still scaled, leave it: a second
            // apply at the same factor is ScalerCore's toggle and would shrink the boss.
            ScaleManager.ApplyIfNotScaled(enemy.Rigidbody.gameObject, options);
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

            if (PluginConfig.BossHealthMultiplier.Value <= 1f || KeepsNormalHealth(enemy)) return;

            int newMax = BossMaxHealth(enemy.Health.health);
            enemy.Health.health = newMax;
            // OnSpawn ran just before this (sets healthCurrent = health), so lift the
            // live pool to match the new maximum.
            enemy.Health.healthCurrent = newMax;
            Plugin.LogVerbose($"[Promote] health -> {newMax}");
        }

        private static int BossMaxHealth(int baseHealth) =>
            Mathf.Max(1, Mathf.RoundToInt(baseHealth * Mathf.Max(1f, PluginConfig.BossHealthMultiplier.Value)));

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
