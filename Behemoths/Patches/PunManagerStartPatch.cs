using Behemoths.Services;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// PunManager resolves the PhotonView the whole lobby shares in its Start, so that is where
    /// the mod's own state channel goes on. Start, not Awake: at Awake the view is still null.
    /// </summary>
    [HarmonyPatch(typeof(PunManager), "Start")]
    internal static class PunManagerStartPatch
    {
        [HarmonyPostfix]
        public static void Postfix(PunManager __instance)
        {
            BehemothsNet.Attach(__instance);
        }
    }
}
