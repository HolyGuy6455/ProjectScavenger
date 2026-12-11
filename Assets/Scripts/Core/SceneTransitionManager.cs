using Scavenger.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Scavenger.Core
{
    public enum LoadingIntent
    {
        None,
        EnterInGame,
        ReturnToLobby,
        StartSingleplayerHost,
        ReturnToIngameTest,
        ReturnToLogin,
        // 나중에 EnterDungeon 등 추가 가능
    }

    public static class SceneTransitionManager
    {
        public static LoadingIntent CurrentIntent { get; private set; } = LoadingIntent.None;
        private static int _lastPlayedStageId;
        private static StageType _lastPlayedStageType = StageType.None;
        private static bool _returnToStageInfoPending;

        public static bool HasLastPlayedStage => _lastPlayedStageId > 0;
        public static int LastPlayedStageId => _lastPlayedStageId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            CurrentIntent = LoadingIntent.None;
            _lastPlayedStageId = 0;
            _lastPlayedStageType = StageType.None;
            _returnToStageInfoPending = false;
        }

        public static void LoadSceneWithIntent(LoadingIntent intent, string loadingSceneName = "LoadingScene")
        {
            CurrentIntent = intent;
            // 이전 씬 카메라가 로딩 중 다시 리스너를 등록하지 못하게 막습니다.
            SoundManager.BeginSceneTransition();
            Debug.Log($"[SceneTransition] 로딩 씬으로 이동합니다. 인텐트: {intent}");
            SceneManager.LoadScene(loadingSceneName);
        }

        // 인텐트를 소모(확인)한 후 초기화하는 유틸리티 메서드 (실수 방지용)
        public static void ConsumeIntent()
        {
            CurrentIntent = LoadingIntent.None;
        }

        public static void RecordLastPlayedStage(int stageId, StageType stageType)
        {
            if (stageId <= 0) return;
            _lastPlayedStageId = stageId;
            _lastPlayedStageType = stageType == StageType.None ? StageType.Normal : stageType;
        }

        public static void MarkReturnToStageInfoIfAvailable()
        {
            if (_lastPlayedStageId > 0)
            {
                _returnToStageInfoPending = true;
            }
        }

        public static bool TryConsumeReturnToStageInfo(out int stageId, out StageType stageType)
        {
            if (!_returnToStageInfoPending || _lastPlayedStageId <= 0)
            {
                stageId = 0;
                stageType = StageType.Normal;
                return false;
            }

            _returnToStageInfoPending = false;
            stageId = _lastPlayedStageId;
            stageType = _lastPlayedStageType == StageType.None ? StageType.Normal : _lastPlayedStageType;
            return true;
        }

        public static void ClearReturnToStageInfo(bool clearLastPlayedStage = false)
        {
            _returnToStageInfoPending = false;
            if (clearLastPlayedStage)
            {
                _lastPlayedStageId = 0;
                _lastPlayedStageType = StageType.None;
            }
        }

        public static int ResolveCurrentStageId()
        {
            StageMinimapBounds bounds = Object.FindFirstObjectByType<StageMinimapBounds>();
            if (bounds != null)
            {
                int resolved = bounds.ResolveStageId();
                if (resolved > 0) return resolved;
            }

            if (_lastPlayedStageId > 0)
            {
                return _lastPlayedStageId;
            }

            if (Scavenger.UI.OutGameUIManager.Instance != null && Scavenger.UI.OutGameUIManager.Instance.SelectedStageId > 0)
            {
                return Scavenger.UI.OutGameUIManager.Instance.SelectedStageId;
            }

            return 1;
        }
    }
}
