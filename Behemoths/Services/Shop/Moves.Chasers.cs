using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        /// <summary>The ones that don't stop at you, and the ones that aren't really gone.</summary>
        private static void Chasers()
        {
            // Out of time, or out of someone to chase. The game has forgotten which one a frame later.
            Instead<EnemyDuck>("ChaseStop", (duck, kit) =>
            {
                kit.Flag = duck.chaseTimer >= 10f;
                return false;
            });
            Before<EnemyDuck>("StateDeTransform", (duck, kit) =>
            {
                bool tired = kit.Flag;
                kit.Flag = false;
                PlayerAvatar? next = tired ? NextVictim(kit, duck.playerTarget, 12f, 3, kit.Steps >= 2 ? kit.Player : null) : null;
                if (next == null) return ChainOver(kit);
                duck.playerTarget = next;
                Crowd.TellTarget(duck.photonView, "UpdatePlayerTargetRPC", next);
                duck.chaseTimer = 0f;
                duck.UpdateState(EnemyDuck.State.ChaseNavmesh);
                return true;
            });

            Instead<EnemyElsa>("StateRoamSmall", (elsa, kit) => kit.GetComponent<ElsaFetch>().Busy());
            During<EnemyElsa>("StateGoToPlayerSmall", (elsa, kit) => kit.GetComponent<ElsaFetch>().Snatch());

            // Caught before it shrinks. A stun or an empty room still ends it.
            Before<EnemyElsa>("StateTransformBigToSmall", (elsa, kit) =>
            {
                PlayerAvatar? next = elsa.enemy.IsStunned() ? null : NextVictim(kit, elsa.playerTarget, 15f);
                if (next == null) return ChainOver(kit);
                elsa.playerTarget = next;
                Crowd.TellTarget(elsa.photonView, "UpdatePlayerTargetRPC", next);
                elsa.chaseTimer = 0f;
                elsa.UpdateState(EnemyElsa.State.GoToPlayerBig);
                return true;
            });

            // One long last one before it lets go. It is the game's own state for it, so everyone
            // sees it, and it comes out wherever you look. kit.Player is whoever is on that last one.
            Before<EnemySlowMouth>("StateDetach", (spewer, kit) =>
            {
                PlayerAvatar? face = spewer.playerTarget;
                bool more = kit.Steps >= 3 && face != null && !face.isDisabled && kit.Player != face;
                kit.Player = more ? face : null;
                if (more) spewer.UpdateState(EnemySlowMouth.State.Puke);
                return more;
            });
            Start<EnemySlowMouth>("StatePuke", (spewer, kit) =>
            {
                if (kit.Player != null) spewer.stateTimer = LastPuke;
            });
            During<EnemySlowMouth>("StatePuke", (spewer, kit) =>
            {
                if (kit.Player != null && spewer.stateTimer < 0.2f) spewer.UpdateState(EnemySlowMouth.State.Detach);
            });
            During<EnemySlowMouth>("StateDetach", (spewer, kit) =>
            {
                if (spewer.currentState == EnemySlowMouth.State.Leave) kit.Flag = true;
            });
            Before<EnemySlowMouth>("StateLeave", (spewer, kit) =>
            {
                bool letGo = kit.Flag;
                kit.Flag = false;
                PlayerAvatar? next = letGo ? NextVictim(kit, spewer.playerTarget, 10f) : null;
                if (next == null) return ChainOver(kit);
                spewer.UpdatePlayerTarget(next);
                spewer.TargettingPlayerStart();
                spewer.possessCooldown = 0f;
                // Letting go gives it two seconds to live.
                spewer.enemy.EnemyParent.SpawnedTimerSet(60f);
                spewer.UpdateState(EnemySlowMouth.State.GoToPlayer);
                return true;
            });

            Start<EnemyRobe>("StateSeekPlayer", (robe, kit) =>
            {
                if (kit.Count < Mathf.Min(kit.Steps, 2) && robe.targetPlayer != null) robe.StartCoroutine(TurnUpBehind(robe, kit));
            });

            // kit.Count: 0 is still to fake it, 1 is on her way to the wrong one, 2 is done lying.
            Start<EnemyShadow>("StateChooseTarget", (loom, kit) => kit.Count = loom.skipTargetTell ? 2 : 0);
            During<EnemyShadow>("StateChooseTarget", (loom, kit) =>
            {
                // The game already warned the first one. Give that a moment to arrive.
                if (kit.Count != 0 || loom.stateTimer > 0.4f || loom.playerTarget == null) return;
                kit.Count = 1;
                PlayerAvatar? loner = kit.Steps >= 3 ? Crowd.Loner() : null;
                bool goodLoner = loner != null && loner != loom.playerTarget && FarFromHer(kit, loner);
                Sneak(loom, goodLoner ? loner : SomeoneElse(kit, loom.playerTarget));
            });
            During<EnemyShadow>("StateFollow", (loom, kit) =>
            {
                if (kit.Steps < 2 || kit.Count != 1 || loom.playerTarget == null || loom.distanceFromPlayer > 10f || loom.closeEnoughToReachOut) return;
                kit.Count = 2;
                Sneak(loom, SomeoneElse(kit, loom.playerTarget));
            });
            Before<EnemyShadow>("StateCoolDown", (loom, kit) =>
            {
                bool again = kit.Steps >= 4 && !kit.Flag && !loom.isStuckAttacking && loom.playerTarget != null && !loom.playerTarget.isDisabled;
                kit.Flag = again;
                if (!again) return false;
                kit.Count = 2;
                loom.UpdateState(EnemyShadow.State.Follow);
                return true;
            });

            Instead<EnemyRunner>("StateStuckAttackNotice", (reaper, kit) =>
            {
                if (!kit.TryGetComponent(out Whirl whirl) || !whirl.Busy) return false;
                whirl.Winding();
                return true;
            });
            Instead<EnemyRunner>("StateAttackPlayer", (reaper, kit) =>
            {
                if (!kit.TryGetComponent(out Whirl whirl)) return false;
                if (!whirl.Busy) return reaper.stateImpulse && whirl.SpinUp(reaper.targetPlayer);
                whirl.Spinning();
                return true;
            });

            Before<EnemyHeadGrabber>("StateGotoPlayer", (grabber, kit) =>
            {
                if (!grabber.headTargetActive || Time.time < kit.Next) return false;
                kit.Next = Time.time + 20f;
                grabber.UpdateState(EnemyHeadGrabber.State.Leave);
                return true;
            });
            Start<EnemyHeadGrabber>("StateLeave", (grabber, kit) =>
            {
                Enemy? cover = grabber.headTargetActive && kit.Steps >= 2 ? Crowd.NearestMonster(kit, kit.Position, 60f, 5f) : null;
                if (cover != null && Crowd.OnNavMesh(cover.transform.position, 3f, out Vector3 spot)) grabber.agentDestination = spot;
            });
        }

        private const float LastPuke = 5f;
        private static readonly Dictionary<PlayerAvatar, float> landed = new();

        /// <summary>A hit from a boss landed on someone. Only the Reaper takes that as a hint.</summary>
        internal static void Landed(HurtCollider hurt, PlayerAvatar player)
        {
            Enemy enemy = hurt.enemyHost;
            BossKit? kit = BossKit.Of(enemy);
            if (kit == null || kit.Steps == 0) return;
            if (hurt.playerRayCast && Physics.Linecast(hurt.transform.position, player.PlayerVisionTarget.VisionTransform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore)) return;
            if (kit.Kind.Id == "Tumbler" || kit.Kind.Id == "Hunter") kit.Player = player;
            if (kit.TryGetComponent(out Whirl whirl) && whirl.Busy)
            {
                whirl.Hit(player);
                return;
            }
            if (kit.Kind.Id != "Runner" || !enemy.TryGetComponent(out EnemyRunner reaper) || reaper.targetPlayer != player) return;
            // Still the last hit, not a new one.
            if (landed.TryGetValue(player, out float when) && Time.time < when + hurt.playerDamageCooldown) return;
            landed[player] = Time.time;

            if (Time.time > kit.Next) ChainOver(kit);
            kit.Next = Time.time + 12f;
            PlayerAvatar? next = NextVictim(kit, player, 15f);
            if (next == null) return;
            reaper.targetPlayer = next;
            Crowd.TellTarget(reaper.photonView, "TargetPlayerRPC", next);
            reaper.UpdateState(EnemyRunner.State.AttackPlayer);
            reaper.stateTimer = 2f;
        }

        /// <summary>The Headman lost someone and went back to wandering.</summary>
        internal static void GaveUp(EnemyStateChaseEnd state)
        {
            BossKit? kit = Ready(state);
            if (kit != null && !kit.Flag) state.StartCoroutine(ComeBack(kit, kit.Enemy.StateChase.ChasePosition));
        }

        private static IEnumerator ComeBack(BossKit kit, Vector3 spot)
        {
            kit.Flag = true;
            for (int visit = 0; visit < (kit.Steps >= 3 ? 2 : 1) && Idle(kit); visit++)
            {
                yield return new WaitForSeconds(8f);
                if (!Idle(kit)) break;
                Crowd.Send(kit.Enemy, spot);
                // Asked again and again, he stays put instead of wandering off.
                for (float wait = kit.Steps >= 2 ? 20f : 0f; wait > 0f && Idle(kit); wait -= 2f)
                {
                    yield return new WaitForSeconds(2f);
                    if (Idle(kit)) Crowd.Send(kit.Enemy, spot);
                }
            }
            kit.Flag = false;
        }

        private static bool Idle(BossKit kit) =>
            kit.Enemy.CurrentState == EnemyState.Roaming || kit.Enemy.CurrentState == EnemyState.Investigate;

        // No warning for this one, so she has to be far enough off to be seen and heard on the way.
        private static bool FarFromHer(BossKit kit, PlayerAvatar player) => Vector3.Distance(player.transform.position, kit.Position) > 10f;

        private static PlayerAvatar? SomeoneElse(BossKit kit, PlayerAvatar warned)
        {
            var others = new List<PlayerAvatar>();
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
                if (player != null && !player.isDisabled && player != warned && FarFromHer(kit, player)) others.Add(player);
            return others.Count > 0 ? others[Random.Range(0, others.Count)] : null;
        }

        private static void Sneak(EnemyShadow loom, PlayerAvatar? player)
        {
            if (player == null) return;
            loom.skipTargetTell = true;
            loom.UpdatePlayerTarget(player);
        }

        // Always five meters off and never where someone is looking, so there is time to turn around.
        private static IEnumerator TurnUpBehind(EnemyRobe robe, BossKit kit)
        {
            yield return new WaitForSeconds(4f);
            PlayerAvatar? player = kit.Count == 0 ? robe.targetPlayer : Crowd.NextPlayer(kit.Position, 40f, null, kit.Done);
            if (robe.currentState != EnemyRobe.State.SeekPlayer && robe.currentState != EnemyRobe.State.Roam && robe.currentState != EnemyRobe.State.Idle) yield break;
            if (player == null || player.isDisabled || kit.Count >= Mathf.Min(kit.Steps, 2) || robe.enemy.OnScreen.OnScreenAny) yield break;

            Vector3 back = -player.PlayerVisionTarget.VisionTransform.forward;
            back.y = 0f;
            if (!Crowd.OnNavMesh(player.transform.position + back.normalized * 5f, 1f, out Vector3 spot)) yield break;
            if (Mathf.Abs(spot.y - player.transform.position.y) > 1f || Watched(spot)) yield break;
            kit.Count++;
            kit.Done.Add(player);
            robe.enemy.EnemyTeleported(spot);
            // Or she slides on for two meters, the way she was going before.
            robe.enemy.NavMeshAgent.Agent.velocity = Vector3.zero;

            // Stands there with its eyes shut until someone looks at it, and gives them a second.
            for (float wait = kit.Steps >= 3 ? 8f : 0f; wait > 0f && !robe.enemy.IsStunned(); wait -= 0.1f)
            {
                robe.enemy.NavMeshAgent.Stop(0.2f);
                robe.enemy.Vision.DisableVision(0.2f);
                robe.enemy.Rigidbody.notMovingTimer = 0f;
                if (robe.enemy.OnScreen.OnScreenAny) wait = Mathf.Min(wait, 1f);
                yield return new WaitForSeconds(0.1f);
            }
        }

        private static bool Watched(Vector3 spot)
        {
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
            {
                if (player == null || player.isDisabled) continue;
                if (Vector3.Distance(player.transform.position, spot) < 4f) return true;
                Transform eyes = player.PlayerVisionTarget.VisionTransform;
                Vector3 to = spot + Vector3.up - eyes.position;
                if (Vector3.Dot(eyes.forward, to.normalized) > 0.2f && !Physics.Raycast(eyes.position, to, to.magnitude, LayerMask.GetMask("Default"))) return true;
            }
            return false;
        }

        /// <summary>Who is next, as long as it still has friends of yours left to pay for.</summary>
        private static PlayerAvatar? NextVictim(BossKit kit, PlayerAvatar? last, float reach, int most = 3, PlayerAvatar? rather = null)
        {
            if (kit.Count >= Mathf.Min(kit.Steps, most)) return null;
            if (last != null) kit.Done.Add(last);
            bool wanted = rather != null && !rather.isDisabled && !kit.Done.Contains(rather) && Vector3.Distance(rather.transform.position, kit.Position) < reach;
            PlayerAvatar? next = wanted ? rather : Crowd.NextPlayer(kit.Position, reach, last, kit.Done);
            if (next != null) kit.Count++;
            return next;
        }

        private static bool ChainOver(BossKit kit)
        {
            kit.Count = 0;
            kit.Done.Clear();
            return false;
        }
    }
}
