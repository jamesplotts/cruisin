using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Cruisin
{
    // Stop-sign rules at junctions of three or more roads. A vehicle coming up to one waits at the
    // stop line until it holds the junction; vehicles take turns in the order they arrived. Several
    // can hold it at once only when they come in by the same road and leave by the same road (one
    // following another). A hold ends once the vehicle's tail is clear of the junction (and it is
    // no longer physically inside the intersection), or after a while if something gets stuck outside.
    internal static class Junctions
    {
        internal const float StopLine = 11f;          // stop this far short of the junction's middle
        private const float Approach = 30f;           // start queueing this close
        private const float HoldLimit = 25f;          // seconds before a hold lapses (when outside the box)
        private const float CrossingApproach = 30f;   // queue this far short of a crossing just before a junction
        private const float Scan = 90f;               // how far ahead to look for a junction (and crossings before it)
        private const float BoxRadius = 6.5f;         // intersection footprint: no cross traffic while occupied

        private sealed class State
        {
            public readonly List<Vehicle> Queue = new List<Vehicle>();
            public readonly List<(Vehicle v, Edge from, Edge to, float until, float since)> Holders = new List<(Vehicle, Edge, Edge, float, float)>();
        }

        private static readonly Dictionary<Node, State> States = new Dictionary<Node, State>();

        internal static void Clear() => States.Clear();

        internal static void Forget(Vehicle v)
        {
            foreach (State s in States.Values)
            {
                s.Queue.Remove(v);
                s.Holders.RemoveAll(h => h.v == v);
            }
        }

        // How far ahead the vehicle may go before the next junction: a stop-line distance when it
        // has to wait there, else infinity. Called every tick for each moving vehicle.
        // It never waits on the rails: when waiting at the stop line would leave any of it on a grade
        // crossing (a T just past the tracks), it queues and waits short of the crossing instead.
        internal static float Limit(Vehicle v, IReadOnlyList<Vehicle> all)
        {
            float now = Time.realtimeSinceStartup;
            // Lapse holds once tail is clear, or after HoldLimit when the vehicle isn't sitting inside the box.
            foreach (var kv in States)
            {
                Node node = kv.Key;
                kv.Value.Holders.RemoveAll(h => h.v == v &&
                    (v.Odometer >= h.until || (now - h.since > HoldLimit && v.DistanceTo(node.Pos) > BoxRadius)));
            }

            // The next junction on its way, how far off, the roads in and out, and any crossings before it.
            float along = 0f;
            var crossings = new List<(float near, float far, Crossing c)>();
            for (int li = v.Leg; li < v.Legs.Count; li++)
            {
                var (edge, forward) = v.Legs[li];
                float start = li == v.Leg ? v.S : 0f;
                foreach (Crossing c in edge.Crossings)
                {
                    float cs = forward ? c.S : edge.Length - c.S;
                    float far = along + cs + c.Half - start;
                    if (far > 0f)
                        crossings.Add((along + cs - c.Half - start, far, c));
                }
                along += edge.Length - start;
                if (along > Scan)
                    break;
                Node end = forward ? edge.B : edge.A;
                if (end.Edges.Count < 3)
                    continue;
                // Where it waits: the stop line, or short of a crossing it would otherwise stand on.
                float stop = along - StopLine;
                bool moved = false;
                foreach (var (near, far, _) in crossings.OrderByDescending(x => x.near))
                {
                    if (near < 0.5f)
                        break;     // already on it: clear it and wait at the stop line
                    if (far > stop - v.Kind.Reach - 1f && near < stop + v.Kind.Overhang + 1f)
                    {
                        stop = near - 1.5f - v.Kind.Overhang;
                        moved = true;
                    }
                }
                // Already past the stop line (committed into the junction): never freeze inside it.
                if (stop <= 0.5f)
                    return float.PositiveInfinity;

                bool crossingBlocked = crossings.Any(x => x.near >= 0.5f && x.c.Busy());
                if (!crossingBlocked && li + 1 < v.Legs.Count)
                {
                    // Don't pull into the junction if a busy crossing just past it would leave us parked across the box.
                    var (nextEdge, nextFwd) = v.Legs[li + 1];
                    foreach (Crossing c in nextEdge.Crossings)
                    {
                        float cs = nextFwd ? c.S : nextEdge.Length - c.S;
                        if (cs - c.Half < v.Kind.Length + 5f && c.Busy())
                        {
                            crossingBlocked = true;
                            break;
                        }
                    }
                }

                if (!States.TryGetValue(end, out State st))
                    States[end] = st = new State();

                if (crossingBlocked)
                {
                    // Don't hog the junction (or jump the queue) while stopped for a train.
                    st.Queue.Remove(v);
                    st.Holders.RemoveAll(h => h.v == v);
                    return stop;
                }

                if (stop > (moved ? CrossingApproach : Approach - StopLine))
                    break;

                Edge to = li + 1 < v.Legs.Count ? v.Legs[li + 1].edge : null;   // null: its trip ends here and it picks a way on
                if (st.Holders.Any(h => h.v == v))
                    return float.PositiveInfinity;

                if (!st.Queue.Contains(v))
                    st.Queue.Add(v);

                st.Queue.RemoveAll(q => q == null || q.Root == null || q.Parked != null || !Approaching(q, end));
                st.Holders.RemoveAll(h => h.v == null || h.v.Root == null || h.v.Parked != null ||
                    (now - h.since > HoldLimit && h.v.DistanceTo(end.Pos) > BoxRadius));

                // Never release conflicting traffic while any vehicle is physically inside the intersection box.
                bool sameWay = to != null && st.Holders.Count > 0 &&
                    st.Holders.All(h => h.from == edge && h.to == to && h.v.Speed > 0.5f);
                bool boxOccupied = all.Any(o => o != v && o.Root != null && o.Parked == null &&
                    !(sameWay && st.Holders.Any(h => h.v == o)) && o.DistanceTo(end.Pos) < BoxRadius);

                if (!boxOccupied)
                {
                    if (sameWay)
                    {
                        st.Queue.Remove(v);
                        st.Holders.Add((v, edge, to, v.Odometer + along + v.Kind.Length + 10f, now));
                        return float.PositiveInfinity;
                    }
                    if (st.Holders.Count == 0 && !HasAhead(v, all, along))
                    {
                        // Pick the first queued vehicle that isn't stuck behind another car on its own approach.
                        Vehicle first = st.Queue.FirstOrDefault(q => !HasAhead(q, all, DistanceToNode(q, end)));
                        if (first == v)
                        {
                            st.Queue.Remove(v);
                            st.Holders.Add((v, edge, to, v.Odometer + along + v.Kind.Length + 10f, now));
                            return float.PositiveInfinity;
                        }
                    }
                }
                return stop;
            }
            return float.PositiveInfinity;
        }

        // True when another vehicle is ahead of v on the same approach before the junction.
        private static bool HasAhead(Vehicle v, IReadOnlyList<Vehicle> all, float toNode)
        {
            if (toNode <= 0f)
                return false;
            for (int i = 0; i < all.Count; i++)
            {
                Vehicle o = all[i];
                if (o == v || o.Root == null || o.Parked != null)
                    continue;
                float g = Traffic.GapTo(v, o);
                if (g >= 0f && g < toNode)
                    return true;
            }
            return false;
        }

        private static bool Approaching(Vehicle v, Node target) => DistanceToNode(v, target) > 0f;

        private static float DistanceToNode(Vehicle v, Node target)
        {
            float along = 0f;
            for (int li = v.Leg; li < v.Legs.Count; li++)
            {
                var (edge, forward) = v.Legs[li];
                along += li == v.Leg ? edge.Length - v.S : edge.Length;
                if (along > Scan)
                    return -1f;
                if ((forward ? edge.B : edge.A) == target)
                    return along;
            }
            return -1f;
        }
    }
}
