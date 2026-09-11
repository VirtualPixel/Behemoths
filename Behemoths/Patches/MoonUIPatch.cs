using Behemoths.Configuration;
using Behemoths.Services;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// The game runs its moon-phase check once per level, right after the intro finishes for
    /// every player. On a boss level that moment shows BOSS LEVEL instead, so the popup never
    /// plays behind a loading screen and never lands on the wrong level.
    /// </summary>
    [HarmonyPatch(typeof(MoonUI), "Check")]
    internal static class MoonUIPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(MoonUI __instance)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || !SemiFunc.RunIsLevel()) return true;
            if (!BossRoundService.IsBossLevel || !PluginConfig.AnnounceBossLevel.Value) return true;
            return !BossAnnouncer.Show(__instance);
        }
    }
}
