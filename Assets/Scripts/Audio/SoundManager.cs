using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Scavenger.Audio
{
    public enum SoundBus
    {
        Master,
        UI,
        SFX,
        Music
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public enum SoundDebugPlaybackKind
    {
        OneShot2D,
        OneShot3D,
        Loop2D,
        Loop3D,
        Music
    }

    public readonly struct SoundDebugPlaybackEvent
    {
        public readonly SoundKey Key;
        public readonly SoundDebugPlaybackKind Kind;
        public readonly bool Succeeded;
        public readonly string Detail;

        public SoundDebugPlaybackEvent(SoundKey key, SoundDebugPlaybackKind kind, bool succeeded, string detail)
        {
            Key = key;
            Kind = kind;
            Succeeded = succeeded;
            Detail = detail;
        }
    }
#endif

    /// <summary>
    /// Shared FMOD playback service, created lazily on first use and retained across scenes.
    /// All calls must run on Unity's main thread. Listener setup is owned by the game.
    /// Await InitializeAsync before playback; calls made while loading return false/an invalid handle.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SoundManager : MonoBehaviour
    {
        // Music is optional; public distributions omit the licensed BGM bank.
        private static readonly string[] RequiredBanks = { "Master.strings", "Master", "SFX" };
        private static readonly string[] OptionalBanks = { "Music" };
        private static readonly Dictionary<SoundBus, float> desiredVolumes = new Dictionary<SoundBus, float>();
        private static SoundManager current;
        private static bool quitting;
        private static bool dedicatedServer;
        private static bool sceneTransition;

        private sealed class FadingMusic
        {
            public readonly SoundKey Key;
            public readonly SoundHandle Handle;
            public readonly float FadeRate;
            public float Volume;

            public FadingMusic(SoundKey key, SoundHandle handle, float volume, float fadeRate)
            {
                Key = key;
                Handle = handle;
                Volume = volume;
                FadeRate = fadeRate;
            }
        }

        private readonly List<SoundHandle> loops = new List<SoundHandle>();
        // These have already been released to FMOD, but remain stoppable while playing.
        private readonly List<EventInstance> spatialOneShots = new List<EventInstance>();
        private readonly List<FadingMusic> fadingOutMusic = new List<FadingMusic>();
        private readonly List<string> ownedBanks = new List<string>();
        private readonly HashSet<string> warnings = new HashSet<string>();
        private Dictionary<SoundKey, EventReference> events;
        private AsyncOperationHandle<SoundCatalog> catalogLoad;
        private Task<bool> initializationTask;
        private bool initialized;
        private bool initializationFailed;
        private bool shuttingDown;
        private SoundListenerRig listenerRig;
        private SoundKey musicKey;
        private SoundHandle music;
        private float musicVolume = 1f;
        private float musicTargetVolume = 1f;
        private float musicFadeRate;
        private bool musicPauseOnZero;
        private bool musicStopOnZero;

        public static bool IsAudioEnabled => Application.isPlaying && !quitting && !dedicatedServer;

        public static bool IsWorldListenerReady => IsAudioEnabled && !sceneTransition
            && current != null && current.listenerRig != null && current.listenerRig.IsWorldReady;

        public static bool IsInitialized => current != null && current.initialized
            && !quitting && RuntimeManager.IsInitialized;

        public static SoundKey CurrentMusicKey => current != null && current.music != null && current.music.IsPlaying
            ? current.musicKey
            : SoundKey.None;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static event Action<SoundDebugPlaybackEvent> OnDebugPlayback;
#endif

        internal bool OwnsLiveHandles => current == this && !shuttingDown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (current != null)
            {
                current.Shutdown();
                Destroy(current.gameObject);
            }
            current = null;
            quitting = false;
            sceneTransition = false;
            desiredVolumes.Clear();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            OnDebugPlayback = null;
#endif
#if UNITY_SERVER && !UNITY_EDITOR
            dedicatedServer = true;
#else
            dedicatedServer = Array.Exists(System.Environment.GetCommandLineArgs(),
                argument => string.Equals(argument, "-server", StringComparison.OrdinalIgnoreCase));
#endif
        }

        /// <summary>
        /// Starts loading without blocking; returns true only once ready. Update continues pending loads.
        /// Also retries a previous failure. Prefer InitializeAsync when playback must wait for readiness.
        /// </summary>
        public static bool Initialize()
        {
            SoundManager manager = GetManager();
            if (manager == null)
                return false;
            manager.initializationFailed = false;
            return manager.EnsureInitialized();
        }

        /// <summary>
        /// Loads the Addressable catalog and required banks before allowing playback.
        /// Concurrent callers share one task. Returns false on failure, shutdown, or dedicated servers.
        /// </summary>
        public static Task<bool> InitializeAsync()
        {
            SoundManager manager = GetManager();
            if (manager == null)
                return Task.FromResult(false);
            if (manager.initializationTask != null && !manager.initializationTask.IsCompleted)
                return manager.initializationTask;

            manager.initializationFailed = false;
            return manager.initializationTask = manager.WaitForInitializationAsync();
        }

        private async Task<bool> WaitForInitializationAsync()
        {
            while (this != null && current == this && !quitting && !shuttingDown)
            {
                if (EnsureInitialized())
                    return true;
                // An independently destroyed FMOD runtime cannot make this session ready again.
                if (initializationFailed || initialized)
                    return false;
                await Task.Yield();
            }
            return false;
        }

        /// <summary>Plays a 2D one-shot, such as UIClick.</summary>
        public static bool Play(SoundKey key) => PlayOneShot(key, false, default);

        /// <summary>Plays a 3D one-shot at a fixed world position.</summary>
        public static bool PlayAt(SoundKey key, Vector3 position) => PlayOneShot(key, true, position);

        /// <summary>
        /// Called after moving the local player's camera. The caller checks local client ownership;
        /// emitters have no ownership restriction. Distance uses the supplied focus, panning the camera.
        /// </summary>
        public static bool SetWorldListener(Camera camera, Vector3 attenuationPosition)
        {
            if (sceneTransition || camera == null || !camera.isActiveAndEnabled)
                return false;
            SoundManager manager = GetManager();
            if (manager == null)
                return false;
            try
            {
                if (manager.listenerRig == null)
                    manager.listenerRig = new SoundListenerRig(manager.transform);
                if (manager.listenerRig.HasWorldListener && !manager.listenerRig.UsesCamera(camera))
                    manager.StopWorldSounds();
                manager.listenerRig.SetWorld(camera, attenuationPosition);
                return true;
            }
            catch (Exception exception)
            {
                manager.WarnOnce($"Cannot set world listener: {exception.Message}");
                return false;
            }
        }

        /// <summary>A stale camera cannot detach a newer camera's listener.</summary>
        public static void ClearWorldListener(Camera camera)
        {
            if (current != null && current.listenerRig != null && current.listenerRig.UsesCamera(camera))
                current.ClearWorldListener();
        }

        /// <summary>Loading keeps 2D audio available and stops all owned 3D audio.</summary>
        public static void BeginSceneTransition()
        {
            sceneTransition = true;
            if (current != null)
                current.ClearWorldListener();
        }

        /// <summary>World audio still waits for a local gameplay camera after loading completes.</summary>
        public static void CompleteSceneTransition() => sceneTransition = false;

        private void ClearWorldListener()
        {
            StopWorldSounds();
            if (!quitting && !shuttingDown)
                listenerRig?.ClearWorld();
        }

        private void StopWorldSounds()
        {
            foreach (SoundHandle handle in loops)
            {
                if (handle.IsSpatial)
                    handle.Stop(true);
            }
            if (RuntimeManager.IsInitialized)
            {
                foreach (EventInstance instance in spatialOneShots)
                {
                    if (instance.isValid())
                        instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                }
            }
            spatialOneShots.Clear();
        }

        /// <summary>Plays a 2D loop; stop the returned handle when finished.</summary>
        public static SoundHandle PlayLoop(SoundKey key, SoundLifetime lifetime = SoundLifetime.Scene)
            => StartLoop(key, false, default, null, lifetime);

        public static SoundHandle PlayLoopAt(SoundKey key, Vector3 position,
            SoundLifetime lifetime = SoundLifetime.Scene)
            => StartLoop(key, true, position, null, lifetime);

        /// <summary>Follows an emitter and stops when it is disabled, destroyed, or its scene unloads.</summary>
        public static SoundHandle PlayLoopAttached(SoundKey key, Transform emitter)
        {
            if (emitter == null || !emitter.gameObject.activeInHierarchy)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(current, key, SoundDebugPlaybackKind.Loop3D, true, false, "InvalidEmitter");
#endif
                return SoundHandle.Invalid;
            }
            return StartLoop(key, true, emitter.position, emitter, SoundLifetime.Scene);
        }

        /// <summary>Plays one music loop owned by the active scene. Repeated requests keep its position.</summary>
        public static bool PlayMusic(SoundKey key) => PlayMusic(key, SceneManager.GetActiveScene());

        /// <summary>
        /// Plays one 2D music loop until the supplied scene unloads. Capture that scene before awaiting
        /// initialization; loading an additive scene must not change which scene owns the music.
        /// Invalid requests leave the previous music playing.
        /// </summary>
        public static bool PlayMusic(SoundKey key, Scene ownerScene)
        {
            if (!ownerScene.IsValid() || !ownerScene.isLoaded)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(current, key, SoundDebugPlaybackKind.Music, false, false, "InvalidScene");
#endif
                return false;
            }
            SoundManager manager = GetManager();
            if (manager == null)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(null, key, SoundDebugPlaybackKind.Music, false, false);
#endif
                return false;
            }
            if (manager.musicKey == key && manager.music != null && manager.music.IsPlaying)
            {
                manager.music.SetPaused(false);
                manager.music.SetVolume(1f);
                manager.ResetMusicFade(1f);
                return true;
            }

            manager.StopFadingOutMusic(key);
            SoundHandle next = StartLoop(key, false, default, null, SoundLifetime.Scene, ownerScene.handle, isMusic: true);
            if (!next.IsValid)
                return false;

            manager.StopFadingOutMusic();
            manager.music?.Stop();
            manager.musicKey = key;
            manager.music = next;
            manager.ResetMusicFade(1f);
            return true;
        }

        /// <summary>
        /// Plays a scene-owned music track or resumes it with a volume fade-in when already loaded.
        /// Optionally crossfades out the previous music track over fadeOutSeconds.
        /// </summary>
        public static bool PlayOrResumeMusic(SoundKey key, Scene ownerScene, float fadeInSeconds = 0.5f, float fadeOutSeconds = 0f)
        {
            if (!ownerScene.IsValid() || !ownerScene.isLoaded)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(current, key, SoundDebugPlaybackKind.Music, false, false, "InvalidScene");
#endif
                return false;
            }
            SoundManager manager = GetManager();
            if (manager == null)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(null, key, SoundDebugPlaybackKind.Music, false, false);
#endif
                return false;
            }
            if (manager.musicKey == key && manager.music != null && manager.music.IsPlaying)
            {
                manager.music.SetPaused(false);
                manager.musicPauseOnZero = false;
                manager.musicStopOnZero = false;
                if (fadeInSeconds <= 0f)
                {
                    manager.ResetMusicFade(1f);
                    manager.music.SetVolume(1f);
                }
                else
                {
                    manager.musicTargetVolume = 1f;
                    manager.musicFadeRate = 1f / fadeInSeconds;
                }
                return true;
            }

            manager.StopFadingOutMusic(key);
            float startVol = fadeInSeconds > 0f ? 0f : 1f;
            SoundHandle next = StartLoop(key, false, default, null, SoundLifetime.Scene, ownerScene.handle, isMusic: true, initialVolume: startVol);
            if (!next.IsValid)
                return false;

            if (fadeOutSeconds > 0f && manager.music != null && manager.music.IsPlaying && manager.musicVolume > 0.001f)
            {
                manager.fadingOutMusic.Add(new FadingMusic(
                    manager.musicKey,
                    manager.music,
                    manager.musicVolume,
                    manager.musicVolume / fadeOutSeconds));
            }
            else
            {
                manager.music?.Stop();
            }

            manager.musicKey = key;
            manager.music = next;
            manager.ResetMusicFade(startVol);
            if (fadeInSeconds > 0f)
            {
                manager.musicTargetVolume = 1f;
                manager.musicFadeRate = 1f / fadeInSeconds;
            }
            return true;
        }

        /// <summary>Fades out the matching music track and pauses it so it can resume from its timeline position.</summary>
        public static void PauseMusic(SoundKey key, float fadeOutSeconds = 1f)
        {
            if (current == null || current.musicKey != key || current.music == null || !current.music.IsPlaying)
                return;

            if (fadeOutSeconds <= 0f)
            {
                current.ResetMusicFade(0f);
                current.music.SetVolume(0f);
                current.music.SetPaused(true);
                return;
            }

            current.musicTargetVolume = 0f;
            current.musicFadeRate = 1f / fadeOutSeconds;
            current.musicPauseOnZero = true;
            current.musicStopOnZero = false;
        }

        /// <summary>Fades out the matching music track and stops it cleanly regardless of event AHDSR.</summary>
        public static void FadeOutAndStopMusic(SoundKey key, float fadeOutSeconds = 1f)
        {
            if (current == null || current.musicKey != key || current.music == null || !current.music.IsPlaying)
                return;

            if (fadeOutSeconds <= 0f || current.musicVolume <= 0.001f)
            {
                StopMusic(immediately: true);
                return;
            }

            current.musicTargetVolume = 0f;
            current.musicFadeRate = 1f / fadeOutSeconds;
            current.musicPauseOnZero = false;
            current.musicStopOnZero = true;
        }

        /// <summary>Stops the current music, allowing its authored fade-out by default.</summary>
        public static void StopMusic(bool immediately = false)
        {
            if (current == null)
                return;
            current.StopFadingOutMusic(immediately: immediately);
            current.music?.Stop(immediately);
            current.ClearMusic();
        }

        private void ClearMusic()
        {
            musicKey = SoundKey.None;
            music = null;
            ResetMusicFade();
        }

        private void StopFadingOutMusic(SoundKey? onlyKey = null, bool immediately = true)
        {
            for (int i = fadingOutMusic.Count - 1; i >= 0; i--)
            {
                FadingMusic entry = fadingOutMusic[i];
                if (onlyKey.HasValue && entry.Key != onlyKey.Value)
                    continue;
                entry.Handle?.Stop(immediately);
                fadingOutMusic.RemoveAt(i);
            }
        }

        private void ResetMusicFade(float initialVolume = 1f)
        {
            float clamped = Mathf.Clamp01(initialVolume);
            musicVolume = clamped;
            musicTargetVolume = clamped;
            musicFadeRate = 0f;
            musicPauseOnZero = false;
            musicStopOnZero = false;
        }

        public static void StopAllLoops(bool immediately = false)
        {
            if (current == null)
                return;
            current.fadingOutMusic.Clear();
            foreach (SoundHandle handle in current.loops)
                handle.Stop(immediately);
            current.ClearMusic();
        }

        /// <summary>Sets a bus volume in the range 0–1. Saving settings is the caller's responsibility.</summary>
        public static bool SetVolume(SoundBus bus, float volume)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume))
                return false;
            if (!TryGetBusPath(bus, out string path))
                return false;

            float clamped = Mathf.Clamp01(volume);
            desiredVolumes[bus] = clamped;

            if (!IsInitialized)
                return IsAudioEnabled;

            return current.ApplyBusVolume(path, clamped);
        }

        private static bool TryGetBusPath(SoundBus bus, out string path)
        {
            switch (bus)
            {
                case SoundBus.Master: path = "bus:/"; return true;
                case SoundBus.UI: path = "bus:/UI"; return true;
                case SoundBus.SFX: path = "bus:/SFX"; return true;
                case SoundBus.Music: path = "bus:/Music"; return true;
                default: path = null; return false;
            }
        }

        private bool ApplyBusVolume(string path, float clampedVolume)
        {
            FMOD.RESULT result = RuntimeManager.StudioSystem.getBus(path, out Bus target);
            return Check(result, $"Find {path}")
                && Check(target.setVolume(clampedVolume), $"Set volume: {path}");
        }

        private void ApplyDesiredVolumes()
        {
            foreach (KeyValuePair<SoundBus, float> pair in desiredVolumes)
            {
                if (TryGetBusPath(pair.Key, out string path))
                    ApplyBusVolume(path, pair.Value);
            }
        }

        private static SoundManager GetManager()
        {
            if (!IsAudioEnabled)
                return null;
            if (current == null)
                new GameObject("SoundManager").AddComponent<SoundManager>();
            return current;
        }

        private void Awake()
        {
            if (current != null && current != this)
            {
                Destroy(gameObject);
                return;
            }
            current = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private bool EnsureInitialized()
        {
            if (initialized)
                return RuntimeManager.IsInitialized;
            if (initializationFailed || shuttingDown || quitting)
                return false;

            try
            {
                if (events == null)
                {
                    if (!catalogLoad.IsValid())
                        catalogLoad = Addressables.LoadAssetAsync<SoundCatalog>(SoundCatalog.Address);
                    if (!catalogLoad.IsDone)
                        return false;
                    if (catalogLoad.Status != AsyncOperationStatus.Succeeded || catalogLoad.Result == null)
                        throw new InvalidOperationException(
                            $"Could not load Addressable '{SoundCatalog.Address}': {catalogLoad.OperationException?.Message}");

                    SoundCatalog catalog = catalogLoad.Result;
                    if (!catalog.TryCreateLookup(out events, out string error))
                        throw new InvalidOperationException(error);
                    // The dictionary copies value-type EventReferences; it no longer needs the asset.
                    ReleaseCatalogLoad();
                }

                // FMOD's auto-load setting may already own these banks. Only acquire missing ones.
                if (listenerRig == null)
                    listenerRig = new SoundListenerRig(transform);
                listenerRig.EnsureFallback();
                foreach (string bank in RequiredBanks)
                {
                    if (!RuntimeManager.HasBankLoaded(bank) && !ownedBanks.Contains(bank))
                    {
                        RuntimeManager.LoadBank(bank);
                        ownedBanks.Add(bank);
                    }
                    // Async bank sources can complete on a later frame; don't request them twice.
                    if (!RuntimeManager.HasBankLoaded(bank))
                        return false;
                }
                foreach (string bank in OptionalBanks)
                {
                    if (!RuntimeManager.HasBankLoaded(bank) && !ownedBanks.Contains(bank))
                    {
                        if (!HasOptionalBankFile(bank))
                            continue;
                        RuntimeManager.LoadBank(bank);
                        ownedBanks.Add(bank);
                    }
                    if (ownedBanks.Contains(bank) && !RuntimeManager.HasBankLoaded(bank))
                        return false;
                }
                initialized = true;
                ApplyDesiredVolumes();
                return true;
            }
            catch (Exception exception)
            {
                ReleaseCatalogLoad();
                initializationFailed = true;
                WarnOnce($"Initialization failed: {exception.Message} Call InitializeAsync() to retry after fixing the catalog/banks.");
                return false;
            }
        }

        private static bool HasOptionalBankFile(string bank)
        {
            string fileName = Path.HasExtension(bank) ? bank : bank + ".bank";
#if UNITY_EDITOR
            Settings settings = Settings.Instance;
            if (settings != null && !string.IsNullOrEmpty(settings.SourceBankPath))
            {
                string editorFolder = settings.HasPlatforms
                    ? Path.Combine(settings.SourceBankPath, "Desktop")
                    : settings.SourceBankPath;
                if (File.Exists(Path.Combine(editorFolder, fileName)))
                    return true;
            }
#endif
            string folder = Application.streamingAssetsPath;
#if !UNITY_EDITOR
            Settings runtimeSettings = Settings.Instance;
            if (runtimeSettings != null && !string.IsNullOrEmpty(runtimeSettings.TargetSubFolder))
                folder = Path.Combine(folder, runtimeSettings.TargetSubFolder);
#endif
            return !string.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, fileName));
        }

        private bool TryCreate(SoundKey key, bool spatial, bool loop, Vector3 position,
            Transform emitter, out EventInstance instance, bool isMusic = false)
        {
            instance = default;
            if (spatial && !IsWorldListenerReady)
                return false;
            if (!EnsureInitialized())
                return false;
            // Keep UI and gameplay audio available when the optional BGM is not distributed.
            if (isMusic && !RuntimeManager.HasBankLoaded("Music"))
                return false;
            if (!events.TryGetValue(key, out EventReference reference))
            {
                WarnOnce($"Unknown sound key: {key}.");
                return false;
            }

            try
            {
                EventDescription description = RuntimeManager.GetEventDescription(reference);
                if (!Check(description.is3D(out bool is3D), $"Read spatial mode: {key}")
                    || !Check(description.isOneshot(out bool isOneShot), $"Read playback mode: {key}"))
                    return false;
                if (is3D != spatial || isOneShot == loop)
                {
                    WarnOnce($"{key} is a {(is3D ? "3D" : "2D")} {(isOneShot ? "one-shot" : "loop")}; use the matching Play/PlayAt/PlayLoop API.");
                    return false;
                }
                if (!Check(description.createInstance(out instance), $"Create: {key}"))
                    return false;
                if (spatial)
                {
                    FMOD.ATTRIBUTES_3D attributes = emitter != null
                        ? RuntimeUtils.To3DAttributes(emitter) : RuntimeUtils.To3DAttributes(position);
                    if (!Check(instance.set3DAttributes(attributes), $"Position: {key}"))
                    {
                        instance.release();
                        instance = default;
                        return false;
                    }
                }
                return true;
            }
            catch (Exception exception)
            {
                if (instance.isValid())
                    instance.release();
                instance = default;
                WarnOnce($"Cannot create {key}: {exception.Message}");
                return false;
            }
        }

        private static bool PlayOneShot(SoundKey key, bool spatial, Vector3 position)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SoundDebugPlaybackKind kind = spatial ? SoundDebugPlaybackKind.OneShot3D : SoundDebugPlaybackKind.OneShot2D;
#endif
            SoundManager manager = GetManager();
            if (manager == null || !manager.TryCreate(key, spatial, false, position, null, out EventInstance instance))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(manager, key, kind, spatial, false);
#endif
                return false;
            }
            bool started = manager.Check(instance.start(), $"Start: {key}");
            // A released one-shot finishes naturally; a failed start must still release its instance.
            manager.Check(instance.release(), $"Release: {key}");
            if (started && spatial)
                manager.spatialOneShots.Add(instance);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            NotifyDebugPlayback(manager, key, kind, spatial, started, started ? null : "StartFailed");
#endif
            return started;
        }

        private static SoundHandle StartLoop(SoundKey key, bool spatial, Vector3 position,
            Transform emitter, SoundLifetime lifetime, int? ownerSceneHandle = null, bool isMusic = false,
            float initialVolume = 1f)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SoundDebugPlaybackKind kind = isMusic
                ? SoundDebugPlaybackKind.Music
                : (spatial ? SoundDebugPlaybackKind.Loop3D : SoundDebugPlaybackKind.Loop2D);
#endif
            if (lifetime != SoundLifetime.Scene && lifetime != SoundLifetime.Persistent)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(current, key, kind, spatial, false, "InvalidLifetime");
#endif
                return SoundHandle.Invalid;
            }
            SoundManager manager = GetManager();
            if (manager == null || !manager.TryCreate(key, spatial, true, position, emitter, out EventInstance instance, isMusic))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(manager, key, kind, spatial, false);
#endif
                return SoundHandle.Invalid;
            }
            if (initialVolume < 1f)
                instance.setVolume(Mathf.Clamp01(initialVolume));
            if (!manager.Check(instance.start(), $"Start loop: {key}"))
            {
                instance.release();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NotifyDebugPlayback(manager, key, kind, spatial, false, "StartFailed");
#endif
                return SoundHandle.Invalid;
            }
            int sceneHandle = emitter != null ? emitter.gameObject.scene.handle
                : ownerSceneHandle ?? SceneManager.GetActiveScene().handle;
            var handle = new SoundHandle(manager, instance, lifetime, sceneHandle, emitter, spatial);
            manager.loops.Add(handle);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            NotifyDebugPlayback(manager, key, kind, spatial, true);
#endif
            return handle;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static void NotifyDebugPlayback(SoundManager manager, SoundKey key, SoundDebugPlaybackKind kind,
            bool spatial, bool succeeded, string explicitReason = null)
        {
            if (quitting || !Application.isPlaying || OnDebugPlayback == null)
                return;

            string reason = explicitReason;
            if (!succeeded && reason == null)
            {
                if (manager == null)
                    reason = "AudioDisabled";
                else if (spatial && !IsWorldListenerReady)
                    reason = "NoWorldListener";
                else if (!manager.initialized)
                    reason = "NotInitialized";
                else if (kind == SoundDebugPlaybackKind.Music && !RuntimeManager.HasBankLoaded("Music"))
                    reason = "MusicBankMissing";
                else if (manager.events != null && !manager.events.ContainsKey(key))
                    reason = "UnknownKey";
                else
                    reason = "Failed";
            }

            try
            {
                OnDebugPlayback?.Invoke(new SoundDebugPlaybackEvent(key, kind, succeeded, reason));
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
#endif

        private void TickMusicFade()
        {
            for (int i = fadingOutMusic.Count - 1; i >= 0; i--)
            {
                FadingMusic fading = fadingOutMusic[i];
                if (fading.Handle == null || !fading.Handle.IsPlaying)
                {
                    fadingOutMusic.RemoveAt(i);
                    continue;
                }

                fading.Volume = Mathf.MoveTowards(fading.Volume, 0f, fading.FadeRate * Time.unscaledDeltaTime);
                fading.Handle.SetVolume(fading.Volume);
                if (fading.Volume <= 0f)
                {
                    fading.Handle.Stop(true);
                    fadingOutMusic.RemoveAt(i);
                }
            }

            if (music == null || !music.IsPlaying || musicFadeRate <= 0f)
                return;

            musicVolume = Mathf.MoveTowards(musicVolume, musicTargetVolume, musicFadeRate * Time.unscaledDeltaTime);
            music.SetVolume(musicVolume);
            if (!Mathf.Approximately(musicVolume, musicTargetVolume))
                return;

            musicFadeRate = 0f;
            if (musicVolume > 0f)
                return;

            if (musicStopOnZero)
            {
                musicStopOnZero = false;
                musicPauseOnZero = false;
                music.Stop(true);
                ClearMusic();
            }
            else if (musicPauseOnZero)
            {
                musicPauseOnZero = false;
                music.SetPaused(true);
            }
        }

        private void Update()
        {
            if (listenerRig != null && listenerRig.HasWorldListener && !listenerRig.IsWorldReady)
                ClearWorldListener();
            if (!initialized && !initializationFailed && (catalogLoad.IsValid() || events != null))
                EnsureInitialized();
            TickMusicFade();
            for (int i = loops.Count - 1; i >= 0; i--)
            {
                SoundHandle handle = loops[i];
                if (!handle.Tick())
                {
                    if (ReferenceEquals(handle, music))
                        ClearMusic();
                    for (int j = fadingOutMusic.Count - 1; j >= 0; j--)
                    {
                        if (ReferenceEquals(fadingOutMusic[j].Handle, handle))
                            fadingOutMusic.RemoveAt(j);
                    }
                    loops.RemoveAt(i);
                }
            }
            for (int i = spatialOneShots.Count - 1; i >= 0; i--)
            {
                EventInstance instance = spatialOneShots[i];
                if (!RuntimeManager.IsInitialized || !instance.isValid()
                    || instance.getPlaybackState(out PLAYBACK_STATE state) != FMOD.RESULT.OK
                    || state == PLAYBACK_STATE.STOPPED)
                    spatialOneShots.RemoveAt(i);
            }
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (music != null && music.BelongsToScene(scene.handle))
                ClearMusic();
            foreach (SoundHandle handle in loops)
            {
                if (handle.BelongsToScene(scene.handle))
                    handle.Stop();
            }
        }

        private bool Check(FMOD.RESULT result, string operation)
        {
            if (result == FMOD.RESULT.OK)
                return true;
            WarnOnce($"{operation}: {result}.");
            return false;
        }

        private void WarnOnce(string message)
        {
            if (warnings.Add(message))
                Debug.LogWarning($"[SoundManager] {message}", this);
        }

        private void OnApplicationQuit()
        {
            if (current != this)
                return;
            quitting = true;
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
            if (current == this)
                current = null;
        }

        private void ReleaseCatalogLoad()
        {
            if (!catalogLoad.IsValid())
                return;
            Addressables.Release(catalogLoad);
            catalogLoad = default;
        }

        private void Shutdown()
        {
            if (shuttingDown)
                return;
            listenerRig?.Dispose();
            listenerRig = null;
            StopWorldSounds();
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            foreach (SoundHandle handle in loops)
                handle.Stop(true);
            loops.Clear();
            fadingOutMusic.Clear();
            ClearMusic();
            // Releasing a pending handle also releases its asset when the asynchronous load completes.
            ReleaseCatalogLoad();
            // Never resurrect FMOD while Unity is tearing objects down.
            if (RuntimeManager.IsInitialized)
            {
                for (int i = ownedBanks.Count - 1; i >= 0; i--)
                    RuntimeManager.UnloadBank(ownedBanks[i]);
            }
            ownedBanks.Clear();
            events = null;
            initialized = false;
            shuttingDown = true;
        }
    }
}
