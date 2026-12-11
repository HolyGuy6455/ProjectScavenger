using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using System;
using TMPro;

namespace Scavenger.UI
{
    public struct LootInfo
    {
        public int itemId;
        public int count;
        public bool isBonus;
    }

    public struct CharExpResult
    {
        public CharData charData;
        public int oldLevel;
        public int newLevel;
        public int oldExp;
        public int newExp;
        public int maxExpForOldLevel;
        public int maxExpForNewLevel;
        public int addedExp;
    }
    
    public struct PlayerExpResult
    {
        public int oldLevel;
        public int newLevel;
        public int oldExp;
        public int newExp;
        public int maxExpForOldLevel;
        public int maxExpForNewLevel;
        public int addedExp;
    }

    public struct StageClearSummary
    {
        public int stageId;
        public float clearTimeSeconds;
        public int killedEnemyCount;
    }

    public class StageClearPopup : MonoBehaviour
    {
        [Header("Header Summary")]
        [SerializeField] private TextMeshProUGUI stageTitleText;
        [SerializeField] private TextMeshProUGUI clearTimeText;
        [SerializeField] private TextMeshProUGUI killedEnemiesText;

        [Header("Loot Scroll View")]
        [SerializeField] private ScrollRect lootScrollRect;
        [SerializeField] private Transform scrollContent;
        [SerializeField] private StageClearItemRow rowPrefab;
        [SerializeField] private int itemsPerRow = 8;
        [SerializeField] private TextMeshProUGUI totalLootCountText;
        [SerializeField] private GameObject emptyLootObject;
        [SerializeField] private GameObject scrollCueObject;
        
        [Header("Character EXP View")]
        [Tooltip("프리팹에 미리 배치된 4개의 캐릭터 노드")]
        [SerializeField] private List<StageClearCharNode> charNodes;

        [Header("Commander EXP Banner")]
        [SerializeField] private TextMeshProUGUI commanderLevelText;
        [SerializeField] private Image commanderExpBarFill;
        [SerializeField] private TextMeshProUGUI commanderExpGainedText;
        [SerializeField] private TextMeshProUGUI commanderExpRatioText;

        [Header("Controls")]
        [SerializeField] private Button confirmButton;
        
        [Header("Mode Visuals")]
        [SerializeField] private UnityFigmaBridge.Runtime.UI.FigmaImage badgeImage;
        [SerializeField] private TextMeshProUGUI badgeText;
        [SerializeField] private GameObject commanderExpBannerObject;
        [SerializeField] private GameObject squadPanelObject;
        [SerializeField] private GameObject lootTitleObject;
        [SerializeField] private RectTransform lootPanelRect;
        [SerializeField] private TextMeshProUGUI emptyLootText;
        [SerializeField] private GameObject scrollTrackObject;

        private static readonly Color FailBadgeFillColor = new Color(0.82f, 0.24f, 0.24f, 1f);
        private static readonly Color FailNoticeTextColor = new Color(0.88f, 0.78f, 0.78f, 0.95f);

        private List<StageClearItemRow> _spawnedRows = new List<StageClearItemRow>();
        private Action _onCloseCallback;
        private StageClearSummary _summary;
        private int _totalLootQuantity;
        private int _currentDisplayedAddedExp;
        private PlayerExpResult _playerExpResultForAnim;
        private bool _isClearMode = true;
        private bool _defaultsCaptured;
        private Color _defaultBadgeFillColor;
        private Color _defaultBadgeTextColor;
        private Vector2 _defaultLootAnchorMin;
        private Vector2 _defaultLootAnchorMax;
        private Color _defaultEmptyLootColor;
        private float _defaultEmptyLootFontSize;

        private void OnEnable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshLocalizedTexts;
            LocalizationManager.OnLanguageChanged += RefreshLocalizedTexts;
            RefreshLocalizedTexts();
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= RefreshLocalizedTexts;
        }

        public void Initialize(List<LootInfo> loots, List<CharExpResult> expResults, PlayerExpResult playerExpResult, Action onCloseCallback = null)
            => Initialize(loots, expResults, playerExpResult, default, onCloseCallback);

        public void Initialize(List<LootInfo> loots, List<CharExpResult> expResults, PlayerExpResult playerExpResult, StageClearSummary summary, Action onCloseCallback = null)
        {
            _isClearMode = true;
            ApplyModeVisuals(true);
            _onCloseCallback = onCloseCallback;
            _summary = summary;
            _playerExpResultForAnim = playerExpResult;
            _currentDisplayedAddedExp = 0;

            int oldMaxExp = Mathf.Max(1, playerExpResult.maxExpForOldLevel);

            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveAllListeners();
                confirmButton.onClick.AddListener(() => {
                    _onCloseCallback?.Invoke();
                });
            }

            // 팝업 자체는 비활성화 상태로 둔 채 데이터 세팅만 함. PlayShowAnimation 시 켜짐.
            SetConfirmButtonInteractable(false);
            ClearLoot();

            // 0. 지휘관 경험치 초기 텍스트 세팅
            if (commanderLevelText != null) commanderLevelText.text = $"Lv.{playerExpResult.oldLevel}";
            if (commanderExpRatioText != null) commanderExpRatioText.text = $"{playerExpResult.oldExp:N0} / {oldMaxExp:N0}";
            if (commanderExpBarFill != null) commanderExpBarFill.fillAmount = Mathf.Clamp01((float)playerExpResult.oldExp / oldMaxExp);

            // 1. 전리품 세팅
            _totalLootQuantity = 0;
            if (loots != null && loots.Count > 0 && rowPrefab != null && scrollContent != null)
            {
                StageClearItemRow currentRow = null;
                int currentCountInRow = 0;

                foreach (var loot in loots)
                {
                    if (loot.count <= 0) continue;

                    ItemData itemData = DataManager.Instance != null ? DataManager.Instance.GetData<ItemData>("Item", loot.itemId) : null;
                    if (itemData == null) continue;

                    if (currentRow == null || currentCountInRow >= itemsPerRow)
                    {
                        currentRow = Instantiate(rowPrefab, scrollContent);
                        _spawnedRows.Add(currentRow);
                        currentCountInRow = 0;
                    }

                    currentRow.AddNode(itemData, loot.count, loot.isBonus);
                    _totalLootQuantity += loot.count;
                    currentCountInRow++;
                }
            }

            bool hasLoot = _totalLootQuantity > 0 && _spawnedRows.Count > 0;
            if (scrollContent != null) scrollContent.gameObject.SetActive(hasLoot);
            if (emptyLootObject != null) emptyLootObject.SetActive(!hasLoot);
            if (scrollCueObject != null) scrollCueObject.SetActive(false);
            if (scrollTrackObject != null) scrollTrackObject.SetActive(false);

            // 2. 캐릭터 경험치 노드 세팅 (미리 배치된 노드 사용)
            if (charNodes != null)
            {
                for (int i = 0; i < charNodes.Count; i++)
                {
                    if (charNodes[i] == null) continue;

                    if (expResults != null && i < expResults.Count)
                    {
                        charNodes[i].gameObject.SetActive(true);
                        var expRes = expResults[i];
                        charNodes[i].Setup(
                            expRes.charData, 
                            expRes.oldLevel, 
                            expRes.newLevel, 
                            expRes.oldExp, 
                            expRes.newExp, 
                            expRes.maxExpForOldLevel, 
                            expRes.maxExpForNewLevel, 
                            expRes.addedExp
                        );
                    }
                    else
                    {
                        // 결과 데이터가 없으면 남는 노드는 숨김 처리
                        charNodes[i].gameObject.SetActive(false);
                    }
                }
            }

            RefreshLocalizedTexts();
        }

        public void InitializeFail(StageClearSummary summary, Action onCloseCallback = null)
        {
            _isClearMode = false;
            _summary = summary;
            _onCloseCallback = onCloseCallback;
            _totalLootQuantity = 0;
            _currentDisplayedAddedExp = 0;

            if (confirmButton != null)
            {
                confirmButton.onClick.RemoveAllListeners();
                confirmButton.onClick.AddListener(() => {
                    _onCloseCallback?.Invoke();
                });
            }

            SetConfirmButtonInteractable(false);
            ClearLoot();
            ApplyModeVisuals(false);
            RefreshLocalizedTexts();
        }

        private void EnsureDefaultVisualsCaptured()
        {
            if (_defaultsCaptured) return;
            _defaultsCaptured = true;
            if (badgeImage != null) _defaultBadgeFillColor = badgeImage.FillColor;
            if (badgeText != null) _defaultBadgeTextColor = badgeText.color;
            if (lootPanelRect != null)
            {
                _defaultLootAnchorMin = lootPanelRect.anchorMin;
                _defaultLootAnchorMax = lootPanelRect.anchorMax;
            }
            if (emptyLootText != null)
            {
                _defaultEmptyLootColor = emptyLootText.color;
                _defaultEmptyLootFontSize = emptyLootText.fontSize;
            }
        }

        private void ApplyModeVisuals(bool isClear)
        {
            EnsureDefaultVisualsCaptured();

            if (badgeImage != null)
            {
                badgeImage.FillColor = isClear ? _defaultBadgeFillColor : FailBadgeFillColor;
                badgeImage.SetAllDirty();
            }

            if (badgeText != null)
            {
                badgeText.color = isClear ? _defaultBadgeTextColor : Color.white;
            }

            if (commanderExpBannerObject != null) commanderExpBannerObject.SetActive(isClear);
            if (squadPanelObject != null) squadPanelObject.SetActive(isClear);
            if (lootTitleObject != null) lootTitleObject.SetActive(isClear);

            if (lootPanelRect != null)
            {
                if (isClear)
                {
                    lootPanelRect.anchorMin = _defaultLootAnchorMin;
                    lootPanelRect.anchorMax = _defaultLootAnchorMax;
                }
                else
                {
                    lootPanelRect.anchorMin = new Vector2(_defaultLootAnchorMin.x, 0.34f);
                    lootPanelRect.anchorMax = new Vector2(_defaultLootAnchorMax.x, 0.60f);
                }
            }

            if (!isClear)
            {
                if (scrollContent != null) scrollContent.gameObject.SetActive(false);
                if (scrollCueObject != null) scrollCueObject.SetActive(false);
                if (scrollTrackObject != null) scrollTrackObject.SetActive(false);
                if (emptyLootObject != null) emptyLootObject.SetActive(true);
            }

            if (emptyLootText != null)
            {
                emptyLootText.color = isClear ? _defaultEmptyLootColor : FailNoticeTextColor;
                emptyLootText.fontSize = isClear ? _defaultEmptyLootFontSize : 22f;
            }
        }

        private void RefreshLocalizedTexts()
        {
            SetLocalizedOrDirect(badgeText, _isClearMode ? "UI_STAGECLEAR_BADGE" : "UI_STAGEFAIL_BADGE", _isClearMode ? "작전 완료" : "작전 실패");
            SetLocalizedOrDirect(emptyLootText, _isClearMode ? "UI_STAGECLEAR_EMPTY_REWARDS" : "UI_STAGEFAIL_NO_REWARDS", _isClearMode ? "획득한 보상이 없습니다" : "작전에 실패하여 아이템을 가져갈 수 없습니다.");

            if (stageTitleText != null && _summary.stageId > 0 && DataManager.Instance != null)
            {
                StageData stageData = DataManager.Instance.GetData<StageData>("Stage", _summary.stageId);
                if (stageData != null)
                {
                    LocalizedText.ApplyFont(stageTitleText);
                    stageTitleText.text = stageData.GetLocalizedName();
                }
            }

            if (clearTimeText != null)
            {
                int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(_summary.clearTimeSeconds));
                clearTimeText.text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
            }

            if (killedEnemiesText != null)
            {
                LocalizedText.ApplyFont(killedEnemiesText);
                string format = ResolveLocalized("UI_STAGECLEAR_KILLS_FORMAT", "처치 {0}");
                killedEnemiesText.text = string.Format(format, Mathf.Max(0, _summary.killedEnemyCount));
            }

            if (!_isClearMode) return;

            if (totalLootCountText != null)
            {
                LocalizedText.ApplyFont(totalLootCountText);
                string format = ResolveLocalized("UI_STAGECLEAR_TOTAL_ITEMS_FORMAT", "총 {0}개");
                totalLootCountText.text = string.Format(format, _totalLootQuantity);
            }

            UpdateCommanderExpGainedText(_currentDisplayedAddedExp);
        }

        private static void SetLocalizedOrDirect(TextMeshProUGUI target, string key, string fallback)
        {
            if (target == null) return;
            var loc = target.GetComponent<LocalizedText>();
            if (loc != null)
            {
                loc.SetKey(key);
            }
            else
            {
                LocalizedText.ApplyFont(target);
                target.text = ResolveLocalized(key, fallback);
            }
        }

        private void UpdateCommanderExpGainedText(int addedExp)
        {
            _currentDisplayedAddedExp = addedExp;
            if (commanderExpGainedText == null) return;
            LocalizedText.ApplyFont(commanderExpGainedText);
            string format = ResolveLocalized("UI_STAGECLEAR_EXP_GAINED_FORMAT", "+{0} EXP 획득");
            commanderExpGainedText.text = string.Format(format, addedExp);
        }

        private void RefreshScrollCueVisibility()
        {
            if (scrollCueObject == null && scrollTrackObject == null) return;
            if (!_isClearMode)
            {
                if (scrollCueObject != null) scrollCueObject.SetActive(false);
                if (scrollTrackObject != null) scrollTrackObject.SetActive(false);
                return;
            }
            bool overflow = false;
            if (lootScrollRect != null && lootScrollRect.viewport != null && scrollContent is RectTransform contentRect)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
                overflow = contentRect.rect.height > lootScrollRect.viewport.rect.height + 4f;
            }
            else
            {
                overflow = _spawnedRows.Count > 2;
            }
            if (scrollCueObject != null) scrollCueObject.SetActive(overflow);
            if (scrollTrackObject != null) scrollTrackObject.SetActive(overflow);
        }

        public void PlayShowAnimation(Action onAnimationFinished)
        {
            gameObject.SetActive(true);
            RefreshLocalizedTexts();

            CanvasGroup cg = GetComponent<CanvasGroup>();
            if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();

            cg.alpha = 0f;
            StartCoroutine(ShowAndAnimateRoutine(cg, onAnimationFinished));
        }

        private IEnumerator ShowAndAnimateRoutine(CanvasGroup cg, Action onAnimationFinished)
        {
            yield return StartCoroutine(FadeInRoutine(cg, 0.5f));
            RefreshScrollCueVisibility();

            if (!_isClearMode)
            {
                onAnimationFinished?.Invoke();
                yield break;
            }

            bool hasActiveCharAnim = false;
            if (charNodes != null)
            {
                foreach (var charNode in charNodes)
                {
                    if (charNode != null && charNode.gameObject.activeSelf)
                    {
                        charNode.PlayExpBarAnimation();
                        hasActiveCharAnim = true;
                    }
                }
            }

            if (commanderExpBarFill != null)
            {
                yield return StartCoroutine(CommanderExpBarAnimation(_playerExpResultForAnim));
            }
            else if (hasActiveCharAnim)
            {
                yield return new WaitForSeconds(1.0f);
            }

            onAnimationFinished?.Invoke();
        }

        private IEnumerator CommanderExpBarAnimation(PlayerExpResult expRes)
        {
            if (commanderExpBarFill == null) yield break;

            float duration = 1.0f;
            float time = 0f;
            int oldMaxExp = Mathf.Max(1, expRes.maxExpForOldLevel);
            int newMaxExp = Mathf.Max(1, expRes.maxExpForNewLevel);

            bool isLevelUp = expRes.newLevel > expRes.oldLevel;

            if (isLevelUp)
            {
                float startFill = Mathf.Clamp01((float)expRes.oldExp / oldMaxExp);
                float halfDuration = duration / 2f;
                
                while (time < halfDuration)
                {
                    time += Time.deltaTime;
                    float progress = Mathf.Clamp01(time / halfDuration);
                    commanderExpBarFill.fillAmount = Mathf.Lerp(startFill, 1f, progress);
                    
                    int currentAdded = Mathf.RoundToInt(Mathf.Lerp(0, expRes.addedExp / 2f, progress));
                    int currentExp = expRes.oldExp + currentAdded;
                    UpdateCommanderExpGainedText(currentAdded);
                    if (commanderExpRatioText != null) commanderExpRatioText.text = $"{currentExp:N0} / {oldMaxExp:N0}";
                    yield return null;
                }

                // 레벨업 순간 텍스트 업데이트
                if (commanderLevelText != null) commanderLevelText.text = $"Lv.{expRes.newLevel}";

                time = 0f;
                float targetFill = Mathf.Clamp01((float)expRes.newExp / newMaxExp);

                while (time < halfDuration)
                {
                    time += Time.deltaTime;
                    float progress = Mathf.Clamp01(time / halfDuration);
                    commanderExpBarFill.fillAmount = Mathf.Lerp(0f, targetFill, progress);
                    
                    int currentAdded = Mathf.RoundToInt(Mathf.Lerp(expRes.addedExp / 2f, expRes.addedExp, progress));
                    int currentExp = Mathf.RoundToInt(Mathf.Lerp(0, expRes.newExp, progress));
                    UpdateCommanderExpGainedText(currentAdded);
                    if (commanderExpRatioText != null) commanderExpRatioText.text = $"{currentExp:N0} / {newMaxExp:N0}";
                    yield return null;
                }
                
                commanderExpBarFill.fillAmount = targetFill;
                UpdateCommanderExpGainedText(expRes.addedExp);
                if (commanderExpRatioText != null) commanderExpRatioText.text = $"{expRes.newExp:N0} / {newMaxExp:N0}";
            }
            else
            {
                float startFill = Mathf.Clamp01((float)expRes.oldExp / oldMaxExp);
                float targetFill = Mathf.Clamp01((float)expRes.newExp / newMaxExp);

                while (time < duration)
                {
                    time += Time.deltaTime;
                    float progress = Mathf.Clamp01(time / duration);
                    commanderExpBarFill.fillAmount = Mathf.Lerp(startFill, targetFill, progress);
                    
                    int currentAdded = Mathf.RoundToInt(Mathf.Lerp(0, expRes.addedExp, progress));
                    int currentExp = expRes.oldExp + currentAdded;
                    UpdateCommanderExpGainedText(currentAdded);
                    if (commanderExpRatioText != null) commanderExpRatioText.text = $"{currentExp:N0} / {oldMaxExp:N0}";
                    yield return null;
                }
                
                commanderExpBarFill.fillAmount = targetFill;
                UpdateCommanderExpGainedText(expRes.addedExp);
                if (commanderExpRatioText != null) commanderExpRatioText.text = $"{expRes.newExp:N0} / {newMaxExp:N0}";
            }
        }

        private static IEnumerator FadeInRoutine(CanvasGroup cg, float duration)
        {
            float time = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                cg.alpha = Mathf.Clamp01(time / duration);
                yield return null;
            }
            cg.alpha = 1f;
        }

        private static string ResolveLocalized(string key, string fallback)
        {
            return LocalizationManager.HasKey(key) ? LocalizationManager.Get(key) : fallback;
        }

        public void SetConfirmButtonInteractable(bool isInteractable)
        {
            if (confirmButton != null)
            {
                confirmButton.interactable = isInteractable;
            }
        }

        private void ClearLoot()
        {
            foreach (var row in _spawnedRows)
            {
                if (row != null) Destroy(row.gameObject);
            }
            _spawnedRows.Clear();
            
            // Editor dummy object clear
            foreach (Transform child in scrollContent)
            {
                Destroy(child.gameObject);
            }
        }

        // UI 버튼 이벤트에 연결
        public void OnClickClose()
        {
            // 이 버튼을 눌렀을 때 팝업이 바로 꺼질지 여부는 매니저가 결정하거나 여기서 바로 꺼짐.
            // 일단 바로 꺼지는 대신 콜백만 날리고 매니저가 통제하게 할 수도 있음.
            // 기획 상 레벨업 팝업이 끝나야 이 버튼이 켜지고, 이 버튼을 누르면 로비로 감.
            gameObject.SetActive(false);
            _onCloseCallback?.Invoke();
        }
    }
}
