using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Decides whether a wall may be cut where the laser hit it. Host only. Both sides need a room,
    /// a floor at the same height and space to walk, and nothing that opens, moves or drives off.
    /// </summary>
    internal static class HoleSpot
    {
        /// <summary>Two walls back to back and the gap between them, at the most.</summary>
        public const float Deepest = 3f;
        private const float Step = 0.1f;
        // Neither end of the wall and no door frame closer than this to the edge of the hole.
        private const float Margin = 0.15f;
        private const float FarFromTruck = 1.5f;

        private static readonly Collider[] found = new Collider[128];
        private static readonly RaycastHit[] hits = new RaycastHit[32];

        private static int Solid => LayerMask.GetMask("Default", "PhysGrabObjectHinge", "StaticGrabObject");
        private static int Level => LayerMask.GetMask("Default");
        private static int Rooms => LayerMask.GetMask("RoomVolume");

        /// <summary>Whether there is any room behind it at all. Quick, so most walls are done with here.</summary>
        public static bool Worth(RaycastHit hit, out string why)
        {
            why = Wall(hit, out Vector3 into);
            if (why != "") return false;
            Vector3 along = Vector3.Cross(Vector3.up, into);
            if (!Floor(hit.point - into * 0.45f, out float floor)) { why = "no floor here"; return false; }
            for (int i = -1; i <= 1; i++)
            {
                Vector3 at = hit.point + along * (i * 0.9f);
                var small = new WallHole { Position = new Vector3(at.x, Mathf.Max(floor + 0.3f, at.y - 0.12f), at.z), OnFloor = false, Yaw = Quaternion.LookRotation(into).eulerAngles.y, Width = 0.24f, Height = 0.24f };
                if (Through(small, floor - small.Position.y, out why)) return true;
            }
            return false;
        }

        /// <summary>Tries the spot itself, then a bit to either side of it.</summary>
        public static WallHole? Find(RaycastHit hit, float width, float height, bool onFloor, int seed, out string why)
        {
            why = Wall(hit, out Vector3 into);
            if (why != "") return null;
            Vector3 along = Vector3.Cross(Vector3.up, into);
            string first = "";
            for (int i = 0; i < 9; i++)
            {
                float shift = (i + 1) / 2 * 0.35f * (i % 2 == 0 ? 1f : -1f);
                WallHole? hole = Try(hit.point + along * shift, into, width, height, onFloor, seed, out why);
                if (hole != null) return hole;
                if (first == "") first = why;
            }
            why = first;
            return null;
        }

        private static string Wall(RaycastHit hit, out Vector3 into)
        {
            into = Vector3.zero;
            if (hit.collider is not BoxCollider box) return "not a box";
            if (box.attachedRigidbody != null) return "it moves";
            if (Mathf.Abs(hit.normal.y) > 0.05f) return "not upright";
            // The wall's own axis, so the pieces around the hole line up with it exactly.
            float best = 0f;
            foreach (Vector3 axis in new[] { box.transform.right, box.transform.up, box.transform.forward })
            {
                float dot = Vector3.Dot(axis, -hit.normal);
                if (Mathf.Abs(dot) <= Mathf.Abs(best)) continue;
                best = dot;
                into = axis * Mathf.Sign(dot);
            }
            into = Vector3.ProjectOnPlane(into, Vector3.up).normalized;
            return Mathf.Abs(best) > 0.99f ? "" : "slanted";
        }

        private static WallHole? Try(Vector3 point, Vector3 into, float width, float height, bool onFloor, int seed, out string why)
        {
            Vector3 side = Vector3.Cross(Vector3.up, into);
            if (!Floor(point - into * 0.45f, out float floor)) { why = "no floor here"; return null; }
            // One that nearly touches the floor may as well.
            float bottom = point.y - height / 2f;
            if (!onFloor && bottom < floor + 0.15f)
            {
                onFloor = true;
                height = Mathf.Max(0.3f, point.y + height / 2f - floor);
            }
            var hole = new WallHole
            {
                Position = new Vector3(point.x, onFloor ? floor : bottom, point.z),
                OnFloor = onFloor,
                Yaw = Quaternion.LookRotation(into).eulerAngles.y,
                Width = width, Height = height, Seed = seed,
            };
            why = "the wall ends";
            if (!Physics.Raycast(hole.At(-width / 2f - Margin, height * 0.5f, -0.5f), into, 0.8f, Level, QueryTriggerInteraction.Ignore)
                || !Physics.Raycast(hole.At(width / 2f + Margin, height * 0.5f, -0.5f), into, 0.8f, Level, QueryTriggerInteraction.Ignore)) return null;
            float up = floor - hole.Position.y;
            if (!Room(hole.At(0f, up + 1f, -0.5f), out why)) return null;
            if (!Through(hole, up, out why)) return null;

            float half = width / 2f;
            foreach (float x in new[] { -half - Margin, 0f, half + Margin })
            {
                foreach (float y in new[] { onFloor ? Mathf.Min(0.35f, height * 0.3f) : -0.1f, height * 0.5f, height + 0.15f })
                    if (!Covered(hole, x, y)) { why = "the wall ends"; return null; }
            }
            if (onFloor && !Walkable(hole, floor, out why)) return null;
            if (Corner(hole)) { why = "another wall stands in half of it"; return null; }
            why = InTheWay(hole);
            return why == "" ? hole : null;
        }

        /// <summary>
        /// An older hole and a new shot at its edge, as one bigger hole. The wall was already found
        /// good, so this only looks at what the extra size runs into.
        /// </summary>
        public static WallHole? Widen(WallHole old, Vector3 shot, float size, float most, int seed, out string why)
        {
            const float spare = 1.3f;
            Vector3 at = old.ToWorld.inverse.MultiplyPoint3x4(shot);
            float had = Mathf.Max(old.Width, old.Height) / 2f * spare;
            var middle = new Vector2(0f, old.Height / 2f);
            Vector2 to = new Vector2(at.x, at.y) - middle;
            float radius = Mathf.Max(had, (to.magnitude + had + size / 2f) / 2f);
            if (radius * 2f > HoleOrder.TooNarrow && radius * 2f < HoleOrder.ForCart)
                radius = (old.Width < HoleOrder.TooNarrow - 0.1f ? HoleOrder.TooNarrow : HoleOrder.ForCart) / 2f;
            why = "big enough";
            if (radius * 2f > most) return null;
            middle += to.normalized * (radius - had);

            why = "no floor here";
            if (!Floor(old.At(middle.x, middle.y, -0.45f), out float floor)) return null;
            float up = floor - old.Position.y, bottom = middle.y - radius;
            WallHole Grown(float from, bool onFloor) => new()
            {
                Position = old.At(middle.x, from, 0f), Yaw = old.Yaw, Depth = old.Depth, Seed = seed, OnFloor = onFloor,
                Width = radius * 2f, Height = middle.y + radius - from,
            };
            // Big enough for people: down to the floor, if there is one on the other side as well.
            bool people = radius * 2f >= HoleOrder.ForPeople;
            if (people || old.OnFloor || bottom < up + 0.15f)
            {
                WallHole low = Grown(up, true);
                if (Opens(low, floor, out why)) return low;
                if (old.OnFloor || bottom < up + 0.15f) return null;
            }
            WallHole hole = Grown(bottom, false);
            return (!people || Leads(hole, up, out why)) && Fits(hole, out why) ? hole : null;
        }

        private static bool Opens(WallHole hole, float floor, out string why) =>
            Leads(hole, 0f, out why) && Walkable(hole, floor, out why) && Fits(hole, out why);

        // A peephole never had to go anywhere you can stand.
        private static bool Leads(WallHole hole, float up, out string why)
        {
            float depth = hole.Depth;
            bool leads = Through(hole, up, out why);
            hole.Depth = depth;
            return leads;
        }

        private static bool Fits(WallHole hole, out string why)
        {
            why = "the wall ends";
            float half = hole.Width / 2f + Margin;
            foreach (float x in new[] { -half, half })
                if (!Covered(hole, x, hole.Height * 0.5f) || !Covered(hole, x, hole.Height + 0.15f)) return false;
            if (Corner(hole)) { why = "another wall stands in half of it"; return false; }
            why = InTheWay(hole);
            return why == "";
        }

        /// <summary>Room to walk up to it on both sides, over a floor that's level.</summary>
        private static bool Walkable(WallHole hole, float floor, out string why)
        {
            // A small one only needs space for a Semibot.
            float half = hole.Width / 2f, clear = hole.Width < 1.5f ? 0.35f : half * 0.85f;
            why = "something is in front of it";
            if (Blocked(hole, -0.5f, 0.6f, clear) || Blocked(hole, hole.Depth + 0.5f, 0.6f, clear)) return false;
            why = "the floor isn't level";
            foreach (float x in new[] { -half, 0f, half })
                if (!Floor(hole.At(x, 1f, -0.45f), out float near) || Mathf.Abs(near - floor) > 0.1f
                    || !Floor(hole.At(x, 1f, hole.Depth + 0.45f), out float far) || Mathf.Abs(far - floor) > 0.1f) return false;
            why = "";
            return true;
        }

        // Walks into the wall until there is somebody's room again.
        private static bool Through(WallHole hole, float up, out string why)
        {
            why = "nothing behind it";
            // Too small to climb through, so it only has to be a room.
            bool peephole = !hole.OnFloor && Mathf.Min(hole.Width, hole.Height) < 0.7f;
            float drop = hole.OnFloor ? 0.1f : peephole ? 2f : 0.5f;
            for (float z = Step; z <= Deepest; z += Step)
            {
                if (Blocked(hole, z + 0.35f, 0.4f, 0.3f)) continue;
                if (!Floor(hole.At(0f, up + 1f, z + 0.35f), out float floor) || Mathf.Abs(floor - hole.Position.y - up) > drop) continue;
                Vector3 there = hole.At(0f, up, z + 0.5f);
                there.y = floor;
                if (!peephole && (!NavMesh.SamplePosition(there, out NavMeshHit nav, 0.8f, NavMesh.AllAreas)
                    || Vector3.Dot(nav.position - hole.Position, hole.Forward) < z)) continue;
                if (!Room(there + Vector3.up, out string room))
                {
                    why = room;
                    continue;
                }
                // Back the way we came, for the face of the wall on that side.
                Vector3 back = hole.At(0f, hole.Height / 2f, z + 0.35f);
                hole.Depth = Physics.Raycast(back, -hole.Forward, out RaycastHit face, z + 0.35f, Level, QueryTriggerInteraction.Ignore)
                    ? Mathf.Max(0.02f, z + 0.35f - face.distance) : z;
                why = "";
                return true;
            }
            return false;
        }

        private static bool Room(Vector3 at, out string why)
        {
            why = "no room there";
            int count = Physics.OverlapSphereNonAlloc(at, FarFromTruck, found, Rooms, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                var room = found[i].GetComponentInParent<RoomVolume>();
                if (room == null) continue;
                if (room.Truck || room.Extraction || (room.Module != null && room.Module.StartRoom))
                {
                    why = "truck or extraction";
                    return false;
                }
                if ((found[i] is not MeshCollider mesh || mesh.convex) && (found[i].ClosestPoint(at) - at).sqrMagnitude < 0.01f) why = "";
                else if (found[i] is MeshCollider && found[i].bounds.Contains(at)) why = "";
            }
            return why == "";
        }

        public static bool Floor(Vector3 from, out float y)
        {
            bool any = Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3f, Level, QueryTriggerInteraction.Ignore);
            y = any ? hit.point.y : 0f;
            return any && hit.normal.y > 0.95f && hit.collider.attachedRigidbody == null;
        }

        private static bool Blocked(WallHole hole, float z, float depth, float halfWidth)
        {
            float y0 = hole.OnFloor ? 0.2f : 0f, y1 = Mathf.Max(y0 + 0.1f, hole.Height - 0.1f);
            return Physics.CheckBox(hole.At(0f, (y0 + y1) / 2f, z), new Vector3(halfWidth, (y1 - y0) / 2f, depth / 2f), hole.Rotation, Solid, QueryTriggerInteraction.Ignore);
        }

        // Wall on this side and wall on the other, right where the edge will be.
        private static bool Covered(WallHole hole, float x, float y)
        {
            return Face(hole.At(x, y, -0.5f), hole.Forward) && Face(hole.At(x, y, hole.Depth + 0.5f), -hole.Forward);
        }

        // Where walls meet, half the hole would open into whatever is behind the other wall. Usually nothing.
        private static bool Corner(WallHole hole)
        {
            const float tall = 2.4f;
            // The edge isn't even, so a bit more than half.
            float half = hole.Width / 2f + Margin;
            foreach (float z in new[] { -0.2f, hole.Depth + 0.2f })
                foreach (float side in new[] { -1f, 1f })
                {
                    int count = Physics.RaycastNonAlloc(hole.At(0f, hole.Height / 2f, z), hole.Right * side, hits, half, Level, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < count; i++)
                        if (hits[i].collider.attachedRigidbody == null && (hits[i].collider.CompareTag("Wall") || hits[i].collider.bounds.size.y > tall)) return true;
                }
            return false;
        }

        // The face of the wall itself. A crate next to it isn't something to cut an edge into.
        private static bool Face(Vector3 from, Vector3 along)
        {
            const float slack = 0.12f;
            int count = Physics.RaycastNonAlloc(from, along, hits, 0.5f + slack, Level, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].distance > 0.5f - slack && hits[i].collider.attachedRigidbody == null) return true;
            return false;
        }

        private static string InTheWay(WallHole hole)
        {
            var half = new Vector3(hole.Width / 2f + Margin, hole.Height / 2f, hole.Depth / 2f + 0.2f);
            int count = Physics.OverlapBoxNonAlloc(hole.At(0f, hole.Height / 2f + 0.1f, hole.Depth / 2f), half, found, hole.Rotation, Solid, QueryTriggerInteraction.Ignore);
            if (count == found.Length) return "too much in the way";
            HoleShape shape = hole.Shape();
            for (int i = 0; i < count; i++)
            {
                Collider thing = found[i];
                if (thing.gameObject.layer != LayerMask.NameToLayer("Default") || thing.attachedRigidbody != null || thing.GetComponentInParent<PhysGrabHinge>() != null) return "a door, or something that moves";
                // It stands in rooms of its own, so the rooms don't tell.
                if (thing.GetComponentInParent<ExtractionPoint>() != null) return "truck or extraction";
                if (HoleWalls.Clear(hole, thing) || HoleWalls.Fits(hole, shape, thing)) continue;
                return $"odd shape in the way ({thing.name})";
            }
            return "";
        }

        /// <summary>The first thing along the laser. Anything loose in front of it doesn't count.</summary>
        public static bool Beam(Vector3 from, Vector3 along, float reach, out RaycastHit wall)
        {
            wall = default;
            float closest = float.MaxValue;
            int count = Physics.RaycastNonAlloc(from, along, hits, reach, Level, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.attachedRigidbody != null || hits[i].distance >= closest) continue;
                closest = hits[i].distance;
                wall = hits[i];
            }
            return closest < float.MaxValue;
        }

        private const float Behind = 1.8f;

        /// <summary>
        /// What a hit there may mean: the thing itself, or the wall behind the wardrobe. A hit on
        /// the floor carries on to the wall it was heading for.
        /// </summary>
        public static void Walls(RaycastHit first, Vector3 along, List<RaycastHit> into)
        {
            into.Clear();
            Vector3 from = first.point - along * 0.05f;
            float reach = Behind;
            if (Mathf.Abs(first.normal.y) > 0.7f)
            {
                along = Vector3.ProjectOnPlane(along, Vector3.up).normalized;
                if (along == Vector3.zero || first.normal.y < 0f) return;
                from = first.point + Vector3.up;
                reach = 5f;
            }
            else into.Add(first);
            if (into.Count > 0 && first.collider.CompareTag("Wall")) return;
            int count = Physics.RaycastNonAlloc(from, along, hits, reach, Level, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, 0, count, nearest);
            for (int i = 0; i < count && into.Count < 4; i++)
            {
                if (hits[i].collider.attachedRigidbody != null || hits[i].collider == first.collider) continue;
                into.Add(hits[i]);
                // Never past a real wall, or the hole would start in the next one.
                if (hits[i].collider.CompareTag("Wall")) return;
            }
        }

        private static readonly IComparer<RaycastHit> nearest = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));
    }
}
