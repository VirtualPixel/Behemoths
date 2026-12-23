using System.Collections.Generic;
using System.Reflection;
using Behemoths.Services;
using Behemoths.Services.Shop;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    /// <summary>Lets <see cref="Moves"/> in on the monster states it asked for.</summary>
    [HarmonyPatch]
    internal static class StateImpulsePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => Moves.OnImpulse;

        private static bool Prefix(MonoBehaviour __instance, MethodBase __originalMethod, bool ___stateImpulse, out bool __state)
        {
            __state = ___stateImpulse;
            if (!BossRoundService.IsBossLevel || Moves.Enter(__originalMethod, __instance, ___stateImpulse)) return true;
            __state = false;
            return false;
        }

        private static void Postfix(MonoBehaviour __instance, MethodBase __originalMethod, bool ___stateImpulse, bool __state, bool __runOriginal)
        {
            if (BossRoundService.IsBossLevel && __runOriginal) Moves.Leave(__originalMethod, __instance, __state && !___stateImpulse);
        }
    }

    /// <summary>The same for the monsters that call the flag stateStart.</summary>
    [HarmonyPatch]
    internal static class StateStartPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => Moves.OnStart;

        private static bool Prefix(MonoBehaviour __instance, MethodBase __originalMethod, bool ___stateStart, out bool __state)
        {
            __state = ___stateStart;
            if (!BossRoundService.IsBossLevel || Moves.Enter(__originalMethod, __instance, ___stateStart)) return true;
            __state = false;
            return false;
        }

        private static void Postfix(MonoBehaviour __instance, MethodBase __originalMethod, bool ___stateStart, bool __state, bool __runOriginal)
        {
            if (BossRoundService.IsBossLevel && __runOriginal) Moves.Leave(__originalMethod, __instance, __state && !___stateStart);
        }
    }

    /// <summary>A faster nav agent. The game sets its speed through these three and nowhere else.</summary>
    [HarmonyPatch(typeof(EnemyNavMeshAgent))]
    internal static class BoughtSpeedPatch
    {
        [HarmonyPrefix, HarmonyPatch(nameof(EnemyNavMeshAgent.OverrideAgent))]
        private static void Override(EnemyNavMeshAgent __instance, ref float speed) => Raise(__instance, ref speed);

        [HarmonyPrefix, HarmonyPatch(nameof(EnemyNavMeshAgent.UpdateAgent))]
        private static void Set(EnemyNavMeshAgent __instance, ref float speed) => Raise(__instance, ref speed);

        [HarmonyPostfix, HarmonyPatch("Update")]
        private static void Default(EnemyNavMeshAgent __instance)
        {
            if (BossKit.Speed.Count == 0 || __instance.OverrideTimer > 0f || __instance.Agent.speed != __instance.DefaultSpeed) return;
            float speed = __instance.DefaultSpeed;
            Raise(__instance, ref speed);
            __instance.Agent.speed = speed;
        }

        private static void Raise(EnemyNavMeshAgent agent, ref float speed)
        {
            if (BossKit.Speed.Count > 0 && BossKit.Speed.TryGetValue(agent, out float faster)) speed *= faster;
        }
    }
}
