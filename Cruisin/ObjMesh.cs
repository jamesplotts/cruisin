using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cruisin
{
    // Wavefront OBJ reader for triangulated meshes in Blender axes (+Y forward, +Z up).
    // Swaps Y and Z for Unity (+Z forward, +Y up) and reverses triangle winding so outward faces stay outward.
    internal sealed class ObjMesh
    {
        public Mesh Mesh;
        public List<string> Materials = new List<string>();

        private readonly struct CornerKey : IEquatable<CornerKey>
        {
            public readonly int V;
            public readonly int T;
            public readonly int N;

            public CornerKey(int v, int t, int n)
            {
                V = v;
                T = t;
                N = n;
            }

            public bool Equals(CornerKey other) => V == other.V && T == other.T && N == other.N;
            public override bool Equals(object obj) => obj is CornerKey other && Equals(other);
            public override int GetHashCode() => ((V * 397) ^ T) * 397 ^ N;
        }

        public static ObjMesh Read(string path, string name)
        {
            var positions = new List<Vector3>();
            var texCoords = new List<Vector2>();
            var normals = new List<Vector3>();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var norms = new List<Vector3>();
            var lookup = new Dictionary<CornerKey, int>();
            var submeshes = new List<List<int>>();
            var result = new ObjMesh();
            List<int> current = null;

            foreach (string raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.Length < 2 || line[0] == '#')
                    continue;
                string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                switch (p[0])
                {
                    case "v":
                        positions.Add(new Vector3(F(p[1]), F(p[3]), F(p[2])));
                        break;
                    case "vt":
                        texCoords.Add(new Vector2(F(p[1]), F(p[2])));
                        break;
                    case "vn":
                        normals.Add(new Vector3(F(p[1]), F(p[3]), F(p[2])));
                        break;
                    case "usemtl":
                        int index = result.Materials.IndexOf(p[1]);
                        if (index < 0)
                        {
                            result.Materials.Add(p[1]);
                            submeshes.Add(new List<int>());
                            index = submeshes.Count - 1;
                        }
                        current = submeshes[index];
                        break;
                    case "f":
                        if (current == null)
                        {
                            result.Materials.Add("default");
                            current = new List<int>();
                            submeshes.Add(current);
                        }
                        for (int i = p.Length - 1; i >= 1; i--)
                            current.Add(Corner(p[i], positions, texCoords, normals, verts, uvs, norms, lookup));
                        break;
                }
            }

            bool hasUvs = texCoords.Count > 0;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            if (hasUvs)
                mesh.SetUVs(0, uvs);
            mesh.subMeshCount = submeshes.Count;
            for (int i = 0; i < submeshes.Count; i++)
                mesh.SetTriangles(submeshes[i], i);
            mesh.RecalculateBounds();
            if (hasUvs)
                mesh.RecalculateTangents();
            mesh.UploadMeshData(false);
            result.Mesh = mesh;
            return result;
        }

        private static int Corner(string token, List<Vector3> positions, List<Vector2> texCoords,
            List<Vector3> normals, List<Vector3> verts, List<Vector2> uvs, List<Vector3> norms,
            Dictionary<CornerKey, int> lookup)
        {
            string[] parts = token.Split('/');
            int v = int.Parse(parts[0], CultureInfo.InvariantCulture) - 1;
            int t = parts.Length > 1 && parts[1].Length > 0 ? int.Parse(parts[1], CultureInfo.InvariantCulture) - 1 : -1;
            int n = parts.Length > 2 && parts[2].Length > 0 ? int.Parse(parts[2], CultureInfo.InvariantCulture) - 1 : -1;
            var key = new CornerKey(v, t, n);
            if (lookup.TryGetValue(key, out int index))
                return index;
            index = verts.Count;
            verts.Add(positions[v]);
            uvs.Add(t >= 0 && t < texCoords.Count ? texCoords[t] : Vector2.zero);
            norms.Add(n >= 0 && n < normals.Count ? normals[n] : Vector3.up);
            lookup[key] = index;
            return index;
        }

        private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }
}
