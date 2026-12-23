using Behemoths.Services.Shop;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    /// <summary>Counts what the crew breaks. Every break, big or small, comes through this one RPC.</summary>
    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "BreakRPC")]
    internal static class ValuableBreakPatch
    {
        [HarmonyPrefix]
        public static void Prefix(PhysGrabObjectImpactDetector __instance, bool _loseValue, out float __state)
        {
            __state = -1f;
            if (_loseValue && __instance.isValuable && SemiFunc.IsMasterClientOrSingleplayer() && SemiFunc.RunIsLevel())
                __state = __instance.valuableObject.dollarValueCurrent;
        }

        [HarmonyPostfix]
        public static void Postfix(PhysGrabObjectImpactDetector __instance, float __state)
        {
            if (__state < 0f) return;
            float left = __instance.valuableObject.dollarValueCurrent;
            // Under 15% the game destroys it, so the rest is gone too.
            if (left < __instance.valuableObject.dollarValueOriginal * 0.15f) left = 0f;
            BossShop.CrewBroke(__state - left);
        }
    }

    /// <summary>
    /// The crew's share has to be on the books before the level changes, since the game saves
    /// inside this call.
    /// </summary>
    [HarmonyPatch(typeof(RunManager), nameof(RunManager.ChangeLevel))]
    internal static class LevelDonePatch
    {
        [HarmonyPrefix]
        public static void Prefix(RunManager __instance, bool _completedLevel, bool _levelFailed)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || __instance.restarting) return;
            if (_completedLevel && !_levelFailed && SemiFunc.RunIsLevel()) BossShop.PayDay();
        }
    }
}
