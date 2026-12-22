using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UI.Builder;
using UI.CompanyWindow;
using UnityEngine;

namespace Cruisin
{
    // The Cruisin' page in Company > Settings (its own entry in the list, under "Mods"), built with
    // the game's own controls. Everything saves to Cruisin.json as it changes and takes effect at once.
    //
    // SettingsPanelBuilder.Build makes its page list and hands it to AddListDetail in one go, and its
    // page type is private, so the transpiler swaps that call for AddListDetailHook, which adds our
    // entry and builds our page when it's picked. Other mods (Brakeman) do the same: the transpiler
    // takes whichever AddListDetail call is there (the game's or another mod's hook) and the hook
    // passes everything on to it, so each mod's page is added in turn.
    [HarmonyPatch(typeof(SettingsPanelBuilder), nameof(SettingsPanelBuilder.Build))]
    public static class SettingsPage
    {
        internal const string ItemId = "cruisin";
        private static object _page;
        private static MethodInfo _next;     // the call we replaced: the game's AddListDetail or another mod's hook

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            bool done = false;
            foreach (CodeInstruction ins in instructions)
            {
                if (!done && (ins.opcode == OpCodes.Call || ins.opcode == OpCodes.Callvirt) && ins.operand is MethodInfo m
                    && m.IsGenericMethod && m.Name.StartsWith(nameof(UIPanelBuilder.AddListDetail), StringComparison.Ordinal)
                    && (m.DeclaringType == typeof(UIPanelBuilder) || m.IsStatic))
                {
                    Type pageType = m.GetGenericArguments()[0];
                    _next = m.GetGenericMethodDefinition();
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(SettingsPage), nameof(AddListDetailHook)).MakeGenericMethod(pageType);
                    done = true;
                }
                yield return ins;
            }
            if (!done)
                ModEntry.Log?.Warning("Cruisin': couldn't find the settings page list; no Cruisin' page in Company > Settings.");
        }

        public static RectTransform AddListDetailHook<T>(ref UIPanelBuilder builder, IEnumerable<UIPanelBuilder.ListItem<T>> data,
            UIState<string> selectedItem, Action<UIPanelBuilder, T> builderClosure, float? listWidth, Action<UIPanelBuilder> listFooter)
            where T : class
        {
            List<UIPanelBuilder.ListItem<T>> items = data.ToList();
            T ours = null;
            try
            {
                if (_page == null || _page.GetType() != typeof(T))
                {
                    // Page(PageId id): any id the game doesn't use; the game never sees this page.
                    Type idType = typeof(T).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0]
                        .GetParameters()[0].ParameterType;
                    _page = Activator.CreateInstance(typeof(T), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new[] { Enum.ToObject(idType, 901) }, null);
                }
                ours = (T)_page;
                items.Add(new UIPanelBuilder.ListItem<T>(ItemId, ours, "Mods", "Cruisin'"));
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("Cruisin': couldn't add the settings page: " + e.Message);
            }

            Action<UIPanelBuilder, T> closure = (b, page) =>
            {
                if (ours != null && ReferenceEquals(page, ours))
                {
                    b.VScrollView(inner =>
                    {
                        inner.ConfigureLayout(null, new RectOffset(0, 4, 0, 0));
                        SafeBuild(inner);
                    });
                }
                else
                    builderClosure(b, page);
            };

            // On to whatever was called here before us.
            if (_next == null || (_next.DeclaringType == typeof(UIPanelBuilder) && !_next.IsStatic))
                return builder.AddListDetail(items, selectedItem, closure, listWidth, listFooter);
            object[] args = { builder, items, selectedItem, closure, listWidth, listFooter };
            var result = (RectTransform)_next.MakeGenericMethod(typeof(T)).Invoke(null, args);
            builder = (UIPanelBuilder)args[0];
            return result;
        }

        private static Settings S => Settings.Current;

        private static void SafeBuild(UIPanelBuilder b)
        {
            try
            {
                Build(b);
            }
            catch (Exception e)
            {
                ModEntry.Log?.Error("Cruisin': settings page: " + e);
                b.AddLabel("Couldn't build the Cruisin' settings; edit Cruisin.json in the mod folder instead.");
            }
        }

        private static void Build(UIPanelBuilder b)
        {
            b.AddSection("Cruisin'", s =>
            {
                s.AddField("Traffic on the roads", s.AddToggle(() => S.Enabled, v => Set(() => S.Enabled = v)))
                    .Tooltip("Traffic", "Cars and trucks on the roads around you. Ctrl+Shift+C also turns it on and off.");
            });

            b.AddSection("How Much Traffic", s =>
            {
                s.AddField("Vehicles by day", s.AddSlider(() => S.MaxVehicles, () => $"{S.MaxVehicles}",
                    v => S.MaxVehicles = Mathf.RoundToInt(v), 0f, 60f, true, _ => Settings.Save()))
                    .Tooltip("Vehicles by day", "How many are on the roads around you in the daytime. Fewer in the evening, and fewer again late at night.");
                s.AddField("Out at night", s.AddSlider(() => S.NightShare, () => $"{Mathf.RoundToInt(S.NightShare * 100f)}%",
                    v => S.NightShare = v, 0f, 1f, false, _ => Settings.Save()))
                    .Tooltip("Out at night", "Share of the daytime traffic still about late at night.");
                s.AddField("Trucks", s.AddSlider(() => S.TruckShare, () => $"{Mathf.RoundToInt(S.TruckShare * 100f)}%",
                    v => S.TruckShare = v, 0f, 0.5f, false, _ => Settings.Save()))
                    .Tooltip("Trucks", "Share of semis, and as many again straight trucks; the rest are cars and light trucks.");
                s.AddField("Around you", s.AddSlider(() => S.Radius, () => $"{S.Radius / 1609.34f:0.0} mi",
                    v => S.Radius = Mathf.Round(v / 50f) * 50f, 500f, 2500f, false, _ => Settings.Save()))
                    .Tooltip("Around you", "How far from the camera traffic runs. Vehicles come and go out of sight beyond it.");
            });

            b.AddSection("Driving", s =>
            {
                s.AddField("Cruising speed", s.AddSlider(() => S.SpeedMph, () => $"{S.SpeedMph:0} mph",
                    v => S.SpeedMph = Mathf.Round(v), 15f, 55f, true, _ => Settings.Save()))
                    .Tooltip("Cruising speed", "Speed on the open road. They slow for curves, junctions and crossings. Applies to vehicles that start out after the change.");
                s.AddField("Headlight beams", s.AddSlider(() => S.LitVehicles, () => $"{S.LitVehicles} nearest",
                    v => S.LitVehicles = Mathf.RoundToInt(v), 0f, 16f, true, _ => Settings.Save()))
                    .Tooltip("Headlight beams", "At night, how many of the nearest vehicles cast real light on the road. More looks better and costs more.");
            });

            b.AddSection("Sound", s =>
            {
                s.AddField("Vehicle sounds", s.AddToggle(() => S.Sound, v => Set(() => S.Sound = v)))
                    .Tooltip("Vehicle sounds", "Engines and tyres of the vehicles near you, and the air brakes of semis as they stop.");
                s.AddField("Volume", s.AddSlider(() => S.Volume, () => $"{Mathf.RoundToInt(S.Volume * 100f)}",
                    v => S.Volume = v, 0f, 2f, false, _ => Settings.Save()))
                    .Tooltip("Volume", "Road traffic volume. It also follows the game's Main and Environment volume (Preferences > Sound).");
                s.AddField("Heard", s.AddSlider(() => S.HeardVehicles, () => $"{S.HeardVehicles} nearest",
                    v => S.HeardVehicles = Mathf.RoundToInt(v), 0f, 16f, true, _ => Settings.Save()))
                    .Tooltip("Heard", "How many of the nearest vehicles you can hear at once.");
            });

            b.AddLabel("<size=90%>Find other great mods at RailroaderMods.com</size>");
        }

        private static void Set(Action change)
        {
            change();
            Settings.Save();
        }
    }
}
