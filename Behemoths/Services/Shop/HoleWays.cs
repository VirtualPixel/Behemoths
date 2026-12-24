using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The ways through the holes, for the monsters. Host only. Every hole is its own kind of
    /// ground, and a monster that wouldn't fit isn't allowed on it, so it never tries.
    /// </summary>
    internal sealed class HoleWays
    {
        private const int Areas = 32;
        private const float Look = 0.5f;
        private const float Spare = 0.1f;

        private sealed class Way
        {
            public WallHole Hole = null!;
            public HoleShape Shape = null!;
            public int Area;
            public readonly List<NavMeshLinkInstance> Links = new();
        }

        private static int[]? named;
        private readonly List<Way> ways = new();
        private readonly Dictionary<Enemy, (float Scale, Vector2 Size)> bodies = new();
        private float next;

        public void Add(WallHole hole, HoleShape shape)
        {
            if (!hole.OnFloor || !Free(out int area)) return;
            if (!Beside(hole, -1f, out Vector3 here) || !Beside(hole, 1f, out Vector3 there))
            {
                Plugin.LogVerbose("[Holes] no way through for the monsters, they can't stand in front of it");
                return;
            }
            var way = new Way { Hole = hole, Shape = shape, Area = area };
            ways.Add(way);
            // Who may use it is settled before it opens.
            Sort();
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                NavMeshLinkInstance link = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = here,
                    endPosition = there,
                    // Right through the middle, there's no room to spare on the sides.
                    width = 0f,
                    costModifier = -1f,
                    bidirectional = true,
                    area = area,
                    agentTypeID = NavMesh.GetSettingsByIndex(i).agentTypeID,
                });
                if (NavMesh.IsLinkValid(link)) way.Links.Add(link);
            }
        }

        public void Remove(WallHole hole)
        {
            for (int i = ways.Count - 1; i >= 0; i--)
            {
                if (ways[i].Hole != hole) continue;
                Close(ways[i]);
                ways.RemoveAt(i);
            }
        }

        public void Drop()
        {
            foreach (Way way in ways) Close(way);
            ways.Clear();
        }

        public void Tick()
        {
            if (ways.Count == 0 || Time.time < next) return;
            Sort();
        }

        private static void Close(Way way)
        {
            foreach (NavMeshLinkInstance link in way.Links) NavMesh.RemoveLink(link);
        }

        // The spot straightest in front of it. With a barrel or a shelf nearby that's a step further back.
        private static bool Beside(WallHole hole, float side, out Vector3 at)
        {
            at = Vector3.zero;
            float best = float.MaxValue;
            foreach (float away in new[] { 0.6f, 1f, 1.4f })
            {
                float z = side < 0f ? -away : hole.Depth + away;
                if (!NavMesh.SamplePosition(hole.At(0f, 0f, z), out NavMeshHit near, 0.8f, NavMesh.AllAreas)) continue;
                Vector3 there = hole.ToWorld.inverse.MultiplyPoint3x4(near.position);
                // On its own side of the wall.
                if (side < 0f ? there.z >= 0f : there.z <= hole.Depth) continue;
                float off = Mathf.Abs(there.x) + away * 0.2f;
                if (off >= best) continue;
                best = off;
                at = near.position;
            }
            return best < float.MaxValue;
        }

        // One the game has no name for, and that no other hole here has.
        private bool Free(out int area)
        {
            named ??= System.Array.ConvertAll(NavMesh.GetAreaNames(), NavMesh.GetAreaFromName);
            for (area = Areas - 1; area > 2; area--)
            {
                int index = area;
                if (ways.Exists(w => w.Area == index) || System.Array.IndexOf(named, index) >= 0) continue;
                return true;
            }
            return false;
        }

        private void Sort()
        {
            next = Time.time + Look;
            foreach (EnemyParent parent in EnemyDirector.instance.enemiesSpawned)
            {
                if (parent == null || !parent.Spawned || parent.Enemy == null || !parent.Enemy.HasNavMeshAgent || !parent.Enemy.HasRigidbody) continue;
                Vector2 size = Body(parent.Enemy);
                NavMeshAgent agent = parent.Enemy.NavMeshAgent.Agent;
                int mask = agent.areaMask;
                foreach (Way way in ways)
                {
                    int bit = 1 << way.Area;
                    mask = way.Shape.WidthAt(size.y) >= size.x + Spare ? mask | bit : mask & ~bit;
                }
                if (mask != agent.areaMask) agent.areaMask = mask;
            }
        }

        /// <summary>How wide it is, and how high its head is off the floor.</summary>
        private Vector2 Body(Enemy enemy)
        {
            Transform body = enemy.Rigidbody.transform;
            float scale = body.lossyScale.x;
            if (bodies.TryGetValue(enemy, out (float Scale, Vector2 Size) known) && Mathf.Approximately(known.Scale, scale)) return known.Size;
            Vector2 size = Measure(enemy, body);
            bodies[enemy] = (scale, size);
            return size;
        }

        internal static Vector2 Measure(Enemy enemy, Transform body)
        {
            float wide = 0f, top = 0f;
            foreach (Collider solid in body.GetComponentsInChildren<Collider>())
            {
                if (solid.isTrigger || !solid.enabled) continue;
                (Vector3 middle, Vector3 half) = solid switch
                {
                    BoxCollider box => (box.center, box.size / 2f),
                    SphereCollider ball => (ball.center, Vector3.one * ball.radius),
                    CapsuleCollider pill => (pill.center, Pill(pill)),
                    MeshCollider mesh when mesh.sharedMesh != null => (mesh.sharedMesh.bounds.center, mesh.sharedMesh.bounds.extents),
                    _ => (Vector3.zero, Vector3.zero),
                };
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = middle + Vector3.Scale(half, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    Vector3 off = Quaternion.Inverse(body.rotation) * (solid.transform.TransformPoint(corner) - body.position);
                    wide = Mathf.Max(wide, Mathf.Abs(off.x));
                    top = Mathf.Max(top, off.y);
                }
            }
            Transform rest = enemy.Rigidbody.followTarget;
            return new Vector2(wide * 2f, top + (rest != null ? rest.position.y - enemy.transform.position.y + enemy.Rigidbody.yOffset : 0f));
        }

        private static Vector3 Pill(CapsuleCollider pill)
        {
            Vector3 half = Vector3.one * pill.radius;
            half[pill.direction] = Mathf.Max(pill.radius, pill.height / 2f);
            return half;
        }
    }
}
