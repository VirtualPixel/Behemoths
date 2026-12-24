using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The inside of the hole and the burn around it. Glows when it's fresh, then cools down to
    /// soot and stops doing anything.
    /// </summary>
    internal sealed class HoleEdge : MonoBehaviour
    {
        private const float Hot = 1.5f;
        private const float Cooling = 14f;

        private static Texture2D? sootRamp, glowRamp;
        private static Material? soot;

        private readonly List<Object> made = new();
        private Material glow = null!;
        private Light lamp = null!;
        private float born;
        private readonly bool[] bare = new bool[HoleShape.Corners];

        public WallHole Hole { get; private set; } = null!;
        public Transform? Sill;

        public static HoleEdge Build(WallHole hole, HoleShape shape, HoleCut cut, Material? wall, Transform parent)
        {
            var edge = new GameObject("Behemoth hole").AddComponent<HoleEdge>();
            edge.transform.SetParent(parent, false);
            edge.transform.SetPositionAndRotation(hole.Position, hole.Rotation);
            edge.born = Time.time;
            edge.Hole = hole;
            edge.Dress(hole, shape, cut, wall);
            return edge;
        }

        private void Dress(WallHole hole, HoleShape shape, HoleCut cut, Material? wall)
        {
            if (soot == null) soot = new Material(Shader.Find("Sprites/Default")) { mainTexture = sootRamp, color = new Color(0.015f, 0.012f, 0.01f, 1f), renderQueue = 2998, hideFlags = HideFlags.HideAndDontSave };
            Shader? additive = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Particles/Additive") ?? Shader.Find("Mobile/Particles/Additive");
            glow = new Material(additive != null ? additive : Shader.Find("Sprites/Default")) { mainTexture = glowRamp, renderQueue = 2999, hideFlags = HideFlags.HideAndDontSave };
            made.Add(glow);

            Mesh burn = NewMesh("burn");
            burn.SetVertices(cut.Burned);
            burn.SetUVs(0, cut.BurnedUv);
            var order = new int[cut.Burned.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            burn.SetTriangles(order, 0);
            Part("soot", burn, soot);
            Part("glow", burn, glow);

            Settle(hole, shape);
            Part("inside", Tube(shape, 0f, false), Charred(wall));
            Part("inside glow", Tube(shape, 0.006f, true), glow);

            lamp = new GameObject("light").AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.localPosition = new Vector3(0f, shape.MiddleY, hole.Depth / 2f);
            lamp.type = LightType.Point;
            lamp.range = Mathf.Clamp(hole.Width * 1.8f, 1.5f, 4.5f);
            lamp.color = new Color(1f, 0.38f, 0.08f);
            Cool(0f);
        }

        // Corners where nothing was cut take after the ones next to them.
        private void Settle(WallHole hole, HoleShape shape)
        {
            // Beside the wall there is nothing to line, and a strip out there would hang in the air.
            for (int i = 0; i < HoleShape.Corners; i++) bare[i] = shape.Near[i] > shape.Far[i] && shape.OutlineY[i] > 0.02f;
            const float most = 0.08f;
            float near = 0f, far = hole.Depth;
            for (int lap = 0; lap < 2; lap++)
                for (int i = 0; i < HoleShape.Corners; i++)
                {
                    if (shape.Near[i] > shape.Far[i])
                    {
                        if (lap == 0) continue;
                        shape.Near[i] = near;
                        shape.Far[i] = far;
                    }
                    shape.Near[i] = Mathf.Clamp(shape.Near[i], -most, hole.Depth);
                    shape.Far[i] = Mathf.Clamp(shape.Far[i], Mathf.Max(shape.Near[i], hole.Depth - most), hole.Depth + most);
                    near = shape.Near[i];
                    far = shape.Far[i];
                }
        }

        private Mesh Tube(HoleShape shape, float lift, bool glowing)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var order = new List<int>();
            float around = 0f;
            for (int i = 0; i <= HoleShape.Corners; i++)
            {
                int k = i % HoleShape.Corners, last = (i + HoleShape.Corners - 1) % HoleShape.Corners;
                float x = shape.OutlineX[k], y = shape.OutlineY[k];
                if (i > 0) around += Mathf.Sqrt((x - shape.OutlineX[last]) * (x - shape.OutlineX[last]) + (y - shape.OutlineY[last]) * (y - shape.OutlineY[last]));
                Vector2 inward = new Vector2(-x, shape.MiddleY - y).normalized * lift;
                // A hair over the floor, or the two would flicker. In a long one the dirt on the floor would show too.
                y = shape.OnFloor ? Mathf.Max(y + inward.y, (shape.Back - shape.Front > 1.2f ? 0.03f : 0.006f) + lift) : y + inward.y;
                float near = shape.Near[k], far = shape.Far[k];
                for (int side = 0; side < 2; side++)
                {
                    float z = side == 0 ? near : far;
                    vertices.Add(new Vector3(x + inward.x, y, z));
                    uvs.Add(glowing ? new Vector2(0.03f, i / (float)HoleShape.Corners) : new Vector2(around, z));
                }
                if (i == 0 || (bare[k] && bare[last])) continue;
                int v = vertices.Count - 4;
                order.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
            }
            // Facing in, whichever way round that came out.
            Vector3 normal = Vector3.Cross(vertices[1] - vertices[0], vertices[2] - vertices[0]);
            if (Vector3.Dot(normal, new Vector3(-vertices[0].x, shape.MiddleY - vertices[0].y, 0f)) < 0f) order.Reverse();
            if (shape.OnFloor && !glowing)
            {
                Step(shape, true, vertices, uvs, order);
                Step(shape, false, vertices, uvs, order);
            }
            Mesh mesh = NewMesh("inside");
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(order, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            return mesh;
        }

        // The front of the doorstep. The floor can be a bit lower than the hole, and you'd look in under it.
        private static void Step(HoleShape shape, bool front, List<Vector3> vertices, List<Vector2> uvs, List<int> order)
        {
            const float down = 0.15f;
            float left = 0f, right = 0f, z = front ? float.MaxValue : float.MinValue;
            for (int i = 0; i < HoleShape.Corners; i++)
            {
                if (shape.OutlineY[i] > 0.02f) continue;
                left = Mathf.Min(left, shape.OutlineX[i]);
                right = Mathf.Max(right, shape.OutlineX[i]);
                z = front ? Mathf.Min(z, shape.Near[i]) : Mathf.Max(z, shape.Far[i]);
            }
            if (right - left < 0.01f) return;
            // Behind the wall's own face, where that still goes down to the floor.
            z += front ? 0.01f : -0.01f;
            float top = shape.Back - shape.Front > 1.2f ? 0.03f : 0.006f;
            int v = vertices.Count;
            foreach ((float x, float y) in new[] { (left, top), (right, top), (right, -down), (left, -down) })
            {
                vertices.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(x, y));
            }
            order.AddRange(front ? new[] { v, v + 1, v + 2, v, v + 2, v + 3 } : new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
        }

        private Material Charred(Material? wall)
        {
            Material material = wall != null && wall.shader.name == "Standard" ? new Material(wall) : new Material(Shader.Find("Standard"));
            material.hideFlags = HideFlags.HideAndDontSave;
            material.color = new Color(0.16f, 0.13f, 0.11f);
            material.mainTextureScale = Vector2.one;
            material.SetFloat("_Glossiness", 0.1f);
            material.SetFloat("_Metallic", 0f);
            made.Add(material);
            return material;
        }

        private Mesh NewMesh(string label)
        {
            var mesh = new Mesh { name = "Behemoth hole " + label, hideFlags = HideFlags.HideAndDontSave };
            made.Add(mesh);
            return mesh;
        }

        private void Part(string label, Mesh mesh, Material material)
        {
            var part = new GameObject(label);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var look = part.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // Full at the edge, gone at the end, with streaks so it doesn't look airbrushed.
        private const int along = 64, around = 128;

        /// <summary>Draws the two ramps, the first time only and not on the main thread.</summary>
        public static IEnumerator Ready()
        {
            if (glowRamp != null) yield break;
            Task<Color32[]> dark = Task.Run(() => Ramp(1.5f, 0.9f)), hot = Task.Run(() => Ramp(5f, 1f));
            while (!dark.IsCompleted || !hot.IsCompleted) yield return null;
            sootRamp = Picture(dark.Result);
            yield return null;
            glowRamp = Picture(hot.Result);
            yield return null;
        }

        private static Texture2D Picture(Color32[] pixels)
        {
            var ramp = new Texture2D(along, around, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            ramp.wrapModeU = TextureWrapMode.Clamp;
            ramp.wrapModeV = TextureWrapMode.Repeat;
            ramp.SetPixels32(pixels);
            ramp.Apply(false, true);
            return ramp;
        }

        private static Color32[] Ramp(float falloff, float full)
        {
            var pixels = new Color32[along * around];
            for (int y = 0; y < around; y++)
            {
                // Around a circle in the noise, so the last row meets the first.
                float angle = y * Mathf.PI * 2f / around;
                float streak = Mathf.PerlinNoise(8f + Mathf.Cos(angle) * 6f, 8f + Mathf.Sin(angle) * 6f) * 0.6f + Mathf.PerlinNoise(40f + Mathf.Cos(angle) * 20f, 40f + Mathf.Sin(angle) * 20f) * 0.4f;
                for (int x = 0; x < along; x++)
                {
                    float t = Mathf.Clamp01(x / (along - 1f) / Mathf.Lerp(0.05f, 1.25f, Mathf.InverseLerp(0.25f, 0.72f, streak)));
                    pixels[y * along + x] = new Color(1f, 1f, 1f, Mathf.Pow(1f - t, falloff) * full);
                }
            }
            return pixels;
        }

        private void Update()
        {
            float age = Time.time - born;
            Cool(age);
            if (age < Hot + Cooling) return;
            lamp.enabled = false;
            foreach (MeshRenderer part in GetComponentsInChildren<MeshRenderer>())
                if (part.sharedMaterial == glow) part.enabled = false;
            enabled = false;
        }

        private void Cool(float age)
        {
            float heat = 1f - Mathf.Clamp01((age - Hot) / Cooling);
            heat *= heat;
            // Yellow, orange, dull red, out. The blue goes first.
            float flicker = 0.93f + 0.07f * Mathf.PerlinNoise(age * 6f, 0f);
            var color = new Color(heat * flicker, 0.42f * Mathf.Pow(heat, 1.8f) * flicker, 0.1f * heat * heat * heat, Mathf.Clamp01(heat * 1.2f));
            if (glow.HasProperty("_TintColor")) glow.SetColor("_TintColor", color);
            else glow.color = color;
            lamp.intensity = 2.6f * heat * flicker;
        }

        private void OnDestroy()
        {
            foreach (Object thing in made) Destroy(thing);
            if (Sill != null) Destroy(Sill.gameObject);
        }
    }
}
