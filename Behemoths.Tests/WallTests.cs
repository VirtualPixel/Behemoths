using System;
using System.Collections.Generic;
using System.Linq;
using Behemoths.Services.Shop;
using Xunit;
using Point = Behemoths.Services.Shop.HoleShape.Point;

namespace Behemoths.Tests
{
    public class WallTests
    {
        private static readonly Point[] Wall =
        {
            new(-3, -1, 0, 1), new(-3, 4, 0, 0, 1), new(3, 4, 0, 0, 0, 1),
            new(-3, -1, 0, 1), new(3, 4, 0, 0, 1), new(3, -1, 0, 0, 0, 1),
        };

        private static List<Point> Cut(HoleShape shape, Point[] wall, List<Point>? burned = null)
        {
            var kept = new List<Point>();
            for (int i = 0; i < wall.Length; i += 3) shape.Cut(wall[i], wall[i + 1], wall[i + 2], kept, burned ?? new List<Point>());
            return kept;
        }

        private static float Area(IReadOnlyList<Point> t)
        {
            float sum = 0f;
            for (int i = 0; i < t.Count; i += 3) sum += Signed(t[i], t[i + 1], t[i + 2]);
            return sum;
        }

        private static float Signed(Point a, Point b, Point c) => ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2f;

        private static float Outline(HoleShape s)
        {
            float sum = 0f;
            for (int i = 0; i < HoleShape.Corners; i++)
            {
                int j = (i + 1) % HoleShape.Corners;
                sum += (s.OutlineX[i] * s.OutlineY[j] - s.OutlineX[j] * s.OutlineY[i]) / 2f;
            }
            return sum;
        }

        private static bool Covers(IReadOnlyList<Point> t, float x, float y)
        {
            var p = new Point(x, y, 0);
            for (int i = 0; i < t.Count; i += 3)
            {
                float a = Signed(t[i], t[i + 1], p), b = Signed(t[i + 1], t[i + 2], p), c = Signed(t[i + 2], t[i], p);
                if ((a <= 0 && b <= 0 && c <= 0) || (a >= 0 && b >= 0 && c >= 0)) return true;
            }
            return false;
        }

        [Theory]
        [InlineData(1.7f, 2f, true)]
        [InlineData(2.7f, 2.6f, true)]
        [InlineData(0.24f, 0.24f, false)]
        [InlineData(1.6f, 1.6f, false)]
        public void TheWallLosesExactlyTheHole(float width, float height, bool onFloor)
        {
            for (int seed = 0; seed < 25; seed++)
            {
                var shape = new HoleShape(width, height, -0.3f, 0.5f, seed, onFloor);
                List<Point> kept = Cut(shape, Wall);
                Assert.InRange(-Area(kept), 30f - Outline(shape) - 0.01f, 30f - Outline(shape) + 0.01f);
                Assert.False(Covers(kept, 0f, height / 2f));
                Assert.True(Covers(kept, width * 0.75f, height * 0.53f));
                Assert.All(kept, p => Assert.InRange(p.A + p.B + p.C, 0.999f, 1.001f));
            }
        }

        [Fact]
        public void TheHoleIsNeverSmallerThanAskedAndStaysOnTheFloor()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var shape = new HoleShape(2.2f, 2.3f, -0.3f, 0.5f, seed);
                Assert.True(shape.OutlineX.Max() >= 1.09f && shape.OutlineX.Min() <= -1.09f && shape.OutlineY.Max() >= 2.29f);
                Assert.Equal(0f, shape.OutlineY.Min());
                Assert.True(shape.OutlineX.Max() < 1.1f * 1.2f && shape.OutlineY.Max() < 2.3f * 1.2f);
            }
        }

        [Fact]
        public void ADoorIsAsWideAtYourFeetAsAtYourHips()
        {
            foreach ((float width, float height) in new[] { (0.7f, 0.95f), (1f, 1f), (1.7f, 2f), (2.7f, 2.6f) })
                for (int seed = 0; seed < 50; seed++)
                {
                    var shape = new HoleShape(width, height, -0.3f, 0.5f, seed);
                    foreach (float y in new[] { 0.05f, height * 0.4f })
                    {
                        Assert.InRange(shape.WidthAt(y), width * 0.8f, width * 1.2f);
                        Assert.True(shape.Inside(width * 0.38f, y) && shape.Inside(-width * 0.38f, y));
                    }
                    Assert.Equal(0f, shape.WidthAt(height * 1.3f));
                    Assert.True(shape.WidthAt(height * 0.97f) < shape.WidthAt(height * 0.4f));
                    Assert.False(shape.Inside(width * 0.7f, height * 0.4f));
                }
        }

        [Fact]
        public void WallsFurtherAwayAreLeftAlone()
        {
            var shape = new HoleShape(2f, 2f, -0.3f, 0.5f, 1);
            Point[] far = Wall.Select(p => new Point(p.X, p.Y, 2f, p.A, p.B, p.C)).ToArray();
            Assert.False(shape.Touches(far[0], far[1], far[2]));
            // One that runs from in front of the hole to behind it only loses the middle.
            Point[] floor = { new(-0.5f, 1, -5), new(-0.5f, 1, 5), new(0.5f, 1, 5) };
            Assert.All(Cut(shape, floor), p => Assert.True(p.Z <= -0.299f || p.Z >= 0.499f));
        }

        [Fact]
        public void TheEdgeRemembersBothFaces()
        {
            var shape = new HoleShape(2f, 2f, -0.3f, 0.5f, 3);
            Cut(shape, Wall);
            Cut(shape, Wall.Select(p => new Point(p.X, p.Y, 0.2f, p.A, p.B, p.C)).ToArray());
            for (int i = 0; i < HoleShape.Corners; i++)
            {
                if (shape.OutlineY[i] <= 0f) continue;
                Assert.Equal(0f, shape.Near[i], 3);
                Assert.Equal(0.2f, shape.Far[i], 3);
            }
        }

        [Theory]
        [InlineData(2.2f, 2.3f, true)]
        [InlineData(0.5f, 0.5f, false)]
        public void BoxesFillTheWallAndNothingElse(float width, float height, bool onFloor)
        {
            var shape = new HoleShape(width, height, -0.3f, 0.5f, 5, onFloor);
            var wall = new HoleShape.Box { X0 = -3, Y0 = -1, Z0 = 0, X1 = 3, Y1 = 4, Z1 = 0.2f };
            var pieces = new List<HoleShape.Box>();
            shape.Around(wall, pieces);
            Assert.InRange(pieces.Count, 4, 14);
            Assert.All(pieces, p => Assert.True(p.X0 >= wall.X0 && p.X1 <= wall.X1 && p.Y0 >= wall.Y0 && p.Y1 <= wall.Y1 && p.X1 > p.X0 && p.Y1 > p.Y0));
            // Nothing solid sticks into what you see as open, and the rest of the wall is still there.
            for (int i = 0; i < HoleShape.Corners; i++)
            {
                float x = shape.OutlineX[i] * 0.97f, y = shape.MiddleY + (shape.OutlineY[i] - shape.MiddleY) * 0.97f;
                Assert.DoesNotContain(pieces, p => x > p.X0 && x < p.X1 && y > p.Y0 && y < p.Y1);
            }
            foreach ((float x, float y) in new[] { (-2.5f, 1f), (2.5f, 1f), (0f, 3.5f), (0f, -0.5f) })
                Assert.Contains(pieces, p => x > p.X0 && x < p.X1 && y > p.Y0 && y < p.Y1);
        }

        [Fact]
        public void ABoxTheHoleMissesStaysWhole()
        {
            var shape = new HoleShape(2f, 2f, -0.3f, 0.5f, 5);
            var pieces = new List<HoleShape.Box>();
            shape.Around(new HoleShape.Box { X0 = 2, Y0 = 0, Z0 = 0, X1 = 3, Y1 = 4, Z1 = 0.2f }, pieces);
            Assert.Single(pieces);
        }

        [Fact]
        public void ADentKeepsTheFloorClosedAndFlatAroundIt()
        {
            var dent = new DentShape(0.6f, 0.6f, 0.1f, true, 9);
            var flat = new List<Point>();
            var bent = new List<Point>();
            for (int i = 0; i < Wall.Length; i += 3)
            {
                Point[] t = Wall.Skip(i).Take(3).Select(p => new Point(p.X, p.Y - 2f, 0f, p.A, p.B, p.C)).ToArray();
                Assert.True(dent.Touches(t[0], t[1], t[2]));
                dent.Slice(t[0], t[1], t[2], flat, bent);
            }
            Assert.InRange(-Area(flat) - Area(bent), 29.98f, 30.02f);
            int first = 0, second = 0;
            for (int i = 0; i < bent.Count; i += 3)
                if (dent.Bare(bent[i], bent[i + 1], bent[i + 2])) first++;
            for (int i = 0; i < bent.Count; i += 3)
                if (dent.Bare(bent[i], bent[i + 1], bent[i + 2])) second++;
            Assert.Equal(bent.Count / 3, first);
            Assert.InRange(second, 0, first / 10);
            Assert.InRange(dent.Push(0f, 0f), 0.099f, 0.101f);
            float edge = 0.6f * DentShape.Rim;
            for (float at = -edge; at <= edge; at += 0.02f)
                foreach (float push in new[] { dent.Push(at, edge), dent.Push(edge, at), dent.Push(at, -edge), dent.Push(-edge, at) })
                    Assert.InRange(push, -0.0001f, 0.0001f);
        }
    }
}
