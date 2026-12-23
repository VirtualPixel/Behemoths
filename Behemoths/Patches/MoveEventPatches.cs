using Behemoths.Services;
using Behemoths.Services.Shop;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    /// <summary>
    /// A boss touched someone with something that hurts. Whether it really landed is worked out on
    /// that player's own machine, so the host checks the wall and the cooldown again in Landed.
    /// </summary>
    [HarmonyPatch(typeof(HurtCollider), "PlayerHurt")]
    internal static class BossHitLandedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(HurtCollider __instance, PlayerAvatar _player)
        {
            if (!BossRoundService.IsBossLevel || __instance.enemyHost == null || !SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (__instance.detectionOnly || _player.isDisabled) return;
            Moves.Landed(__instance, _player);
        }
    }

    [HarmonyPatch(typeof(EnemyStateChaseEnd), "Update")]
    internal static class HeadmanGaveUpPatch
    {
        [HarmonyPrefix]
        public static void Prefix(EnemyStateChaseEnd __instance, out bool __state) =>
            __state = BossRoundService.IsBossLevel && __instance.Enemy.CurrentState == EnemyState.ChaseEnd;

        [HarmonyPostfix]
        public static void Postfix(EnemyStateChaseEnd __instance, bool __state)
        {
            if (__state && __instance.Enemy.CurrentState == EnemyState.Roaming) Moves.GaveUp(__instance);
        }
    }

    [HarmonyPatch(typeof(EnemyGnome), nameof(EnemyGnome.OnHurt))]
    internal static class GnomeHurtPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyGnome __instance)
        {
            if (BossRoundService.IsBossLevel) Moves.GnomeComplaint(__instance, __instance.enemy.Health.onObjectHurtPlayer, 1);
        }
    }

    [HarmonyPatch(typeof(EnemyTricycle), "DoBellRing")]
    internal static class BellRingPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyTricycle __instance)
        {
            if (BossRoundService.IsBossLevel) Moves.Rang(__instance);
        }
    }

    [HarmonyPatch(typeof(EnemyBirthdayBoy), "RemoveBalloon")]
    internal static class BalloonPopPatch
    {
        // Counted before and after: the game keeps the balloon when nobody was close enough to pop it.
        [HarmonyPrefix]
        public static void Prefix(EnemyBirthdayBoy __instance, out int __state) => __state = __instance.balloons.Count;

        [HarmonyPostfix]
        public static void Postfix(EnemyBirthdayBoy __instance, Vector3 _position, bool _manualRemove, int __state)
        {
            if (BossRoundService.IsBossLevel && !_manualRemove && __instance.balloons.Count < __state) Moves.Popped(__instance, _position);
        }
    }

    [HarmonyPatch(typeof(EnemyUpscreamAnim), nameof(EnemyUpscreamAnim.AttackImpulse))]
    internal static class UpscreamTossPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyUpscreamAnim __instance)
        {
            PlayerAvatar player = __instance.controller.targetPlayer;
            if (BossRoundService.IsBossLevel && player != null && player.tumble != null) Moves.Tossed(__instance.controller);
        }
    }

    [HarmonyPatch(typeof(EnemySnatcher), "PlayerReleaseImpulsePrepare")]
    internal static class PonyFlingPatch
    {
        [HarmonyPrefix]
        public static void Prefix(EnemySnatcher __instance, out bool __state) => __state = __instance.playerReleaseImpulse.sqrMagnitude > 0.0001f;

        [HarmonyPostfix]
        public static void Postfix(EnemySnatcher __instance, bool __state)
        {
            float force = __instance.playerReleaseImpulse.magnitude;
            if (__state || force < 0.01f || !BossRoundService.IsBossLevel) return;
            Vector3 direction = __instance.playerReleaseImpulse / force;
            Moves.AimFling(__instance, ref direction);
            __instance.playerReleaseImpulse = direction * force;
        }
    }

    [HarmonyPatch(typeof(EnemySnatcher), "PhysObjectThrowDirection")]
    internal static class PonySpitPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemySnatcher __instance, ref Vector3 __result)
        {
            if (BossRoundService.IsBossLevel) Moves.AimSpit(__instance, ref __result);
        }
    }

    /// <summary>The Apex Predator remembers whoever touched it last, also while it is busy.</summary>
    [HarmonyPatch(typeof(EnemyDuck), nameof(EnemyDuck.OnGrabbed))]
    internal static class DuckTouchedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyDuck __instance)
        {
            if (!BossRoundService.IsBossLevel) return;
            BossKit? kit = Moves.Owner(__instance);
            if (kit != null) kit.Player = __instance.enemy.Rigidbody.onGrabbedPlayerAvatar;
        }
    }

    [HarmonyPatch(typeof(EnemyGnome), "Start")]
    internal static class GnomeTouchedPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyGnome __instance)
        {
            if (__instance.enemy.HasRigidbody)
                __instance.enemy.Rigidbody.onGrabbed.AddListener(() =>
                    Moves.GnomeComplaint(__instance, __instance.enemy.Rigidbody.onGrabbedPlayerAvatar, 2));
        }
    }

    /// <summary>The black hole catches players its own way, see <see cref="BlackHole"/>.</summary>
    [HarmonyPatch(typeof(SlowWalkerAttack))]
    internal static class BlackHolePatch
    {
        [HarmonyPrefix, HarmonyPatch("SuckInListPlayerUpdate")]
        private static bool Players(SlowWalkerAttack __instance) => !BlackHole.IsOurs(__instance);

        [HarmonyPostfix, HarmonyPatch("SuckInListUpdate")]
        private static void First(SlowWalkerAttack __instance) => Things(__instance);

        [HarmonyPostfix, HarmonyPatch("StandaloneSuckInUpdate")]
        private static void Things(SlowWalkerAttack __instance)
        {
            if (BlackHole.IsOurs(__instance)) BlackHole.LeaveBehind(__instance, __instance.physGrabObjects);
        }
    }
}
