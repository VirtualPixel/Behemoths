using Behemoths.Services;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    /// <summary>
    /// A boss orb's own setup, on every machine. The amber glow is a local visual, so each
    /// player paints their own here rather than seeing the host's; the orb's Start is where
    /// the game resolves the material the tint writes to.
    ///
    /// The host does one thing more: a big, heavy orb on a thin floor can tunnel straight
    /// through with the default discrete collision check, so it switches the orb to continuous
    /// collision before it has a chance to fall. Physics is the host's, so that half stays
    /// there.
    /// </summary>
    [HarmonyPatch(typeof(EnemyValuable), "Start")]
    internal static class EnemyValuableSpawnPatch
    {
        [HarmonyPostfix]
        public static void Postfix(EnemyValuable __instance)
        {
            if (!SemiFunc.RunIsLevel() || !BossRoundService.IsBossLevel) return;

            BossRoundService.TintOrb(__instance);

            if (!SemiFunc.IsMasterClientOrSingleplayer()) return;

            var rb = __instance.GetComponentInChildren<Rigidbody>();
            if (rb != null && !rb.isKinematic)
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
    }
}
