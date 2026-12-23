using Behemoths.Services;
using Behemoths.Services.Shop;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    /// <summary>The Huntsman's shot, where it landed.</summary>
    [HarmonyPatch(typeof(EnemyHunter), "ShootRPC")]
    internal static class HunterShotPatch
    {
        [HarmonyPostfix]
        private static void Postfix(EnemyHunter __instance, Vector3 _hitPosition)
        {
            if (BossRoundService.IsBossLevel && SemiFunc.IsMasterClientOrSingleplayer()) HunterHoles.Landed(__instance, _hitPosition);
        }
    }

    /// <summary>Trudge's footsteps. The animation calls these on every machine.</summary>
    [HarmonyPatch(typeof(EnemySlowWalkerAnim))]
    internal static class TrudgeStepPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(EnemySlowWalkerAnim.SfxFootstepSmall))]
        [HarmonyPatch(nameof(EnemySlowWalkerAnim.SfxFootstepBig))]
        [HarmonyPatch(nameof(EnemySlowWalkerAnim.SfxLand))]
        private static void Postfix(EnemySlowWalkerAnim __instance) => TrudgeDents.Step(__instance);
    }

    /// <summary>The club just hit, and the attack has moved to where.</summary>
    [HarmonyPatch(typeof(SlowWalkerAttack), "ActivateImplosionHurtColliders")]
    internal static class TrudgeClubPatch
    {
        [HarmonyPostfix]
        private static void Postfix(SlowWalkerAttack __instance) => TrudgeDents.Club(__instance);
    }
}
