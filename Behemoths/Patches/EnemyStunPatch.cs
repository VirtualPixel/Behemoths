using Behemoths.Services;
using Behemoths.Services.Shop;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// "That tickles". Every stun in the game goes through here, whether it came from a gun, a
    /// grenade, a melee hit or a fall. Trudge can buy his way out of it, the others can only make
    /// it shorter. The hit still hurts either way.
    /// </summary>
    [HarmonyPatch(typeof(EnemyStateStunned), nameof(EnemyStateStunned.Set))]
    internal static class EnemyStunPatch
    {
        [HarmonyPrefix]
        public static bool Prefix(EnemyStateStunned __instance, ref float time)
        {
            if (!BossRoundService.IsBossLevel) return true;
            BossKit? kit = BossKit.Of(__instance.enemy);
            if (kit == null) return true;
            if (kit.Kind.Id == "SlowWalker" && kit.Steps > 0) return false;
            time = kit.StunTime(time);
            return true;
        }
    }
}
