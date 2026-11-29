using System;
using UnityEngine;

namespace OniKit
{
    /// <summary>
    /// A per-frame callback for features that must watch something between game events (a held mouse
    /// button, a pending action). One hidden object that survives scene loads; it runs on the main
    /// thread from Unity's Update, like the game's own scripts.
    /// </summary>
    internal static class Ticker
    {
        /// <summary>Raised once per rendered frame. Handlers must be cheap and must not throw.</summary>
        public static event System.Action Update;

        private static GameObject host;

        public static void Start()
        {
            if (host == null)
            {
                host = new GameObject("OniKitTicker");
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<Behaviour>();
            }
        }

        /// <summary>Runs a Unity coroutine on the hidden object (for work that must wait for a frame to end).</summary>
        public static void Run(System.Collections.IEnumerator routine)
        {
            Start();
            host.GetComponent<Behaviour>().StartCoroutine(routine);
        }

        private sealed class Behaviour : MonoBehaviour
        {
            private void Update()
            {
                System.Action handlers = Ticker.Update;
                if (handlers == null)
                {
                    return;
                }
                try
                {
                    handlers();
                }
                catch (Exception e)
                {
                    // An exception escaping to Unity is logged as an error, which this game treats as a crash.
                    Log.WarnOnce("Ticker.Update", e);
                }
            }
        }
    }
}
