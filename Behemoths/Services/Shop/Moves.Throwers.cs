using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        /// <summary>Things that fly: bullets, bodies, loot and you.</summary>
        private static void Throwers()
        {
            During<EnemyHunter>("StateShoot", (hunter, kit) =>
            {
                if (kit.Count >= (kit.Steps >= 3 ? 2 : 1)) return;
                // His own aim, which already leads whoever it follows. He just keeps doing it.
                hunter.AimLogic();
                hunter.horizontalAimTarget = hunter.investigateAimHorizontal;
                if (hunter.stateTimer > 1f) return;
                kit.Count++;
                hunter.stateImpulse = true;
            });
            Start<EnemyHunter>("StateShootEnd", (hunter, kit) =>
            {
                kit.Count = 0;
                kit.Flag = kit.Steps >= 2 && kit.Player == null;
                kit.Player = null;
            });
            // At his limit he leaves straight from the last shot. Then it's over.
            Start<EnemyHunter>("StateLeaveStart", (hunter, kit) => kit.Flag = false);
            // Nobody screamed, so he goes to see for himself.
            Before<EnemyHunter>("StateIdle", (hunter, kit) =>
            {
                if (!kit.Flag) return false;
                kit.Flag = false;
                hunter.UpdateState(EnemyHunter.State.InvestigateWalk);
                return true;
            });

            // kit.Player is whoever the last leap hit.
            Start<EnemyTumbler>("StateTumble", (chef, kit) => kit.Player = null);
            Start<EnemyTumbler>("StateTumbleEnd", (chef, kit) =>
            {
                PlayerAvatar target = chef.targetPlayer;
                kit.Flag = kit.Player == null && kit.Count < kit.Steps && target != null && !target.isDisabled
                    // Further than it sounds. A miss sends him well past you.
                    && Crowd.Sees(chef.enemy.CenterTransform.position, target, 14f);
                if (kit.Flag) chef.stateTimer = 0.6f;
            });
            Before<EnemyTumbler>("StateBackToNavmesh", (chef, kit) =>
            {
                if (!kit.Flag || chef.enemy.IsStunned())
                {
                    kit.Count = 0;
                    return false;
                }
                kit.Flag = false;
                kit.Count++;
                PlayerAvatar? friend = kit.Count >= 2 ? Crowd.NextPlayer(kit.Position, 14f, chef.targetPlayer) : null;
                if (friend != null)
                {
                    chef.targetPlayer = friend;
                    Crowd.TellTarget(chef.photonView, "TargetPlayerRPC", friend);
                }
                chef.UpdateState(EnemyTumbler.State.Tumble);
                return true;
            });

            // Stays put until the last one is down.
            During<EnemyFloater>("StateAttack", (mentalist, kit) =>
            {
                if (kit.Flag) mentalist.stateTimer = Mathf.Max(mentalist.stateTimer, 0.3f);
            });
            Before<FloaterAttackLogic>("StateSmash", (lift, kit) =>
            {
                PlayerAvatar? bystander = null;
                float closest = 15f;
                foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
                {
                    if (player == null || player.isDisabled || lift.capturedPlayerAvatars.Contains(player)) continue;
                    float distance = Vector3.Distance(player.transform.position, kit.Position);
                    if (distance >= closest || !Crowd.Sees(lift.transform.position, player, 15f)) continue;
                    closest = distance;
                    bystander = player;
                }
                int throws = bystander == null ? 0 : kit.Steps >= 2 ? 3 : 1;
                List<PhysGrabObject> loose = lift.capturedPhysGrabObjects
                    .Where(o => o != null && !o.isEnemy && !o.isPlayer && !o.isCart && o.rb != null && !o.rb.isKinematic).Take(throws).ToList();
                foreach (PhysGrabObject thing in loose)
                {
                    // Out of the pile, or it gets slammed down with the rest.
                    lift.capturedPhysGrabObjects.Remove(thing);
                    Vector3 to = bystander!.PlayerVisionTarget.VisionTransform.position - thing.centerPoint;
                    // He holds things ten meters up, so it has to be thrown for the drop as well.
                    float flight = Mathf.Max(to.magnitude / 12f, 0.3f);
                    thing.rb.linearVelocity = to / flight - Physics.gravity * (flight / 2f);
                }
                if (kit.Steps >= 3) SlamSeries.Begin(kit, lift, kit.Steps >= 4 ? 10 : 5);
                return false;
            });

            Before<EnemyValuableThrower>("StateGetValuable", (rugrat, kit) =>
            {
                if (RugratCart.Of(kit)?.BackToCart() == true) return true;
                if (kit.Steps < 2 || !kit.Flag) return false;
                kit.Flag = false;
                PlayerAvatar? next = Crowd.NextPlayer(kit.Position, 15f, rugrat.playerTarget);
                if (next == null) return false;
                rugrat.playerTarget = next;
                Crowd.TellTarget(rugrat.photonView, "UpdatePlayerTargetRPC", next);
                return false;
            });
            Before<EnemyValuableThrower>("StateGoToTarget", (rugrat, kit) =>
            {
                PhysGrabObject? best = RugratCart.ThrowsFromCart(rugrat) ? null : MostExpensive(rugrat);
                if (best != null) rugrat.valuableTarget = best;
                return false;
            });
            Start<EnemyValuableThrower>("StateThrow", (rugrat, kit) => kit.Flag = true);
            Before<EnemyValuableThrower>("StateLeave", (rugrat, kit) => RugratCart.Of(kit)?.BackToCart() == true);
            Instead<EnemyValuableThrower>("StateIdle", (rugrat, kit) => RugratCart.Of(kit)?.Busy() == true);
            Instead<EnemyValuableThrower>("StateRoam", (rugrat, kit) => RugratCart.Of(kit)?.Busy() == true);

            // Still holding on. Remembered here because the game forgets before it lets go.
            During<EnemyOogly>("StateWrestlePlayer", (oogly, kit) =>
            {
                if (oogly.grabbedPlayer != null) kit.Player = oogly.grabbedPlayer;
            });
            Before<EnemyOogly>("StateFindCeiling", DropOnFriend);
            Before<EnemyOogly>("StateLeave", DropOnFriend);
        }

        // Same search as the game's own, only it looks at the price tag instead of the distance.
        private static PhysGrabObject? MostExpensive(EnemyValuableThrower rugrat)
        {
            if (rugrat.playerTarget == null) return null;
            PhysGrabObject? best = null;
            float most = 0f;
            foreach (Collider hit in Physics.OverlapSphere(rugrat.playerTarget.transform.position, 10f, LayerMask.GetMask("PhysGrabObject")))
            {
                var valuable = hit.GetComponentInParent<ValuableObject>();
                if (valuable == null || valuable.volumeType > ValuableVolume.Type.Big || valuable.dollarValueCurrent <= most) continue;
                if (!Crowd.OnNavMesh(valuable.transform.position, 1f, out _)) continue;
                most = valuable.dollarValueCurrent;
                best = valuable.physGrabObject;
            }
            return best;
        }

        private static bool DropOnFriend(EnemyOogly oogly, BossKit kit)
        {
            PlayerAvatar? victim = kit.Player;
            kit.Player = null;
            PlayerAvatar? friend = victim != null ? Crowd.NextPlayer(victim.transform.position, 12f, victim) : null;
            if (friend == null)
            {
                kit.Count = 0;
                return false;
            }

            if (!victim!.isDisabled && victim.tumble != null && victim.tumble.isTumbling)
            {
                Vector3 to = friend.transform.position - victim.transform.position;
                Crowd.Toss(victim, to.normalized * Mathf.Min(3f + to.magnitude, 10f) + Vector3.up * 4f);
            }
            if (kit.Count >= kit.Steps - 1)
            {
                kit.Count = 0;
                return false;
            }
            kit.Count++;
            oogly.SetTarget(friend);
            oogly.attacksRemaining = 1;
            oogly.StateSet(EnemyOogly.State.Dive);
            return true;
        }

        /// <summary>The Pony picks a direction to spit you in. There is a monster that way.</summary>
        internal static void AimFling(EnemySnatcher pony, ref Vector3 direction)
        {
            BossKit? kit = Ready(pony);
            if (kit == null || kit.Steps < 2) return;
            Enemy? monster = Crowd.NearestMonster(kit, kit.Position, 25f, 3f);
            if (monster == null) return;
            PlayerTumble? victim = pony.playerTarget != null ? pony.playerTarget.tumble : null;
            Vector3 to = monster.transform.position - (victim != null && victim.isTumbling ? victim.rb.position : kit.Position);
            to.y = 0f;
            float up = direction.y;
            direction = (to.normalized * Mathf.Sqrt(Mathf.Max(0f, 1f - up * up)) + Vector3.up * up).normalized;
        }

        /// <summary>And where it spits your stuff. Your friend is that way.</summary>
        internal static void AimSpit(EnemySnatcher pony, ref Vector3 direction)
        {
            BossKit? kit = Ready(pony);
            PlayerAvatar? friend = kit != null ? Crowd.NextPlayer(kit.Position, 15f, pony.playerTarget) : null;
            if (friend == null) return;
            Vector3 to = friend.transform.position - kit!.Position;
            to.y = 0f;
            direction = (to.normalized + Vector3.up * Mathf.Max(0f, direction.y)).normalized;
        }
    }
}
