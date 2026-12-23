using Behemoths.Services;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// Every Behemoth pays out, the ones that never drop an orb included: gnomes, or a tick
    /// that hasn't fed. Asked for here, right before the game decides, because the tick keeps
    /// rewriting its own flag while it's alive. The game still picks the orb off the monster's
    /// tier, so a gnome's is a small one, and its limit on orbs per monster still counts.
    /// </summary>
    [HarmonyPatch(typeof(EnemyParent), nameof(EnemyParent.Despawn))]
    internal static class EnemyDespawnPatch
    {
        [HarmonyPrefix]
        public static void Prefix(EnemyParent __instance)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || !BossRoundService.IsBossLevel) return;

            Enemy enemy = __instance.Enemy;
            if (!BossRoundService.IsBoss(enemy) || !enemy.HasHealth) return;

            enemy.Health.spawnValuable = true;
        }
    }
}
