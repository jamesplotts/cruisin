using System.Collections.Generic;
using Helpers;
using UnityEngine;

namespace Cruisin
{
    // One car or truck: its trip as a list of road legs, where it is on them, and its models.
    // Positions are game coordinates (the vehicles hang under a root the WorldTransformer moves).
    internal sealed class Vehicle
    {
        private const float Lane = 1.7f;          // keep right of the road's middle
        private const float Crumb = 0.5f;         // breadcrumb spacing for the rear axle and trailer

        public Models.Kind Kind;
        public GameObject Root;
        private Transform _body, _trailer;
        public Transform Body => _body;
        public Transform Trailer => _trailer;

        public List<(Edge edge, bool forward)> Legs = new List<(Edge, bool)>();
        public int Leg;
        public float S;                            // front axle's distance along the current leg
        public float Speed;                        // m/s
        public float Odometer;                     // metres driven, for junction holds
        public float Cruise;
        public Node Destination;                   // where its trip ends
        public Node Parked;                        // standing at a node until ParkedUntil (game seconds)
        public double ParkedUntil;
        public Node LogSite;                       // a log truck: where it brings its logs
        public bool Loaded;                        // ... and whether it still has them
        private Color _trailerPaint;
        public Crossing StopAt, StopDone;          // stop-and-go at a crossing with a train standing by it
        public float StopSince, StopDoneAt = -1000f;
        public Crossing HeldAt;                    // stopped first in line at a crossing a stalled train blocks
        public VehicleSound Sound;                 // while it's one of the nearest few (rides on the body)
        public float HeldFor;                      // seconds waited there
        public bool WaitingForTrain;               // stopped for a moving/approaching train this tick
        public float StuckFor;                     // seconds stopped without a moving train (anti-bottleneck)
        private float _turn = -1f;                 // >= 0 while swinging round to leave the way it came
        private Quaternion _turnFrom, _turnTo;

        // Where the front axle has been, newest first, for the rear axle and trailer to follow.
        private readonly LinkedList<Vector3> _crumbs = new LinkedList<Vector3>();
        private float _sinceCrumb;
        private Vector3 _axles;                    // trailer's axles (semis), dragged along behind the kingpin
        private bool _axlesSet;

        public (Edge edge, bool forward) Current => Legs[Leg];
        public Vector3 Front { get; private set; }
        public Vector3 Forward
        {
            get
            {
                if (_body == null)
                    return Vector3.forward;
                Vector3 f = _body.localRotation * Vector3.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            }
        }

        // Horizontal distance from game-space point p to this vehicle's body (and trailer if semi).
        public float DistanceTo(Vector3 p)
        {
            if (_body == null)
                return float.PositiveInfinity;
            Vector3 fwd = Forward;
            Vector3 a = Front + fwd * Kind.Overhang;
            Vector3 b = Front - fwd * (Kind.Semi ? Kind.Wheelbase + 1.5f : Kind.Reach);
            float d = ToSegment(p, a, b);
            if (_trailer != null && _axlesSet)
            {
                Vector3 king = Front - fwd * (Kind.Wheelbase - Kind.FifthWheel);
                Vector3 tf = king - _axles;
                tf.y = 0f;
                if (tf.sqrMagnitude > 1e-4f)
                {
                    tf.Normalize();
                    d = Mathf.Min(d, ToSegment(p, king + tf * 1.2f, _axles - tf * 2.5f));
                }
            }
            return d;
        }

        private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z);
            var ap = new Vector2(p.x - a.x, p.z - a.z);
            float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (ap - ab * t).magnitude;
        }

        // Point and heading d metres ahead along this vehicle's planned legs (in its lane).
        public bool PointAhead(float d, out Vector3 pos, out Vector3 dir)
        {
            float left = d;
            for (int li = Leg; li < Legs.Count; li++)
            {
                var leg = Legs[li];
                float start = li == Leg ? S : 0f;
                float rest = leg.edge.Length - start;
                if (left <= rest)
                {
                    pos = LanePoint(leg, start + left, out dir,
                        li > 0 ? Legs[li - 1] : ((Edge, bool)?)null,
                        li + 1 < Legs.Count ? Legs[li + 1] : ((Edge, bool)?)null);
                    return true;
                }
                left -= rest;
            }
            pos = Front;
            dir = Forward;
            return false;
        }

        public Vehicle(Models.Kind kind, Transform parent, Color paint)
        {
            Kind = kind;
            Root = new GameObject("Cruisin " + kind.Name) { layer = Models.Layer };
            Root.transform.SetParent(parent, false);
            Color trailerPaint = Models.Paints[Random.Range(0, Models.Paints.Length)];
            _trailerPaint = trailerPaint;
            if (kind.Prefab != null)
            {
                _body = PropVehicles.Make("Body", kind.Prefab, Root.transform, paint).transform;
                AddLamps(_body, kind.PropId, kind.Width, kind.Front, kind.Rear, true);
                if (kind.TrailerPrefab != null)
                {
                    _trailer = PropVehicles.Make("Trailer", kind.TrailerPrefab, Root.transform, trailerPaint).transform;
                    Bounds tb = PropVehicles.LocalBounds(kind.TrailerPrefab);
                    AddLamps(_trailer, kind.TrailerPropId, tb.size.x, tb.max.z, tb.min.z, false);
                }
            }
            else
            {
                _body = Models.Make("Body", kind.Body, Root.transform, paint).transform;
                if (kind.Semi && kind.Trailer != null)
                    _trailer = Models.Make("Trailer", kind.Trailer, Root.transform, trailerPaint).transform;
            }
        }

        // Lamps: glowing lenses over the model's own headlights, tail lights and marker lights (from
        // LampData, measured off the pack's lamp meshes), or simple ones where a model isn't listed.
        // Headlights and markers glow from dusk to dawn; tail lights glow at night and much brighter
        // whenever the vehicle brakes or stands in traffic, day or night.
        private readonly List<GameObject> _heads = new List<GameObject>();
        private readonly List<GameObject> _markers = new List<GameObject>();
        private readonly List<MeshRenderer> _tails = new List<MeshRenderer>();
        public readonly List<Vector3> HeadLocal = new List<Vector3>();   // headlight centres on the body
        public readonly List<(Transform on, Vector3 at)> TailLocal = new List<(Transform, Vector3)>();   // rear taillight glow points (trailer for semis, body otherwise)
        private bool _night, _braking;
        public bool Braking => _braking;

        private void AddLamps(Transform on, string propId, float width, float front, float rear, bool heads)
        {
            // For a semi, the trailer's rear taillights replace the tractor's for rear glow point lights.
            if (!heads)
                TailLocal.Clear();
            if (propId != null && LampData.ByModel.TryGetValue(propId, out Lamp[] lamps))
            {
                foreach (Lamp l in lamps)
                {
                    var at = new Vector3(l.X, l.Y, l.Z);
                    var size = new Vector3(l.SX, l.SY, l.SZ);
                    switch (l.Kind)
                    {
                        case 0:
                            if (!heads)
                                break;
                            // Nudge slightly forward with a rounded bulb depth so the glowing lens clears
                            // the bezel and reads as a bright headlight point from angled/overhead views.
                            var bulbSize = new Vector3(Mathf.Max(size.x, 0.22f), Mathf.Max(size.y, 0.22f), Mathf.Max(size.z, 0.14f));
                            _heads.Add(Lamp(on, Models.Headlight, at + new Vector3(0f, 0f, 0.04f), bulbSize));
                            HeadLocal.Add(at + new Vector3(0f, 0f, 0.14f));
                            break;
                        case 1:
                            if (size.x >= size.z)
                            {
                                // Rear-facing taillight: nudge slightly back with rounded bulb depth so it reads cleanly from above/behind.
                                var tailSize = new Vector3(Mathf.Max(size.x, 0.16f), Mathf.Max(size.y, 0.14f), Mathf.Max(size.z, 0.10f));
                                _tails.Add(Lamp(on, Models.Tail, at + new Vector3(0f, 0f, -0.03f), tailSize).GetComponent<MeshRenderer>());
                                if (TailLocal.Count < 2)
                                    TailLocal.Add((on, at + new Vector3(0f, 0f, -0.14f)));
                            }
                            else
                                _tails.Add(Lamp(on, Models.Tail, at, size).GetComponent<MeshRenderer>());
                            break;
                        case 2:
                            _markers.Add(Lamp(on, Models.Tail, at, size, false));
                            break;
                        default:
                            _markers.Add(Lamp(on, Models.Amber, at, size, false));
                            break;
                    }
                }
            }
            else
            {
                float x = Mathf.Max(0.4f, width * 0.5f - 0.28f);
                foreach (float side in new[] { -1f, 1f })
                {
                    if (heads)
                    {
                        var at = new Vector3(side * x, 0.95f, front + 0.02f);
                        _heads.Add(Lamp(on, Models.Headlight, at, new Vector3(0.22f, 0.22f, 0.14f)));
                        HeadLocal.Add(at + new Vector3(0f, 0f, 0.12f));
                    }
                    var tat = new Vector3(side * (x + 0.1f), 0.8f, rear - 0.03f);
                    _tails.Add(Lamp(on, Models.Tail, tat, new Vector3(0.16f, 0.14f, 0.10f)).GetComponent<MeshRenderer>());
                    TailLocal.Add((on, tat + new Vector3(0f, 0f, -0.11f)));
                }
            }
            Apply();
        }

        // Round lenses for head and tail lights; small markers are plain boxes (a trailer has dozens).
        private static GameObject Lamp(Transform on, Material m, Vector3 at, Vector3 size, bool round = true)
        {
            GameObject g = GameObject.CreatePrimitive(round ? PrimitiveType.Sphere : PrimitiveType.Cube);
            Object.Destroy(g.GetComponent<Collider>());
            g.name = "Lamp";
            g.layer = Models.Layer;
            g.transform.SetParent(on, false);
            g.transform.localPosition = at;
            g.transform.localScale = size;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return g;
        }

        // Same tractor, another trailer (a log truck leaving its logs behind).
        public void SwapTrailer(Models.Kind kind)
        {
            if (kind?.TrailerPrefab == null || _trailer == null)
                return;
            Transform old = _trailer;
            _markers.RemoveAll(g => g == null || g.transform.IsChildOf(old));
            _tails.RemoveAll(r => r == null || r.transform.IsChildOf(old));
            TailLocal.RemoveAll(t => t.on == null || t.on == old);
            Object.Destroy(old.gameObject);
            Kind = kind;
            _trailer = PropVehicles.Make("Trailer", kind.TrailerPrefab, Root.transform, _trailerPaint).transform;
            Bounds tb = PropVehicles.LocalBounds(kind.TrailerPrefab);
            AddLamps(_trailer, kind.TrailerPropId, tb.size.x, tb.max.z, tb.min.z, false);
            _axlesSet = false;
            Pose();
        }

        public void SetLamps(bool on)
        {
            if (on == _night)
                return;
            _night = on;
            Apply();
        }

        public void SetBraking(bool on)
        {
            if (on == _braking)
                return;
            _braking = on;
            Apply();
        }

        private void Apply()
        {
            foreach (GameObject g in _heads)
                if (g != null && g.activeSelf != _night)
                    g.SetActive(_night);
            foreach (GameObject g in _markers)
                if (g != null && g.activeSelf != _night)
                    g.SetActive(_night);
            bool tail = _night || _braking;
            Material m = _braking ? Models.Brake : Models.Tail;
            foreach (MeshRenderer r in _tails)
            {
                if (r == null)
                    continue;
                if (r.gameObject.activeSelf != tail)
                    r.gameObject.SetActive(tail);
                if (r.sharedMaterial != m)
                    r.sharedMaterial = m;
            }
        }

        public void Destroy()
        {
            if (Root != null)
                Object.Destroy(Root);
            Root = null;
        }

        // Starts a trip with the front axle s metres along the first leg; the road behind is laid as
        // breadcrumbs so the rear axle and trailer start in line.
        public void Start(List<(Edge, bool)> legs, float s)
        {
            Legs = legs;
            Leg = 0;
            S = s;
            Destination = EndOf(legs);
            Front = LaneHere(S);
            LanePoint(Legs[0], S, out Vector3 dir);
            _crumbs.Clear();
            float behind = Kind.Trail;
            for (float d = 0f; d <= behind; d += Crumb)
                _crumbs.AddLast(S - d >= 0f ? LaneHere(S - d) : Front - dir * d);
            _sinceCrumb = 0f;
            _axlesSet = false;
        }

        // On from the end of one trip into the next without stopping: the breadcrumbs stay.
        public void Continue(List<(Edge, bool)> legs)
        {
            Destination = EndOf(legs);
            Legs = legs;
            Leg = 0;
            S = 0f;
        }

        // A new trip from where it's parked: back the way it came when that's the way out.
        public void Leave(List<(Edge, bool)> legs)
        {
            Quaternion before = _body.rotation;
            Parked = null;
            Start(legs, Mathf.Min(4f, legs[0].Item1.Length * 0.5f));
            Pose();
            if (Quaternion.Angle(before, _body.rotation) > 30f)
            {
                _turnFrom = before;
                _turnTo = _body.rotation;
                _turn = 0f;
            }
        }

        // Turns round where it stands and heads off on a new trip, the first leg back along this road.
        public void UTurn(List<(Edge, bool)> legs, float s)
        {
            Quaternion before = _body.rotation;
            HeldAt = null;
            HeldFor = 0f;
            Speed = 0f;
            Start(legs, s);
            Pose();
            _turnFrom = before;
            _turnTo = _body.rotation;
            _turn = 0f;
        }

        public bool Turning => _turn >= 0f;

        private static Node EndOf(List<(Edge edge, bool forward)> legs)
        {
            var last = legs[legs.Count - 1];
            return last.forward ? last.edge.B : last.edge.A;
        }

        // Front axle point on a leg, in the right-hand lane. The lane follows the road's heading
        // smoothed over a few metres, carried on into the legs before and after when they're known, so
        // it runs straight on through joins (bridges) and junctions it goes straight over. It eases to
        // the middle only at a dead end, or at a junction where the route turns (or isn't known).
        public static Vector3 LanePoint((Edge edge, bool forward) leg, float s, out Vector3 dir,
            (Edge edge, bool forward)? prev = null, (Edge edge, bool forward)? next = null)
        {
            Edge e = leg.edge;
            Vector3 p = Center(leg, s);
            const float look = 4f;
            dir = Along(leg, s + look, prev, next) - Along(leg, s - look, prev, next);
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f)
            {
                e.At(leg.forward ? s : e.Length - s, out dir);
                if (!leg.forward)
                    dir = -dir;
            }
            else
                dir.Normalize();
            float ease = 1f;
            Node start = leg.forward ? e.A : e.B, end = leg.forward ? e.B : e.A;
            if (s < 8f && Eases(start, prev, leg, true))
                ease = Mathf.Min(ease, Mathf.Clamp01(s / 8f));
            if (e.Length - s < 8f && Eases(end, next, leg, false))
                ease = Mathf.Min(ease, Mathf.Clamp01((e.Length - s) / 8f));
            var right = new Vector3(dir.z, 0f, -dir.x);
            return p + right * (Lane * ease);
        }

        // The road's middle this far along a leg.
        private static Vector3 Center((Edge edge, bool forward) leg, float s)
        {
            Edge e = leg.edge;
            return e.At(leg.forward ? s : e.Length - s, out _);
        }

        // The road's middle this far along a leg, running on into the leg before or after.
        private static Vector3 Along((Edge edge, bool forward) leg, float s,
            (Edge edge, bool forward)? prev, (Edge edge, bool forward)? next)
        {
            if (s > leg.edge.Length && next.HasValue)
                return Center(next.Value, Mathf.Min(s - leg.edge.Length, next.Value.edge.Length));
            if (s < 0f && prev.HasValue)
                return Center(prev.Value, Mathf.Max(0f, prev.Value.edge.Length + s));
            return Center(leg, Mathf.Clamp(s, 0f, leg.edge.Length));
        }

        // Ease to the road's middle at this end of a leg? At a dead end, and at a junction unless the
        // route is known to go straight over it. Not where two roads simply join (a bridge, a bend).
        private static bool Eases(Node n, (Edge edge, bool forward)? other, (Edge edge, bool forward) leg, bool atStart)
        {
            if (n.Edges.Count <= 1)
                return true;
            if (n.Edges.Count == 2)
                return false;
            if (!other.HasValue)
                return true;
            return atStart ? Turns(other.Value, leg) : Turns(leg, other.Value);
        }

        // Does the route turn (rather than carry straight on) going from one leg into the next?
        internal static bool Turns((Edge edge, bool forward) into, (Edge edge, bool forward) outOf)
        {
            Vector3 a = Center(into, into.edge.Length) - Center(into, Mathf.Max(0f, into.edge.Length - 6f));
            Vector3 b = Center(outOf, Mathf.Min(6f, outOf.edge.Length)) - Center(outOf, 0f);
            a.y = b.y = 0f;
            if (a.sqrMagnitude < 1e-4f || b.sqrMagnitude < 1e-4f)
                return true;
            return Vector3.Angle(a, b) >= 25f;
        }

        // Front axle point at s along the current leg, with its neighbours known.
        private Vector3 LaneHere(float s) =>
            LanePoint(Current, s, out _,
                Leg > 0 ? Legs[Leg - 1] : ((Edge, bool)?)null,
                Leg + 1 < Legs.Count ? Legs[Leg + 1] : ((Edge, bool)?)null);

        // Moves on by the speed; returns false when it has reached the end of its trip.
        public bool Advance(float dt)
        {
            if (_turn >= 0f)
            {
                _turn += dt / 3f;
                _body.rotation = Quaternion.Slerp(_turnFrom, _turnTo, Mathf.SmoothStep(0f, 1f, _turn));
                if (_turn >= 1f)
                    _turn = -1f;
                return true;
            }
            float step = Speed * dt;
            S += step;
            Odometer += step;
            while (S > Current.edge.Length)
            {
                if (Leg + 1 >= Legs.Count)
                {
                    S = Current.edge.Length;
                    Speed = 0f;
                    Move(step);
                    return false;
                }
                S -= Current.edge.Length;
                Leg++;
            }
            Move(step);
            return true;
        }

        private void Move(float step)
        {
            Front = LaneHere(S);
            if (Kind.Semi)
                Front += Swing();
            _sinceCrumb += step;
            if (_sinceCrumb >= Crumb)
            {
                _crumbs.AddFirst(Front);
                _sinceCrumb = 0f;
                float keep = Kind.Trail / Crumb + 4;
                while (_crumbs.Count > keep)
                    _crumbs.RemoveLast();
            }
            Pose();
        }

        // A semi swings wide through a junction turn so its trailer's wheels stay on the road: the
        // tractor runs on out into the junction and over toward the far side before it turns,
        // most for a right turn (where it uses the other lane), less for a left.
        private const float SwingReach = 15f;

        private Vector3 Swing()
        {
            Edge e = Current.edge;
            float toEnd = e.Length - S;
            if (toEnd < SwingReach && Leg + 1 < Legs.Count && (Current.forward ? e.B : e.A).Edges.Count >= 3)
                return SwingAt(Current, Legs[Leg + 1], toEnd);
            if (S < SwingReach && Leg > 0 && (Current.forward ? e.A : e.B).Edges.Count >= 3)
                return SwingAt(Legs[Leg - 1], Current, S);
            return Vector3.zero;
        }

        private static Vector3 SwingAt((Edge edge, bool forward) into, (Edge edge, bool forward) outOf, float from)
        {
            LanePoint(into, Mathf.Max(0f, into.edge.Length - 6f), out Vector3 dIn);
            LanePoint(outOf, Mathf.Min(6f, outOf.edge.Length), out Vector3 dOut);
            dIn.y = dOut.y = 0f;
            if (dIn.sqrMagnitude < 1e-4f || dOut.sqrMagnitude < 1e-4f)
                return Vector3.zero;
            dIn.Normalize();
            dOut.Normalize();
            if (Vector3.Angle(dIn, dOut) < 25f)
                return Vector3.zero;
            bool right = Vector3.Dot(dOut, new Vector3(dIn.z, 0f, -dIn.x)) > 0f;
            float bump = 0.5f * (1f + Mathf.Cos(Mathf.PI * Mathf.Clamp01(from / SwingReach)));
            // dIn - dOut points out across the corner, away from where the turn goes.
            return (dIn - dOut) * ((right ? 2.3f : 1.2f) * bump);
        }

        // A point this far behind the front axle along where it has driven.
        private Vector3 BehindBy(float d)
        {
            Vector3 prev = Front;
            float left = d;
            foreach (Vector3 c in _crumbs)
            {
                float seg = Edge.Flat(prev, c);
                if (seg >= left && seg > 1e-4f)
                    return Vector3.Lerp(prev, c, left / seg);
                left -= seg;
                prev = c;
            }
            return prev;
        }

        public void Pose()
        {
            Vector3 f = Ground(Front);
            Vector3 r = Ground(BehindBy(Kind.Wheelbase));
            Vector3 fwd = f - r;
            if (fwd.sqrMagnitude < 1e-4f)
                return;
            fwd.Normalize();
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
            // The model's origin sits RearAxle metres along from its rear axle.
            _body.localPosition = r - fwd * Kind.RearAxle;
            _body.localRotation = rot;
            if (_trailer != null)
            {
                // The kingpin rides on the tractor's fifth wheel; the trailer's axles are dragged after it,
                // so they cut inside a turn as a real trailer's do.
                Vector3 king = r + fwd * Kind.FifthWheel;
                float gap = Kind.TrailerWheelbase;
                if (!_axlesSet)
                {
                    _axles = Ground(BehindBy(Kind.Wheelbase - Kind.FifthWheel + gap));
                    _axlesSet = true;
                }
                else
                {
                    Vector3 back = _axles - king;
                    back.y = 0f;
                    if (back.sqrMagnitude < 1e-4f)
                        back = -fwd;
                    Vector3 target = king + back.normalized * gap;
                    target.y = BehindBy(Kind.Wheelbase - Kind.FifthWheel + gap).y;
                    _axles = Ground(target);
                }
                Vector3 tf = king - _axles;
                if (tf.sqrMagnitude > 1e-4f)
                {
                    tf.Normalize();
                    _trailer.localRotation = Quaternion.LookRotation(tf, Vector3.up);
                    _trailer.localPosition = king - tf * Kind.TrailerKingpin;
                }
            }
        }

        // Height of the ground under a point (from the loaded terrain), else the road's own height.
        internal static Vector3 Ground(Vector3 game)
        {
            Vector3 w = WorldTransformer.GameToWorld(game);
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null || t.terrainData == null)
                    continue;
                Vector3 o = t.GetPosition(), size = t.terrainData.size;
                if (w.x < o.x || w.z < o.z || w.x > o.x + size.x || w.z > o.z + size.z)
                    continue;
                // Follow terrain on normal roads, and blend smoothly back to road/deck height when
                // terrain drops away under a bridge (no abrupt 1 m step at bridge abutments).
                float h = t.SampleHeight(w) + o.y;
                if (h >= w.y)
                {
                    if (h < w.y + 4f)
                        w.y = h;
                }
                else
                {
                    float drop = w.y - h;
                    if (drop < 0.6f)
                        w.y = Mathf.Lerp(h, w.y, Mathf.Clamp01((drop - 0.15f) / 0.45f));
                }
                return WorldTransformer.WorldToGame(w);
            }
            return game;
        }
    }
}
