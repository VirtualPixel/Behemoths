using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Behemoths.Services;
using Behemoths.Services.Shop;
using HarmonyLib;
using UnityEngine;

namespace Behemoths.Patches
{
    // These monsters decide how close to a player they need to be with meter counts written into
    // their state code, measured from their own center. A wider Behemoth keeps players further out
    // than those numbers expect: a swinger stops short and hits air, and the coin thrower never
    // settles between backing off and closing in. Each count is multiplied by the body's width
    // right where the game reads it.
    [HarmonyPatch]
    internal static class ReachPatch
    {
        private static readonly (string Type, string Method, float[] Meters)[] Targets =
        {
            ("EnemyRobe", "StateTargetPlayer", new[] { 2f }),
            ("EnemyRobe", "StateLookUnder", new[] { 2.5f }),
            ("EnemyAnimal", "StateGoToPlayer", new[] { 3f }),
            ("EnemyFloater", "StateNotice", new[] { 2.5f }),
            ("EnemySlowWalker", "StateLookUnder", new[] { 3f }),
            ("EnemyUpscream", "StateGoToPlayer", new[] { 1.5f }),
            ("EnemyValuableThrower", "StateTargetPlayer", new[] { 3f, 5f }),
        };

        private static readonly Dictionary<MonoBehaviour, Enemy?> owners = new();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach ((string type, string method, float[] _) in Targets)
            {
                MethodBase? m = AccessTools.Method(AccessTools.TypeByName(type), method);
                if (m != null)
                    yield return m;
                else
                    Plugin.LogAlways($"[Reach] {type}.{method} is not in this build, its reach stays vanilla");
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            float[] meters = Targets.First(t => t.Type == original.DeclaringType!.Name && t.Method == original.Name).Meters;
            MethodInfo scale = AccessTools.Method(typeof(ReachPatch), nameof(Scale));
            MethodInfo distance = AccessTools.Method(typeof(Vector3), nameof(Vector3.Distance), new[] { typeof(Vector3), typeof(Vector3) });
            int swapped = 0;
            bool afterDistance = false;
            foreach (CodeInstruction code in instructions)
            {
                yield return code;
                // Only the meter count compared right after a Vector3.Distance call; the same number
                // used as a timer elsewhere in the method is left alone.
                if (afterDistance && code.opcode == OpCodes.Ldc_R4 && code.operand is float f && meters.Any(m => Mathf.Approximately(m, f)))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, scale);
                    swapped++;
                }
                afterDistance = code.opcode == OpCodes.Call && code.operand is MethodInfo mi && mi == distance;
            }
            Plugin.LogInfo($"[Reach] {original.DeclaringType!.Name}.{original.Name}: {swapped} distance(s) now follow boss size");
        }

        public static float Scale(float meters, MonoBehaviour self)
        {
            if (!BossRoundService.IsBossLevel || self == null)
                return meters;
            if (!owners.TryGetValue(self, out Enemy? enemy))
            {
                enemy = self.GetComponent<Enemy>() ?? self.GetComponentInParent<Enemy>();
                owners[self] = enemy;
            }
            if (enemy == null || !BossRoundService.IsBoss(enemy))
                return meters;
            // Reach is horizontal, so it follows the width the body actually has.
            return meters * BossRoundService.BodyWidth() + BossKit.ThrowRange(enemy);
        }

        internal static void Forget() => owners.Clear();
    }
}
