using System;
using System.Collections.Generic;
using System.Linq;
using Effects;
using Game;
using Helpers;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Cruisin
{
    // Runs the traffic: keeps the right number of vehicles on the roads near the camera, drives
    // them, and switches their lights with the game's own dusk and dawn.
    internal sealed class Traffic : MonoBehaviour
    {
        private const float Accel = 1.8f, Brake = 3.5f;
        private const float JunctionSpeed = 5.5f;    // m/s through a junction (about 12 mph)

        private RoadNet _net;
        private Transform _root;
        private readonly List<Vehicle> _vehicles = new List<Vehicle>();
        private readonly List<Light> _beams = new List<Light>();
        private readonly List<Light> _glows = new List<Light>();
        private readonly List<(Light l, Vehicle v)> _tailGlows = new List<(Light, Vehicle)>();
        private int _errors;
        private float _lastError = -1000f;
        private IDisposable _clock;
        private bool _dark;
        private float _nextCheck, _nextSpawn, _nextBeams;
        private int _lastPathCount = -1;
        private bool _filled;

        private static Settings S => Settings.Current;

        private void Start()
        {
            var go = new GameObject("Cruisin Root");
            go.transform.position = Vector3.zero;
            if (WorldTransformer.TryGetShared(out WorldTransformer wt) && wt != null)
                wt.AddObjectToMove(go.transform);
            else
                go.transform.position = WorldTransformer.GameToWorld(Vector3.zero);
            _root = go.transform;
        }

        private void OnDestroy()
        {
            Clear();
            _clock?.Dispose();
            if (_root != null)
            {
                if (WorldTransformer.TryGetShared(out WorldTransformer wt) && wt != null)
                    wt.RemoveObjectToMove(_root);
                Destroy(_root.gameObject);
            }
            Models.Unload();
        }

        private void Clear()
        {
            Junctions.Clear();
            foreach (Vehicle v in _vehicles)
                v.Destroy();
            _vehicles.Clear();
            foreach (Light l in _beams)
                if (l != null)
                    Destroy(l.gameObject);
            _beams.Clear();
            foreach (Light l in _glows)
                if (l != null)
                    Destroy(l.gameObject);
            _glows.Clear();
            foreach (var t in _tailGlows)
                if (t.l != null)
                    Destroy(t.l.gameObject);
            _tailGlows.Clear();
        }

        private void Update()
        {
            try
            {
                if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.C))
                {
                    S.Enabled = !S.Enabled;
                    Settings.Save();
                    if (!S.Enabled)
                        Clear();
                    global::Console.Log($"Cruisin': traffic {(S.Enabled ? "on" : "off")}.");
                }
                if (!S.Enabled)
                    return;
                if (!Prepare())
                    return;
                Tick(Mathf.Min(Time.deltaTime, 0.1f));
            }
            catch (Exception e)
            {
                // Clear the roads and start over; only give up if it keeps going wrong.
                ModEntry.Log?.Error("Cruisin': " + e);
                Clear();
                if (Time.unscaledTime - _lastError > 120f)
                    _errors = 0;
                _lastError = Time.unscaledTime;
                if (++_errors >= 5)
                {
                    S.Enabled = false;
                    global::Console.Log("Cruisin': traffic turned off after repeated errors (see Player.log). Ctrl+Shift+C turns it back on.");
                }
            }
        }

        // Models, the road network (rebuilt when the map's roads change) and the night switch.
        private bool Prepare()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextCheck)
                return _net != null && _net.Edges.Count > 0;
            _nextCheck = now + 10f;
            if (!Models.TryLoad() || TrainController.Shared == null || Track.Graph.Shared == null)
                return false;
            int count = RoadNet.RoadPaths().Count;
            if (count > 0 && count == _lastPathCount && (_net == null || _net.SourceCount != count))
            {
                Clear();
                _net = RoadNet.Build(count);
                _filled = false;
            }
            _lastPathCount = count;
            if (_clock == null && ClockDriver.Instance != null)
                _clock = ClockDriver.Instance.ScheduleByLightLevel(0.70f, 0.80f, 0.0005f, on =>
                {
                    _dark = on;
                    Models.SetLamps(on);
                });
            return _net != null && _net.Edges.Count > 0;
        }

        private Vector3 Camera()
        {
            Camera c = UnityEngine.Camera.main;
            return c != null ? WorldTransformer.WorldToGame(c.transform.position) : Vector3.zero;
        }

        private void Tick(float dt)
        {
            Vector3 cam = Camera();
            double now = TimeWeather.Now.TotalSeconds;
            float hour = TimeWeather.Now.Hours;

            // Despawn what has wandered off.
            for (int i = _vehicles.Count - 1; i >= 0; i--)
                if (Edge.Flat(_vehicles[i].Front, cam) > S.Radius + 300f)
                {
                    Junctions.Forget(_vehicles[i]);
                    _vehicles[i].Destroy();
                    _vehicles.RemoveAt(i);
                }

            // Keep the numbers up: fewer late at night.
            bool night = hour < 6f || hour >= 21f;
            int want = Mathf.RoundToInt(S.MaxVehicles * (night ? Mathf.Clamp01(S.NightShare) : hour < 7f || hour >= 19f ? 0.6f : 1f));
            int regular = _vehicles.Count(o => o.LogSite == null);
            if (regular < want && Time.realtimeSinceStartup >= _nextSpawn)
            {
                _nextSpawn = Time.realtimeSinceStartup + (_filled ? 1.5f : 0f);
                Spawn(cam, !_filled);
                if (regular + 1 >= want)
                    _filled = true;
            }
            else if (regular > want + 2 && Time.realtimeSinceStartup >= _nextSpawn)
            {
                // Too many for the hour: send one home (the farthest parked one, or the farthest).
                Vehicle far = _vehicles.Where(v => v.LogSite == null).OrderByDescending(v => (v.Parked != null ? 1e6f : 0f) + Edge.Flat(v.Front, cam)).First();
                if (Edge.Flat(far.Front, cam) > 300f)
                {
                    Junctions.Forget(far);
                    far.Destroy();
                    _vehicles.Remove(far);
                }
                _nextSpawn = Time.realtimeSinceStartup + 5f;
            }

            Haul(cam, hour);

            foreach (Vehicle v in _vehicles.ToList())
            {
                if (v.Parked != null)
                {
                    if (now >= v.ParkedUntil && v.LogSite != null && v.Loaded)
                    {
                        // Unloaded: same tractor, empty trailer, off back the way it came.
                        var rig = Models.LogRigs.FirstOrDefault(r => r.loaded == v.Kind);
                        if (rig.empty != null)
                            v.SwapTrailer(rig.empty);
                        v.Loaded = false;
                        List<(Edge, bool)> away = Trip(v.Parked, hour);
                        if (away != null)
                            v.Leave(away);
                        else
                            Gone(v);
                        continue;
                    }
                    if (now >= v.ParkedUntil)
                    {
                        List<(Edge, bool)> trip = Trip(v.Parked, hour);
                        if (trip != null)
                            v.Leave(trip);
                        else
                            v.ParkedUntil = now + 600;
                    }
                    continue;
                }
                if (v.Turning)
                {
                    v.Advance(dt);
                    continue;
                }
                v.HeldAt = null;
                v.WaitingForTrain = false;
                float target = TargetSpeed(v);
                // Brake lights: slowing down, or standing in traffic.
                v.SetBraking(v.Speed > 0.5f ? target < v.Speed - 0.4f : target < 0.5f);
                if (v.HeldAt != null && v.Speed < 0.3f && !v.Kind.Semi)
                {
                    v.HeldFor += dt;
                    if (v.HeldFor >= UTurnAfter && Time.realtimeSinceStartup - v.HeldAt.LastUTurn > 4f && TryUTurn(v))
                        continue;
                }
                else
                    v.HeldFor = 0f;
                // Anti-bottleneck: if stopped for a long time with no moving train holding us up, break the jam.
                if (v.Speed < 0.2f && !v.WaitingForTrain)
                {
                    v.StuckFor += dt;
                    if (v.StuckFor >= 45f && !v.Kind.Semi && TryUTurn(v))
                    {
                        v.StuckFor = 0f;
                        continue;
                    }
                    if (v.StuckFor >= 75f)
                    {
                        Gone(v);
                        continue;
                    }
                }
                else
                    v.StuckFor = 0f;
                v.Speed = Mathf.Clamp(target, v.Speed - Brake * dt, v.Speed + Accel * dt);
                v.Speed = Mathf.Max(0f, v.Speed);
                bool going = v.Advance(dt);
                bool lastLeg = v.Leg == v.Legs.Count - 1;
                Node tripEnd = v.Current.forward ? v.Current.edge.B : v.Current.edge.A;
                if (!going || (lastLeg && tripEnd.Edges.Count < 3 && v.Speed < 0.1f && v.Current.edge.Length - v.S <= ParkGap(tripEnd, v) + 1.5f))
                {
                    v.Speed = 0f;
                    Arrive(v, now);
                }
            }

            if (Time.realtimeSinceStartup >= _nextBeams)
            {
                _nextBeams = Time.realtimeSinceStartup + 1f;
                Beams(cam);
            }
            for (int i = 0; i < _tailGlows.Count; i++)
            {
                var (l, v) = _tailGlows[i];
                if (l != null && l.enabled && v != null)
                    l.intensity = v.Braking ? 3.0f : 0.9f;
            }
            Sounds(cam, dt);
        }

        // Engine and tyre sounds on the nearest few vehicles on the move (parked ones are switched off).
        private const float Hearing = 300f;
        private float _nextHeard;

        private void Sounds(Vector3 cam, float dt)
        {
            if (Time.realtimeSinceStartup >= _nextHeard)
            {
                _nextHeard = Time.realtimeSinceStartup + 0.5f;
                int n = S.Sound ? Mathf.Max(0, S.HeardVehicles) : 0;
                var heard = new HashSet<Vehicle>(_vehicles
                    .Where(v => v.Parked == null && v.Body != null && Edge.Flat(v.Front, cam) < Hearing)
                    .OrderBy(v => Edge.Flat(v.Front, cam)).Take(n));
                foreach (Vehicle v in _vehicles)
                {
                    if (v.Sound != null && (!v.Sound.Alive || !heard.Contains(v)))
                    {
                        v.Sound.Destroy();
                        v.Sound = null;
                    }
                    else if (v.Sound == null && heard.Contains(v))
                        v.Sound = new VehicleSound(v);
                }
            }
            float volume = Mathf.Max(0f, S.Volume) * 0.5f * Game.Preferences.SoundVolumeMain / 0.8f * Game.Preferences.SoundVolumeEnvironment;
            foreach (Vehicle v in _vehicles)
                v.Sound?.Update(v, dt, cam, volume);
        }

        // Fed up waiting for a stopped train: back along this road and off somewhere else, by a way
        // that doesn't use this road (or to the dead end behind it, if that's all there is).
        private const float UTurnAfter = 30f;

        private bool TryUTurn(Vehicle v)
        {
            var (edge, forward) = v.Current;
            Node behind = forward ? edge.A : edge.B;
            var legs = new List<(Edge, bool)> { (edge, !forward) };
            if (!behind.DeadEnd)
            {
                List<(Edge, bool)> on = Trip(behind, TimeWeather.Now.Hours, edge, edge);
                if (on != null && on[0].Item1 != edge)
                    legs.AddRange(on);
            }
            if (v.HeldAt != null)
                v.HeldAt.LastUTurn = Time.realtimeSinceStartup;
            Junctions.Forget(v);
            v.UTurn(legs, edge.Length - v.S);
            return true;
        }

        // At the end of its trip: at a dead end it's gone (into the works, the yard, the driveway),
        // leaving room for one more on the move; anywhere else it carries on somewhere new.
        private void Arrive(Vehicle v, double now)
        {
            Node at = v.Current.forward ? v.Current.edge.B : v.Current.edge.A;
            if (v.LogSite != null && v.Loaded && at == v.LogSite)
            {
                // A log truck at the landing: stands while the logs come off (20-45 game minutes).
                v.Parked = at;
                v.ParkedUntil = now + Random.Range(20f, 45f) * 60f;
                return;
            }
            List<(Edge, bool)> trip = at.DeadEnd ? null : Trip(at, TimeWeather.Now.Hours, v.Current.edge);
            if (trip != null)
            {
                v.Continue(trip);
                return;
            }
            Gone(v);
        }

        private void Gone(Vehicle v)
        {
            Junctions.Forget(v);
            v.Destroy();
            _vehicles.Remove(v);
        }

        // Log trucks: by day, one at a time to each log loading track near you, loaded, from out of
        // sight; it unloads there and leaves empty.
        private float _nextHaul;

        private void Haul(Vector3 cam, float hour)
        {
            if (Time.realtimeSinceStartup < _nextHaul || Models.LogRigs.Count == 0 || S.TruckShare <= 0f)
                return;
            _nextHaul = Time.realtimeSinceStartup + Random.Range(20f, 50f);
            if (hour < 6.5f || hour >= 17.5f)
                return;
            foreach (Node site in _net.Nodes.Where(n => n.Logs && Edge.Flat(n.Pos, cam) < S.Radius).OrderBy(_ => Random.value))
            {
                if (_vehicles.Any(o => o.LogSite == site && o.Loaded))
                    continue;    // one on its way in or unloading already
                var rig = Models.LogRigs[Random.Range(0, Models.LogRigs.Count)];
                var near = _net.Edges.Where(e => e.Length >= rig.loaded.Length + 4f && e.P.Any(p =>
                {
                    float d = Edge.Flat(p, cam);
                    return d > 220f && d < S.Radius;
                })).ToList();
                for (int tries = 0; tries < 10 && near.Count > 0; tries++)
                {
                    Edge e = near[Random.Range(0, near.Count)];
                    bool forward = Random.value < 0.5f;
                    float s = Random.Range(rig.loaded.Length, e.Length - 2f);
                    Vector3 p = Vehicle.LanePoint((e, forward), s, out _);
                    if (Edge.Flat(p, cam) < 220f || Edge.Flat(p, site.Pos) < 300f || _vehicles.Any(o => Edge.Flat(o.Front, p) < 30f))
                        continue;
                    Node next = forward ? e.B : e.A;
                    List<(Edge, bool)> route = next == site ? new List<(Edge, bool)>() : _net.Route(next, site, e);
                    if (route == null)
                        continue;
                    var legs = new List<(Edge, bool)> { (e, forward) };
                    legs.AddRange(route);
                    var v = new Vehicle(rig.loaded, _root, Models.Paints[Random.Range(0, Models.Paints.Length)])
                    {
                        Cruise = S.SpeedMph * 0.447f * Random.Range(0.75f, 0.9f),
                        LogSite = site,
                        Loaded = true,
                    };
                    v.Start(legs, s);
                    v.Speed = v.Cruise * 0.7f;
                    v.Pose();
                    _vehicles.Add(v);
                    return;    // one at a time
                }
            }
        }

        // Somewhere to go from a node: to work by day, home or anywhere otherwise; a short wander
        // when there's no way to the place picked.
        private List<(Edge, bool)> Trip(Node from, float hour, Edge cameBy = null, Edge avoid = null)
        {
            bool workHours = hour >= 6.5f && hour < 17.5f;
            List<Node> pool = workHours && Random.value < 0.55f
                ? _net.Nodes.Where(n => n.Work).ToList()
                : _net.Nodes.Where(n => n.DeadEnd).ToList();
            Vector3 cam = Camera();
            pool = pool.Where(n => n != from && Edge.Flat(n.Pos, cam) < S.Radius * 1.5f && Bound(n) < (n.Work ? 3 : 2)).ToList();
            for (int tries = 0; tries < 4 && pool.Count > 0; tries++)
            {
                Node to = pool[Random.Range(0, pool.Count)];
                List<(Edge, bool)> legs = _net.Route(from, to, avoid);
                if (legs != null && legs.Count > 0)
                    return legs;
            }
            return Wander(from, cameBy, 6);
        }

        // Vehicles parked at a node or on their way to it.
        private int Bound(Node n) => _vehicles.Count(o => o.Parked == n || (o.Parked == null && o.Destination == n));

        private static List<(Edge, bool)> Wander(Node from, Edge cameBy, int count)
        {
            var legs = new List<(Edge, bool)>();
            Node at = from;
            Edge last = cameBy;
            for (int i = 0; i < count; i++)
            {
                var ways = at.Edges.Where(e => e != last).ToList();
                if (ways.Count == 0)
                    ways = at.Edges.ToList();
                if (ways.Count == 0)
                    break;
                Edge e = ways[Random.Range(0, ways.Count)];
                legs.Add((e, e.A == at));
                at = e.Other(at);
                last = e;
                if (at.DeadEnd)
                    break;
            }
            return legs.Count > 0 ? legs : null;
        }

        // How fast it may go now: its cruise, slower for curves and junctions ahead, for the
        // vehicle in front, and stopping short of a crossing with a train on or near it.
        private float TargetSpeed(Vehicle v)
        {
            float target = v.Cruise;
            float look = 90f;
            // Where it would have to stop anyway: behind the vehicle ahead, at a junction's stop line,
            // or at the end of its trip. It doesn't go onto a crossing without room to get past it.
            float blocked = float.PositiveInfinity;
            foreach (Vehicle o in _vehicles)
            {
                if (o == v)
                    continue;
                float g = GapTo(v, o);
                // Slow or slowing (coming up to a junction just past a crossing, say): don't follow
                // it onto the rails unless there's room behind wherever it stops.
                if (g >= 0f && o.Speed < 5f)
                    blocked = Mathf.Min(blocked, g - o.Kind.Reach - 2f);
            }
            float stopAt = Junctions.Limit(v, _vehicles);
            blocked = Mathf.Min(blocked, stopAt);
            float crossStop = CrossObstacle(v);
            blocked = Mathf.Min(blocked, crossStop);
            {
                float total = 0f;
                for (int li = v.Leg; li < v.Legs.Count; li++)
                    total += li == v.Leg ? v.Legs[li].edge.Length - v.S : v.Legs[li].edge.Length;
                Node last = v.Destination;
                // Only treat the dead end as a hard stop before a crossing when a vehicle will actually
                // park there (a loaded log truck, or behind one already parked); regular traffic vanishes
                // on arrival rather than sitting on the road with its tail on the tracks.
                if (last != null && last.Edges.Count < 3 &&
                    ((v.LogSite != null && v.Loaded && last == v.LogSite) || _vehicles.Any(o => o != v && o.Parked == last)))
                    blocked = Mathf.Min(blocked, total - ParkGap(last, v));
            }
            // Collect all crossings ahead within look (across upcoming legs) and evaluate farthest
            // to nearest so stopping at a second crossing (e.g. Wilmot, Ela) propagates back to the
            // first: a vehicle never crosses track 1 only to stop for track 2 with its tail on track 1.
            var upcoming = new List<(Crossing c, float d)>();
            float scan = 0f;
            for (int li = v.Leg; li < v.Legs.Count && scan < look; li++)
            {
                var (edge, forward) = v.Legs[li];
                float start = li == v.Leg ? v.S : 0f;
                foreach (Crossing c in edge.Crossings)
                {
                    float cs = forward ? c.S : edge.Length - c.S;
                    float d = scan + (cs - start);
                    if (d - c.Half > look || cs < start - c.Half)
                        continue;
                    upcoming.Add((c, d));
                }
                scan += edge.Length - start;
            }
            upcoming.Sort((a, b) => b.d.CompareTo(a.d));   // farthest first
            float hardStop = blocked, softStop = float.PositiveInfinity;
            bool stopRecent = v.Odometer - v.StopDoneAt < 60f;
            foreach (var (c, d) in upcoming)
            {
                float near = d - c.Half;                 // where the fouled stretch starts
                float line = near - 1.5f - v.Kind.Overhang;
                bool busy = c.Busy();
                bool hardNoRoom = hardStop < d + c.Half + v.Kind.Reach + 1f;
                bool softNoRoom = softStop < d + c.Half + v.Kind.Reach + 1f;
                bool stopFirst = !busy && !hardNoRoom && ((c.StopFirst && !stopRecent) || softNoRoom);
                if (busy || hardNoRoom)
                {
                    if (near < 0.5f)
                        continue;                        // already on it: keep going and clear it
                    target = Mathf.Min(target, StopWithin(line));   // front bumper short of it
                    hardStop = Mathf.Min(hardStop, line);
                    if (c.Moving)
                        v.WaitingForTrain = true;
                    if (near < 10f && blocked > line && c.Stalled)
                        v.HeldAt = c;     // first in line, and the train isn't going anywhere
                }
                else if (stopFirst)
                {
                    // A train standing by (here or at a closely-spaced crossing just ahead): stop once
                    // short of the first track, look, then clear all tracks in one go.
                    if (near < 0.5f)
                        continue;
                    target = Mathf.Min(target, StopWithin(line));
                    softStop = Mathf.Min(softStop, line);
                    if (line < 3f && v.Speed < 0.3f)
                    {
                        if (v.StopAt != c)
                        {
                            v.StopAt = c;
                            v.StopSince = Time.realtimeSinceStartup;
                        }
                        else if (Time.realtimeSinceStartup - v.StopSince > 1.5f)
                        {
                            v.StopDone = c;
                            v.StopDoneAt = v.Odometer;
                            v.StopAt = null;
                        }
                    }
                }
                else
                    target = Mathf.Min(target, Mathf.Max(6f, StopWithin(d) + 6f));   // slow over the rails
            }

            float along = 0f;
            Vector3 dir0;
            Vehicle.LanePoint(v.Current, v.S, out dir0);
            for (int li = v.Leg; li < v.Legs.Count && along < look; li++)
            {
                var (edge, forward) = v.Legs[li];
                float start = li == v.Leg ? v.S : 0f;
                float rest = edge.Length - start;
                // Curves: heading change over the next stretch.
                for (float k = 10f; k <= Mathf.Min(rest, look - along); k += 10f)
                {
                    Vehicle.LanePoint((edge, forward), start + k, out Vector3 dk);
                    float turn = Vector3.Angle(dir0, dk) * Mathf.Deg2Rad;
                    if (turn > 0.05f)
                    {
                        float radius = (along + k) / turn;
                        float vmax = Mathf.Sqrt(2.2f * radius);
                        target = Mathf.Min(target, Mathf.Sqrt(vmax * vmax + 2f * Brake * 0.6f * Mathf.Max(0f, along + k - 10f)));
                    }
                }
                along += rest;
                Node end = forward ? edge.B : edge.A;
                if (li + 1 < v.Legs.Count && end.Edges.Count >= 3)
                    target = Mathf.Min(target, Mathf.Sqrt(JunctionSpeed * JunctionSpeed + 2f * Brake * 0.6f * along));
                // The end of its trip: stop there (behind anyone parked) unless it's a junction,
                // where it carries straight on into its next trip.
                if (li + 1 >= v.Legs.Count && end.Edges.Count < 3)
                    target = Mathf.Min(target, StopWithin(along - ParkGap(end, v)));
            }
            // Stop-sign rules at junctions, and cross-traffic physically blocking our lane (e.g. a
            // vehicle or semi trailer stopped across an intersection waiting for a crossing).
            if (!float.IsPositiveInfinity(stopAt))
                target = Mathf.Min(target, StopWithin(stopAt));
            if (!float.IsPositiveInfinity(crossStop))
                target = Mathf.Min(target, StopWithin(crossStop));
            // The vehicle ahead in the same lane.
            foreach (Vehicle o in _vehicles)
            {
                if (o == v || o.Parked != null && Edge.Flat(o.Front, v.Front) > 30f)
                    continue;
                float gap = GapTo(v, o);
                if (gap < 0f)
                    continue;
                float room = gap - o.Kind.Reach - v.Kind.Overhang - 3f;
                target = Mathf.Min(target, Mathf.Min(StopWithin(room), (o.Parked != null ? 0f : o.Speed) + Mathf.Max(0f, room) * 0.4f));
            }
            return Mathf.Max(0f, target);
        }

        // How far short of the end of its trip a vehicle stops: behind any already parked there.
        private float ParkGap(Node end, Vehicle v)
        {
            float gap = 1f + v.Kind.Overhang;
            foreach (Vehicle o in _vehicles)
                if (o != v && o.Parked == end)
                    gap += o.Kind.Overhang + o.Kind.Reach + 2.5f;
            return gap;
        }

        private static float StopWithin(float d) => d <= 0f ? 0f : Mathf.Sqrt(2f * Brake * 0.7f * d);

        // How far ahead another vehicle (not already in our lane via GapTo) physically lies across
        // our upcoming path — e.g. a car or semi parked across an intersection waiting for a crossing.
        private float CrossObstacle(Vehicle v)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < _vehicles.Count; i++)
            {
                Vehicle o = _vehicles[i];
                if (o == v || o.Root == null || o.Parked != null)
                    continue;
                if (Edge.Flat(v.Front, o.Front) > 45f)
                    continue;
                if (GapTo(v, o) >= 0f)
                    continue;
                float clearance = (v.Kind.Width + o.Kind.Width) * 0.5f + 0.35f;
                for (float d = 2f; d <= 24f; d += 2f)
                {
                    if (d - v.Kind.Overhang - 2f >= best)
                        break;
                    if (!v.PointAhead(d, out Vector3 p, out Vector3 dir))
                        break;
                    // Ignore normal parallel/opposing-lane traffic (handled by GapTo or passing in the other
                    // lane), unless it is stopped dead-center in our lane.
                    float dist = o.DistanceTo(p);
                    if (Mathf.Abs(Vector3.Dot(dir, o.Forward)) > 0.7f)
                    {
                        if (o.Speed >= 0.5f || dist >= 0.9f)
                            continue;
                    }
                    if (dist < clearance && (o.Speed < 1.5f || Edge.Flat(o.Front, p) < d))
                    {
                        best = Mathf.Min(best, d - v.Kind.Overhang - 2f);
                        break;
                    }
                }
            }
            return best;
        }

        // How far ahead o is along v's way (same lane, same direction), or -1 when it isn't ahead.
        internal static float GapTo(Vehicle v, Vehicle o)
        {
            if (o.Parked != null)
            {
                // A parked vehicle stands at the end of v's last leg's node only.
                return -1f;
            }
            float along = 0f;
            for (int li = v.Leg; li < v.Legs.Count && li <= v.Leg + 2; li++)
            {
                var leg = v.Legs[li];
                float start = li == v.Leg ? v.S : 0f;
                if (o.Current.edge == leg.edge && o.Current.forward == leg.forward && o.S > start)
                    return along + (o.S - start);
                along += leg.edge.Length - start;
                if (along > 80f)
                    break;
            }
            return -1f;
        }

        // A new vehicle on a road near the camera, out of the way of the others.
        private void Spawn(Vector3 cam, bool initial)
        {
            float min = initial ? 60f : 220f;
            var near = _net.Edges.Where(e => e.P.Any(p => { float d = Edge.Flat(p, cam); return d < S.Radius && d > min; })).ToList();
            if (near.Count == 0)
                return;
            float roll = Random.value;
            bool semi = Models.Semis.Count > 0 && roll < S.TruckShare;
            bool truck = !semi && Models.Trucks.Count > 0 && roll < S.TruckShare * 2f;
            List<Models.Kind> kinds = semi ? Models.Semis : truck ? Models.Trucks : Models.Cars;
            Models.Kind kind = kinds[Random.Range(0, kinds.Count)];
            for (int tries = 0; tries < 8; tries++)
            {
                Edge e = near[Random.Range(0, near.Count)];
                if (e.Length < kind.Length + 4f)
                    continue;
                bool forward = Random.value < 0.5f;
                float s = Random.Range(kind.Length, e.Length - 2f);
                Vector3 p = Vehicle.LanePoint((e, forward), s, out _);
                float d = Edge.Flat(p, cam);
                if (d < min || d > S.Radius)
                    continue;
                if (_vehicles.Any(o => Edge.Flat(o.Front, p) < 25f))
                    continue;
                var legs = new List<(Edge, bool)> { (e, forward) };
                Node next = forward ? e.B : e.A;
                List<(Edge, bool)> on = Trip(next, TimeWeather.Now.Hours, e);
                if (on != null)
                    legs.AddRange(on);
                var v = new Vehicle(kind, _root, Models.Paints[Random.Range(0, Models.Paints.Length)])
                {
                    Cruise = S.SpeedMph * 0.447f * Random.Range(0.85f, 1.1f) * (semi ? 0.85f : truck ? 0.9f : 1f),
                };
                v.Start(legs, s);
                v.Speed = v.Cruise * 0.8f;
                v.Pose();
                v.SetLamps(_dark);
                _vehicles.Add(v);
                return;
            }
        }

        // At night, real headlight beams on the nearest few vehicles that are moving: a spotlight at
        // each headlight aimed down the road, plus a small warm point light just ahead of each lens
        // so the headlight housings and front of the vehicle glow brightly like real headlights.
        private void Beams(Vector3 cam)
        {
            int n = _dark ? Mathf.Max(0, S.LitVehicles) : 0;
            // Beams and glows ride on a vehicle's body, so they go when that vehicle is cleared away.
            _beams.RemoveAll(b => b == null);
            _glows.RemoveAll(g => g == null);
            _tailGlows.RemoveAll(t => t.l == null);
            while (_beams.Count < n * 2)
            {
                var go = new GameObject("Cruisin Beam");
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(1f, 0.93f, 0.78f);
                l.range = 48f;
                l.spotAngle = 62f;
                l.innerSpotAngle = 30f;
                l.intensity = 7f;
                l.shadows = LightShadows.None;
                _beams.Add(l);
            }
            while (_glows.Count < n * 2)
            {
                var go = new GameObject("Cruisin HeadGlow");
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.90f, 0.70f);
                l.range = 2.6f;
                l.intensity = 2.4f;
                l.shadows = LightShadows.None;
                _glows.Add(l);
            }
            while (_tailGlows.Count < n * 2)
            {
                var go = new GameObject("Cruisin TailGlow");
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(1f, 0.12f, 0.07f);
                l.range = 5.5f;
                l.spotAngle = 110f;
                l.innerSpotAngle = 50f;
                l.intensity = 0.9f;
                l.shadows = LightShadows.None;
                _tailGlows.Add((l, null));
            }
            Models.SetLamps(_dark);
            foreach (Vehicle v in _vehicles)
            {
                v.SetLamps(_dark);
                if (v.Parked != null)
                    v.SetBraking(false);
            }
            var lit = _vehicles.Where(v => v.Parked == null && v.Body != null).OrderBy(v => Edge.Flat(v.Front, cam)).Take(n).ToList();
            int k = 0;
            foreach (Vehicle v in lit)
            {
                Vector3 a, b;
                if (v.HeadLocal.Count >= 2)
                {
                    a = v.HeadLocal[0];
                    b = v.HeadLocal[1];
                }
                else
                {
                    float z = v.Kind.Prefab != null ? v.Kind.Front : v.Kind.Semi ? 4.5f : 2.6f;
                    a = new Vector3(-0.6f, 0.9f, z);
                    b = new Vector3(0.6f, 0.9f, z);
                }
                Transform taOn, tbOn;
                Vector3 ta, tb;
                if (v.TailLocal.Count >= 2 && v.TailLocal[0].on != null && v.TailLocal[1].on != null)
                {
                    (taOn, ta) = v.TailLocal[0];
                    (tbOn, tb) = v.TailLocal[1];
                }
                else
                {
                    taOn = tbOn = v.Trailer != null ? v.Trailer : v.Body;
                    float z = v.Trailer != null ? (v.Kind.TrailerRear != 0f ? v.Kind.TrailerRear - 0.14f : -4.7f) : v.Kind.Rear - 0.14f;
                    float x = v.Trailer != null ? 0.95f : 0.65f;
                    float y = v.Trailer != null ? 1.15f : 0.85f;
                    ta = new Vector3(-x, y, z);
                    tb = new Vector3(x, y, z);
                }
                float tailInt = v.Braking ? 3.0f : 0.9f;
                Aim(_beams[k], v, a);
                Glow(_glows[k], v.Body, a);
                TailGlow(k, v, taOn, ta, tailInt);
                k++;
                Aim(_beams[k], v, b);
                Glow(_glows[k], v.Body, b);
                TailGlow(k, v, tbOn, tb, tailInt);
                k++;
            }
            for (int i = k; i < _beams.Count; i++)
                if (_beams[i].enabled)
                    _beams[i].enabled = false;
            for (int i = k; i < _glows.Count; i++)
                if (_glows[i].enabled)
                    _glows[i].enabled = false;
            for (int i = k; i < _tailGlows.Count; i++)
                if (_tailGlows[i].l.enabled)
                    _tailGlows[i].l.enabled = false;
        }

        private static void Aim(Light l, Vehicle v, Vector3 at)
        {
            l.transform.SetParent(v.Body, false);
            l.transform.localPosition = at;
            l.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            l.enabled = true;
        }

        private static void Glow(Light l, Transform on, Vector3 at)
        {
            l.transform.SetParent(on, false);
            l.transform.localPosition = at;
            l.enabled = true;
        }

        private void TailGlow(int idx, Vehicle v, Transform on, Vector3 at, float intensity)
        {
            Light l = _tailGlows[idx].l;
            l.transform.SetParent(on, false);
            l.transform.localPosition = at;
            l.transform.localRotation = Quaternion.Euler(8f, 180f, 0f);
            l.intensity = intensity;
            l.enabled = true;
            _tailGlows[idx] = (l, v);
        }
    }
}
