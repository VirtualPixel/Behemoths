using Behemoths.Services.Shop;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>On the pony he doesn't walk anywhere himself.</summary>
    [HarmonyPatch(typeof(EnemyHunter))]
    internal static class MountedHunterPatch
    {
        [HarmonyPrefix, HarmonyPatch("StateRoam")]
        private static bool Roam(EnemyHunter __instance) => !Stays(__instance);

        [HarmonyPrefix, HarmonyPatch("StateLeave")]
        private static bool Leave(EnemyHunter __instance) => !Stays(__instance);

        [HarmonyPrefix, HarmonyPatch("StateInvestigateWalk")]
        private static bool Walk(EnemyHunter __instance)
        {
            if (PonyRide.Under(__instance) is not { } ride) return true;
            ride.GoLook(__instance.investigatePoint);
            __instance.UpdateState(EnemyHunter.State.Idle);
            return false;
        }

        private static bool Stays(EnemyHunter hunter)
        {
            if (PonyRide.Under(hunter) == null) return false;
            hunter.UpdateState(EnemyHunter.State.Idle);
            return true;
        }
    }

    /// <summary>No walking on the ceiling with someone in the saddle. The game does the same for a player.</summary>
    [HarmonyPatch(typeof(EnemySnatcher), "CeilingJumpReady")]
    internal static class MountedCeilingPatch
    {
        private static void Postfix(EnemySnatcher __instance, ref bool __result)
        {
            if (__result && PonyRide.Ridden(__instance)) __result = false;
        }
    }
}
