using Behemoths.Services.Shop;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>A cart being stolen stays lit up, so you can see it go.</summary>
    [HarmonyPatch(typeof(PhysGrabCart), "AutoTurnOff")]
    internal static class CartThiefPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(PhysGrabCart __instance) => !Carts.HeldByThief(__instance);
    }

    /// <summary>With the handle in his hands, Rugrat looks around for himself. See <see cref="RugratCart"/>.</summary>
    [HarmonyPatch(typeof(EnemyValuableThrower))]
    internal static class RugratBusyPatch
    {
        [HarmonyPrefix, HarmonyPatch(nameof(EnemyValuableThrower.OnVisionTriggered))]
        private static bool Saw(EnemyValuableThrower __instance) => !RugratCart.HandsFull(__instance);

        [HarmonyPrefix, HarmonyPatch(nameof(EnemyValuableThrower.OnInvestigate))]
        private static bool Heard(EnemyValuableThrower __instance) => !RugratCart.HandsFull(__instance);
    }
}
