using Behemoths.Services;
using HarmonyLib;

namespace Behemoths.Patches
{
    /// <summary>
    /// EnemyParent.SpawnRPC is the spawn handler, and it runs on every machine in the room.
    /// On the host that is where a monster is promoted, so a boss is fully scaled and hardened
    /// the moment it enters the level, with re-runs on respawn guarded inside the service.
    /// Everyone else uses the same moment to pick up a monster the host has already named, so
    /// a Behemoth that spawns after the message landed is still treated as one here.
    /// </summary>
    [HarmonyPatch(typeof(EnemyParent), "SpawnRPC")]
    internal static class EnemySpawnPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyParent __instance)
        {
            if (!SemiFunc.RunIsLevel()) return;

            if (SemiFunc.IsMasterClientOrSingleplayer())
                BossRoundService.Promote(__instance);
            else
                BossRoundService.ClientPromote(__instance);
        }
    }
}
