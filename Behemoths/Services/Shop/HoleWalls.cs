using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>The solid part of the walls: every box in the way becomes boxes around the hole.</summary>
    internal static class HoleWalls
    {
        private static readonly Collider[] found = new Collider[128];
        private static readonly List<HoleShape.Box> pieces = new();

        /// <summary>Floors under it and ceilings above it.</summary>
        public static bool Clear(WallHole hole, Collider thing) =>
            thing.bounds.max.y <= hole.Position.y + 0.08f || thing.bounds.min.y >= hole.Position.y + hole.Height * 1.1f;

        /// <summary>Can be cut: a box square to the hole, or something small that goes as a whole.</summary>
        public static bool Fits(WallHole hole, HoleShape shape, Collider thing) =>
            (thing is BoxCollider box && Square(hole, box, out _)) || Swallowed(hole, shape, thing);

        public static int Open(WallHole hole, HoleShape shape)
        {
            var half = new Vector3(hole.Width / 2f + 0.2f, hole.Height / 2f + 0.1f, hole.Depth / 2f + 0.15f);
            int count = Physics.OverlapBoxNonAlloc(hole.At(0f, hole.Height / 2f + 0.1f, hole.Depth / 2f), half, found, hole.Rotation, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore);
            int opened = 0;
            for (int i = 0; i < count; i++)
            {
                Collider wall = found[i];
                if (wall.attachedRigidbody != null || Clear(hole, wall)) continue;
                if (wall is BoxCollider box && Square(hole, box, out Matrix4x4 toHole)) Split(box, toHole, shape);
                else if (!Swallowed(hole, shape, wall)) continue;
                // Last, so there is never a moment without a wall. The pieces are all inside the
                // old box, so whoever leans on it stays where they are.
                wall.enabled = false;
                opened++;
            }
            return opened;
        }

        private static bool Square(WallHole hole, BoxCollider box, out Matrix4x4 toHole)
        {
            toHole = hole.ToWorld.inverse * box.transform.localToWorldMatrix;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector3 to = toHole.GetColumn(axis);
                float most = Mathf.Max(Mathf.Abs(to.x), Mathf.Max(Mathf.Abs(to.y), Mathf.Abs(to.z)));
                if (most < 0.9995f * to.magnitude) return false;
            }
            return true;
        }

        private static bool Swallowed(WallHole hole, HoleShape shape, Collider thing)
        {
            Bounds bounds = thing.bounds;
            Matrix4x4 toHole = hole.ToWorld.inverse;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                Vector3 p = toHole.MultiplyPoint3x4(corner);
                if (Mathf.Abs(p.x) > shape.Width / 2f || p.y < -0.05f || p.y > shape.Height || p.z < shape.Front || p.z > shape.Back) return false;
            }
            return true;
        }

        private static void Split(BoxCollider wall, Matrix4x4 toHole, HoleShape shape)
        {
            Vector3 a = toHole.MultiplyPoint3x4(wall.center - wall.size / 2f), b = toHole.MultiplyPoint3x4(wall.center + wall.size / 2f);
            Vector3 low = Vector3.Min(a, b), high = Vector3.Max(a, b);
            pieces.Clear();
            shape.Around(new HoleShape.Box { X0 = low.x, Y0 = low.y, Z0 = low.z, X1 = high.x, Y1 = high.y, Z1 = high.z }, pieces);

            Matrix4x4 back = toHole.inverse;
            foreach (HoleShape.Box piece in pieces)
            {
                Vector3 from = back.MultiplyPoint3x4(new Vector3(piece.X0, piece.Y0, piece.Z0)), to = back.MultiplyPoint3x4(new Vector3(piece.X1, piece.Y1, piece.Z1));
                // On the wall itself, so its layer, tag and footstep surface still count.
                var box = wall.gameObject.AddComponent<BoxCollider>();
                box.center = (from + to) / 2f;
                box.size = Vector3.Max(from, to) - Vector3.Min(from, to);
                box.sharedMaterial = wall.sharedMaterial;
            }
        }

        /// <summary>Something to stand on between the two rooms, where there may be no floor at all.</summary>
        public static Transform Sill(WallHole hole, HoleShape shape, Transform parent)
        {
            shape.Widest(0f, shape.Height * 0.2f, out float left, out float right);
            var sill = new GameObject("Behemoth hole floor") { layer = LayerMask.NameToLayer("Default") };
            sill.transform.SetParent(parent, false);
            sill.transform.SetPositionAndRotation(hole.At((left + right) / 2f, -0.1f, hole.Depth / 2f), hole.Rotation);
            sill.AddComponent<BoxCollider>().size = new Vector3(right - left, 0.2f, hole.Depth + 0.1f);
            return sill.transform;
        }

        /// <summary>
        /// Sides and a roof for a long one. Between two walls there may be nothing at all, and
        /// you'd walk out through the side of it.
        /// </summary>
        public static void Line(WallHole hole, HoleShape shape, Transform edge)
        {
            if (hole.Depth < 0.4f) return;
            var lining = new GameObject("lining") { layer = LayerMask.NameToLayer("Default") };
            lining.transform.SetParent(edge, false);
            pieces.Clear();
            float half = hole.Width * 0.65f + 0.2f;
            shape.Around(new HoleShape.Box { X0 = -half, X1 = half, Y0 = hole.OnFloor ? 0f : -0.2f, Y1 = hole.Height * 1.25f + 0.2f, Z0 = 0.05f, Z1 = hole.Depth - 0.05f }, pieces);
            foreach (HoleShape.Box piece in pieces)
            {
                var box = lining.AddComponent<BoxCollider>();
                box.center = new Vector3(piece.X0 + piece.X1, piece.Y0 + piece.Y1, piece.Z0 + piece.Z1) / 2f;
                box.size = new Vector3(piece.X1 - piece.X0, piece.Y1 - piece.Y0, piece.Z1 - piece.Z0);
            }
        }
    }
}
