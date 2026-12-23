using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The parts of this level you can see and nobody can carry off, looked up once per room, and
    /// the meshes that came back from the graphics card.
    /// </summary>
    internal sealed class LevelPieces
    {
        private const double Budget = 1.0;

        private sealed class Room
        {
            public readonly List<MeshFilter> Filters = new();
            public readonly List<Bounds> Bounds = new();
        }

        private readonly Dictionary<Transform, Room> rooms = new();
        private readonly Dictionary<Mesh, LevelMesh.Copy> copies = new();
        private readonly HashSet<Mesh> own = new();
        private readonly Stopwatch clock = new();

        public double Worst { get; private set; }

        public LevelMesh.Copy Copy(Mesh mesh) => copies[mesh];

        /// <summary>One we made. Whoever changes it next starts from this one.</summary>
        public Mesh Own(Mesh mesh)
        {
            own.Add(mesh);
            copies[mesh] = new LevelMesh.Copy { Mesh = mesh };
            return mesh;
        }

        public void Throw(Mesh mesh)
        {
            if (!own.Remove(mesh)) return;
            copies.Remove(mesh);
            Object.Destroy(mesh);
        }

        private bool Enough()
        {
            double spent = clock.Elapsed.TotalMilliseconds;
            Worst = System.Math.Max(Worst, spent);
            return spent > Budget;
        }

        /// <summary>Everything that touches the box, with its mesh on the way. Takes a few frames the first time.</summary>
        public IEnumerator Near(Vector3 around, Bounds box, List<MeshFilter> into)
        {
            Transform level = LevelGenerator.Instance.LevelParent.transform;
            clock.Restart();
            for (int i = 0; i < level.childCount; i++)
            {
                Transform part = level.GetChild(i);
                // A module is 15 wide, the big ones 30.
                Vector3 off = part.position - around;
                if (off.x * off.x + off.z * off.z > 32f * 32f) continue;
                if (!rooms.TryGetValue(part, out Room room))
                {
                    rooms[part] = room = new Room();
                    MeshRenderer[] looks = part.GetComponentsInChildren<MeshRenderer>();
                    foreach (MeshRenderer look in looks)
                    {
                        if (Enough())
                        {
                            yield return null;
                            clock.Restart();
                        }
                        if (look == null || !Fixed(look) || !look.TryGetComponent(out MeshFilter filter)) continue;
                        room.Filters.Add(filter);
                        room.Bounds.Add(look.bounds);
                    }
                }
                for (int k = 0; k < room.Filters.Count; k++)
                {
                    if (!room.Bounds[k].Intersects(box)) continue;
                    MeshFilter filter = room.Filters[k];
                    if (filter == null || filter.sharedMesh == null || !filter.TryGetComponent(out MeshRenderer look) || !look.enabled || !filter.gameObject.activeInHierarchy) continue;
                    into.Add(filter);
                    Mesh mesh = filter.sharedMesh;
                    if (!copies.ContainsKey(mesh)) WallHoles.Here()!.StartCoroutine(LevelMesh.Fetch(mesh, copies[mesh] = new LevelMesh.Copy()));
                }
                if (!Enough()) continue;
                yield return null;
                clock.Restart();
            }
            Enough();
        }

        private static bool Fixed(MeshRenderer look) =>
            look.GetComponentInParent<Rigidbody>() == null && look.GetComponentInParent<EnemyParent>() == null && look.GetComponentInParent<PhysGrabObject>() == null && look.GetComponentInParent<HoleEdge>() == null && look.name != "Behemoth dent";

        public void Drop()
        {
            foreach (KeyValuePair<Mesh, LevelMesh.Copy> pair in copies)
                if (pair.Value.Mesh != null && pair.Value.Mesh != pair.Key) Object.Destroy(pair.Value.Mesh);
            foreach (Mesh mesh in own) Object.Destroy(mesh);
        }
    }
}
