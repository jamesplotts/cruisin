using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AssetPack.Runtime;
using Helpers;
using Model.Definition.Data;
using UnityEngine;

namespace Cruisin
{
    // Vehicles from Malidene's "MM Vehicles Pack" (BMR), when it's installed: the game loads each
    // prop's model as it would for one placed on the map, and Cruisin' drives copies of it. Nothing
    // from the pack is copied into this mod. Without the pack, Cruisin' uses its own simple models.
    internal static class PropVehicles
    {
        private const string Pack = "malidene/";

        // (prop, what it is)
        private static readonly (string id, string role)[] Wanted =
        {
            ("car-sedan-1940s", "car"), ("car-coupe-1940s", "car"), ("car-touring-1940s", "car"),
            ("pickup-1950s", "car"), ("panel-truck-1950s", "car"), ("delivery-van-1950s", "car"),
            ("stake-truck-1950s", "truck"), ("tank-truck-1950s", "truck"), ("dump-truck-1950s", "truck"),
            ("dump-truck-gravel-1950s", "truck"), ("dump-truck-coal-1950s", "truck"),
            ("coe-stake-truck-1950s", "truck"), ("coe-box-truck-1950s", "truck"), ("coe-dump-truck-1950s", "truck"),
            ("semi-tractor-1950s", "tractor"), ("semi-tractor-tandem-1950s", "tractor"), ("semi-tractor-sleeper-1950s", "tractor"),
            ("coe-tractor-1950s", "tractor"), ("coe-tractor-tandem-1950s", "tractor"), ("semi-tractor-logging-1950s", "logtractor"),
            ("box-trailer-1950s", "trailer"), ("flatbed-trailer-1950s", "trailer"), ("grain-trailer-1950s", "trailer"),
            ("log-trailer-loaded-1950s", "logtrailer"), ("log-trailer-1950s", "logtrailer"),
        };

        // Where the pack says to put a trailer behind each tractor (same heading), metres.
        private static readonly Dictionary<string, float> Couple = new Dictionary<string, float>
        {
            ["semi-tractor-1950s"] = 6.30f, ["semi-tractor-tandem-1950s"] = 6.94f, ["semi-tractor-sleeper-1950s"] = 7.44f,
            ["semi-tractor-logging-1950s"] = 6.94f, ["coe-tractor-1950s"] = 6.50f, ["coe-tractor-tandem-1950s"] = 7.13f,
        };

        private static Task _loading;
        private static readonly List<LoadedAssetReference<GameObject>> Held = new List<LoadedAssetReference<GameObject>>();
        private static readonly Dictionary<string, (GameObject prefab, string role)> Loaded = new Dictionary<string, (GameObject, string)>();

        internal static bool Done => _loading != null && _loading.IsCompleted;

        internal static void Start()
        {
            if (_loading == null && PropManager.Shared != null)
                _loading = LoadAll();
        }

        private static async Task LoadAll()
        {
            foreach (var (id, role) in Wanted)
            {
                try
                {
                    string full = Pack + id;
                    if (!PropManager.Shared.TryFindPropDefinition(full, out PropDefinition def) || def?.ModelIdentifier == null)
                        continue;
                    LoadedAssetReference<GameObject> r = await PropManager.Shared.LoadProp(def.ModelIdentifier, full);
                    if (r?.Asset == null)
                        continue;
                    Held.Add(r);
                    Loaded[id] = (r.Asset, role);
                }
                catch (Exception e)
                {
                    ModEntry.Log?.Warning($"Cruisin': couldn't load {id}: {e.Message}");
                }
            }
            if (Loaded.Count > 0)
                ModEntry.Log?.Info($"Cruisin': using {Loaded.Count} vehicles from MM Vehicles Pack.");
        }

        // The loaded vehicles as kinds: cars, straight trucks, and every tractor with each trailer it suits.
        internal static void AddKinds(List<Models.Kind> cars, List<Models.Kind> trucks, List<Models.Kind> semis)
        {
            var trailers = new List<(string id, GameObject prefab, bool logs)>();
            foreach (var kv in Loaded)
                if (kv.Value.role == "trailer" || kv.Value.role == "logtrailer")
                    trailers.Add((kv.Key, kv.Value.prefab, kv.Value.role == "logtrailer"));
            foreach (var kv in Loaded)
            {
                string id = kv.Key;
                (GameObject prefab, string role) = kv.Value;
                switch (role)
                {
                    case "car":
                        Models.Kind car = Measure(id, prefab, 0.58f);
                        car.PropId = id;
                        cars.Add(car);
                        break;
                    case "truck":
                        Models.Kind truck = Measure(id, prefab, 0.58f);
                        truck.PropId = id;
                        trucks.Add(truck);
                        break;
                    case "tractor":
                    case "logtractor":
                        foreach (var t in trailers)
                        {
                            if (t.logs != (role == "logtractor"))
                                continue;
                            Models.Kind k = Measure(id + " + " + t.id, prefab, 0.62f);
                            k.Semi = true;
                            k.PropId = id;
                            k.TrailerPropId = t.id;
                            k.TrailerPrefab = t.prefab;
                            k.Couple = Couple.TryGetValue(id, out float c) ? c : 6.5f;
                            Bounds tb = LocalBounds(t.prefab);
                            k.TrailerLength = tb.size.z;
                            float frontAxle = k.RearAxle + k.Wheelbase;
                            k.TrailerCenter = tb.center.z;
                            k.TrailerRear = tb.min.z;
                            k.FifthWheel = 0.3f;
                            k.TrailerKingpin = k.RearAxle + k.FifthWheel + k.Couple;          // kingpin, trailer's own z
                            float axles = tb.min.z + Mathf.Max(1.6f, tb.size.z * 0.13f);     // rear axle pair, trailer's own z
                            k.TrailerWheelbase = Mathf.Max(3f, k.TrailerKingpin - axles);
                            k.ReachSet = frontAxle + k.Couple - tb.min.z + 0.5f;   // back to the trailer's rear end
                            k.Length = k.Overhang + k.ReachSet;
                            semis.Add(k);
                        }
                        break;
                }
            }
        }

        // Size from the model's meshes; the axles are placed as a share of the length.
        private static Models.Kind Measure(string name, GameObject prefab, float wheelbaseShare)
        {
            Bounds b = LocalBounds(prefab);
            float len = Mathf.Max(3f, b.size.z);
            var k = new Models.Kind
            {
                Name = name,
                Prefab = prefab,
                Length = len,
                Width = Mathf.Max(1.6f, b.size.x),
                Front = b.max.z,
                Rear = b.min.z,
                Wheelbase = len * wheelbaseShare,
                RearAxle = b.min.z + len * (1f - wheelbaseShare) * 0.45f,
            };
            float fa = k.RearAxle + k.Wheelbase;
            k.Overhang = Mathf.Max(0.3f, b.max.z - fa);
            k.ReachSet = Mathf.Max(1f, fa - b.min.z);
            return k;
        }

        internal static Bounds LocalBounds(GameObject prefab)
        {
            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
            bool any = false;
            var b = new Bounds();
            foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null)
                    continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (!any)
                    {
                        b = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                    else
                        b.Encapsulate(p);
                }
            }
            return any ? b : new Bounds(Vector3.zero, new Vector3(1.8f, 1.6f, 5f));
        }

        // A copy of a pack vehicle: colliders off, body and roof painted.
        internal static GameObject Make(string name, GameObject prefab, Transform parent, Color paint)
        {
            GameObject go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = name;
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.Destroy(c);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    if (!n.StartsWith("Body", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Roof", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var block = new MaterialPropertyBlock();
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", paint);
                    block.SetColor("_Color", paint);
                    r.SetPropertyBlock(block, i);
                }
            }
            return go;
        }

        internal static void Release()
        {
            foreach (var r in Held)
                r?.Dispose();
            Held.Clear();
            Loaded.Clear();
            _loading = null;
        }
    }
}
