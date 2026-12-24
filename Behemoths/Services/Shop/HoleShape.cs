using System;
using System.Collections.Generic;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The geometry of a hole, seen by someone facing the wall: x to the right, y up from the
    /// floor, z into the wall. No Unity types in here so it can be tested on its own.
    /// </summary>
    internal sealed class HoleShape
    {
        /// <summary>A point in the hole's space, and where it came from inside its triangle.</summary>
        internal struct Point
        {
            public float X, Y, Z;
            public float A, B, C;

            public Point(float x, float y, float z, float a = 0f, float b = 0f, float c = 0f)
            {
                X = x; Y = y; Z = z;
                A = a; B = b; C = c;
            }

            public static Point Mix(in Point p, in Point q, float t) => new(
                p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, p.Z + (q.Z - p.Z) * t,
                p.A + (q.A - p.A) * t, p.B + (q.B - p.B) * t, p.C + (q.C - p.C) * t);
        }

        internal struct Box
        {
            public float X0, Y0, Z0, X1, Y1, Z1;
        }

        public const int Corners = 56;
        /// <summary>How far the burn marks reach over the wall.</summary>
        public readonly float Scorch;
        private const int Rows = 6;
        // A cut polygon never gets near this many corners: a triangle gains one per plane.
        private const int Room = 24;

        public readonly float Width;
        public readonly float Height;
        /// <summary>Where the cut starts and stops along z.</summary>
        public readonly float Front, Back;

        /// <summary>The outline, counterclockwise around the middle.</summary>
        public readonly float[] OutlineX = new float[Corners];
        public readonly float[] OutlineY = new float[Corners];
        /// <summary>First and last wall surface found at each corner, for the inside of the hole.</summary>
        public readonly float[] Near = new float[Corners];
        public readonly float[] Far = new float[Corners];

        /// <summary>Stands on the floor, so it's flat at the bottom. Otherwise it's just round.</summary>
        public readonly bool OnFloor;

        public float MiddleY => Height * (OnFloor ? 0.42f : 0.5f);

        private readonly float[] outerX = new float[Corners];
        private readonly float[] outerY = new float[Corners];
        private readonly float left, right, top, bottom;
        private readonly Point[] work = new Point[Room], inside = new Point[Room], side = new Point[Room], wedge = new Point[Room], part = new Point[Room];

        public HoleShape(float width, float height, float front, float back, int seed, bool onFloor = true)
        {
            Width = width;
            Height = height;
            Front = front;
            Back = back;
            OnFloor = onFloor;
            Scorch = Math.Clamp(width * 0.18f, 0.07f, 0.34f);
            var random = new Random(seed);
            double a = random.NextDouble() * 6.28, b = random.NextDouble() * 6.28;
            for (int i = 0; i < Corners; i++)
            {
                double angle = Math.PI * 2 * i / Corners;
                double cos = Math.Cos(angle), sin = Math.Sin(angle);
                double up = sin > 0 ? height - MiddleY : MiddleY;
                // An arch: round at the top, and straight down to the floor so feet and wheels fit too.
                double square = !onFloor ? 2 : sin > 0 ? 2.5 : 10;
                double reach = Math.Pow(Math.Pow(Math.Abs(cos) / (width / 2), square) + Math.Pow(Math.Abs(sin) / up, square), -1 / square);
                // Only ever bites outward. The size asked for is the size you can walk through.
                double uneven = 1 + 0.05 * (1 + Math.Sin(angle * 3 + a)) / 2 + 0.03 * (1 + Math.Sin(angle * 7 + b)) / 2 + (onFloor ? 0.09 : 0.14) * random.NextDouble();
                OutlineX[i] = (float)(cos * reach * uneven);
                OutlineY[i] = MiddleY + (float)(sin * reach * uneven);
                if (onFloor) OutlineY[i] = Math.Max(0f, OutlineY[i]);
                float dx = OutlineX[i], dy = OutlineY[i] - MiddleY;
                float grow = 1f + Scorch * (0.35f + 0.65f * (float)random.NextDouble()) / (float)Math.Sqrt(dx * dx + dy * dy);
                outerX[i] = dx * grow;
                outerY[i] = MiddleY + dy * grow;
                left = Math.Min(left, dx);
                right = Math.Max(right, dx);
                top = Math.Max(top, OutlineY[i]);
                bottom = Math.Min(bottom, OutlineY[i]);
                Near[i] = float.MaxValue;
                Far[i] = float.MinValue;
            }
        }

        public bool Touches(in Point a, in Point b, in Point c)
        {
            float s = Scorch;
            return Math.Min(a.X, Math.Min(b.X, c.X)) < right + s && Math.Max(a.X, Math.Max(b.X, c.X)) > left - s
                && Math.Min(a.Y, Math.Min(b.Y, c.Y)) < top + s && Math.Max(a.Y, Math.Max(b.Y, c.Y)) > bottom - s
                && Math.Min(a.Z, Math.Min(b.Z, c.Z)) < Back && Math.Max(a.Z, Math.Max(b.Z, c.Z)) > Front;
        }

        /// <summary>
        /// Takes the hole out of a triangle. What is left goes into <paramref name="kept"/> three
        /// points at a time, the strip along the edge goes into <paramref name="burned"/> as well.
        /// </summary>
        public void Cut(in Point a, in Point b, in Point c, List<Point> kept, List<Point> burned)
        {
            work[0] = a; work[1] = b; work[2] = c;
            int n = 3;
            // Everything well clear of the hole comes off in big pieces first.
            n = Peel(n, 0, 0, 1, -Front, kept);
            n = Peel(n, 0, 0, -1, Back, kept);
            n = Peel(n, 1, 0, 0, Scorch * 1.1f - left, kept);
            n = Peel(n, -1, 0, 0, Scorch * 1.1f + right, kept);
            n = Peel(n, 0, 1, 0, Scorch * 1.1f - bottom, kept);
            n = Peel(n, 0, -1, 0, Scorch * 1.1f + top, kept);
            if (n < 3) return;

            for (int i = 0; i < Corners; i++)
            {
                int j = (i + 1) % Corners;
                float ax = OutlineX[i], ay = OutlineY[i] - MiddleY, bx = OutlineX[j], by = OutlineY[j] - MiddleY;
                // The slice of cake between two corners.
                int m = Clip(work, n, side, -ay, ax, 0, -ax * MiddleY);
                m = Clip(side, m, wedge, by, -bx, 0, bx * MiddleY);
                if (m < 3) continue;

                float ex = bx - ax, ey = by - ay;
                float px = ey, py = -ex, d = -(px * ax + py * (ay + MiddleY));
                int outside = Clip(wedge, m, part, px, py, 0, d);
                Fan(part, outside, kept);
                if (outside >= 3)
                {
                    float qx = outerY[j] - outerY[i], qy = -(outerX[j] - outerX[i]);
                    int strip = Clip(part, outside, side, -qx, -qy, 0, qx * outerX[i] + qy * outerY[i]);
                    Fan(side, strip, burned);
                }
                int gone = Clip(wedge, m, part, -px, -py, 0, -d);
                float size = (float)Math.Sqrt(px * px + py * py);
                for (int k = 0; k < gone; k++)
                {
                    if (Math.Abs(px * part[k].X + py * part[k].Y + d) > size * 0.001f) continue;
                    float along = ((part[k].X - ax) * ex + (part[k].Y - MiddleY - ay) * ey) / Math.Max(1e-6f, ex * ex + ey * ey);
                    int corner = along < 0.5f ? i : j;
                    Near[corner] = Math.Min(Near[corner], part[k].Z);
                    Far[corner] = Math.Max(Far[corner], part[k].Z);
                }
            }
        }

        /// <summary>How far from the edge of the hole, 0 at the edge and 1 where the burn ends.</summary>
        public float Burn(in Point p, out float around)
        {
            double angle = Math.Atan2(p.Y - MiddleY, p.X);
            if (angle < 0) angle += Math.PI * 2;
            around = (float)(angle / (Math.PI * 2));
            float best = 0f;
            // The outline isn't evenly spaced in angle once the floor flattens it, so look.
            for (int i = 0; i < Corners; i++)
            {
                int j = (i + 1) % Corners;
                float ax = OutlineX[i], ay = OutlineY[i] - MiddleY, bx = OutlineX[j], by = OutlineY[j] - MiddleY, y = p.Y - MiddleY;
                if (ax * y - ay * p.X < -1e-5f || p.X * by - y * bx < -1e-5f) continue;
                float inner = Reach(ax, ay, bx, by, p.X, y);
                float outer = Reach(outerX[i], outerY[i] - MiddleY, outerX[j], outerY[j] - MiddleY, p.X, y);
                // Reach is in multiples of the point's own distance.
                best = (1f - inner) / Math.Max(1e-5f, outer - inner);
                break;
            }
            return Math.Clamp(best, 0f, 1f);
        }

        // Where the ray from the middle through (x, y) crosses the line a to b.
        private static float Reach(float ax, float ay, float bx, float by, float x, float y)
        {
            float ex = bx - ax, ey = by - ay, under = x * ey - y * ex;
            return Math.Abs(under) < 1e-9f ? 1f : (ax * ey - ay * ex) / under;
        }

        /// <summary>
        /// The solid box around the hole, in pieces. Never sticks out of the box it was, and never
        /// into the hole: the pieces give way a little more than the wall you see.
        /// </summary>
        public void Around(in Box wall, List<Box> pieces)
        {
            if (wall.X1 <= left || wall.X0 >= right || wall.Y1 <= bottom || wall.Y0 >= top || wall.Z1 <= Front || wall.Z0 >= Back)
            {
                pieces.Add(wall);
                return;
            }
            Add(pieces, wall, wall.X0, wall.Y0, wall.X1, bottom);
            Add(pieces, wall, wall.X0, top, wall.X1, wall.Y1);
            for (int row = 0; row < Rows; row++)
            {
                float low = bottom + (top - bottom) * row / Rows, high = bottom + (top - bottom) * (row + 1) / Rows;
                Widest(low, high, out float l, out float r);
                Add(pieces, wall, wall.X0, low, l, high);
                Add(pieces, wall, r, low, wall.X1, high);
            }
        }

        public void Widest(float low, float high, out float l, out float r)
        {
            l = 0f;
            r = 0f;
            for (int i = 0; i < Corners; i++)
            {
                int j = (i + 1) % Corners;
                float ay = OutlineY[i], by = OutlineY[j];
                float from = Math.Max(low, Math.Min(ay, by)), to = Math.Min(high, Math.Max(ay, by));
                if (from > to) continue;
                float x0 = OutlineX[i], x1 = OutlineX[j], rise = by - ay;
                if (Math.Abs(rise) > 1e-5f)
                {
                    x0 = OutlineX[i] + (OutlineX[j] - OutlineX[i]) * (from - ay) / rise;
                    x1 = OutlineX[i] + (OutlineX[j] - OutlineX[i]) * (to - ay) / rise;
                }
                l = Math.Min(l, Math.Min(x0, x1));
                r = Math.Max(r, Math.Max(x0, x1));
            }
        }

        public bool Inside(float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = Corners - 1; i < Corners; j = i++)
                if (OutlineY[i] > y != OutlineY[j] > y && x < (OutlineX[j] - OutlineX[i]) * (y - OutlineY[i]) / (OutlineY[j] - OutlineY[i]) + OutlineX[i]) inside = !inside;
            return inside;
        }

        /// <summary>How wide something this tall can be and still go straight through the middle.</summary>
        public float WidthAt(float height)
        {
            if (height >= top) return 0f;
            float most = float.MaxValue;
            for (int i = 0; i < Corners; i++)
            {
                int j = (i + 1) % Corners;
                float ay = OutlineY[i], by = OutlineY[j], ax = OutlineX[i], bx = OutlineX[j];
                if (ay > 0.02f && ay <= height) most = Math.Min(most, Math.Abs(ax));
                if (ay == by || (ay - height) * (by - height) > 0f) continue;
                most = Math.Min(most, Math.Abs(ax + (bx - ax) * (height - ay) / (by - ay)));
            }
            return most * 2f;
        }

        private static void Add(List<Box> pieces, in Box wall, float x0, float y0, float x1, float y1)
        {
            x0 = Math.Max(x0, wall.X0); x1 = Math.Min(x1, wall.X1);
            y0 = Math.Max(y0, wall.Y0); y1 = Math.Min(y1, wall.Y1);
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f) return;
            pieces.Add(new Box { X0 = x0, Y0 = y0, Z0 = wall.Z0, X1 = x1, Y1 = y1, Z1 = wall.Z1 });
        }

        // Keeps what is on the wrong side of a plane and carries on with the rest.
        private int Peel(int n, float x, float y, float z, float d, List<Point> kept)
        {
            if (n < 3) return 0;
            int off = Clip(work, n, part, -x, -y, -z, -d);
            Fan(part, off, kept);
            int left = Clip(work, n, inside, x, y, z, d);
            Array.Copy(inside, work, left);
            return left;
        }

        internal static int Clip(Point[] from, int n, Point[] to, float x, float y, float z, float d)
        {
            int count = 0;
            if (n < 3) return 0;
            Point last = from[n - 1];
            float was = x * last.X + y * last.Y + z * last.Z + d;
            for (int i = 0; i < n; i++)
            {
                Point next = from[i];
                float now = x * next.X + y * next.Y + z * next.Z + d;
                if (was > 0f != now > 0f && was != now) to[count++] = Point.Mix(last, next, was / (was - now));
                if (now > 0f) to[count++] = next;
                last = next;
                was = now;
            }
            return count;
        }

        internal static void Fan(Point[] polygon, int n, List<Point> to)
        {
            for (int i = 2; i < n; i++)
            {
                Point a = polygon[0], b = polygon[i - 1], c = polygon[i];
                float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                if (nx * nx + ny * ny + nz * nz < 1e-14f) continue;
                to.Add(a);
                to.Add(b);
                to.Add(c);
            }
        }
    }
}
