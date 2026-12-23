using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Boss Trudge is heavy. A footprint where he steps and a crater where the club lands, on every
    /// machine for itself. Bigger and deeper with every step he bought.
    /// </summary>
    internal static class TrudgeDents
    {
        private static readonly Dictionary<EnemySlowWalkerAnim, Transform[]> feet = new();

        public static void Step(EnemySlowWalkerAnim anim)
        {
            BossKit? kit = Boss(anim);
            if (kit == null) return;
            if (!feet.TryGetValue(anim, out Transform[] both))
            {
                var found = new List<Transform>();
                foreach (Transform part in kit.Parent.GetComponentsInChildren<Transform>(true))
                    if (part.name.StartsWith("ANIM foot_bot_")) found.Add(part);
                feet[anim] = both = found.ToArray();
            }
            // The one he's standing on.
            Transform foot = anim.transform;
            for (int i = 0; i < both.Length; i++)
                if (i == 0 || both[i].position.y < foot.position.y) foot = both[i];
            Vector3 ahead = Vector3.ProjectOnPlane(anim.transform.forward, Vector3.up).normalized;
            float size = Mathf.Max(1f, BossRoundService.Tuning.Size);
            if (ahead == Vector3.zero || !Surface(foot.position + Vector3.up * 0.5f, Vector3.down, 1.2f, out RaycastHit floor) || floor.normal.y < 0.95f) return;
            int seed = Seed(floor.point);
            WallHoles.Here()?.Dent(new DentShape(0.17f * size, 0.27f * size, 0.03f + 0.004f * kit.Steps, false, seed), floor.point, -floor.normal, ahead, DentKind.Step, seed);
        }

        public static void Club(SlowWalkerAttack attack)
        {
            BossKit? kit = attack.clubHitPoint != null ? Boss(attack) : null;
            if (kit == null) return;
            Vector3 club = attack.clubHitPoint!.position, from = attack.slowWalkerCenter;
            float radius = 0.5f + 0.12f * kit.Steps, depth = 0.07f + 0.015f * kit.Steps;
            // The club may end up in a wall or over a bed. Then as close to it as there is flat floor.
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = Vector3.Lerp(club, from, i / 4f);
                at.y = Mathf.Max(club.y, from.y) + 0.3f;
                if (!Surface(at, Vector3.down, 4f, out RaycastHit floor) || floor.normal.y < 0.95f) continue;
                Crater(floor, radius, depth);
                break;
            }

            Vector3 ahead = Vector3.ProjectOnPlane(club - from, Vector3.up);
            if (Surface(from, ahead.normalized, ahead.magnitude + 0.5f, out RaycastHit wall) && Mathf.Abs(wall.normal.y) < 0.05f) Crater(wall, radius * 0.8f, depth);
        }

        private static void Crater(RaycastHit hit, float radius, float depth)
        {
            int seed = Seed(hit.point);
            Vector3 up = Mathf.Abs(hit.normal.y) > 0.5f ? Vector3.forward : Vector3.up;
            WallHoles.Here()?.Dent(new DentShape(radius, radius, depth, true, seed), hit.point, -hit.normal, up, DentKind.Crater, seed);
        }

        private static bool Surface(Vector3 from, Vector3 along, float reach, out RaycastHit hit) => HoleSpot.Beam(from, along, reach, out hit);

        private static BossKit? Boss(MonoBehaviour part)
        {
            if (!BossRoundService.IsBossLevel || !Configuration.PluginConfig.WallDamage.Value) return null;
            BossKit? kit = BossKit.Of(part);
            return kit != null && kit.Kind.Id == "SlowWalker" ? kit : null;
        }

        private static int Seed(Vector3 at) => Mathf.Abs((int)(at.x * 100f) * 73856093 ^ (int)(at.z * 100f) * 19349663) % 1000000;

        public static void ForgetLevel() => feet.Clear();
    }
}
