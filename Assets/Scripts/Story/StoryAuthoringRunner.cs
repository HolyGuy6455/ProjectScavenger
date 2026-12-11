using System;
using System.IO;
using UnityEngine;

namespace Scavenger.Story
{
    /// <summary>
    /// Entry point inside StoryAuthoring.unity for Play Mode testing from any step.
    /// </summary>
    public class StoryAuthoringRunner : MonoBehaviour
    {
        public const string PrefHasPendingPlay = "StoryAuthoring.HasPendingPlay";
        public const string PrefPendingScriptPath = "StoryAuthoring.PendingScriptPath";
        public const string PrefPendingStartStep = "StoryAuthoring.PendingStartStep";

        [SerializeField] private StoryPlayerController controller;
        [SerializeField] private string defaultScriptRelativePath = "Assets/GameData/Stories/story_ch01_ep01.json";
        [SerializeField] private LanguageCode previewLanguage = LanguageCode.KO;

        private async Awaitable Start()
        {
#if UNITY_EDITOR
            Application.runInBackground = true;
#endif
            if (controller == null)
            {
                controller = FindFirstObjectByType<StoryPlayerController>();
            }
            if (controller == null)
            {
                Debug.LogError("[StoryAuthoringRunner] StoryPlayerController not found in scene.");
                return;
            }

            string path = ResolveScriptPath(out int startStep);
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[StoryAuthoringRunner] Script file not found: {path}");
                return;
            }

#if UNITY_EDITOR
            LocalizationManager.ReloadEditorTsvCache();
#endif
            try
            {
                await LocalizationManager.LoadLanguageAsync(previewLanguage, destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            string json = File.ReadAllText(path);
            StoryScriptData script = JsonUtility.FromJson<StoryScriptData>(json);
            if (script == null)
            {
                Debug.LogError($"[StoryAuthoringRunner] Failed to parse script: {path}");
                return;
            }

            controller.PlayScript(script, startStep, skipped =>
            {
                Debug.Log($"[StoryAuthoringRunner] Playback finished (skipped={skipped}, script={script.scriptId}).");
            });
        }

        public void BindController(StoryPlayerController target)
        {
            controller = target;
        }

        private string ResolveScriptPath(out int startStep)
        {
            startStep = 0;
            string relPath = defaultScriptRelativePath;

#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetBool(PrefHasPendingPlay, false))
            {
                UnityEditor.EditorPrefs.DeleteKey(PrefHasPendingPlay);
                string saved = UnityEditor.EditorPrefs.GetString(PrefPendingScriptPath, string.Empty);
                if (!string.IsNullOrEmpty(saved)) relPath = saved;
                startStep = Mathf.Max(0, UnityEditor.EditorPrefs.GetInt(PrefPendingStartStep, 0));
            }
#endif

            if (Path.IsPathRooted(relPath)) return relPath;
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, relPath));
        }
    }
}
