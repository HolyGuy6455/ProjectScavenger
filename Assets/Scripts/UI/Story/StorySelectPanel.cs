using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Scavenger.Network;
using Scavenger.Story;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 챕터 내 에피소드 목록(좌측 세로 책갈피)과 오버레이(해금 승인서/스토리 플레이어) 흐름을 조율합니다.
    /// </summary>
    public class StorySelectPanel : MonoBehaviour
    {
        [Header("Header & Episode List")]
        [SerializeField] private TextMeshProUGUI chapterTitleText;
        [SerializeField] private TextMeshProUGUI progressCountText;
        [SerializeField] private ScrollRect episodeScrollRect;
        [SerializeField] private Transform episodeListContent;
        [SerializeField] private StoryEpisodeTabNode episodeTabPrefab;

        [Header("Detail View & Overlays")]
        [SerializeField] private StoryDetailMemoView detailMemoView;
        [SerializeField] private GameObject storyPlayerPrefab;
        [SerializeField] private StoryUnlockPopup storyUnlockPopupPrefab;

        private readonly List<StoryEpisodeTabNode> _spawnedTabs = new List<StoryEpisodeTabNode>();
        private readonly List<StoryData> _chapterStories = new List<StoryData>();

        private int _currentChapterId = 1;
        private int _selectedStoryId;
        private bool _hasUserSelected;
        private bool _isLoadingScript;
        private bool _isQuitting;
        private CancellationTokenSource _scriptLoadCts;
        private GameObject _playerOverlayInstance;
        private StoryUnlockPopup _unlockPopupInstance;

        public bool IsStoryPlaybackActive =>
            _isLoadingScript || (_playerOverlayInstance != null && _playerOverlayInstance.activeInHierarchy);

        public void SetChapterForNextOpen(int chapterId)
        {
            int nextChapterId = chapterId > 0 ? chapterId : 1;
            if (_currentChapterId != nextChapterId)
            {
                _currentChapterId = nextChapterId;
                _hasUserSelected = false;
                _selectedStoryId = 0;
            }
        }

        private void OnApplicationQuit()
        {
            _isQuitting = true;
        }

        private void OnEnable()
        {
            _hasUserSelected = false;
            _selectedStoryId = 0;

            if (StoryProgressManager.HasInstance || Application.isPlaying)
                StoryProgressManager.Instance.OnStoryStatesUpdated += RefreshUI;

            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated += RefreshUI;
                UserDataManager.Instance.OnCurrencyDataUpdated += RefreshUI;
            }
            LocalizationManager.OnLanguageChanged += RefreshUI;

            RefreshUI();

            if (Application.isPlaying)
            {
                bool needLoadingOverlay = !StoryProgressManager.Instance.HasLoaded;
                StoryProgressManager.Instance.FetchStoryList(showLoading: needLoadingOverlay);
            }
        }

        private void OnDisable()
        {
            if (StoryProgressManager.HasInstance)
                StoryProgressManager.Instance.OnStoryStatesUpdated -= RefreshUI;

            if (UserDataManager.Instance != null)
            {
                UserDataManager.Instance.OnItemDataUpdated -= RefreshUI;
                UserDataManager.Instance.OnCurrencyDataUpdated -= RefreshUI;
            }
            LocalizationManager.OnLanguageChanged -= RefreshUI;

            CancelScriptLoad();

            if (_playerOverlayInstance != null && _playerOverlayInstance.activeSelf)
            {
                var ctrl = _playerOverlayInstance.GetComponent<StoryPlayerController>();
                if (ctrl != null) ctrl.StopPlayback();
                _playerOverlayInstance.SetActive(false);
            }

            if (_unlockPopupInstance != null && _unlockPopupInstance.gameObject.activeSelf)
                _unlockPopupInstance.CloseSelf();

            if (!_isQuitting && Application.isPlaying
                && StoryProgressManager.HasInstance && StoryProgressManager.Instance.HasPendingRewardsHint)
            {
                PendingRewardManager.Instance.ClaimPendingRewards(showLoading: false, showErrorToast: false);
            }
        }

        private void OnDestroy()
        {
            CancelScriptLoad();

            if (_playerOverlayInstance != null)
            {
                Destroy(_playerOverlayInstance);
                _playerOverlayInstance = null;
            }

            if (_unlockPopupInstance != null)
            {
                Destroy(_unlockPopupInstance.gameObject);
                _unlockPopupInstance = null;
            }
        }

        public void RefreshUI()
        {
            LoadChapterStories();
            EnsureDefaultSelection();

            if (chapterTitleText != null)
            {
                LocalizedText.ApplyFont(chapterTitleText);
                string chapterKey = $"STORY_CHAPTER_TITLE_{_currentChapterId}";
                chapterTitleText.text = LocalizationManager.HasKey(chapterKey)
                    ? LocalizationManager.Get(chapterKey)
                    : $"Chapter {_currentChapterId}";
            }

            int readCount = 0;
            StoryProgressManager progressMgr = StoryProgressManager.Instance;
            foreach (StoryData s in _chapterStories)
            {
                if (progressMgr.IsRead(s.id)) readCount++;
            }

            if (progressCountText != null)
            {
                LocalizedText.ApplyFont(progressCountText);
                progressCountText.text = StoryUIHelper.GetLocalizedFormat(
                    "UI_STORY_PROGRESS_COUNT",
                    "{0} / {1} 열람",
                    readCount,
                    _chapterStories.Count);
            }

            EnsureTabPool(_chapterStories.Count);
            for (int i = 0; i < _spawnedTabs.Count; i++)
            {
                StoryEpisodeTabNode node = _spawnedTabs[i];
                if (node == null) continue;

                if (i < _chapterStories.Count)
                {
                    StoryData story = _chapterStories[i];
                    StoryEpisodeState state = progressMgr.GetEpisodeState(story);
                    bool isSelected = story.id == _selectedStoryId;
                    node.Setup(story, state, isSelected, OnEpisodeTabClicked);
                }
                else
                {
                    node.gameObject.SetActive(false);
                }
            }

            if (episodeListContent is RectTransform listRt)
                LayoutRebuilder.ForceRebuildLayoutImmediate(listRt);

            ScrollToSelectedTab();

            StoryData selectedStory = _chapterStories.Find(s => s.id == _selectedStoryId);
            StoryEpisodeState selectedState = selectedStory != null
                ? progressMgr.GetEpisodeState(selectedStory)
                : StoryEpisodeState.Locked;
            bool isRewarded = selectedStory != null && progressMgr.IsRewarded(selectedStory.id);

            if (detailMemoView != null)
            {
                detailMemoView.Bind(selectedStory, selectedState, isRewarded, () => HandlePrimaryAction(selectedStory));
                if (_isLoadingScript)
                    detailMemoView.SetPrimaryActionInteractable(false);
            }
        }

        private void LoadChapterStories()
        {
            _chapterStories.Clear();
            if (DataManager.Instance == null) return;

            List<StoryData> allStories = DataManager.Instance.GetAllData<StoryData>("Story");
            if (allStories == null) return;

            foreach (StoryData story in allStories
                .Where(s => s != null && s.chapterId == _currentChapterId)
                .OrderBy(s => s.episodeIndex)
                .ThenBy(s => s.id))
            {
                _chapterStories.Add(story);
            }
        }

        private void EnsureDefaultSelection()
        {
            if (_chapterStories.Count == 0)
            {
                _selectedStoryId = 0;
                return;
            }

            if (_hasUserSelected && _selectedStoryId > 0 && _chapterStories.Exists(s => s.id == _selectedStoryId))
                return;

            StoryProgressManager progressMgr = StoryProgressManager.Instance;
            StoryData best =
                _chapterStories.FirstOrDefault(s => progressMgr.GetEpisodeState(s) == StoryEpisodeState.Unlockable)
                ?? _chapterStories.FirstOrDefault(s => progressMgr.GetEpisodeState(s) == StoryEpisodeState.Unread)
                ?? _chapterStories.FirstOrDefault(s => progressMgr.GetEpisodeState(s) == StoryEpisodeState.Locked)
                ?? _chapterStories[0];

            _selectedStoryId = best != null ? best.id : 0;
        }

        private void ScrollToSelectedTab()
        {
            if (episodeScrollRect == null || episodeScrollRect.content == null || episodeScrollRect.viewport == null)
                return;

            int selectedIndex = _chapterStories.FindIndex(s => s.id == _selectedStoryId);
            if (selectedIndex < 0 || selectedIndex >= _spawnedTabs.Count || _spawnedTabs[selectedIndex] == null)
                return;

            Canvas.ForceUpdateCanvases();

            float contentWidth = episodeScrollRect.content.rect.width;
            float viewportWidth = episodeScrollRect.viewport.rect.width;
            if (contentWidth <= viewportWidth + 1f)
            {
                episodeScrollRect.horizontalNormalizedPosition = 0f;
                return;
            }

            RectTransform tabRt = _spawnedTabs[selectedIndex].transform as RectTransform;
            if (tabRt == null) return;

            Bounds tabBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(episodeScrollRect.content, tabRt);
            float offsetFromLeft = tabBounds.center.x - episodeScrollRect.content.rect.xMin;
            float targetLeft = offsetFromLeft - (viewportWidth * 0.5f);
            float maxScroll = contentWidth - viewportWidth;
            episodeScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(targetLeft / maxScroll);
        }

        private void EnsureTabPool(int requiredCount)
        {
            if (episodeListContent == null) return;

            if (_spawnedTabs.Count == 0)
            {
                foreach (Transform child in episodeListContent)
                {
                    var node = child.GetComponent<StoryEpisodeTabNode>();
                    if (node != null) _spawnedTabs.Add(node);
                }
            }

            if (episodeTabPrefab == null)
                episodeTabPrefab = Resources.Load<StoryEpisodeTabNode>("UIPrefabs/Node/StoryEpisodeTabNode");

            while (_spawnedTabs.Count < requiredCount && episodeTabPrefab != null)
            {
                StoryEpisodeTabNode newTab = Instantiate(episodeTabPrefab, episodeListContent, false);
                _spawnedTabs.Add(newTab);
            }
        }

        private void OnEpisodeTabClicked(StoryData story)
        {
            if (story == null || story.id == _selectedStoryId) return;
            _hasUserSelected = true;
            _selectedStoryId = story.id;
            RefreshUI();
        }

        private void HandlePrimaryAction(StoryData story)
        {
            if (story == null) return;

            StoryEpisodeState state = StoryProgressManager.Instance.GetEpisodeState(story);
            if (state == StoryEpisodeState.Unlockable)
                OpenUnlockPopup(story);
            else if (state == StoryEpisodeState.Unread || state == StoryEpisodeState.Read)
                _ = PlayStoryAsync(story);
        }

        private void OpenUnlockPopup(StoryData story)
        {
            if (story == null) return;

            if (OutGameUIManager.Instance != null)
            {
                StoryUnlockPopup managedPopup = OutGameUIManager.Instance.ShowPopup<StoryUnlockPopup>(OutGamePopupType.StoryUnlock);
                if (managedPopup != null)
                {
                    managedPopup.Open(story, RefreshUI, openedViaOutGameUIManager: true);
                    return;
                }
            }

            if (_unlockPopupInstance == null)
            {
                StoryUnlockPopup prefab = storyUnlockPopupPrefab != null
                    ? storyUnlockPopupPrefab
                    : Resources.Load<StoryUnlockPopup>("UIPrefabs/Popups/StoryUnlockPopup");

                if (prefab == null)
                {
                    Debug.LogError("[StorySelectPanel] StoryUnlockPopup prefab not found.");
                    return;
                }

                Transform parent = ResolveOverlayParent();
                _unlockPopupInstance = Instantiate(prefab, parent, false);
            }

            _unlockPopupInstance.Open(story, RefreshUI, openedViaOutGameUIManager: false);
        }

        private async Awaitable PlayStoryAsync(StoryData story)
        {
            if (story == null || _isLoadingScript || DataManager.Instance == null) return;

            _isLoadingScript = true;
            if (detailMemoView != null) detailMemoView.SetPrimaryActionInteractable(false);

            CancelScriptLoad();
            _scriptLoadCts = new CancellationTokenSource();

            StoryScriptData script = null;
            using (CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                _scriptLoadCts.Token,
                destroyCancellationToken))
            {
                try
                {
                    script = await DataManager.Instance.LoadStoryScriptAsync(story.scriptId, linkedCts.Token);
                }
                catch (System.OperationCanceledException)
                {
                    return;
                }
                finally
                {
                    _isLoadingScript = false;
                }
            }

            if (this == null || !gameObject.activeInHierarchy) return;

            if (script == null)
            {
                RefreshUI();
                NetworkRequestManager.Instance.ShowToast(
                    StoryUIHelper.GetLocalizedFormat(
                        "UI_STORY_ERR_SCRIPT_LOAD",
                        "스토리 스크립트({0})를 불러오지 못했습니다.",
                        story.scriptId));
                return;
            }

            if (_playerOverlayInstance == null)
            {
                GameObject prefab = storyPlayerPrefab != null
                    ? storyPlayerPrefab
                    : Resources.Load<GameObject>("UIPrefabs/Panels/StoryPlayerPanel");

                if (prefab == null)
                {
                    RefreshUI();
                    Debug.LogError("[StorySelectPanel] StoryPlayerPanel prefab not found.");
                    return;
                }

                _playerOverlayInstance = Instantiate(prefab, ResolveOverlayParent(), false);
            }

            _playerOverlayInstance.SetActive(true);
            _playerOverlayInstance.transform.SetAsLastSibling();

            StoryPlayerController controller = _playerOverlayInstance.GetComponent<StoryPlayerController>();
            if (controller == null)
            {
                _playerOverlayInstance.SetActive(false);
                RefreshUI();
                Debug.LogError("[StorySelectPanel] StoryPlayerController missing on StoryPlayerPanel.");
                return;
            }

            controller.PlayScript(script, 0, wasSkipped => HandleStoryPlaybackFinished(story, wasSkipped));
        }

        private void HandleStoryPlaybackFinished(StoryData story, bool wasSkipped)
        {
            if (_playerOverlayInstance != null)
                _playerOverlayInstance.SetActive(false);

            if (this == null || story == null) return;

            if (OutGameUIManager.Instance != null)
                OutGameUIManager.Instance.TryShowDeferredRewardClaimPopup();

            if (gameObject.activeInHierarchy)
                RefreshUI();

            StoryProgressManager.Instance.CompleteStory(
                story.id,
                onSuccess: response =>
                {
                    if (this == null || !gameObject.activeInHierarchy) return;
                    RefreshUI();

                    if (response != null && response.hasPendingRewards && Application.isPlaying)
                        PendingRewardManager.Instance.ClaimPendingRewards(showLoading: false, showErrorToast: false);
                },
                onFailure: _ => { if (this != null && gameObject.activeInHierarchy) RefreshUI(); },
                showLoading: true);
        }

        private Transform ResolveOverlayParent()
        {
            Canvas rootCanvas = GetComponentInParent<Canvas>();
            if (rootCanvas != null)
                return rootCanvas.rootCanvas.transform;
            return transform.parent != null ? transform.parent : transform;
        }

        private void CancelScriptLoad()
        {
            if (_scriptLoadCts != null)
            {
                _scriptLoadCts.Cancel();
                _scriptLoadCts.Dispose();
                _scriptLoadCts = null;
            }
        }
    }
}
