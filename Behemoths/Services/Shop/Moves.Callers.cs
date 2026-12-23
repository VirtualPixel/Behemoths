using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        /// <summary>The loud ones.</summary>
        private static void Callers()
        {
            // His first step is the stun patch. The whole swing is the warning for the rest.
            Start<SlowWalkerAttack>("StateAttack", (slam, kit) =>
                BlackHole.Open(kit, slam.transform.position, slam.enemy.TryGetComponent(out EnemySlowWalker trudge) ? trudge.targetPlayer : null));
            Before<EnemySlowWalker>("StateAttack", (trudge, kit) =>
            {
                if (!BlackHole.HoldsSomeone) return false;
                trudge.UpdateState(EnemySlowWalker.State.Idle);
                return true;
            });

            Start<EnemyUpscream>("StateAttack", (upscream, kit) =>
            {
                Crowd.Call(kit, kit.Position, kit.Steps >= 3 ? 2 : 1, kit.Kind);
            });

            Start<EnemyBowtie>("StateYell", (bowtie, kit) =>
            {
                bool everyone = kit.Steps >= 2;
                foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
                {
                    if (player == null || player.isDisabled) continue;
                    Vector3 to = player.transform.position - kit.Position;
                    if (to.magnitude > (everyone ? 14f : 9f)) continue;
                    if (!everyone && Vector3.Dot(bowtie.transform.forward, to.normalized) < 0.5f) continue;
                    if (Crowd.Sees(bowtie.enemy.CenterTransform.position, player, 15f)) Crowd.KnockLoose(player, 1f);
                }
                if (kit.Steps >= 3) EmptyCarts(bowtie, kit.Position, 10f, kit.Steps >= 4);
            });

            Start<EnemyCeilingEye>("StateHasTarget", (eye, kit) => kit.Flag = false);
            During<EnemyCeilingEye>("StateHasTarget", (eye, kit) =>
            {
                if (eye.eyeDamageWaitTimer > 0f || eye.targetPlayer == null) return;
                if (!kit.Flag) Crowd.Call(kit, eye.targetPlayer.transform.position, kit.Steps >= 3 ? 2 : 1);
                kit.Flag = true;

                // Whoever comes to pull you away gets looked at instead. Once every few seconds,
                // or two people side by side would trade it back and forth.
                if (kit.Steps < 2 || Time.time < kit.Next) return;
                PlayerAvatar? helper = Crowd.NextPlayer(eye.targetPlayer.transform.position, 2.5f, eye.targetPlayer);
                if (helper == null || !Crowd.Sees(eye.enemy.Vision.VisionTransform.position, helper, 20f)) return;
                kit.Next = Time.time + 6f;
                eye.targetPlayer = helper;
                if (SemiFunc.IsMultiplayer()) Crowd.TellTarget(eye.photonView, "TargetPlayerRPC", helper);
                else eye.TargetPlayerRPC(helper.photonView.ViewID);
                eye.eyeDamageWaitTimer = 3f;
            });

            Start<EnemyAnimal>("StateWreakHavoc", (animal, kit) => ChainOver(kit));
            During<EnemyAnimal>("StateWreakHavoc", (animal, kit) =>
            {
                if (Time.time < kit.Next || animal.playerTarget == null) return;
                kit.Next = Time.time + 1f;
                if (kit.Steps >= 3)
                    foreach (Object friend in kit.Done)
                        if (friend is Enemy runner && runner != null && runner.HasStateInvestigate) Crowd.Send(runner, kit.Position);
                if (kit.Count >= Mathf.Min(kit.Steps, 2)) return;
                Enemy? sleeper = Crowd.Others(kit, kit.Position, 8f).FirstOrDefault(e => !kit.Done.Contains(e));
                if (sleeper == null) return;
                kit.Count++;
                kit.Done.Add(sleeper);
                Crowd.Send(sleeper, animal.playerTarget.transform.position);
            });


            // Further along the fuse for each one ahead of it in line, so there is a beat between them.
            Start<EnemyBang>("StateFuse", (bang, kit) =>
            {
                if (kit.Steps < 2) return;
                List<EnemyBang> units = EnemyBangDirector.instance.units;
                bang.FuseSet(true, Mathf.Min(0.12f * (units.Count - 1 - units.IndexOf(bang)), 0.5f));
            });
            // A ring around you while there is plenty of fuse left, then in.
            During<EnemyBang>("StateMove", (bang, kit) =>
            {
                PlayerAvatar? target = EnemyBangDirector.instance.playerTarget;
                if (target == null || !bang.fuseActive) return;
                List<EnemyBang> units = EnemyBangDirector.instance.units;
                int place = units.IndexOf(bang);
                PlayerAvatar? friend = kit.Steps >= 3 && place % 2 == 1 ? Crowd.NextPlayer(target.transform.position, 20f, target) : null;
                if (friend == null && bang.fuseLerp > 0.6f) return;
                Vector3 goal = friend != null ? friend.transform.position : target.transform.position;
                Vector3 side = Quaternion.Euler(0f, 360f / Mathf.Max(1, units.Count) * place, 0f) * Vector3.forward;
                if (Crowd.OnNavMesh(goal + side * (bang.fuseLerp > 0.6f ? 1f : 4f), 1f, out Vector3 spot)) bang.enemy.NavMeshAgent.SetDestination(spot);
            });

            // kit.Flag is lying still, kit.Count is how often it already did. It keeps laughing
            // quietly and its eyes stay open, so you can tell.
            Start<EnemyBombThrowerHead>("StateActive", (head, kit) =>
            {
                kit.Flag = kit.Count == 0;
                kit.Next = Time.time + PlayDead;
            });
            During<EnemyBombThrowerHead>("StateActive", PlaysDead);
            Start<EnemyBombThrowerHead>("StateExplode", (head, kit) => kit.Count = 0);

            Start<EnemyTick>("StateBite", (tick, kit) => kit.Flag = true);
            Start<EnemyTick>("StateTumbleEnd", (tick, kit) =>
            {
                if (!kit.Flag) return;
                kit.Flag = false;
                IEnumerable<Enemy> hurt = Crowd.Others(kit, kit.Position, 20f).Where(e => e.HasHealth && e.Health.healthCurrent < e.Health.health);
                foreach (Enemy enemy in hurt.Take(1))
                    enemy.Health.Heal(Mathf.Min(enemy.Health.health / 4, enemy.Health.health - enemy.Health.healthCurrent));
            });

            // Full and on its way out, it has room for one more.
            Before<EnemyTick>("StateRunAway", (tick, kit) =>
            {
                if (kit.Steps < 2 || kit.Count > 0) return false;
                PlayerAvatar? next = Crowd.NextPlayer(kit.Position, 8f, tick.playerTarget);
                if (next == null) return false;
                kit.Count++;
                tick.playerTarget = next;
                Crowd.TellTarget(tick.photonView, "UpdatePlayerTargetRPC", next);
                tick.UpdateState(EnemyTick.State.Notice);
                return true;
            });

            Start<EnemySpinny>("StateRouletteEffect", SharePrize);
            Before<EnemySpinny>("StateLeave", (gambit, kit) =>
            {
                PlayerAvatar? last = kit.Player;
                kit.Player = null;
                PlayerAvatar? next = kit.Steps >= 3 && last != null && kit.Count == 0 ? Crowd.NextPlayer(kit.Position, 8f, last) : null;
                if (next == null)
                {
                    kit.Count = 0;
                    return false;
                }
                kit.Count = 1;
                gambit.UpdatePlayerTarget(next.photonView.ViewID);
                gambit.UpdateState(EnemySpinny.State.GoToPlayer);
                return true;
            });
        }

        private static void SharePrize(EnemySpinny gambit, BossKit kit)
        {
            EnemySpinny.Colors prize = gambit.GetCurrentColorbyAngle(gambit.targetAngleDegrees);
            kit.Player = gambit.playerTarget;
            var done = new List<Object>();
            for (int i = 0; i < (kit.Steps >= 2 ? 99 : 1); i++)
            {
                PlayerAvatar? friend = Crowd.NextPlayer(kit.Position, 6f, gambit.playerTarget, done);
                if (friend == null) return;
                done.Add(friend);
                PlayerHealth health = friend.playerHealth;
                switch (prize)
                {
                    case EnemySpinny.Colors.Green: health.HealOther(25, true); break;
                    case EnemySpinny.Colors.White: health.HealOther(health.maxHealth, true); break;
                    case EnemySpinny.Colors.Red: health.HurtOther(50, friend.transform.position, false); break;
                    // Leaves you with one, the same as the one who spun it.
                    case EnemySpinny.Colors.Black: health.HurtOther(health.health - 1, friend.transform.position, false); break;
                }
            }
        }

        private const float PlayDead = 40f;

        private static void PlaysDead(EnemyBombThrowerHead head, BossKit kit)
        {
            Vector3 position = head.physGrabObject.centerPoint;
            PlayerAvatar? closest = Crowd.NextPlayer(position, 7f, null);
            if (!kit.Flag)
            {
                // Got away from it. Last step only, and only once, then the fuse runs out as usual.
                if (kit.Steps < 3 || kit.Count >= 2 || closest != null || head.stateTimer > 2.5f) return;
                kit.Flag = true;
                kit.Next = Time.time + PlayDead;
            }

            bool woken = closest != null && Vector3.Distance(closest.transform.position, position) < 2.5f;
            if (woken || Time.time > kit.Next || head.physGrabObject.playerGrabbing.Count > 0)
            {
                kit.Flag = false;
                kit.Count++;
                if (closest != null) head.UpdatePlayerTarget(closest);
                head.stateTimer = 4f;
                return;
            }
            head.stateTimer = 5f;
            head.activeDisableTimer = 0.2f;

            // Into the cart while nobody is near enough to see it climb in.
            if (kit.Steps < 2 || closest != null) return;
            foreach (PhysGrabCart cart in Carts.All())
            {
                Vector3 to = cart.inCart.position + Vector3.up * 0.8f - position;
                var flat = new Vector3(to.x, 0f, to.z);
                if (to.magnitude > 6f || flat.magnitude < 0.3f || !Carts.Free(cart)) continue;
                head.physGrabObject.OverrideZeroGravity();
                head.physGrabObject.rb.linearVelocity = to.y > 0.3f ? Vector3.up * 4f : Vector3.ClampMagnitude(to * 4f, 4f);
                return;
            }
        }

        private const float TossBreak = 20f;
        private static int tosses;
        private static float nextToss;

        /// <summary>
        /// The game already threw them. With another one close enough to catch, it's that way.
        /// </summary>
        internal static void Tossed(EnemyUpscream thrower)
        {
            BossKit? kit = Ready(thrower);
            if (kit == null || kit.Steps < 2 || Time.time < nextToss) return;
            PlayerAvatar player = thrower.targetPlayer;
            Enemy? next = null;
            foreach (Enemy enemy in Crowd.Others(kit, kit.Position, 12f))
                if (BossKit.Of(enemy)?.Kind == kit.Kind && !enemy.IsStunned() && Vector3.Distance(enemy.transform.position, kit.Position) > 2f)
                {
                    next = enemy;
                    break;
                }
            if (next == null || !next.TryGetComponent(out EnemyUpscream catcher) || !Crowd.Open(next.CenterTransform.position, player, 14f)) return;

            tosses++;
            if (tosses >= kit.Steps - 1)
            {
                // That's enough. Everyone lets go of it for a while, and they can catch their breath.
                tosses = 0;
                nextToss = Time.time + TossBreak;
            }
            Vector3 thrown = (player.transform.position - thrower.upscreamAnim.transform.position).normalized * 45f;
            Vector3 to = next.transform.position - player.transform.position;
            to.y = 0f;
            Vector3 speed = to.normalized * Mathf.Clamp(to.magnitude * 1.2f, 4f, 9f) + Vector3.up * 4f;
            player.tumble.TumbleForce(speed * player.tumble.rb.mass - thrown);

            catcher.targetPlayer = player;
            Crowd.TellTarget(catcher.photonView, "TargetPlayerRPC", player);
            catcher.UpdateState(EnemyUpscream.State.PlayerNotice);
            thrower.UpdateState(EnemyUpscream.State.Leave);
        }

        internal static void ForgetLevel()
        {
            landed.Clear();
            tosses = 0;
            nextToss = 0f;
        }

        private static void EmptyCarts(EnemyBowtie bowtie, Vector3 position, float reach, bool shove)
        {
            foreach (PhysGrabCart cart in Carts.All())
            {
                if (Vector3.Distance(cart.transform.position, position) > reach) continue;
                foreach (PhysGrabObject thing in Carts.Inside(cart))
                {
                    Vector3 away = thing.centerPoint - cart.inCart.position;
                    away.y = 0f;
                    thing.rb.linearVelocity = away.normalized * 2f + Vector3.up * 5f;
                }
                if (!shove || !Carts.Free(cart) || Carts.OffLimits(cart.transform.position, cart)) continue;
                bowtie.StartCoroutine(Shove(cart, position));
            }
        }

        // The loot goes first. A cart that rolls takes everything in it along. And it doesn't roll
        // far by itself, so it gets blown along for a bit.
        private static IEnumerator Shove(PhysGrabCart cart, Vector3 from)
        {
            yield return new WaitForSeconds(0.6f);
            for (float left = 0.8f; left > 0f && Carts.Free(cart); left -= Time.fixedDeltaTime)
            {
                Vector3 roll = cart.transform.position - from;
                roll.y = 0f;
                roll.Normalize();
                if (!Crowd.OnNavMesh(cart.transform.position + roll * 1.5f, 0.75f, out _)) yield break;
                cart.rb.linearVelocity = roll * 4f + Vector3.up * cart.rb.linearVelocity.y;
                yield return new WaitForFixedUpdate();
            }
        }

        /// <summary>Someone hit a gnome, or picked one up. The others heard.</summary>
        internal static void GnomeComplaint(EnemyGnome gnome, PlayerAvatar? culprit, int fromStep)
        {
            BossKit? kit = Ready(gnome);
            if (kit == null || kit.Steps < fromStep || EnemyGnomeDirector.instance == null) return;
            PlayerAvatar? player = culprit != null ? culprit : Crowd.NextPlayer(kit.Position, 15f, null);
            if (player != null) EnemyGnomeDirector.instance.SetTarget(player);
        }

        internal static void Rang(EnemyTricycle bella)
        {
            BossKit? kit = Ready(bella);
            if (kit != null) Crowd.Call(kit, kit.Position, Mathf.Min(kit.Steps, 2));
        }

        internal static void Popped(EnemyBirthdayBoy boy, Vector3 where)
        {
            BossKit? kit = Ready(boy);
            if (kit == null) return;
            PlayerAvatar? popper = Crowd.NextPlayer(where, 4f, null);
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
            {
                if (player == null || player.isDisabled || player.tumble == null) continue;
                if (player != popper && (kit.Steps < 2 || Vector3.Distance(player.transform.position, where) > 4f)) continue;
                if (kit.Steps >= 3) Crowd.KnockLoose(player, 1.5f);
                player.tumble.TumbleRequest(true, false);
                player.tumble.TumbleOverrideTime(1.5f);
                Crowd.Toss(player, Vector3.up * 7f);
            }
            if (kit.Steps < 2) return;
            foreach (Collider hit in Physics.OverlapSphere(where, 4f, LayerMask.GetMask("PhysGrabObject")))
            {
                var thing = hit.GetComponentInParent<ValuableObject>();
                if (thing != null && thing.physGrabObject.rb != null && !thing.physGrabObject.rb.isKinematic) thing.physGrabObject.rb.linearVelocity = Vector3.up * 5f;
            }
        }
    }
}
