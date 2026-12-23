using System;
using System.Collections.Generic;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// A dent, looking straight at the surface: x right, y up, z into it. No Unity types in here so
    /// it can be tested on its own.
    /// </summary>
    internal sealed class DentShape
    {
        /// <summary>The pushed out edge ends here, in multiples of the dent itself.</summary>
        public const float Rim = 1.4f;

        public readonly float RadiusX, RadiusY, Depth;
        private readonly int cells;
        private readonly bool rough;
        private readonly float a, b;
        private float[]? covered;
        private readonly HoleShape.Point[] work = new HoleShape.Point[24], next = new HoleShape.Point[24], part = new HoleShape.Point[24], cell = new HoleShape.Point[24];

        public DentShape(float radiusX, float radiusY, float depth, bool rough, int seed)
        {
            RadiusX = radiusX;
            RadiusY = radiusY;
            Depth = depth;
            this.rough = rough;
            cells = rough ? 18 : 10;
            var random = new Random(seed);
            a = (float)random.NextDouble() * 6.28f;
            b = (float)random.NextDouble() * 6.28f;
        }

        /// <summary>
        /// Floors come in layers, tiles with dirt on top. True for the first one in this spot, so
        /// the shade isn't laid on once per layer.
        /// </summary>
        public bool Bare(in HoleShape.Point p, in HoleShape.Point q, in HoleShape.Point r)
        {
            float w = RadiusX * Rim, h = RadiusY * Rim;
            int x = Math.Clamp((int)(((p.X + q.X + r.X) / 3f + w) / (2f * w) * cells), 0, cells - 1);
            int y = Math.Clamp((int)(((p.Y + q.Y + r.Y) / 3f + h) / (2f * h) * cells), 0, cells - 1);
            float area = Math.Abs((q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X)) / 2f, full = 4f * w * h / (cells * cells);
            covered ??= new float[cells * cells];
            if (covered[y * cells + x] + area > full * 1.05f) return false;
            covered[y * cells + x] += area;
            return true;
        }

        /// <summary>0 in the middle, 1 at the edge.</summary>
        public float Out(float x, float y)
        {
            x /= RadiusX;
            y /= RadiusY;
            float r = (float)Math.Sqrt(x * x + y * y);
            if (!rough) return r;
            double angle = Math.Atan2(y, x);
            return r * (1f + 0.1f * (float)Math.Sin(angle * 3 + a) + 0.07f * (float)Math.Sin(angle * 7 + b));
        }

        /// <summary>How far the surface goes in there. A little negative around the edge, where it bulges.</summary>
        public float Push(float x, float y)
        {
            float r = Out(x, y);
            if (r < 1f)
            {
                // A bowl for the club, a flat sole for a foot.
                float t = rough ? 1f - r * r : Math.Min(1f, (1f - r) * 3.5f);
                return Depth * t * t * (3f - 2f * t);
            }
            // The uneven edge comes 17% closer in some places.
            float end = rough ? Rim * 0.83f : Rim;
            if (r >= end) return 0f;
            return -Depth * 0.16f * (float)Math.Sin((r - 1f) / (end - 1f) * Math.PI);
        }

        public void Slope(float x, float y, out float dx, out float dy)
        {
            const float e = 0.01f;
            dx = (Push(x + e, y) - Push(x - e, y)) / (2f * e);
            dy = (Push(x, y + e) - Push(x, y - e)) / (2f * e);
        }

        public bool Touches(in HoleShape.Point p, in HoleShape.Point q, in HoleShape.Point r)
        {
            const float thick = 0.12f;
            float w = RadiusX * Rim, h = RadiusY * Rim;
            if (Math.Min(p.X, Math.Min(q.X, r.X)) >= w || Math.Max(p.X, Math.Max(q.X, r.X)) <= -w
                || Math.Min(p.Y, Math.Min(q.Y, r.Y)) >= h || Math.Max(p.Y, Math.Max(q.Y, r.Y)) <= -h
                || Math.Min(p.Z, Math.Min(q.Z, r.Z)) > thick + Depth || Math.Max(p.Z, Math.Max(q.Z, r.Z)) < -thick) return false;
            // Only what faces you.
            float ux = q.X - p.X, uy = q.Y - p.Y, uz = q.Z - p.Z, vx = r.X - p.X, vy = r.Y - p.Y, vz = r.Z - p.Z;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            return nz < -0.6f * (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
        }

        /// <summary>Cuts a triangle small enough to bend. What's outside the dent stays in one piece.</summary>
        public void Slice(in HoleShape.Point p, in HoleShape.Point q, in HoleShape.Point r, List<HoleShape.Point> flat, List<HoleShape.Point> bent)
        {
            float w = RadiusX * Rim, h = RadiusY * Rim;
            work[0] = p;
            work[1] = q;
            work[2] = r;
            int n = Trim(3, 1, 0, w, flat);
            n = Trim(n, -1, 0, w, flat);
            n = Trim(n, 0, 1, h, flat);
            n = Trim(n, 0, -1, h, flat);
            float sx = 2f * w / cells, sy = 2f * h / cells;
            for (int i = 0; i < cells && n >= 3; i++)
            {
                float x = -w + i * sx;
                int m = HoleShape.Clip(work, n, next, 1, 0, 0, -x);
                m = HoleShape.Clip(next, m, part, -1, 0, 0, x + sx);
                for (int k = 0; k < cells && m >= 3; k++)
                {
                    float y = -h + k * sy;
                    int c = HoleShape.Clip(part, m, next, 0, 1, 0, -y);
                    c = HoleShape.Clip(next, c, cell, 0, -1, 0, y + sy);
                    HoleShape.Fan(cell, c, bent);
                }
            }
        }

        private int Trim(int n, float x, float y, float d, List<HoleShape.Point> flat)
        {
            int off = HoleShape.Clip(work, n, part, -x, -y, 0, -d);
            HoleShape.Fan(part, off, flat);
            int left = HoleShape.Clip(work, n, next, x, y, 0, d);
            Array.Copy(next, work, left);
            return left;
        }
    }
}
