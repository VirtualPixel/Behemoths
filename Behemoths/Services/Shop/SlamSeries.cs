using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The Mentalist slams you, and then keeps slamming. Only the first one hurts, that is the
    /// game's own. The rest are low bounces for the sound of it, and the sound brings company.
    /// </summary>
    internal static class SlamSeries
    {
        private const float Beat = 0.36f;
        private const float Rise = 0.17f;
        private const float BounceSpeed = 3f;
        private const float DropSpeed = 8f;
        // The last one takes a breath first and goes higher.
        private const float Breath = 0.3f;
        private const float LastRise = 0.28f;
        private const float LastSpeed = 5f;
        /// <summary>How long he can't see anyone afterwards, so nobody goes straight back up.</summary>
        private const float LetThemRun = 5f;

        /// <summary>Called right before the game's own slam, with everything he still holds.</summary>
        public static void Begin(BossKit kit, FloaterAttackLogic lift, int slams)
        {
            List<PlayerAvatar> players = lift.capturedPlayerAvatars.Where(p => p != null && p.tumble != null && p.tumble.isTumbling).ToList();
            if (players.Count == 0) return;
            // Not the other monsters. Their own fall already cost them.
            List<PhysGrabObject> things = lift.capturedPhysGrabObjects.Where(t => t != null && !t.isEnemy && !t.isPlayer).ToList();
            kit.Flag = true;
            lift.StartCoroutine(Run(kit, lift, players, things, slams));
        }

        private static IEnumerator Run(BossKit kit, FloaterAttackLogic lift, List<PlayerAvatar> players, List<PhysGrabObject> things, int slams)
        {
            EnemyFloater mentalist = lift.controller;
            yield return new WaitForSeconds(Beat);
            for (int slam = 2; slam <= slams; slam++)
            {
                bool last = slam == slams;
                if (last)
                {
                    Protect(lift, players, things);
                    yield return new WaitForSeconds(Breath);
                }
                if (kit.Enemy.IsStunned() || mentalist.currentState != EnemyFloater.State.Attack) break;
                Protect(lift, players, things);
                Move(players, things, Vector3.up * (last ? LastSpeed : BounceSpeed));
                yield return new WaitForSeconds(last ? LastRise : Rise);
                Protect(lift, players, things);
                Move(players, things, Vector3.down * DropSpeed);
                yield return new WaitForSeconds(0.06f);
                Bang(kit.Parent);
                BehemothsNet.SendSlam(kit.Parent);
                // Once for the whole thing, not once a slam.
                if (slam == 2) Crowd.Call(kit, kit.Position, slams >= 10 ? 2 : 1);
                yield return new WaitForSeconds(Beat - Rise - 0.06f);
            }

            kit.Flag = false;
            foreach (PlayerAvatar player in players)
                if (Down(player)) player.tumble.TumbleOverrideTime(0.1f);
            if (kit.Enemy.HasVision) kit.Enemy.Vision.DisableVision(LetThemRun);
        }

        private static bool Down(PlayerAvatar player) => player != null && !player.isDisabled && player.tumble != null && player.tumble.isTumbling;

        // Nothing past the first slam breaks anything, what they land on included.
        private static void Protect(FloaterAttackLogic lift, List<PlayerAvatar> players, List<PhysGrabObject> things)
        {
            foreach (PhysGrabObject thing in things)
                if (thing != null) thing.OverrideIndestructible(1.5f);
            foreach (Collider hit in Physics.OverlapSphere(lift.transform.position, lift.range + 1f, LayerMask.GetMask("PhysGrabObject")))
            {
                var valuable = hit.GetComponentInParent<ValuableObject>();
                if (valuable != null) valuable.physGrabObject.OverrideIndestructible(1.5f);
            }
            foreach (PlayerAvatar player in players)
            {
                if (!Down(player)) continue;
                player.FallDamageResetSet(1f);
                player.tumble.OverrideEnemyHurt(1f);
                player.tumble.TumbleOverrideTime(0.8f);
            }
        }

        private static void Move(List<PlayerAvatar> players, List<PhysGrabObject> things, Vector3 speed)
        {
            foreach (PlayerAvatar player in players)
                if (Down(player)) Crowd.Toss(player, speed - player.tumble.rb.linearVelocity);
            foreach (PhysGrabObject thing in things)
                if (thing != null && thing.rb != null && !thing.rb.isKinematic && thing.playerGrabbing.Count == 0) thing.rb.linearVelocity = speed;
        }

        /// <summary>His own slam sound and a shake, on this machine.</summary>
        public static void Bang(EnemyParent? parent)
        {
            EnemyFloaterAnim? anim = parent != null ? parent.GetComponentInChildren<EnemyFloaterAnim>() : null;
            if (anim == null) return;
            anim.SfxAttackDown();
            GameDirector.instance.CameraShake.ShakeDistance(3f, 3f, 8f, anim.transform.position, 0.1f);
        }
    }
}
