using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Behemoths.Configuration;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The holes of this level. Sits on the level itself, so it all goes when the level does.
    /// The host picks a spot and tells the room, and every machine does its own cutting.
    /// </summary>
    internal sealed class WallHoles : MonoBehaviour
    {
        private static WallHoles? instance;
        // Told about it before the level was there.
        private static readonly List<(int Host, int Level, WallHole Hole)> early = new();

        private readonly List<WallHole> holes = new();
        private readonly Queue<IEnumerator> waiting = new();
        private readonly List<NavMeshLinkInstance> links = new();
        private readonly LevelPieces pieces = new();
        private readonly Stopwatch clock = new();
        private readonly Dictionary<string, (int, float)> used = new();
        private readonly List<RaycastHit> candidates = new();
        private Dents? dents;
        private float nextScorch;
        private bool busy;
        private string slowest = "";

        public int DentCount => dents?.Count ?? 0;
        public bool Idle => !busy;
        public IReadOnlyList<WallHole> Holes => holes;

        /// <summary>The slowest single frame of the last cut, in milliseconds.</summary>
        public double Worst { get; private set; }
        public int Finished { get; private set; }

        public static WallHoles? Here()
        {
            if (instance != null) return instance;
            LevelGenerator level = LevelGenerator.Instance;
            if (level == null || !level.Generated || level.LevelParent == null || !SemiFunc.RunIsLevel()) return null;
            return instance = level.LevelParent.AddComponent<WallHoles>();
        }

        /// <summary>Host: something hit this wall. Cuts it if it may.</summary>
        public static bool Hit(HoleOrder order, Vector3 from, Vector3 along, float reach)
        {
            if (!PluginConfig.WallDamage.Value) return false;
            WallHoles? level = Here();
            if (level == null || !HoleSpot.Beam(from, along, reach, out RaycastHit first)) return false;
            bool cut = level.MayCut(order) && level.TryCut(order, first, along);
            if (!cut) level.Scorch(order, first);
            return cut;
        }

        private bool TryCut(HoleOrder order, RaycastHit first, Vector3 along)
        {
            HoleSpot.Walls(first, along, candidates);
            foreach (RaycastHit wall in candidates)
                if (CutOne(order, wall)) return true;
            return false;
        }

        private bool CutOne(HoleOrder order, RaycastHit wall)
        {
            if (order.Widest > 0f && At(wall.point, order.Sizes[0].x) is { } old)
            {
                foreach (Vector2 size in order.Sizes)
                {
                    WallHole? wider = HoleSpot.Widen(old, wall.point, size.x, order.Widest, Random.Range(1, 1 << 20), out string not);
                    if (wider == null)
                    {
                        Plugin.LogVerbose($"[Holes] no wider: {not}");
                        continue;
                    }
                    Send(wider);
                    return true;
                }
                return false;
            }
            WallHole? hole = Fitting(order, wall, out string why);
            if (hole == null || !Apart(hole))
            {
                Plugin.LogVerbose($"[Holes] not this wall: {(hole == null ? why : "too close to another hole")}");
                return false;
            }
            used[order.Who] = (Used(order.Who).Count + 1, Time.time + order.Between);
            Send(hole);
            return true;
        }

        /// <summary>The first size that fits. Bigger ones don't everywhere.</summary>
        public static WallHole? Fitting(HoleOrder order, RaycastHit wall, out string why)
        {
            if (!HoleSpot.Worth(wall, out why)) return null;
            int seed = Random.Range(1, 1 << 20);
            foreach (Vector2 size in order.Sizes)
                if (HoleSpot.Find(wall, size.x, size.y, order.OnFloor, seed, out why) is { } hole) return hole;
            // Low enough to climb into.
            if (order.Rounds.Length > 0 && HoleSpot.Floor(wall.point + wall.normal * 0.45f, out float floor)) wall.point = new Vector3(wall.point.x, Mathf.Min(wall.point.y, floor + 0.25f + order.Rounds[0] / 2f), wall.point.z);
            foreach (float size in order.Rounds)
                if (HoleSpot.Find(wall, size, size, false, seed, out why) is { } hole) return hole;
            return null;
        }

        // Nothing to cut here, but he did hit it.
        private void Scorch(HoleOrder order, RaycastHit wall)
        {
            if (Time.time < nextScorch) return;
            nextScorch = Time.time + 0.4f;
            float size = order.Who == "Clown" ? 0.35f : 0.22f;
            BehemothsNet.SendScorch(BossRoundService.LevelSerial, wall.point, wall.normal, size);
            Scorch(wall.point, wall.normal, size);
        }

        private void Scorch(Vector3 at, Vector3 normal, float size)
        {
            Vector3 up = Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up;
            int seed = Mathf.Abs((int)(at.x * 100f) * 7919 + (int)(at.z * 100f)) % 1000000;
            Dent(new DentShape(size, size, size * 0.12f, true, seed), at, -normal, up, DentKind.Shot, seed);
        }

        /// <summary>From the host. Only a mark, so nobody waits for it.</summary>
        public static void HearScorch(int host, int level, Vector3 at, Vector3 normal, float size)
        {
            if (!PluginConfig.WallDamage.Value || !BossRoundService.IsThisLevel(host, level) || normal.sqrMagnitude < 0.5f) return;
            Here()?.Scorch(at, normal.normalized, Mathf.Clamp(size, 0.1f, 0.5f));
        }

        private (int Count, float Next) Used(string who) => used.TryGetValue(who, out (int, float) spent) ? spent : (0, 0f);

        private bool MayCut(HoleOrder order)
        {
            (int count, float next) = Used(order.Who);
            return count < order.Limit && Time.time >= next;
        }

        private void Send(WallHole hole)
        {
            BehemothsNet.SendHole(BossRoundService.LevelSerial, hole);
            Open(hole);
        }

        /// <summary>From the host. Kept for later when this machine is still loading.</summary>
        public static void Hear(int host, int level, WallHole hole)
        {
            early.Add((host, level, hole));
            if (Here() != null) instance!.CatchUp();
        }

        /// <summary>The level is there. Cuts what the host cut before we got here.</summary>
        public static void LevelReady()
        {
            if (early.Count > 0 && Here() != null) instance!.CatchUp();
        }

        private void CatchUp()
        {
            foreach ((int host, int level, WallHole hole) in early)
                if (BossRoundService.IsThisLevel(host, level)) Open(hole);
            early.Clear();
        }

        /// <summary>The hole a hit here would run into.</summary>
        private WallHole? At(Vector3 point, float size)
        {
            foreach (WallHole hole in holes)
            {
                Vector3 at = hole.ToWorld.inverse.MultiplyPoint3x4(point);
                if (at.z > -0.4f && at.z < hole.Depth + 0.4f && Mathf.Abs(at.x) < (hole.Width + size) / 2f + 0.1f
                    && at.y > -size / 2f - 0.1f && at.y < hole.Height + size / 2f + 0.1f) return hole;
            }
            return null;
        }

        // A wider one takes the place of the one it grew from.
        private void Replace(WallHole wider)
        {
            foreach (HoleEdge edge in GetComponentsInChildren<HoleEdge>(true))
            {
                WallHole old = edge.Hole;
                Vector3 middle = wider.ToWorld.inverse.MultiplyPoint3x4(old.At(0f, old.Height / 2f, 0f));
                if (old == wider || Mathf.Abs(middle.z) > 0.2f || Mathf.Abs(middle.x) > wider.Width / 2f || middle.y < 0f || middle.y > wider.Height) continue;
                holes.Remove(old);
                Destroy(edge.gameObject);
            }
        }

        private bool Apart(WallHole hole)
        {
            foreach (WallHole other in holes)
                if (Vector3.Distance(other.Position, hole.Position) < (other.Width + hole.Width) / 2f + 1.5f) return false;
            return true;
        }

        public void Open(WallHole hole)
        {
            holes.Add(hole);
            Do(Cut(hole));
        }

        /// <summary>A dent, on this machine only. Skipped when there's a pile of work already.</summary>
        public void Dent(DentShape shape, Vector3 at, Vector3 into, Vector3 up, DentKind kind, int seed)
        {
            dents ??= new Dents(pieces, transform);
            if (kind == DentKind.Crater || waiting.Count < 6) Do(dents.Make(shape, at, into, up, kind, seed));
        }

        // One thing at a time, so nobody changes a mesh someone else is working on.
        private void Do(IEnumerator job)
        {
            waiting.Enqueue(job);
            if (!busy) StartCoroutine(Work());
        }

        private IEnumerator Work()
        {
            busy = true;
            while (waiting.Count > 0) yield return waiting.Dequeue();
            busy = false;
        }

        private void Count(string what)
        {
            double spent = clock.Elapsed.TotalMilliseconds;
            if (spent <= Worst) return;
            Worst = spent;
            slowest = what;
        }

        private IEnumerator Cut(WallHole hole)
        {
            Worst = 0;
            HoleShape shape = hole.Shape();
            Matrix4x4 toHole = hole.ToWorld.inverse;
            var middle = new Vector3(0f, hole.Height / 2f, hole.Depth / 2f);
            var reach = new Bounds(middle, new Vector3(hole.Width, hole.Height, hole.Depth) + Vector3.one * 0.6f);

            yield return HoleEdge.Ready();
            var walls = new List<MeshFilter>();
            yield return pieces.Near(hole.Position, World(hole, reach), walls);
            foreach (MeshFilter wall in walls)
                while (wall != null && !pieces.Copy(wall.sharedMesh).Done) yield return null;

            clock.Reset();
            var maker = new HoleCut(shape);
            var fresh = new List<(MeshFilter Wall, Mesh Mesh)>();
            Material? material = null;
            float widest = 0f;
            foreach (MeshFilter wall in walls)
            {
                yield return null;
                clock.Restart();
                if (wall == null) continue;
                Mesh? source = pieces.Copy(wall.sharedMesh).Mesh;
                if (source == null)
                {
                    Plugin.LogAlways("[Holes] the graphics card kept one of the walls to itself, that one stays shut to look at");
                    continue;
                }
                var mesh = new LevelMesh();
                if (!mesh.Read(source)) continue;
                Matrix4x4 to = toHole * wall.transform.localToWorldMatrix;
                Task<bool> work = Task.Run(() => maker.Cut(mesh, to));
                Count("read");
                while (!work.IsCompleted) yield return null;
                clock.Restart();
                if (!work.Result || wall == null) continue;
                Mesh made = pieces.Own(mesh.Write(" (hole)"));
                Count("write");
                fresh.Add((wall, made));
                var look = wall.GetComponent<MeshRenderer>();
                if (look.bounds.size.sqrMagnitude > widest)
                {
                    widest = look.bounds.size.sqrMagnitude;
                    material = look.sharedMaterial;
                }
            }

            yield return null;
            clock.Restart();
            HoleEdge edge = HoleEdge.Build(hole, shape, maker, material, transform);
            edge.gameObject.SetActive(false);
            Count("edge");

            // The look and the wall itself in the same frame.
            yield return null;
            clock.Restart();
            foreach ((MeshFilter wall, Mesh mesh) in fresh)
                if (wall != null) wall.sharedMesh = mesh;
            int boxes = HoleWalls.Open(hole, shape);
            if (hole.OnFloor) edge.Sill = HoleWalls.Sill(hole, shape, transform);
            HoleWalls.Line(hole, shape, edge.transform);
            dents?.Gone(hole);
            Replace(hole);
            edge.gameObject.SetActive(true);
            Count("swap");

            yield return null;
            clock.Restart();
            Path(hole);
            Bang(hole);
            Count("path");
            Finished++;
            Plugin.LogInfo($"[Holes] {holes.Count} so far. {fresh.Count} meshes and {boxes} boxes cut, {hole.Depth:0.00} thick, slowest frame {Worst:0.0} ms ({slowest}), looking around {pieces.Worst:0.0} ms");
        }

        private static Bounds World(WallHole hole, Bounds reach)
        {
            Vector3 right = hole.Right, forward = hole.Forward;
            var half = new Vector3(
                Mathf.Abs(right.x) * reach.extents.x + Mathf.Abs(forward.x) * reach.extents.z, reach.extents.y,
                Mathf.Abs(right.z) * reach.extents.x + Mathf.Abs(forward.z) * reach.extents.z);
            var world = new Bounds(hole.At(reach.center.x, reach.center.y, reach.center.z), half * 2f);
            // Not the floor it stands on.
            if (hole.OnFloor) world.min = new Vector3(world.min.x, hole.Position.y + 0.03f, world.min.z);
            return world;
        }

        // Monsters walk where the navmesh says. This tells it there is a way through now.
        private void Path(WallHole hole)
        {
            if (!hole.OnFloor || hole.Width < 1.2f || hole.Height < 1.5f || !SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (!NavMesh.SamplePosition(hole.At(0f, 0f, -0.6f), out NavMeshHit here, 1f, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(hole.At(0f, 0f, hole.Depth + 0.6f), out NavMeshHit there, 1f, NavMesh.AllAreas)) return;
            foreach (int agent in Agents())
            {
                NavMeshLinkInstance link = NavMesh.AddLink(new NavMeshLinkData
                {
                    startPosition = here.position,
                    endPosition = there.position,
                    width = Mathf.Max(0f, hole.Width - 1.2f),
                    costModifier = -1f,
                    bidirectional = true,
                    area = 0,
                    agentTypeID = agent,
                });
                if (NavMesh.IsLinkValid(link)) links.Add(link);
            }
        }

        private static IEnumerable<int> Agents()
        {
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++) yield return NavMesh.GetSettingsByIndex(i).agentTypeID;
        }

        private static void Bang(WallHole hole)
        {
            Vector3 middle = hole.At(0f, hole.Height / 2f, 0f);
            GameDirector.instance.CameraShake.ShakeDistance(6f, 3f, 14f, middle, 0.4f);
            GameDirector.instance.CameraImpact.ShakeDistance(10f, 3f, 14f, middle, 0.1f);
            // His own laser's sound, from where the wall was.
            EnemyBeamer? clown = FindFirstObjectByType<EnemyBeamer>();
            if (clown != null && clown.laser != null) clown.laser.soundLaserHitStart.Play(middle);
        }

        private void OnDestroy()
        {
            foreach (NavMeshLinkInstance link in links) NavMesh.RemoveLink(link);
            dents?.Drop();
            pieces.Drop();
            if (instance == this) instance = null;
        }
    }
}
