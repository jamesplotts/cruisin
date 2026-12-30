using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Cruisin
{
    // The vehicle meshes (Models/*.obj) and their materials, made from one of the game's own lit
    // materials with its textures cleared. Lamp materials are shared, so all lights switch together.
    internal static class Models
    {
        internal sealed class Kind
        {
            public string Name;
            public string PropId, TrailerPropId;   // MM Vehicles Pack model names (for LampData)
            public ObjMesh Body;
            public ObjMesh Trailer;        // semis only
            public float TrailerKingpin;   // where the trailer's kingpin sits in its own model (Unity z)
            // Hitch: the fifth wheel this far ahead of the tractor's rear axle, and the trailer's axles
            // this far behind its kingpin (the trailer pivots on the fifth wheel and its wheels trail).
            public float FifthWheel = 0.2f, TrailerWheelbase = 6.7f;
            public float Wheelbase;        // front axle to rear axle
            public float RearAxle;         // rear axle's z in the model
            public float Length;
            public bool Semi;
            // From MM Vehicles Pack instead of an OBJ (see PropVehicles):
            public GameObject Prefab, TrailerPrefab;
            public float Couple;           // trailer origin this far behind the tractor's origin
            public float TrailerLength, TrailerCenter, TrailerRear, Width = 1.8f, Front = 2.5f, Rear = -2.5f;   // trailer: its model's middle and back end (z)
            // Front axle to front bumper, and front axle back to the rear end (trailer included).
            public float Overhang = 1f, ReachSet;
            public float Reach => ReachSet > 0f ? ReachSet : Length - Overhang;
            // How far back along the road the vehicle reaches from its front axle (for its breadcrumbs).
            public float Trail => Couple > 0f ? RearAxle + Wheelbase + Couple - TrailerRear + 4f : Wheelbase + 9f;
        }

        internal static readonly List<Kind> Cars = new List<Kind>();
        internal static readonly List<Kind> Trucks = new List<Kind>();
        internal static readonly List<Kind> Semis = new List<Kind>();
        // Logging tractors with a loaded log trailer, and the same tractor with the empty one.
        internal static readonly List<(Kind loaded, Kind empty)> LogRigs = new List<(Kind, Kind)>();
        internal static Material Headlight, Tail, Brake, Amber, Template;
        internal static int Layer;
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        // 1940s-50s colours.
        internal static readonly Color[] Paints =
        {
            new Color(0.10f, 0.10f, 0.11f), new Color(0.12f, 0.18f, 0.32f), new Color(0.42f, 0.08f, 0.08f),
            new Color(0.20f, 0.30f, 0.22f), new Color(0.55f, 0.50f, 0.40f), new Color(0.30f, 0.42f, 0.52f),
            new Color(0.62f, 0.60f, 0.55f), new Color(0.35f, 0.22f, 0.15f), new Color(0.72f, 0.66f, 0.38f),
            new Color(0.18f, 0.32f, 0.36f), new Color(0.78f, 0.76f, 0.70f),
        };

        internal static bool Ready => Template != null && Cars.Count > 0;

        // Needs a lit material from the scene; tries again until one is found.
        internal static bool TryLoad()
        {
            if (Ready)
                return true;
            if (!FindTemplate())
                return false;
            PropVehicles.Start();
            if (!PropVehicles.Done)
                return false;
            PropVehicles.AddKinds(Cars, Trucks, Semis);
            // Log rigs only run to and from the log loading tracks, not about the roads at large.
            LogRigs.Clear();
            foreach (Kind k in Semis.Where(k => k.Name.EndsWith(" + log-trailer-loaded-1950s")).ToList())
            {
                string rigTractor = k.Name.Substring(0, k.Name.Length - " + log-trailer-loaded-1950s".Length);
                Kind empty = Semis.FirstOrDefault(e => e.Name == rigTractor + " + log-trailer-1950s");
                if (empty != null)
                    LogRigs.Add((k, empty));
            }
            Semis.RemoveAll(k => k.Name.Contains(" + log-trailer"));
            if (Cars.Count > 0)
            {
                ModEntry.Log?.Info($"Cruisin': {Cars.Count} cars, {Trucks.Count} trucks and {Semis.Count} semis from MM Vehicles Pack.");
                return true;
            }
            string dir = Path.Combine(ModEntry.Dir ?? "", "Models");
            ObjMesh Load(string n)
            {
                string p = Path.Combine(dir, n + ".obj");
                if (!File.Exists(p))
                {
                    ModEntry.Log?.Warning("Cruisin': missing model " + p);
                    return null;
                }
                return ObjMesh.Read(p, "Cruisin_" + n);
            }
            void Add(List<Kind> list, Kind k)
            {
                if (k.Body != null && (!k.Semi || k.Trailer != null))
                    list.Add(k);
            }
            ObjMesh tractor = Load("semi-tractor");
            Add(Cars, new Kind { Name = "sedan", Body = Load("sedan"), Wheelbase = 2.95f, RearAxle = -1.45f, Length = 5.1f });
            Add(Cars, new Kind { Name = "pickup", Body = Load("pickup"), Wheelbase = 3.1f, RearAxle = -1.5f, Length = 5.0f });
            Add(Cars, new Kind { Name = "panel truck", Body = Load("panel-truck"), Wheelbase = 3.35f, RearAxle = -1.6f, Length = 5.3f });
            Add(Semis, new Kind { Name = "van semi", Body = tractor, Trailer = Load("van-trailer"), TrailerKingpin = 0f, Wheelbase = 3.45f, RearAxle = 0f, Length = 14.5f, Semi = true, ReachSet = 12.5f });
            Add(Semis, new Kind { Name = "cattle semi", Body = tractor, Trailer = Load("cattle-trailer"), TrailerKingpin = 3.6f, Wheelbase = 3.45f, RearAxle = 0f, Length = 14.0f, Semi = true, ReachSet = 12.5f });
            ModEntry.Log?.Info($"Cruisin': {Cars.Count} cars and {Semis.Count} semis loaded; material from {Template.shader.name}.");
            return Ready;
        }

        private static bool FindTemplate()
        {
            if (Template != null)
                return true;
            // A plain lit material from one of the map's props (the same kind Ela Meat Packing builds on).
            // Prefer one that supports _EmissionColor so headlight/tail/marker lenses actually glow with bloom.
            Material fallback = null;
            int fallbackLayer = 0;
            foreach (Helpers.PropInstance prop in UnityEngine.Object.FindObjectsByType<Helpers.PropInstance>(FindObjectsSortMode.None))
            {
                if (prop == null)
                    continue;
                foreach (MeshRenderer r in prop.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material m = r != null ? r.sharedMaterial : null;
                    if (m == null || m.shader == null || !(m.HasProperty("_BaseColor") || m.HasProperty("_Color")))
                        continue;
                    string s = m.shader.name;
                    if (s.Contains("Unlit") || s.Contains("Terrain") || s.Contains("Water") || s.Contains("Tree") || s.Contains("Foliage"))
                        continue;
                    if (m.HasProperty("_EmissionColor"))
                    {
                        Template = m;
                        Layer = r.gameObject.layer;
                        break;
                    }
                    if (fallback == null)
                    {
                        fallback = m;
                        fallbackLayer = r.gameObject.layer;
                    }
                }
                if (Template != null)
                    break;
            }
            if (Template == null)
            {
                Template = fallback;
                Layer = fallbackLayer;
            }
            if (Template == null)
                return false;
            Headlight = Emissive("lamp_headlight", new Color(1f, 0.97f, 0.86f));
            Tail = Emissive("lamp_red", new Color(0.82f, 0.08f, 0.06f));
            Brake = Emissive("lamp_brake", new Color(0.95f, 0.1f, 0.07f));
            if (Brake.HasProperty("_EmissionColor"))
                Brake.SetColor("_EmissionColor", new Color(9f, 0.35f, 0.18f));   // brake lights: on, bright, day or night
            Amber = Emissive("lamp_amber_glow", new Color(1f, 0.62f, 0.08f));
            return true;
        }

        internal static Material Get(string name)
        {
            if (name == "lamp_headlight" || name == "lamp_amber" || name == "lamp_reverse")
                return name == "lamp_headlight" ? Headlight : Mat(name);
            if (name == "lamp_red")
                return Tail;
            return Mat(name);
        }

        private static Material Mat(string name)
        {
            if (Mats.TryGetValue(name, out Material m) && m != null)
                return m;
            m = new Material(Template) { name = "Cruisin " + name };
            m.DisableKeyword("_PAINTMAP_ENABLE");
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_SPECGLOSSMAP");
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_EMISSION");
            foreach (int id in m.GetTexturePropertyNameIDs())
                m.SetTexture(id, null);
            (Color c, float smooth, float metal) = name switch
            {
                "paint" or "cab_paint" => (Color.white, 0.55f, 0.1f),
                "glass" or "cab_glass" => (new Color(0.14f, 0.2f, 0.25f), 0.9f, 0.1f),
                "chrome" => (new Color(0.8f, 0.8f, 0.82f), 0.85f, 0.9f),
                "rubber" => (new Color(0.06f, 0.06f, 0.06f), 0.1f, 0f),
                "dark" or "frame_iron" => (new Color(0.08f, 0.08f, 0.08f), 0.2f, 0.3f),
                "wood" or "wood_floor" => (new Color(0.42f, 0.32f, 0.22f), 0.1f, 0f),
                "trailer_wood" => (new Color(0.55f, 0.45f, 0.33f), 0.1f, 0f),
                "roof_steel" => (new Color(0.5f, 0.5f, 0.52f), 0.3f, 0.4f),
                "lamp_amber" => (new Color(0.92f, 0.58f, 0.05f), 0.6f, 0f),
                "lamp_reverse" => (new Color(0.75f, 0.76f, 0.74f), 0.7f, 0f),
                _ => (Color.gray, 0.2f, 0f),
            };
            Set(m, c, smooth, metal);
            Mats[name] = m;
            return m;
        }

        private static Material Emissive(string name, Color c)
        {
            Material m = new Material(Mat("dark")) { name = "Cruisin " + name };
            if (!m.HasProperty("_EmissionColor"))
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (lit != null)
                    m = new Material(lit) { name = "Cruisin " + name };
            }
            Set(m, c, 0.7f, 0f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (m.HasProperty("_EmissionColor"))
                m.SetColor("_EmissionColor", Color.black);
            return m;
        }

        private static void Set(Material m, Color c, float smooth, float metal)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        }

        // Lights on (dusk to dawn / overcast) or off, for every vehicle at once.
        internal static void SetLamps(bool on)
        {
            if (Headlight != null && Headlight.HasProperty("_EmissionColor"))
                Headlight.SetColor("_EmissionColor", on ? new Color(22f, 20f, 14.5f) : Color.black);
            if (Tail != null && Tail.HasProperty("_EmissionColor"))
                Tail.SetColor("_EmissionColor", on ? new Color(4.5f, 0.2f, 0.1f) : Color.black);
            if (Amber != null && Amber.HasProperty("_EmissionColor"))
                Amber.SetColor("_EmissionColor", on ? new Color(7.5f, 3.6f, 0.4f) : Color.black);
        }

        // A renderer for a mesh, its paint tinted.
        internal static GameObject Make(string name, ObjMesh mesh, Transform parent, Color paint)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh.Mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mesh.Materials.Select(Get).ToArray();
            for (int i = 0; i < mesh.Materials.Count; i++)
            {
                string n = mesh.Materials[i];
                if (n != "paint" && n != "cab_paint")
                    continue;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", paint);
                block.SetColor("_Color", paint);
                mr.SetPropertyBlock(block, i);
            }
            return go;
        }

        internal static void Unload()
        {
            foreach (Material m in Mats.Values)
                if (m != null)
                    UnityEngine.Object.Destroy(m);
            Mats.Clear();
            if (Headlight != null) UnityEngine.Object.Destroy(Headlight);
            if (Tail != null) UnityEngine.Object.Destroy(Tail);
            if (Brake != null) UnityEngine.Object.Destroy(Brake);
            if (Amber != null) UnityEngine.Object.Destroy(Amber);
            Headlight = Tail = Brake = Amber = Template = null;
            var meshes = new HashSet<Mesh>();
            foreach (Kind k in Cars.Concat(Trucks).Concat(Semis))
            {
                if (k.Body?.Mesh != null) meshes.Add(k.Body.Mesh);
                if (k.Trailer?.Mesh != null) meshes.Add(k.Trailer.Mesh);
            }
            foreach (var pair in LogRigs)
            {
                if (pair.loaded?.Body?.Mesh != null) meshes.Add(pair.loaded.Body.Mesh);
                if (pair.loaded?.Trailer?.Mesh != null) meshes.Add(pair.loaded.Trailer.Mesh);
                if (pair.empty?.Body?.Mesh != null) meshes.Add(pair.empty.Body.Mesh);
                if (pair.empty?.Trailer?.Mesh != null) meshes.Add(pair.empty.Trailer.Mesh);
            }
            foreach (Mesh mesh in meshes)
                UnityEngine.Object.Destroy(mesh);
            Cars.Clear();
            Trucks.Clear();
            Semis.Clear();
            LogRigs.Clear();
            PropVehicles.Release();
        }
    }
}
