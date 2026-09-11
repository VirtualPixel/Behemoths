using Behemoths.Services;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// EnemyDirector is rebuilt once per level, so its Awake is the "new level began" signal.
    /// Awake runs before any Update, so the roll is made before monsters spawn and before the
    /// moon check that announces it.
    /// </summary>
    [HarmonyPatch(typeof(EnemyDirector), "Awake")]
    internal static class EnemyDirectorAwakePatch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            // Every machine forgets the last level, so state from a level this machine hosted
            // never follows it into someone else's lobby. Only the host rolls the new one.
            BossRoundService.ResetLevel();
            if (!SemiFunc.IsMasterClientOrSingleplayer()) return;
            BossRoundService.DecideForLevel();
        }
    }
}
