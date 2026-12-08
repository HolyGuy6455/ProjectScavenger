using Scavenger.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scavenger.UI
{
    /// <summary>
    /// Declares panel or scene background music.
    /// Inside OutGameUIManager, panel BGM transitions and inheritance are coordinated centrally;
    /// outside OutGameUIManager (such as preview scenes), it plays directly on enable.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UI_SceneMusic : MonoBehaviour
    {
        [SerializeField] private SoundKey soundKey = SoundKey.LobbyMusic;
        [Min(0f)] [SerializeField] private float fadeInSeconds = 0.5f;
        [Min(0f)] [SerializeField] private float fadeOutSeconds = 0.5f;

        private uint requestVersion;

        public SoundKey SoundKey => soundKey;
        public float FadeInSeconds => fadeInSeconds;
        public float FadeOutSeconds => fadeOutSeconds;

#if UNITY_EDITOR
        public void ConfigureForEditor(SoundKey key, float fadeIn = 0.5f, float fadeOut = 0.5f)
        {
            soundKey = key;
            fadeInSeconds = Mathf.Max(0f, fadeIn);
            fadeOutSeconds = Mathf.Max(0f, fadeOut);
        }
#endif

        private async void OnEnable()
        {
            uint version = ++requestVersion;
            if (!SoundManager.IsAudioEnabled || soundKey == SoundKey.None)
                return;

            if (OutGameUIManager.Instance != null && OutGameUIManager.Instance.OwnsTransform(transform))
                return;

            Scene ownerScene = gameObject.scene;
            SoundKey requestedKey = soundKey;
            float requestedFadeIn = fadeInSeconds;
            float requestedFadeOut = fadeOutSeconds;

            try
            {
                if (!await SoundManager.InitializeAsync())
                    return;

                // Disabling a cached panel does not cancel its scene's music request.
                // A destroyed/moved panel or a newer request must not start stale music.
                if (this == null || !enabled || version != requestVersion
                    || !ownerScene.IsValid() || !ownerScene.isLoaded
                    || gameObject.scene != ownerScene)
                    return;

                SoundManager.PlayOrResumeMusic(requestedKey, ownerScene, requestedFadeIn, requestedFadeOut);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }
}
