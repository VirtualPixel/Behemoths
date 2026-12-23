using Behemoths.Services.Shop;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>The level stands. Someone who joined late cuts the holes they were told about.</summary>
    [HarmonyPatch(typeof(LevelGenerator), "GenerateDoneApply")]
    internal static class LevelReadyPatch
    {
        [HarmonyPostfix]
        public static void Postfix() => WallHoles.LevelReady();
    }
}
