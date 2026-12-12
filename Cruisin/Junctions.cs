using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Cruisin
{
    // Stop-sign rules at junctions of three or more roads. A vehicle coming up to one waits at the
    // stop line until it holds the junction; vehicles take turns in the order they arrived. Several
    // can hold it at once only when they come in by the same road and leave by the same road (one
    // following another). A hold ends once the vehicle's tail is clear of the junction, or after a
    // while in case something gets stuck.
    internal static class Junctions
    {
        internal const float StopLine = 11f;      // stop this far short of the junction's middle
        private const float Approach = 30f;       // start queueing this close
        private const float HoldLimit = 25f;      // seconds before a hold lapses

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
        internal static float Limit(Vehicle v)
        {
            float now = Time.realtimeSinceStartup;
            // Lapse holds: tail clear, or held too long.
            foreach (State s in States.Values)
                s.Holders.RemoveAll(h => h.v == v && (v.Odometer >= h.until || now - h.since > HoldLimit));

            // The next junction on its way, how far off, and the roads in and out.
            float along = 0f;
            for (int li = v.Leg; li < v.Legs.Count; li++)
            {
                var (edge, forward) = v.Legs[li];
                along += li == v.Leg ? edge.Length - v.S : edge.Length;
                if (along > Approach)
                    break;
                Node end = forward ? edge.B : edge.A;
                if (end.Edges.Count < 3)
                    continue;
                Edge to = li + 1 < v.Legs.Count ? v.Legs[li + 1].edge : null;   // null: its trip ends here and it picks a way on
                if (!States.TryGetValue(end, out State st))
                    States[end] = st = new State();
                if (st.Holders.Any(h => h.v == v))
                    return float.PositiveInfinity;
                if (!st.Queue.Contains(v))
                    st.Queue.Add(v);
                st.Queue.RemoveAll(q => q == null || q.Root == null);
                st.Holders.RemoveAll(h => h.v == null || h.v.Root == null || now - h.since > HoldLimit);
                bool first = st.Queue[0] == v;
                bool sameWay = st.Holders.Count > 0 && st.Holders.All(h => h.from == edge && h.to == to);
                if ((st.Holders.Count == 0 && first) || sameWay)
                {
                    st.Queue.Remove(v);
                    st.Holders.Add((v, edge, to, v.Odometer + along + v.Kind.Length + 10f, now));
                    return float.PositiveInfinity;
                }
                return along - StopLine;
            }
            return float.PositiveInfinity;
        }
    }
}
