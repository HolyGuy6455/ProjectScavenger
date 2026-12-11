using System.Diagnostics;
using System.Threading;
using Scavenger.Network;
using Unity.Netcode;
using UnityEngine;

namespace Scavenger.Core
{
    /// <summary>
    /// Ensures clean network teardown on application quit and prevents zombie processes in PC standalone builds.
    /// </summary>
    public static class ApplicationQuitHandler
    {
        private const int WatchdogDelayMs = 1500;
        private static int _watchdogStarted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _watchdogStarted = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            Application.quitting -= HandleApplicationQuitting;
            Application.quitting += HandleApplicationQuitting;
        }

        private static void HandleApplicationQuitting()
        {
            if (NetworkPartyManager.HasInstance)
            {
                NetworkPartyManager.Instance.ShutdownConnectionForQuit();
            }

            if (NetworkManager.Singleton != null && (NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }

            PlayerPrefs.Save();

#if UNITY_STANDALONE && !UNITY_EDITOR
            if (Application.isBatchMode) return;
            if (Interlocked.Exchange(ref _watchdogStarted, 1) != 0) return;

            var watchdog = new Thread(() =>
            {
                Thread.Sleep(WatchdogDelayMs);
                try
                {
                    Process.GetCurrentProcess().Kill();
                }
                catch
                {
                }
            })
            {
                IsBackground = true,
                Name = "StandaloneQuitWatchdog"
            };
            watchdog.Start();
#endif
        }
    }
}
