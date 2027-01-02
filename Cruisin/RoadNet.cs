using System;
using System.Collections.Generic;
using System.Linq;
using Map.Runtime.MaskComponents;
using Model;
using Model.Ops;
using Track;
using Helpers;
using UnityEngine;

namespace Cruisin
{
    // A road between two junctions (or a junction and a dead end), as points in game coordinates.
    internal sealed class Edge
    {
        public int Id;
        public List<Vector3> P = new List<Vector3>();
        public float[] S;          // distance along at each point
        public Node A, B;
        public float Length;
        public bool Bridge;
        public List<Crossing> Crossings = new List<Crossing>();

        public void Finish()
        {
            S = new float[P.Count];
            for (int i = 1; i < P.Count; i++)
                S[i] = S[i - 1] + Flat(P[i - 1], P[i]);
            Length = S[S.Length - 1];
        }

        // Point and direction at a distance from A.
        public Vector3 At(float s, out Vector3 dir)
        {
            s = Mathf.Clamp(s, 0f, Length);
            int i = Array.BinarySearch(S, s);
            if (i < 0)
                i = ~i;
            i = Mathf.Clamp(i, 1, P.Count - 1);
            float span = S[i] - S[i - 1];
            float t = span > 1e-4f ? (s - S[i - 1]) / span : 0f;
            dir = P[i] - P[i - 1];
            dir.y = 0f;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            return Vector3.Lerp(P[i - 1], P[i], t);
        }

        public Node Other(Node n) => n == A ? B : A;

        internal static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }

    internal sealed class Node
    {
        public int Id;
        public Vector3 Pos;
        public List<Edge> Edges = new List<Edge>();
        public bool Work;          // a dead end by an industry
        public bool Logs;          // a dead end by a log loading track (log trucks bring logs here)
        public bool DeadEnd => Edges.Count == 1;
    }

    // Where a road crosses the railroad, with the track there.
    internal sealed class Crossing
    {
        public float S;            // distance along the edge from A (middle of the crossing)
        public float Half = 6f;    // road either side of S that's close enough to the track to be fouled
        public Vector3 Pos;
        public readonly List<Vector3> Core = new List<Vector3>();   // road points right over the track
        private float _checkedAt = -10f;
        private bool _approach, _blocked, _moving, _standing;
        public float LastUTurn = -100f;      // when a vehicle last gave up waiting here (realtime)

        // Wait: a train moving on or near the crossing or coming up to it, or a car standing across the road.
        public bool Busy()
        {
            Check();
            return _approach || _blocked;
        }

        // A car standing across the road with nothing nearby moving: it isn't going to clear soon.
        public bool Stalled
        {
            get
            {
                Check();
                return _blocked && !_moving;
            }
        }

        // A train is moving on or approaching this crossing (patience is warranted).
        public bool Moving
        {
            get
            {
                Check();
                return _approach || _moving;
            }
        }

        // Clear, but a train is standing near it: stop, look, then go over.
        public bool StopFirst
        {
            get
            {
                Check();
                return !_approach && !_blocked && _standing;
            }
        }

        private void Check()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _checkedAt < 0.5f)
                return;
            _checkedAt = now;
            _approach = _blocked = _moving = _standing = false;
            try
            {
                TrainController tc = TrainController.Shared;
                if (tc == null)
                    return;
                foreach (Car car in tc.Cars)
                {
                    if (car == null || car.IsInBardo)
                        continue;
                    Vector3 c = car.GetCenterPosition(tc.Graph);
                    float d = Edge.Flat(c, Pos);
                    if (d >= 90f + Half + car.carLength * 0.5f)
                        continue;
                    bool moving = Mathf.Abs(car.velocity) > 0.2f;
                    if (moving)
                    {
                        _moving = true;
                        if (d < 14f + Half + car.carLength * 0.5f || (Mathf.Abs(car.velocity) > 0.4f && Approaching(car, c)))
                            _approach = true;
                    }
                    else if (Fouls(car, c, tc))
                        _blocked = true;
                    else if (d < 30f + Half + car.carLength * 0.5f)
                        _standing = true;
                }
            }
            catch (Exception)
            {
                _approach = _blocked = _moving = _standing = false;
            }
        }

        // Does the car's body (end to end, a little extra for couplers) cover the road where it
        // crosses the track?
        private bool Fouls(Car car, Vector3 center, TrainController tc)
        {
            Vector3 dir;
            try
            {
                dir = tc.Graph.GetPosition(car.LocationF) - tc.Graph.GetPosition(car.LocationR);
            }
            catch (Exception)
            {
                return Edge.Flat(center, Pos) < 14f + Half;
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f)
                return Edge.Flat(center, Pos) < 14f + Half;
            dir.Normalize();
            float half = car.carLength * 0.5f + 1f;
            Vector3 a = center - dir * half, b = center + dir * half;
            IEnumerable<Vector3> pts = Core.Count > 0 ? (IEnumerable<Vector3>)Core : new[] { Pos };
            foreach (Vector3 p in pts)
                if (ToSegment(p, a, b) < 3f)
                    return true;
            return false;
        }

        private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z);
            var ap = new Vector2(p.x - a.x, p.z - a.z);
            float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (ap - ab * t).magnitude;
        }

        private bool Approaching(Car car, Vector3 center)
        {
            try
            {
                Vector3 f = TrainController.Shared.Graph.GetPosition(car.LocationF) - center;
                Vector3 to = Pos - center;
                return Vector3.Dot(f, to) * Mathf.Sign(car.velocity) > 0f;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    // The roads of the loaded map (the game's own and any mod's), joined where they meet.
    internal sealed class RoadNet
    {
        private const float Step = 3f;          // sample spacing along a road
        private const float JoinDist = 12f;     // a road end this close to another road joins it
        private const float Cell = 25f;

        public readonly List<Edge> Edges = new List<Edge>();
        public readonly List<Node> Nodes = new List<Node>();
        public int SourceCount;

        public static RoadNet Build(int pathCount)
        {
            var net = new RoadNet { SourceCount = pathCount };
            List<List<Vector3>> roads = ReadRoads();
            if (roads.Count == 0)
                return net;

            // Grid of every sample, for finding where a road end meets another road.
            var grid = new Dictionary<(int, int), List<(int road, int idx)>>();
            for (int r = 0; r < roads.Count; r++)
                for (int i = 0; i < roads[r].Count; i++)
                {
                    var key = CellOf(roads[r][i]);
                    if (!grid.TryGetValue(key, out var list))
                        grid[key] = list = new List<(int, int)>();
                    list.Add((r, i));
                }

            // Union-find over (road, index) break points.
            var parent = new Dictionary<(int, int), (int, int)>();
            (int, int) Find((int, int) k)
            {
                if (!parent.TryGetValue(k, out var p))
                {
                    parent[k] = k;
                    return k;
                }
                if (p.Equals(k))
                    return k;
                var root = Find(p);
                parent[k] = root;
                return root;
            }
            void Union((int, int) a, (int, int) b) => parent[Find(a)] = Find(b);

            var breaks = new List<SortedSet<int>>();
            for (int r = 0; r < roads.Count; r++)
                breaks.Add(new SortedSet<int> { 0, roads[r].Count - 1 });

            for (int r = 0; r < roads.Count; r++)
            {
                foreach (int end in new[] { 0, roads[r].Count - 1 })
                {
                    Vector3 p = roads[r][end];
                    var (cx, cz) = CellOf(p);
                    (int road, int idx) best = (-1, -1);
                    float bestD = JoinDist;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue((cx + dx, cz + dz), out var list))
                                continue;
                            foreach (var (road, idx) in list)
                            {
                                if (road == r && Math.Abs(idx - end) * Step < 40f)
                                    continue;
                                float d = Edge.Flat(p, roads[road][idx]);
                                if (d < bestD && Mathf.Abs(p.y - roads[road][idx].y) < 4f)
                                {
                                    bestD = d;
                                    best = (road, idx);
                                }
                            }
                        }
                    if (best.road < 0)
                        continue;
                    // Snap to the other road's end when it's close to it.
                    int n = roads[best.road].Count;
                    int at = best.idx <= 2 ? 0 : best.idx >= n - 3 ? n - 1 : best.idx;
                    breaks[best.road].Add(at);
                    Union((r, end), (best.road, at));
                }
            }

            // Nodes: one per union-find root among break points.
            var nodeOf = new Dictionary<(int, int), Node>();
            var members = new Dictionary<Node, List<Vector3>>();
            for (int r = 0; r < roads.Count; r++)
                foreach (int b in breaks[r])
                {
                    var root = Find((r, b));
                    if (!nodeOf.TryGetValue(root, out Node node))
                    {
                        node = new Node { Id = net.Nodes.Count };
                        net.Nodes.Add(node);
                        nodeOf[root] = node;
                        members[node] = new List<Vector3>();
                    }
                    nodeOf[(r, b)] = node;
                    members[node].Add(roads[r][b]);
                }
            // Where a road end meets another road part way along (a T), the junction is on that road, so
            // the road going straight on doesn't jog over toward the end that joined it. Where only road
            // ends meet, it's in the middle of them (with three or more, at the one nearest the rest).
            var interior = new Dictionary<Node, List<Vector3>>();
            for (int r = 0; r < roads.Count; r++)
                foreach (int b in breaks[r])
                    if (b != 0 && b != roads[r].Count - 1)
                    {
                        Node node = nodeOf[(r, b)];
                        if (!interior.TryGetValue(node, out var list))
                            interior[node] = list = new List<Vector3>();
                        list.Add(roads[r][b]);
                    }
            foreach (Node node in net.Nodes)
            {
                List<Vector3> pts = interior.TryGetValue(node, out var on) ? on : members[node];
                if (pts == members[node] && pts.Count >= 3)
                {
                    node.Pos = pts.OrderBy(p => pts.Sum(q => Edge.Flat(p, q))).First();
                    continue;
                }
                Vector3 sum = Vector3.zero;
                foreach (Vector3 v in pts)
                    sum += v;
                node.Pos = sum / pts.Count;
            }

            // Edges between consecutive break points, ending exactly at their nodes.
            for (int r = 0; r < roads.Count; r++)
            {
                int[] bs = breaks[r].ToArray();
                for (int k = 0; k + 1 < bs.Length; k++)
                {
                    Node a = nodeOf[(r, bs[k])], b = nodeOf[(r, bs[k + 1])];
                    var e = new Edge { Id = net.Edges.Count, A = a, B = b };
                    e.P.Add(a.Pos);
                    for (int i = bs[k] + 1; i < bs[k + 1]; i++)
                        e.P.Add(roads[r][i]);
                    e.P.Add(b.Pos);
                    e.Finish();
                    if (e.Length < 2f)
                        continue;
                    net.Edges.Add(e);
                    a.Edges.Add(e);
                    b.Edges.Add(e);
                }
            }

            net.JoinGaps();
            net.PruneShortIslands();
            net.FindCrossings();
            net.MarkWork();
            ModEntry.Log?.Info($"Cruisin': {roads.Count} roads, {net.Edges.Sum(e => e.Length) / 1000f:0.0} km, {net.Nodes.Count(n => n.Edges.Count >= 3)} junctions, {net.Nodes.Count(n => n.DeadEnd)} dead ends ({net.Nodes.Count(n => n.Work)} by industries), {net.Edges.Sum(e => e.Crossings.Count)} grade crossings.");
            return net;
        }

        private static (int, int) CellOf(Vector3 p) => (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

        internal static List<RiverPath> RoadPaths() =>
            UnityEngine.Object.FindObjectsByType<RiverPath>(FindObjectsSortMode.None)
                .Where(p => p != null && p.style == RiverPath.RiverPathStyle.Road && p.points != null && p.points.Count >= 2)
                .ToList();

        // Every road as points every few metres along its middle, in game coordinates.
        private static List<List<Vector3>> ReadRoads()
        {
            var roads = new List<List<Vector3>>();
            foreach (RiverPath path in RoadPaths())
            {
                try
                {
                    var pts = new List<Vector3>();
                    float y = path.yOffset;
                    for (int i = 1; i < path.points.Count; i++)
                    {
                        Core.BezierCurve c = path.MakeCurve(i);
                        float len = c.CalculateLength();
                        int n = Mathf.Max(1, Mathf.CeilToInt(len / Step));
                        for (int k = i == 1 ? 0 : 1; k <= n; k++)
                        {
                            float t = c.ParameterForDistance(len * k / n, 0.05f);
                            Vector3 w = c.GetPoint(t) + Vector3.up * y;
                            pts.Add(WorldTransformer.WorldToGame(w));
                        }
                    }
                    if (pts.Count >= 2)
                        roads.Add(pts);
                }
                catch (Exception e)
                {
                    ModEntry.Log?.Warning("Cruisin': skipped a road: " + e.Message);
                }
            }
            return roads;
        }

        // Roads that stop either side of a bridge (the deck is a separate model) or a short gap: two
        // dead ends that face each other within reach are joined only when there is actually a bridge
        // deck/collider spanning the gap (or solid ground on a short spline break) — never empty air
        // over a river with no bridge (e.g. Barker's Creek spur).
        private void JoinGaps()
        {
            const float reach = 80f, maxAngle = 20f;
            var ends = Nodes.Where(n => n.DeadEnd).ToList();
            var used = new HashSet<Node>();
            List<(MeshRenderer r, Bounds local)> meshes = null;
            int joined = 0, skipped = 0;
            foreach (Node a in ends)
            {
                if (used.Contains(a))
                    continue;
                Vector3 outA = Outward(a);
                Node best = null;
                float bestD = reach;
                foreach (Node b in ends)
                {
                    if (b == a || used.Contains(b) || b.Edges[0] == a.Edges[0])
                        continue;
                    Vector3 ab = b.Pos - a.Pos;
                    ab.y = 0f;
                    float d = ab.magnitude;
                    if (d < 1f || d >= bestD || Mathf.Abs(b.Pos.y - a.Pos.y) > 6f)
                        continue;
                    Vector3 dir = ab / d;
                    if (Vector3.Angle(outA, dir) > maxAngle || Vector3.Angle(Outward(b), -dir) > maxAngle)
                        continue;
                    best = b;
                    bestD = d;
                }
                if (best == null)
                    continue;
                if (meshes == null)
                    meshes = CollectBridgeMeshes();
                if (!HasBridgeOrGround(a.Pos, best.Pos, bestD, meshes))
                {
                    skipped++;
                    continue;
                }
                var e = new Edge { Id = Edges.Count, A = a, B = best, Bridge = true };
                Vector3 pa = Vehicle.Ground(a.Pos);
                Vector3 pb = Vehicle.Ground(best.Pos);
                if (Mathf.Abs(pa.y - a.Pos.y) > 1f) pa = a.Pos;
                if (Mathf.Abs(pb.y - best.Pos.y) > 1f) pb = best.Pos;
                int steps = Mathf.Max(1, Mathf.CeilToInt(bestD / Step));
                for (int i = 0; i <= steps; i++)
                    e.P.Add(Vector3.Lerp(pa, pb, i / (float)steps));
                e.Finish();
                Edges.Add(e);
                a.Edges.Add(e);
                best.Edges.Add(e);
                used.Add(a);
                used.Add(best);
                joined++;
            }
            if (joined > 0 || skipped > 0)
                ModEntry.Log?.Info($"Cruisin': joined {joined} road bridges (skipped {skipped} gaps with no bridge).");
        }

        // Drop isolated/disconnected road components shorter than minIsland metres (e.g. a short road
        // stub across a river with no bridge, or an orphaned decorative spline) so traffic never spawns
        // on them just to drive a few metres and vanish at the riverbank.
        private void PruneShortIslands()
        {
            const float minIsland = 120f;
            var seen = new HashSet<Node>();
            var dropNodes = new HashSet<Node>();
            var dropEdges = new HashSet<Edge>();
            int dropped = 0;
            foreach (Node start in Nodes)
            {
                if (!seen.Add(start))
                    continue;
                var compNodes = new List<Node>();
                var compEdges = new HashSet<Edge>();
                var q = new Queue<Node>();
                q.Enqueue(start);
                while (q.Count > 0)
                {
                    Node n = q.Dequeue();
                    compNodes.Add(n);
                    foreach (Edge e in n.Edges)
                    {
                        compEdges.Add(e);
                        Node m = e.Other(n);
                        if (seen.Add(m))
                            q.Enqueue(m);
                    }
                }
                float total = 0f;
                foreach (Edge e in compEdges)
                    total += e.Length;
                if (total < minIsland)
                {
                    foreach (Node n in compNodes)
                        dropNodes.Add(n);
                    foreach (Edge e in compEdges)
                        dropEdges.Add(e);
                    if (compEdges.Count > 0)
                        dropped++;
                }
            }
            if (dropNodes.Count > 0 || dropEdges.Count > 0)
            {
                Edges.RemoveAll(e => dropEdges.Contains(e));
                Nodes.RemoveAll(n => dropNodes.Contains(n));
                if (dropped > 0)
                    ModEntry.Log?.Info($"Cruisin': ignored {dropped} short disconnected road stub(s) (< {minIsland:0} m).");
            }
        }

        private static List<(MeshRenderer r, Bounds local)> CollectBridgeMeshes()
        {
            var list = new List<(MeshRenderer, Bounds)>();
            foreach (MeshRenderer r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Bounds wb = r.bounds;
                if (Mathf.Max(wb.size.x, wb.size.z) < 4f)
                    continue;
                Material m = r.sharedMaterial;
                string sn = m != null && m.shader != null ? m.shader.name : "";
                string gn = r.gameObject.name ?? "";
                if (IsNonBridge(sn) || IsNonBridge(gn))
                    continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                    continue;
                list.Add((r, mf.sharedMesh.bounds));
            }
            return list;
        }

        private static bool IsNonBridge(string s)
        {
            if (string.IsNullOrEmpty(s))
                return false;
            return s.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("river", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("ocean", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("tree", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("foliage", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("grass", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("terrain", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("sky", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("decal", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("particle", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("ballast", StringComparison.OrdinalIgnoreCase) >= 0
                || s.IndexOf("roadbed", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasBridgeOrGround(Vector3 a, Vector3 b, float dist, List<(MeshRenderer r, Bounds local)> meshes)
        {
            Vector3 mid = (a + b) * 0.5f;
            Vector3 w = WorldTransformer.GameToWorld(mid);
            if (dist <= 16f && TerrainNear(w, 1.5f))
                return true;
            foreach (RaycastHit hit in Physics.RaycastAll(w + Vector3.up * 3f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider != null && hit.collider.GetComponent<Terrain>() == null)
                    return true;
            foreach (var (r, local) in meshes)
            {
                if (r == null)
                    continue;
                Vector3 lp = r.transform.InverseTransformPoint(w);
                if (lp.x >= local.min.x - 0.5f && lp.x <= local.max.x + 0.5f &&
                    lp.z >= local.min.z - 0.5f && lp.z <= local.max.z + 0.5f &&
                    lp.y >= local.min.y - 2.5f && lp.y <= local.max.y + 3.5f)
                    return true;
            }
            return false;
        }

        private static bool TerrainNear(Vector3 w, float tol)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null)
                    continue;
                Vector3 o = t.GetPosition(), size = t.terrainData.size;
                if (w.x < o.x || w.z < o.z || w.x > o.x + size.x || w.z > o.z + size.z)
                    continue;
                float h = t.SampleHeight(w) + o.y;
                return Mathf.Abs(h - w.y) <= tol;
            }
            return false;
        }

        // The way out of a dead end, along its road.
        private static Vector3 Outward(Node n)
        {
            Edge e = n.Edges[0];
            bool atA = e.A == n;
            Vector3 end = atA ? e.P[0] : e.P[e.P.Count - 1];
            Vector3 back = atA ? e.At(Mathf.Min(10f, e.Length), out _) : e.At(Mathf.Max(0f, e.Length - 10f), out _);
            Vector3 v = end - back;
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }

        // Track within a few metres of a road (at about the same height) is a grade crossing.
        private void FindCrossings()
        {
            Graph graph = Graph.Shared;
            if (graph == null)
                return;
            var grid = new Dictionary<(int, int), List<Vector3>>();
            foreach (TrackSegment seg in graph.Segments)
            {
                float len = seg.GetLength();
                for (float d = 0f; d <= len; d += 3f)
                {
                    seg.GetPositionRotationAtDistance(d, TrackSegment.End.A, PositionAccuracy.Standard, out Vector3 pos, out _);
                    var key = CellOf(pos);
                    if (!grid.TryGetValue(key, out var list))
                        grid[key] = list = new List<Vector3>();
                    list.Add(pos);
                }
            }
            // A crossing is where the road's middle comes within 2.4 m of a track (still catches every
            // real crossing at 3 m sampling, while ignoring parallel loading/pulpwood spurs beside the
            // road). Its extent is the stretch within 5.5 m, where a vehicle in its lane would foul a
            // car on the track; on a shallow crossing that's a long way, and vehicles stop short of it.
            const float At = 2.4f, Fouls = 5.5f;
            foreach (Edge e in Edges)
            {
                var dist = new float[e.P.Count];
                for (int i = 0; i < e.P.Count; i++)
                {
                    float best = float.PositiveInfinity;
                    var (cx, cz) = CellOf(e.P[i]);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            if (grid.TryGetValue((cx + dx, cz + dz), out var list))
                                foreach (Vector3 t in list)
                                    if (Mathf.Abs(t.y - e.P[i].y) < 3f)
                                        best = Mathf.Min(best, Edge.Flat(t, e.P[i]));
                    dist[i] = best;
                }
                int k = 0;
                while (k < e.P.Count)
                {
                    if (dist[k] >= At)
                    {
                        k++;
                        continue;
                    }
                    int a0 = k, a1 = k;
                    while (a1 + 1 < e.P.Count && dist[a1 + 1] < At)
                        a1++;
                    int f0 = a0, f1 = a1;
                    while (f0 > 0 && dist[f0 - 1] < Fouls)
                        f0--;
                    while (f1 + 1 < e.P.Count && dist[f1 + 1] < Fouls)
                        f1++;
                    float from = e.S[f0], to = e.S[f1];
                    float mid = (from + to) / 2f;
                    var crossing = new Crossing { S = mid, Half = (to - from) / 2f + 2f, Pos = e.At(mid, out _) };
                    for (int i = a0; i <= a1; i++)
                        crossing.Core.Add(e.P[i]);
                    e.Crossings.Add(crossing);
                    k = f1 + 1;
                }
            }
        }

        // Dead ends near an industry are where people go to work.
        private void MarkWork()
        {
            try
            {
                OpsController ops = OpsController.Shared;
                if (ops?.AllIndustries == null)
                    return;
                var spots = ops.AllIndustries.Where(i => i != null).Select(i => i.Position).ToList();
                foreach (Node n in Nodes)
                    if (n.DeadEnd && spots.Any(s => Edge.Flat(s, n.Pos) < 250f))
                        n.Work = true;
                // Log loading tracks: the nearest dead end to each (within 350 m) is where log trucks unload.
                var ends = Nodes.Where(n => n.DeadEnd).ToList();
                foreach (Industry ind in ops.AllIndustries)
                {
                    if (ind == null)
                        continue;
                    foreach (IndustryComponent c in ind.Components)
                    {
                        if (!(c is IndustryLoader loader) || loader.loadId != "rr/logs")
                            continue;
                        Vector3 at = c.CenterPoint;
                        Node best = ends.OrderBy(n => Edge.Flat(n.Pos, at)).FirstOrDefault();
                        if (best != null && Edge.Flat(best.Pos, at) < 350f)
                        {
                            best.Logs = true;
                            best.Work = true;
                        }
                    }
                }
                ModEntry.Log?.Info($"Cruisin': {Nodes.Count(n => n.Logs)} road ends by log loading tracks.");
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("Cruisin': couldn't find the industries: " + e.Message);
            }
        }

        // Shortest way between two nodes, as (edge, forward) legs. Null when there's none.
        public List<(Edge edge, bool forward)> Route(Node from, Node to, Edge avoid = null)
        {
            if (from == to)
                return null;
            var dist = new Dictionary<Node, float> { [from] = 0f };
            var via = new Dictionary<Node, Edge>();
            var open = new List<Node> { from };
            var done = new HashSet<Node>();
            while (open.Count > 0)
            {
                int bi = 0;
                for (int i = 1; i < open.Count; i++)
                    if (dist[open[i]] < dist[open[bi]])
                        bi = i;
                Node n = open[bi];
                open.RemoveAt(bi);
                if (n == to)
                    break;
                if (!done.Add(n))
                    continue;
                foreach (Edge e in n.Edges)
                {
                    if (e == avoid)
                        continue;
                    Node m = e.Other(n);
                    float d = dist[n] + e.Length;
                    if (!dist.TryGetValue(m, out float old) || d < old)
                    {
                        dist[m] = d;
                        via[m] = e;
                        open.Add(m);
                    }
                }
            }
            if (!via.ContainsKey(to))
                return null;
            var legs = new List<(Edge, bool)>();
            for (Node n = to; n != from;)
            {
                Edge e = via[n];
                Node prev = e.Other(n);
                legs.Add((e, e.A == prev));
                n = prev;
            }
            legs.Reverse();
            return legs;
        }
    }
}
