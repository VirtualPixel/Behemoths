using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// A piece of the level, taken apart so it can be changed. The game keeps its meshes on the
    /// graphics card only, so they have to be fetched back from there first. Reading and writing
    /// is for the main thread, everything in between can happen anywhere.
    /// </summary>
    internal sealed class LevelMesh
    {
        /// <summary>One wall mesh on its way back from the graphics card.</summary>
        internal sealed class Copy
        {
            public Mesh? Mesh;
            public bool Failed;
            public bool Done => Mesh != null || Failed;
        }

        public readonly List<Vector3> Positions = new(), Normals = new();
        public readonly List<List<int>> Submeshes = new();
        private readonly List<Vector4> tangents = new();
        private readonly List<Color> colors = new();
        private readonly List<Vector4>[] uvs = { new(), new(), new(), new() };
        private Bounds bounds;
        private string name = "";

        public static IEnumerator Fetch(Mesh mesh, Copy copy)
        {
            if (mesh.isReadable)
            {
                copy.Mesh = mesh;
                yield break;
            }
            int streams = mesh.vertexBufferCount, waiting = streams + 1;
            var data = new byte[streams + 1][];
            for (int i = 0; i <= streams; i++)
            {
                int slot = i;
                GraphicsBuffer buffer = i < streams ? mesh.GetVertexBuffer(i) : mesh.GetIndexBuffer();
                AsyncGPUReadback.Request(buffer, request =>
                {
                    if (request.hasError) copy.Failed = true;
                    else data[slot] = request.GetData<byte>().ToArray();
                    buffer.Dispose();
                    waiting--;
                });
            }
            while (waiting > 0) yield return null;
            if (copy.Failed || mesh == null) yield break;

            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            var made = new Mesh { name = mesh.name, hideFlags = HideFlags.HideAndDontSave };
            made.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
            for (int i = 0; i < streams; i++) made.SetVertexBufferData(data[i], 0, 0, data[i].Length, i, quiet);
            int size = mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4;
            made.SetIndexBufferParams(data[streams].Length / size, mesh.indexFormat);
            made.SetIndexBufferData(data[streams], 0, 0, data[streams].Length, quiet);
            made.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) made.SetSubMesh(i, mesh.GetSubMesh(i), quiet);
            made.bounds = mesh.bounds;
            copy.Mesh = made;
        }

        /// <summary>False when it isn't made of triangles.</summary>
        public bool Read(Mesh source)
        {
            name = source.name;
            bounds = source.bounds;
            source.GetVertices(Positions);
            source.GetNormals(Normals);
            source.GetTangents(tangents);
            source.GetColors(colors);
            for (int i = 0; i < uvs.Length; i++) source.GetUVs(i, uvs[i]);
            Submeshes.Clear();
            for (int i = 0; i < source.subMeshCount; i++)
            {
                if (source.GetTopology(i) != MeshTopology.Triangles) return false;
                var triangles = new List<int>();
                source.GetTriangles(triangles, i);
                Submeshes.Add(triangles);
            }
            return true;
        }

        public Mesh Write(string suffix)
        {
            var mesh = new Mesh { name = name.EndsWith(suffix) ? name : name + suffix, hideFlags = HideFlags.HideAndDontSave };
            if (Positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Positions);
            if (Normals.Count > 0) mesh.SetNormals(Normals);
            if (tangents.Count > 0) mesh.SetTangents(tangents);
            if (colors.Count > 0) mesh.SetColors(colors);
            for (int i = 0; i < uvs.Length; i++)
                if (uvs[i].Count > 0) mesh.SetUVs(i, uvs[i]);
            mesh.subMeshCount = Submeshes.Count;
            for (int i = 0; i < Submeshes.Count; i++) mesh.SetTriangles(Submeshes[i], i, false);
            mesh.bounds = bounds;
            return mesh;
        }

        public HoleShape.Point Point(in Matrix4x4 to, int i, float a, float b, float c)
        {
            Vector3 p = to.MultiplyPoint3x4(Positions[i]);
            return new HoleShape.Point(p.x, p.y, p.z, a, b, c);
        }

        /// <summary>A new corner somewhere inside the triangle a, b, c.</summary>
        public int Blend(int a, int b, int c, in HoleShape.Point p)
        {
            Positions.Add(Positions[a] * p.A + Positions[b] * p.B + Positions[c] * p.C);
            if (Normals.Count > 0) Normals.Add((Normals[a] * p.A + Normals[b] * p.B + Normals[c] * p.C).normalized);
            if (tangents.Count > 0)
            {
                Vector4 t = tangents[a] * p.A + tangents[b] * p.B + tangents[c] * p.C;
                Vector3 n = new Vector3(t.x, t.y, t.z).normalized;
                tangents.Add(new Vector4(n.x, n.y, n.z, tangents[a].w));
            }
            if (colors.Count > 0) colors.Add(colors[a] * p.A + colors[b] * p.B + colors[c] * p.C);
            foreach (List<Vector4> uv in uvs)
                if (uv.Count > 0) uv.Add(uv[a] * p.A + uv[b] * p.B + uv[c] * p.C);
            return Positions.Count - 1;
        }
    }
}
