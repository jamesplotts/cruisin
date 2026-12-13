"""Lamp table for Cruisin' from the MM Vehicles Pack's own lamp meshes.

Input: JSON of lamp clusters per model (centre, min, max in the model's own coordinates), made by
reading the pack's Lights_Head / Lights_Tail / Lights_Amber LOD0 meshes. Output: Cruisin/LampData.cs.

Kinds: 0 headlight, 1 tail/brake light, 2 red marker (trailers), 3 amber marker / ID light.
Left out: tiny bits (< 2 cm), the air-hose couplers ("glad hands", small cubes by the middle),
and red parts that aren't at the back.
"""
import json, sys

def size(c):
    return [b - a for a, b in zip(c['min'], c['max'])]

def classify(name, lamps):
    out = []
    trailer = 'trailer' in name
    tails = lamps.get('Lights_Tail', [])
    rear = min((c['c'][2] for c in tails), default=None)
    for c in lamps.get('Lights_Head', []):
        out.append((0, c))
    for c in tails:
        s = size(c)
        if max(s) < 0.02:
            continue
        z = c['c'][2]
        if rear is not None and z <= rear + 0.4:
            out.append((1 if c['c'][1] < 2.0 else 2, c))
        elif trailer and rear is not None and z <= rear + 1.0:
            out.append((2, c))
    for c in lamps.get('Lights_Amber', []):
        s = size(c)
        if max(s) < 0.02:
            continue
        x, y, _ = c['c']
        if min(s) >= 0.025 and max(s) <= 0.08 and abs(x) <= 0.15 and y < 2.2:
            continue   # glad hand
        out.append((3, c))
    return out

def main(src, dst):
    data = json.load(open(src))
    lines = []
    for name in sorted(data):
        rows = []
        for kind, c in classify(name, data[name]):
            x, y, z = c['c']
            sx, sy, sz = (max(0.03, v * 1.12 + 0.012) for v in size(c))
            rows.append(f'new Lamp({kind}, {x:.3f}f, {y:.3f}f, {z:.3f}f, {sx:.3f}f, {sy:.3f}f, {sz:.3f}f)')
        lines.append(f'            ["{name}"] = new[]\n            {{\n                ' + ',\n                '.join(rows) + ',\n            },')
        kinds = [k for k, _ in classify(name, data[name])]
        print(name, {n: kinds.count(i) for i, n in enumerate(['head', 'tail', 'red', 'amber'])})
    cs = '''// Made by tools/build_lamps.py from the MM Vehicles Pack's lamp meshes. Don't edit by hand.
using System.Collections.Generic;

namespace Cruisin
{
    internal readonly struct Lamp
    {
        public readonly int Kind;          // 0 headlight, 1 tail/brake, 2 red marker, 3 amber marker
        public readonly float X, Y, Z;     // centre, the model's own coordinates
        public readonly float SX, SY, SZ;  // size of the glowing lens

        public Lamp(int kind, float x, float y, float z, float sx, float sy, float sz)
        {
            Kind = kind; X = x; Y = y; Z = z; SX = sx; SY = sy; SZ = sz;
        }
    }

    internal static class LampData
    {
        internal static readonly Dictionary<string, Lamp[]> ByModel = new Dictionary<string, Lamp[]>
        {
''' + '\n'.join(lines) + '''
        };
    }
}
'''
    open(dst, 'w').write(cs)

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
