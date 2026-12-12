using Railroader.Modding;
using UnityEngine;

namespace Cruisin
{
    // Entry point for Railroader's built-in mod loader (0.6+).
    public sealed class ModEntry : IModEntryPoint, IWorldLifecycle
    {
        internal static IModLogger Log;
        internal static string Dir;
        private static GameObject _host;

        public void OnModLoad(IModContext context)
        {
            Log = context.Log;
            Dir = context.ModDirectory;
            Settings.Load(Dir);
        }

        public void OnModUnload()
        {
            OnWorldUnload();
            Log = null;
        }

        public void OnWorldLoad()
        {
            if (_host != null)
                return;
            _host = new GameObject("Cruisin");
            Object.DontDestroyOnLoad(_host);
            _host.AddComponent<Traffic>();
        }

        public void OnWorldUnload()
        {
            if (_host != null)
                Object.Destroy(_host);
            _host = null;
        }
    }
}
