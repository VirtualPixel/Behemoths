using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal enum DentKind { Step, Crater, Shot }

    /// <summary>
    /// Dents in the floors and walls of this level. Only the look: what you stand on stays flat.
    /// Every machine makes its own from what it sees, so nothing is sent.
    /// </summary>
    internal sealed class Dents
    {
        private const int MostSteps = 40;
        private const int MostCraters = 16;
        private const int MostShots = 24;

        private sealed class Dent
        {
            public DentShape Shape = null!;
            public Vector3 Position;
            public Quaternion Rotation;
            public GameObject? Marks;
            public Mesh? Mesh;
            public readonly List<Surface> On = new();

            // Dark in the bottom, kept in the dent's space.
            public readonly List<Vector3> Shade = new();
            public readonly List<Vector2> ShadeUv = new();
            public float Face;

            public Matrix4x4 ToWorld => Matrix4x4.TRS(Position, Rotation, Vector3.one);
        }

        private sealed class Surface
        {
            public MeshFilter Filter = null!;
            public Mesh Source = null!;
            public Mesh? Made;
            public readonly List<Dent> Dents = new();
        }

        private static Material? shade, burn;

        private readonly LevelPieces pieces;
        private readonly Transform level;
        private readonly List<Dent> steps = new(), craters = new(), shots = new();
        private readonly Dictionary<MeshFilter, Surface> surfaces = new();

        public int Count => steps.Count + craters.Count + shots.Count;

        public Dents(LevelPieces pieces, Transform level)
        {
            this.pieces = pieces;
            this.level = level;
        }

        public IEnumerator Make(DentShape shape, Vector3 at, Vector3 into, Vector3 up, DentKind what, int seed)
        {
            List<Dent> kind = what == DentKind.Crater ? craters : what == DentKind.Shot ? shots : steps;
            // Two feet in the same spot is one footprint.
            foreach (Dent other in kind)
                if (Vector3.Distance(other.Position, at) < Mathf.Min(shape.RadiusX, shape.RadiusY) * 0.8f) yield break;

            var dent = new Dent { Shape = shape, Position = at, Rotation = Quaternion.LookRotation(into, up) };
            float reach = Mathf.Max(shape.RadiusX, shape.RadiusY) * DentShape.Rim;
            var filters = new List<MeshFilter>();
            yield return pieces.Near(at, new Bounds(at, new Vector3(Mathf.Abs(into.x) > 0.5f ? 0.1f : reach * 2f, Mathf.Abs(into.y) > 0.5f ? 0.1f : reach * 2f, Mathf.Abs(into.z) > 0.5f ? 0.1f : reach * 2f)), filters);
            var changed = new List<Surface>();
            foreach (MeshFilter filter in filters)
            {
                while (filter != null && !pieces.Copy(filter.sharedMesh).Done) yield return null;
                if (filter == null || pieces.Copy(filter.sharedMesh).Mesh is not { } source) continue;
                if (!surfaces.TryGetValue(filter, out Surface surface)) surfaces[filter] = surface = new Surface { Filter = filter };
                if (surface.Made == null || filter.sharedMesh != surface.Made)
                {
                    // New to us, or a hole was cut in it since. Then what's there is what we start from.
                    surface.Source = source;
                    surface.Made = null;
                    foreach (Dent old in surface.Dents) old.On.Remove(surface);
                    surface.Dents.Clear();
                }
                surface.Dents.Add(dent);
                dent.On.Add(surface);
                changed.Add(surface);
            }

            kind.Add(dent);
            Dent? oldest = null;
            if (kind.Count > (what == DentKind.Crater ? MostCraters : what == DentKind.Shot ? MostShots : MostSteps))
            {
                oldest = kind[0];
                kind.RemoveAt(0);
                foreach (Surface surface in oldest.On)
                {
                    surface.Dents.Remove(oldest);
                    // A hole was cut in it since. Going back to before the dent would close it again.
                    if (surface.Filter == null || surface.Filter.sharedMesh != surface.Made) continue;
                    if (!changed.Contains(surface)) changed.Add(surface);
                }
            }
            foreach (Surface surface in changed) yield return Rebuild(surface, dent);
            if (oldest != null) Forget(oldest);
            yield return null;
            if (dent.Shade.Count > 0) Mark(dent, what, seed);
        }

        private IEnumerator Rebuild(Surface surface, Dent fresh)
        {
            yield return null;
            if (surface.Filter == null) yield break;
            Mesh? made = null;
            var mesh = new LevelMesh();
            if (surface.Dents.Count > 0 && mesh.Read(surface.Source))
            {
                Matrix4x4 local = surface.Filter.transform.localToWorldMatrix;
                Dent[] dents = surface.Dents.ToArray();
                Task<bool> work = Task.Run(() =>
                {
                    bool hit = false;
                    foreach (Dent dent in dents) hit |= Press(mesh, dent, dent.ToWorld.inverse * local, dent == fresh);
                    return hit;
                });
                while (!work.IsCompleted) yield return null;
                if (surface.Filter == null) yield break;
                if (work.Result) made = pieces.Own(mesh.Write(" (dents)"));
                else Leave(surface);
            }
            Mesh? old = surface.Made;
            surface.Made = made;
            surface.Filter.sharedMesh = made != null ? made : surface.Source;
            if (made == null) surfaces.Remove(surface.Filter);
            if (old != null) pieces.Throw(old);
        }

        private static void Leave(Surface surface)
        {
            foreach (Dent dent in surface.Dents) dent.On.Remove(surface);
            surface.Dents.Clear();
        }

        // Not on the main thread, so nothing of Unity's but its math.
        private static bool Press(LevelMesh mesh, Dent dent, Matrix4x4 toDent, bool fresh)
        {
            DentShape shape = dent.Shape;
            Matrix4x4 back = toDent.inverse, turned = toDent.transpose, turnedBack = back.transpose;
            var flat = new List<HoleShape.Point>();
            var bent = new List<HoleShape.Point>();
            bool touched = false;
            for (int sub = 0; sub < mesh.Submeshes.Count; sub++)
            {
                List<int> triangles = mesh.Submeshes[sub];
                var after = new List<int>(triangles.Count);
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    HoleShape.Point p = mesh.Point(toDent, a, 1f, 0f, 0f), q = mesh.Point(toDent, b, 0f, 1f, 0f), r = mesh.Point(toDent, c, 0f, 0f, 1f);
                    if (!shape.Touches(p, q, r))
                    {
                        after.Add(a);
                        after.Add(b);
                        after.Add(c);
                        continue;
                    }
                    touched = true;
                    flat.Clear();
                    bent.Clear();
                    shape.Slice(p, q, r, flat, bent);
                    foreach (HoleShape.Point point in flat) after.Add(mesh.Blend(a, b, c, point));
                    bool bare = false;
                    for (int k = 0; k < bent.Count; k++)
                    {
                        if (fresh && k % 3 == 0) bare = shape.Bare(bent[k], bent[k + 1], bent[k + 2]);
                        HoleShape.Point point = bent[k];
                        int corner = mesh.Blend(a, b, c, point);
                        after.Add(corner);
                        if (fresh && k == 0) dent.Face = point.Z;
                        float push = shape.Push(point.X, point.Y);
                        mesh.Positions[corner] = back.MultiplyPoint3x4(new Vector3(point.X, point.Y, point.Z + push));
                        if (mesh.Normals.Count > 0)
                        {
                            shape.Slope(point.X, point.Y, out float dx, out float dy);
                            Vector3 normal = turnedBack.MultiplyVector(mesh.Normals[corner]).normalized;
                            // The surface is z = push(x, y) and looks towards -z.
                            normal = new Vector3(normal.x + dx, normal.y + dy, normal.z).normalized;
                            mesh.Normals[corner] = turned.MultiplyVector(normal).normalized;
                        }
                        if (!bare) continue;
                        dent.Shade.Add(new Vector3(point.X, point.Y, point.Z + push - 0.012f));
                        dent.ShadeUv.Add(new Vector2(Mathf.Max(0.1f, shape.Out(point.X, point.Y)), Mathf.Atan2(point.Y, point.X) / (Mathf.PI * 2f) + 0.5f));
                    }
                }
                mesh.Submeshes[sub] = after;
            }
            return touched;
        }

        /// <summary>Takes the marks off a piece of wall that isn't there any more.</summary>
        public void Gone(WallHole hole)
        {
            Matrix4x4 toHole = hole.ToWorld.inverse;
            foreach (List<Dent> kind in new[] { steps, craters, shots })
                foreach (Dent dent in kind)
                {
                    if (dent.Marks == null) continue;
                    Vector3 at = toHole.MultiplyPoint3x4(dent.Position);
                    float more = dent.Shape.RadiusX * 0.7f;
                    bool floor = Mathf.Abs((dent.Rotation * Vector3.forward).y) > 0.5f;
                    if (!floor && at.z > -0.3f && at.z < hole.Depth + 0.3f && Mathf.Abs(at.x) < hole.Width / 2f + more && at.y > -more && at.y < hole.Height + more) dent.Marks.SetActive(false);
                }
        }

        private void Mark(Dent dent, DentKind what, int seed)
        {
            bool crater = what != DentKind.Step;
            if (shade == null)
                shade = new Material(Shader.Find("Sprites/Default")) { mainTexture = Shadow(false), renderQueue = 2997, hideFlags = HideFlags.HideAndDontSave };
            var random = new System.Random(seed);
            var points = new List<Vector3>(dent.Shade);
            var uvs = new List<Vector2>(dent.ShadeUv);
            var order = new List<int>();
            for (int i = 0; i < points.Count; i++) order.Add(i);
            if (what == DentKind.Shot)
            {
                if (burn == null) burn = new Material(shade) { mainTexture = Shadow(true), hideFlags = HideFlags.HideAndDontSave };
            }
            int cracks = what == DentKind.Shot ? random.Next(3, 6) : crater ? random.Next(7, 11) : random.Next(0, 3);
            for (int i = 0; i < cracks; i++) Crack(dent, crater, (i + (float)random.NextDouble() * 0.7f) / cracks * Mathf.PI * 2f, random, points, uvs, order);

            dent.Mesh = new Mesh { name = "Behemoth dent", hideFlags = HideFlags.HideAndDontSave };
            dent.Mesh.SetVertices(points);
            dent.Mesh.SetUVs(0, uvs);
            dent.Mesh.SetTriangles(order, 0);
            dent.Marks = new GameObject("Behemoth dent");
            dent.Marks.transform.SetParent(level, false);
            dent.Marks.transform.SetPositionAndRotation(dent.Position, dent.Rotation);
            dent.Marks.AddComponent<MeshFilter>().sharedMesh = dent.Mesh;
            var look = dent.Marks.AddComponent<MeshRenderer>();
            look.sharedMaterial = what == DentKind.Shot ? burn : shade;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dent.Shade.Clear();
            dent.ShadeUv.Clear();
        }

        // Zigzags outward from inside the dent, thinner as it goes. Stops where the floor does.
        private static void Crack(Dent dent, bool crater, float angle, System.Random random, List<Vector3> points, List<Vector2> uvs, List<int> order)
        {
            DentShape shape = dent.Shape;
            const int joints = 6;
            float from = crater ? 0.1f + 0.3f * (float)random.NextDouble() : 0.85f, to = (crater ? 1.3f : 1.15f) + 0.7f * (float)random.NextDouble();
            float thick = shape.RadiusX * (crater ? 0.035f : 0.05f);
            Matrix4x4 world = dent.ToWorld;
            Vector3 into = dent.Rotation * Vector3.forward;
            int first = points.Count;
            for (int i = 0; i <= joints; i++)
            {
                float t = i / (float)joints, r = Mathf.Lerp(from, to, t);
                angle += ((float)random.NextDouble() - 0.5f) * 0.3f;
                var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var at = new Vector2(along.x * shape.RadiusX * r, along.y * shape.RadiusY * r);
                Vector3 there = world.MultiplyPoint3x4(new Vector3(at.x, at.y, 0f));
                if (!Physics.Raycast(there - into * 0.15f, into, 0.25f, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore)) break;
                Vector2 side = new Vector2(-along.y, along.x) * (thick * Mathf.Min(1f - t, 0.15f + t * 3f));
                foreach (Vector2 p in new[] { at - side, at + side })
                {
                    points.Add(new Vector3(p.x, p.y, dent.Face + shape.Push(p.x, p.y) - 0.014f));
                    // The black end of the ramp.
                    uvs.Add(new Vector2(-1f, 0.5f));
                }
                int v = points.Count - 1 - first;
                if (v < 3) continue;
                int k = points.Count;
                order.AddRange(new[] { k - 4, k - 3, k - 2, k - 2, k - 3, k - 1 });
            }
        }

        // Black for the cracks, then the shade inside, darkest under the edge.
        private static Texture2D Shadow(bool burned)
        {
            const int along = 32;
            var ramp = new Texture2D(along, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < along; x++)
            {
                float t = x / (along - 1f);
                // Burned is the other way round, black in the middle.
                float dark = burned ? 0.95f * Mathf.Pow(1f - t, 1.3f) : x == 0 ? 0.85f : t < 0.8f ? Mathf.Lerp(0.1f, 0.4f, t * t / 0.64f) : 0.4f * Mathf.Clamp01((1f - t) / 0.2f);
                ramp.SetPixel(x, 0, new Color(0.03f, 0.028f, 0.025f, dark));
            }
            ramp.Apply(false, true);
            return ramp;
        }

        private static void Forget(Dent dent)
        {
            if (dent.Marks != null) Object.Destroy(dent.Marks);
            if (dent.Mesh != null) Object.Destroy(dent.Mesh);
        }

        public void Drop()
        {
            foreach (Dent dent in steps) Forget(dent);
            foreach (Dent dent in craters) Forget(dent);
            foreach (Dent dent in shots) Forget(dent);
        }
    }
}
