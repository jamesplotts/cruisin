using System;
using System.IO;
using UnityEngine;

namespace Cruisin
{
    // Cruisin.json in the mod folder. Ctrl+Shift+C turns the traffic on and off.
    [Serializable]
    public sealed class Settings
    {
        public bool Enabled = true;
        public int MaxVehicles = 14;          // on the roads around you by day
        public float NightShare = 0.35f;      // how many of those are still out at night (0-1)
        public float Radius = 1200f;          // how far from the camera traffic runs, metres
        public float TruckShare = 0.2f;       // share of semis
        public float SpeedMph = 35f;          // cruising speed on the open road
        public int LitVehicles = 8;           // nearest vehicles that cast real headlight beams at night
        public bool Sound = true;             // engine and tyre sounds
        public float Volume = 1f;             // 0..2; 1 = normal (also follows the game's Main and Environment volume)
        public int HeardVehicles = 8;         // nearest vehicles you can hear

        internal static Settings Current = new Settings();
        private static string _path;

        internal static void Load(string dir)
        {
            _path = Path.Combine(dir ?? "", "Cruisin.json");
            try
            {
                if (File.Exists(_path))
                    Current = JsonUtility.FromJson<Settings>(File.ReadAllText(_path)) ?? new Settings();
                else
                    Save();
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("Cruisin': couldn't read Cruisin.json, using defaults: " + e.Message);
                Current = new Settings();
            }
        }

        internal static void Save()
        {
            try
            {
                File.WriteAllText(_path, JsonUtility.ToJson(Current, true));
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("Cruisin': couldn't save Cruisin.json: " + e.Message);
            }
        }
    }
}
