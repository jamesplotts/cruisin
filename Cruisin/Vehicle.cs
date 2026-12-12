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

        public List<(Edge edge, bool forward)> Legs = new List<(Edge, bool)>();
        public int Leg;
        public float S;                            // front axle's distance along the current leg
        public float Speed;                        // m/s
        public float Cruise;
        public Node Parked;                        // standing at a node until ParkedUntil (game seconds)
        public double ParkedUntil;
        private float _turn = -1f;                 // >= 0 while swinging round to leave the way it came
        private Quaternion _turnFrom, _turnTo;

        // Where the front axle has been, newest first, for the rear axle and trailer to follow.
        private readonly LinkedList<Vector3> _crumbs = new LinkedList<Vector3>();
        private float _sinceCrumb;

        public (Edge edge, bool forward) Current => Legs[Leg];
        public Vector3 Front { get; private set; }

        public Vehicle(Models.Kind kind, Transform parent, Color paint)
        {
            Kind = kind;
            Root = new GameObject("Cruisin " + kind.Name) { layer = Models.Layer };
            Root.transform.SetParent(parent, false);
            _body = Models.Make("Body", kind.Body, Root.transform, paint).transform;
            if (kind.Semi && kind.Trailer != null)
                _trailer = Models.Make("Trailer", kind.Trailer, Root.transform, Models.Paints[Random.Range(0, Models.Paints.Length)]).transform;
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
            Front = LanePoint(Legs[0], S, out Vector3 dir);
            _crumbs.Clear();
            float behind = Kind.Wheelbase + 9f;
            for (float d = 0f; d <= behind; d += Crumb)
                _crumbs.AddLast(S - d >= 0f ? LanePoint(Legs[0], S - d, out _) : Front - dir * d);
            _sinceCrumb = 0f;
        }

        // On from the end of one trip into the next without stopping: the breadcrumbs stay.
        public void Continue(List<(Edge, bool)> legs)
        {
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

        public bool Turning => _turn >= 0f;

        // Front axle point on a leg, in the right-hand lane, easing to the middle near junctions and ends.
        public static Vector3 LanePoint((Edge edge, bool forward) leg, float s, out Vector3 dir)
        {
            Edge e = leg.edge;
            float d = leg.forward ? s : e.Length - s;
            Vector3 p = e.At(d, out dir);
            if (!leg.forward)
                dir = -dir;
            float ease = Mathf.Clamp01(Mathf.Min(s, e.Length - s) / 8f);
            var right = new Vector3(dir.z, 0f, -dir.x);
            return p + right * (Lane * ease);
        }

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
            Front = LanePoint(Current, S, out _);
            _sinceCrumb += step;
            if (_sinceCrumb >= Crumb)
            {
                _crumbs.AddFirst(Front);
                _sinceCrumb = 0f;
                float keep = (Kind.Wheelbase + 9f) / Crumb + 4;
                while (_crumbs.Count > keep)
                    _crumbs.RemoveLast();
            }
            Pose();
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
                Vector3 k = r + fwd * 0.2f;                                   // kingpin over the drive axle
                Vector3 t = Ground(BehindBy(Kind.Wheelbase + 6.5f));          // trailer axles
                Vector3 tf = k - t;
                if (tf.sqrMagnitude > 1e-4f)
                {
                    tf.Normalize();
                    _trailer.localRotation = Quaternion.LookRotation(tf, Vector3.up);
                    _trailer.localPosition = k - tf * Kind.TrailerKingpin;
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
                float h = t.SampleHeight(w) + o.y;
                if (Mathf.Abs(h - w.y) < 4f)
                    w.y = h;
                return WorldTransformer.WorldToGame(w);
            }
            return game;
        }
    }
}
