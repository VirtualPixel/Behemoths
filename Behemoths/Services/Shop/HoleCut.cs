using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>Takes one hole out of the meshes it goes through, and keeps the burned edge apart.</summary>
    internal sealed class HoleCut
    {
        private readonly HoleShape shape;
        private readonly List<HoleShape.Point> kept = new(), strip = new();

        // What is burned along the edge, all walls together, in the hole's space.
        public readonly List<Vector3> Burned = new();
        public readonly List<Vector2> BurnedUv = new();

        /// <summary>How much of the last mesh is gone, 0 to 1.</summary>
        public float Lost { get; private set; }

        public HoleCut(HoleShape shape) => this.shape = shape;

        /// <summary>False when the hole misses it.</summary>
        public bool Cut(LevelMesh mesh, Matrix4x4 toHole)
        {
            bool touched = false;
            float had = 0f, has = 0f;
            for (int sub = 0; sub < mesh.Submeshes.Count; sub++)
            {
                List<int> triangles = mesh.Submeshes[sub];
                var left = new List<int>(triangles.Count);
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    HoleShape.Point p = mesh.Point(toHole, a, 1f, 0f, 0f), q = mesh.Point(toHole, b, 0f, 1f, 0f), r = mesh.Point(toHole, c, 0f, 0f, 1f);
                    float area = Area(p, q, r);
                    had += area;
                    if (!shape.Touches(p, q, r))
                    {
                        has += area;
                        left.Add(a);
                        left.Add(b);
                        left.Add(c);
                        continue;
                    }
                    touched = true;
                    kept.Clear();
                    strip.Clear();
                    shape.Cut(p, q, r, kept, strip);
                    for (int k = 0; k < kept.Count; k += 3) has += Area(kept[k], kept[k + 1], kept[k + 2]);
                    foreach (HoleShape.Point point in kept) left.Add(mesh.Blend(a, b, c, point));
                    Burn(strip);
                }
                mesh.Submeshes[sub] = left;
            }
            Lost = had > 0f ? 1f - has / had : 0f;
            return touched;
        }

        private static float Area(in HoleShape.Point a, in HoleShape.Point b, in HoleShape.Point c) =>
            Vector3.Cross(At(b) - At(a), At(c) - At(a)).magnitude / 2f;

        private void Burn(List<HoleShape.Point> points)
        {
            for (int i = 0; i < points.Count; i += 3)
            {
                Vector3 a = At(points[i]), b = At(points[i + 1]), c = At(points[i + 2]);
                // Just off the wall, on the side you see.
                Vector3 off = Vector3.Cross(b - a, c - a).normalized * 0.004f;
                Burned.Add(a + off);
                Burned.Add(b + off);
                Burned.Add(c + off);
                for (int k = 0; k < 3; k++)
                {
                    float far = shape.Burn(points[i + k], out float around);
                    BurnedUv.Add(new Vector2(far, around));
                }
            }
        }

        private static Vector3 At(in HoleShape.Point p) => new(p.X, p.Y, p.Z);
    }
}
