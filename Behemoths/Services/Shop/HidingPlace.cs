using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Somewhere loot doesn't spawn, but where it is in nobody's way and can be carried out again:
    /// on the floor along a wall, off the walking routes, away from doors, with room to pass.
    /// </summary>
    internal static class HidingPlace
    {
        private const int Tries = 24;

        private static readonly List<Vector3> doors = new();
        private static readonly List<Vector3> usual = new();
        private static bool looked;

        public static void ForgetLevel()
        {
            doors.Clear();
            usual.Clear();
            looked = false;
        }

        private static void Look()
        {
            if (looked) return;
            looked = true;
            doors.AddRange(Object.FindObjectsByType<PhysGrabHinge>(FindObjectsSortMode.None).Select(d => d.transform.position));
            usual.AddRange(Object.FindObjectsByType<ValuableVolume>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(v => v.transform.position));
        }

        /// <summary>Where it goes, and where to stand to put it there.</summary>
        public static bool Find(NavMeshAgent agent, Vector3 from, float near, float far, out Vector3 spot, out Vector3 stand)
        {
            Look();
            spot = stand = from;
            List<LevelPoint> points = SemiFunc.LevelPointGetWithinDistance(from, near, far);
            if (points == null || points.Count == 0) return false;
            for (int i = 0; i < Tries; i++)
            {
                LevelPoint point = points[Random.Range(0, points.Count)];
                if (point == null || point.Truck || point.inStartRoom || (point.Room != null && (point.Room.Truck || point.Room.Extraction))) continue;
                Vector2 around = Random.insideUnitCircle * 5f;
                if (!NavMesh.SamplePosition(point.transform.position + new Vector3(around.x, 0f, around.y), out NavMeshHit floor, 1f, NavMesh.AllAreas)) continue;
                if (!NavMesh.FindClosestEdge(floor.position, out NavMeshHit edge, NavMesh.AllAreas) || edge.distance > 3f) continue;
                Vector3 off = edge.normal;
                off.y = 0f;
                off.Normalize();
                if (off == Vector3.zero) continue;
                spot = edge.position + off * 0.25f;
                stand = spot + off * 1.2f;
                if (Good(spot, off) && Crowd.OnNavMesh(stand, 0.4f, out stand) && Carts.Reachable(agent, stand)) return true;
            }
            return false;
        }

        /// <summary>Every rule at once, so a check can ask the same thing afterwards.</summary>
        public static bool Good(Vector3 spot, Vector3 off)
        {
            if (Carts.OffLimits(spot) || Near(doors, spot, 2.5f) || Near(usual, spot, 1.5f) || OnRoute(spot)) return false;
            // Two and a half meters to the next wall, so there is still a way past it.
            if (NavMesh.Raycast(spot, spot + off * 2.5f, out _, NavMesh.AllAreas)) return false;
            // A real floor under it, with nothing standing there yet and nothing hanging over it.
            if (!Physics.Raycast(spot + Vector3.up * 0.5f, Vector3.down, out RaycastHit floor, 0.8f, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) || floor.normal.y < 0.95f) return false;
            return !Physics.CheckSphere(floor.point + Vector3.up * 0.65f, 0.45f, LayerMask.GetMask("Default", "PhysGrabObject", "PhysGrabObjectHinge", "PhysGrabObjectCart"), QueryTriggerInteraction.Ignore);
        }

        private static bool Near(List<Vector3> places, Vector3 spot, float reach) => places.Any(p => Vector3.Distance(p, spot) < reach);

        // Monsters and players both walk from level point to level point, more or less in a line.
        private static bool OnRoute(Vector3 spot)
        {
            foreach (LevelPoint point in SemiFunc.LevelPointGetWithinDistance(spot, 0f, 20f) ?? new List<LevelPoint>())
            {
                if (point == null) continue;
                if (Vector3.Distance(point.transform.position, spot) < 1.5f) return true;
                foreach (LevelPoint next in point.ConnectedPoints)
                {
                    if (next == null) continue;
                    Vector3 way = next.transform.position - point.transform.position;
                    float along = Mathf.Clamp01(Vector3.Dot(spot - point.transform.position, way) / Mathf.Max(way.sqrMagnitude, 0.01f));
                    if (Vector3.Distance(point.transform.position + way * along, spot) < 1.2f) return true;
                }
            }
            return false;
        }
    }
}
