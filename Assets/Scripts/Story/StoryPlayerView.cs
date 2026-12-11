using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Scavenger.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.Story
{
    public class StoryPlayerView : MonoBehaviour
    {
        [Header("Stage & Backgrounds")]
        [SerializeField] private RectTransform stageContainer;
        [SerializeField] private RectTransform characterLayer;
        [SerializeField] private Image bgImageA;
        [SerializeField] private Image bgImageB;

        [Header("Character Slots (5)")]
        [SerializeField] private StoryCharacterSlotView[] characterSlots;

        [Header("Responsive Character Scaling")]
        [SerializeField] private float characterLayerReferenceHeight = 1240f;
        [SerializeField] private float characterLayerMinScale = 0.65f;
        [SerializeField] private float characterLayerMaxScale = 1.15f;

        [Header("Screen Overlays")]
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private Image flashOverlay;

        [Header("Dialogue Box")]
        [SerializeField] private SpeechBubbleView dialogueBubble;
        [SerializeField] private float bubbleTopAnchorY = 390f;

        [Header("Narration Box")]
        [SerializeField] private GameObject narrationPanelRoot;
        [SerializeField] private CanvasGroup narrationCanvasGroup;
        [SerializeField] private TMP_Text narrationBodyText;
        [SerializeField] private GameObject narrationNextIndicator;

        [Header("Controls")]
        [SerializeField] private Button advanceHitArea;
        [SerializeField] private Button skipButton;
        [SerializeField] private Button logButton;
        [SerializeField] private Button autoButton;
        [SerializeField] private Image autoButtonBackground;
        [SerializeField] private Image autoButtonAccentBar;
        [SerializeField] private Image autoButtonIcon;
        [SerializeField] private TMP_Text autoButtonLabel;
        [SerializeField] private StoryDialogueLogView logView;

        private static readonly Color AutoInactiveBgColor = new Color(0.980f, 0.965f, 0.933f, 0.96f);   // #FAF6EE
        private static readonly Color AutoInactiveRingColor = new Color(0.447f, 0.369f, 0.278f, 0.72f); // #725E47
        private static readonly Color AutoInactiveIconColor = new Color(0.169f, 0.125f, 0.090f, 1f);    // #2B2017
        private static readonly Color AutoActiveBgColor = new Color(0.318f, 0.467f, 0.267f, 1f);        // #517744 Olive Green
        private static readonly Color AutoActiveRingColor = new Color(0.239f, 0.357f, 0.196f, 0.95f);   // Deep Olive
        private static readonly Color AutoActiveIconColor = new Color(0.988f, 0.976f, 0.953f, 1f);      // #FCF9F3

        private bool _usingBgA = true;
        private bool _showingNarration;
        private TMP_FontAsset _narrationOrigFont;

#if UNITY_EDITOR
        private static Dictionary<int, string> _editorCharNameKeys;
#endif

        public event Action OnAdvanceClicked;
        public event Action OnSkipClicked;
        public event Action OnLogClicked;
        public event Action OnAutoToggleClicked;

        public RectTransform StageContainer => stageContainer;
        public SpeechBubbleView DialogueBubble => dialogueBubble;
        public Image FadeOverlay => fadeOverlay;
        public Image FlashOverlay => flashOverlay;
        public StoryCharacterSlotView[] CharacterSlots => characterSlots;
        public StoryDialogueLogView LogView => logView;
        public bool IsLogOpen => logView != null && logView.IsOpen;

        private void Awake()
        {
            CacheOriginalFonts();
            UpdateCharacterLayerResponsiveScale();
            if (advanceHitArea != null) advanceHitArea.onClick.AddListener(HandleAdvanceClick);
            if (skipButton != null) skipButton.onClick.AddListener(HandleSkipClick);
            if (logButton != null) logButton.onClick.AddListener(HandleLogClick);
            if (autoButton != null) autoButton.onClick.AddListener(HandleAutoClick);
        }

        private void OnEnable()
        {
            UpdateCharacterLayerResponsiveScale();
        }

        private void OnRectTransformDimensionsChange()
        {
            UpdateCharacterLayerResponsiveScale();
        }

        private void OnDestroy()
        {
            if (advanceHitArea != null) advanceHitArea.onClick.RemoveListener(HandleAdvanceClick);
            if (skipButton != null) skipButton.onClick.RemoveListener(HandleSkipClick);
            if (logButton != null) logButton.onClick.RemoveListener(HandleLogClick);
            if (autoButton != null) autoButton.onClick.RemoveListener(HandleAutoClick);
        }

        private void HandleAdvanceClick() => OnAdvanceClicked?.Invoke();
        private void HandleSkipClick() => OnSkipClicked?.Invoke();
        private void HandleLogClick() => OnLogClicked?.Invoke();
        private void HandleAutoClick() => OnAutoToggleClicked?.Invoke();

        public void BindReferences(
            RectTransform stage,
            Image bgA,
            Image bgB,
            StoryCharacterSlotView[] slots,
            Image fade,
            Image flash,
            SpeechBubbleView bubble,
            GameObject narrationRoot,
            CanvasGroup narrationGroup,
            TMP_Text narrationText,
            Button advanceBtn,
            Button skipBtn,
            Button logBtn = null,
            Button autoBtn = null,
            Image autoBg = null,
            Image autoAccent = null,
            TMP_Text autoLabel = null,
            StoryDialogueLogView dialogueLogView = null,
            GameObject narrationNextArrow = null,
            Image autoIcon = null,
            RectTransform characterLayerRect = null)
        {
            stageContainer = stage;
            characterLayer = characterLayerRect;
            bgImageA = bgA;
            bgImageB = bgB;
            characterSlots = slots;
            fadeOverlay = fade;
            flashOverlay = flash;
            dialogueBubble = bubble;
            narrationPanelRoot = narrationRoot;
            narrationCanvasGroup = narrationGroup;
            narrationBodyText = narrationText;
            narrationNextIndicator = narrationNextArrow;
            advanceHitArea = advanceBtn;
            skipButton = skipBtn;
            logButton = logBtn;
            autoButton = autoBtn;
            autoButtonBackground = autoBg;
            autoButtonAccentBar = autoAccent;
            autoButtonIcon = autoIcon;
            autoButtonLabel = autoLabel;
            logView = dialogueLogView;
        }

        public void SetAutoVisualState(bool active)
        {
            if (autoButtonBackground != null)
            {
                autoButtonBackground.color = active ? AutoActiveBgColor : AutoInactiveBgColor;
            }
            if (autoButtonAccentBar != null)
            {
                autoButtonAccentBar.color = active ? AutoActiveRingColor : AutoInactiveRingColor;
            }
            if (autoButtonIcon != null)
            {
                autoButtonIcon.color = active ? AutoActiveIconColor : AutoInactiveIconColor;
            }
            if (autoButtonLabel != null)
            {
                autoButtonLabel.color = active ? AutoActiveIconColor : AutoInactiveIconColor;
                autoButtonLabel.text = active ? "AUTO ●" : "AUTO";
            }
        }

        public static Vector2 GetSlotBasePosition(StorySlot slot)
        {
            return slot switch
            {
                StorySlot.Left => new Vector2(-600f, -68f),
                StorySlot.MidLeft => new Vector2(-320f, -68f),
                StorySlot.Center => new Vector2(0f, -68f),
                StorySlot.MidRight => new Vector2(320f, -68f),
                StorySlot.Right => new Vector2(600f, -68f),
                _ => new Vector2(0f, -68f)
            };
        }

        public void UpdateCharacterLayerResponsiveScale()
        {
            if (characterLayer == null && stageContainer != null)
            {
                Transform found = stageContainer.Find("CharacterLayer");
                if (found != null) characterLayer = found as RectTransform;
            }

            RectTransform stageRect = stageContainer != null ? stageContainer : transform as RectTransform;
            if (characterLayer == null || stageRect == null) return;

            float stageHeight = stageRect.rect.height;
            if (stageHeight <= 1f) return;

            if (characterLayer.pivot != new Vector2(0.5f, 0f))
            {
                characterLayer.pivot = new Vector2(0.5f, 0f);
            }

            float scale = Mathf.Clamp(
                stageHeight / Mathf.Max(1f, characterLayerReferenceHeight),
                characterLayerMinScale,
                characterLayerMaxScale);
            characterLayer.localScale = new Vector3(scale, scale, 1f);
        }

        public void ResetVisualState()
        {
            UpdateCharacterLayerResponsiveScale();
            if (stageContainer != null) stageContainer.anchoredPosition = Vector2.zero;

            _usingBgA = true;
            SetImageSpriteImmediate(bgImageA, null, 0f);
            SetImageSpriteImmediate(bgImageB, null, 0f);

            if (characterSlots != null)
            {
                foreach (var slot in characterSlots)
                {
                    if (slot != null) slot.HideImmediate();
                }
            }

            if (fadeOverlay != null) fadeOverlay.color = new Color(0f, 0f, 0f, 0f);
            if (flashOverlay != null) flashOverlay.color = new Color(1f, 1f, 1f, 0f);

            HideTextBoxes();
            if (logView != null)
            {
                logView.Close();
                logView.Clear();
            }
            SetAutoVisualState(false);
        }

        public void HideTextBoxes()
        {
            _showingNarration = false;
            if (dialogueBubble != null) dialogueBubble.Hide();
            if (narrationPanelRoot != null) narrationPanelRoot.SetActive(false);
            if (narrationNextIndicator != null) narrationNextIndicator.SetActive(false);
        }

        public void ApplySnapshotImmediate(StoryStageSnapshot snapshot, StoryStep activeStep = null)
        {
            UpdateCharacterLayerResponsiveScale();
            ResetVisualState();
            if (snapshot == null) return;

            if (!string.IsNullOrEmpty(snapshot.bgPath))
            {
                Sprite bg = LoadSpriteSafe(snapshot.bgPath);
                SetImageSpriteImmediate(bgImageA, bg, bg != null ? 1f : 0f);
            }

            string speakerActorId = GetFocusedSpeakerActorId(activeStep);
            bool hasActiveSpeaker = !string.IsNullOrEmpty(speakerActorId);
            StoryCharacterSlotView focusedSlot = null;
            foreach (var kvp in snapshot.characters)
            {
                var ch = kvp.Value;
                var slotView = GetOrAllocateSlot(ch.actorId);
                if (slotView == null) continue;

                Sprite sprite = LoadSpriteSafe(ch.spritePath);
                if (sprite == null && CharacterExpressionDatabase.Instance != null)
                {
                    sprite = CharacterExpressionDatabase.Instance.ResolveDefaultStandSprite(ch.actorId);
                }
                bool focused = !hasActiveSpeaker || string.Equals(ch.actorId, speakerActorId, StringComparison.OrdinalIgnoreCase);
                if (hasActiveSpeaker && focused)
                {
                    focusedSlot = slotView;
                }
                Vector2 targetPos = GetSlotBasePosition(ch.slot) + new Vector2(ch.offsetX, ch.offsetY);
                slotView.ConfigureImmediate(
                    ch.actorId,
                    sprite,
                    targetPos,
                    ch.scale,
                    ch.flipX,
                    focused,
                    ch.emoteType,
                    ch.expression);
            }

            if (focusedSlot != null)
            {
                focusedSlot.transform.SetAsLastSibling();
            }

            if (fadeOverlay != null)
            {
                Color c = snapshot.fadeColor;
                c.a = Mathf.Clamp01(snapshot.fadeAlpha);
                fadeOverlay.color = c;
            }

            if (activeStep != null)
            {
                ShowStepTextImmediate(activeStep);
            }

            Canvas.ForceUpdateCanvases();
        }

        public void ShowStepTextImmediate(StoryStep step)
        {
            TMP_Text body = PrepareStepTextBox(step);
            if (body == null)
            {
                HideTextBoxes();
                return;
            }

            body.maxVisibleCharacters = int.MaxValue;
            body.ForceMeshUpdate();
            SetNextIndicatorVisible(true);
        }

        public TMP_Text PrepareStepTextBox(StoryStep step)
        {
            if (step == null || step.stepType == StoryStepType.DirectorCut)
            {
                HideTextBoxes();
                return null;
            }

            CacheOriginalFonts();
            string content = step.GetLocalizedText();
            if (string.IsNullOrWhiteSpace(content))
            {
                HideTextBoxes();
                return null;
            }

            if (step.stepType == StoryStepType.Narration)
            {
                _showingNarration = true;
                if (dialogueBubble != null) dialogueBubble.Hide();
                if (narrationPanelRoot != null) narrationPanelRoot.SetActive(true);
                if (narrationCanvasGroup != null) narrationCanvasGroup.alpha = 1f;
                if (narrationNextIndicator != null) narrationNextIndicator.SetActive(false);

                if (narrationBodyText != null)
                {
                    ApplyLocalizedFont(narrationBodyText, _narrationOrigFont);
                    narrationBodyText.text = content;
                    narrationBodyText.maxVisibleCharacters = 0;
                }
                return narrationBodyText;
            }

            _showingNarration = false;
            if (narrationPanelRoot != null) narrationPanelRoot.SetActive(false);
            if (narrationNextIndicator != null) narrationNextIndicator.SetActive(false);
            if (dialogueBubble == null) return null;

            string speaker = ResolveSpeakerName(step);
            TMP_Text body = dialogueBubble.PrepareMessage(content, speaker, showNextIndicator: false);
            if (body == null) return null;

            UpdateCharacterLayerResponsiveScale();

            string speakerActorId = step.ResolveSpeakerActorId();
            StoryCharacterSlotView speakerSlot = !string.IsNullOrEmpty(speakerActorId)
                ? FindSlotByActorId(speakerActorId)
                : null;
            bool hasVisibleSpeaker = speakerSlot != null && speakerSlot.IsVisible;
            float charLayerScaleX = characterLayer != null ? characterLayer.localScale.x : 1f;
            float targetSpeakerX = hasVisibleSpeaker ? speakerSlot.TargetAnchoredX * charLayerScaleX : 0f;

            dialogueBubble.SetHorizontalTarget(targetSpeakerX, bubbleTopAnchorY, showTail: hasVisibleSpeaker);
            return body;
        }

        public void SetNextIndicatorVisible(bool visible)
        {
            if (_showingNarration)
            {
                if (dialogueBubble != null) dialogueBubble.SetNextIndicatorVisible(false);
                if (narrationNextIndicator != null) narrationNextIndicator.SetActive(visible);
            }
            else
            {
                if (narrationNextIndicator != null) narrationNextIndicator.SetActive(false);
                if (dialogueBubble != null) dialogueBubble.SetNextIndicatorVisible(visible);
            }
        }

        public void PlayDialogueBubblePopIn()
        {
            if (dialogueBubble != null) dialogueBubble.PlayPopIn();
        }

        public void UpdateSpeakerFocus(StoryStep step, bool immediate)
        {
            if (characterSlots == null || step == null) return;

            string speakerActorId = GetFocusedSpeakerActorId(step);
            bool focusBySpeaker = !string.IsNullOrEmpty(speakerActorId);
            StoryCharacterSlotView focusedSlot = null;
            foreach (var slot in characterSlots)
            {
                if (slot == null || !slot.IsVisible) continue;
                bool focused = !focusBySpeaker || slot.MatchesActor(speakerActorId);
                if (focusBySpeaker && focused)
                {
                    focusedSlot = slot;
                }
                slot.SetFocused(focused, immediate);
            }

            if (focusedSlot != null)
            {
                focusedSlot.transform.SetAsLastSibling();
            }
        }

        private static string GetFocusedSpeakerActorId(StoryStep step)
        {
            if (step == null || !step.autoFocusSpeaker || step.stepType == StoryStepType.Narration)
            {
                return string.Empty;
            }
            return step.ResolveSpeakerActorId();
        }

        public void CancelAllSlotMotions()
        {
            if (characterSlots == null) return;
            foreach (var slot in characterSlots)
            {
                if (slot != null) slot.CancelAllMotions();
            }
        }

        public async Awaitable SetBackgroundAsync(
            string bgPath,
            StoryBgTransition transition,
            float duration,
            CancellationToken ct)
        {
            Sprite sprite = LoadSpriteSafe(bgPath);
            if (transition == StoryBgTransition.Instant || duration <= 0.001f)
            {
                Image active = _usingBgA ? bgImageA : bgImageB;
                Image inactive = _usingBgA ? bgImageB : bgImageA;
                SetImageSpriteImmediate(active, sprite, sprite != null ? 1f : 0f);
                SetImageSpriteImmediate(inactive, null, 0f);
                return;
            }

            Image front = _usingBgA ? bgImageB : bgImageA;
            Image back = _usingBgA ? bgImageA : bgImageB;
            _usingBgA = !_usingBgA;

            if (front == null) return;
            front.sprite = sprite;
            front.enabled = sprite != null;
            SyncAspectRatio(front, sprite);
            front.color = new Color(1f, 1f, 1f, 0f);
            if (back != null && front.transform.parent == back.transform.parent)
            {
                int backIndex = back.transform.GetSiblingIndex();
                if (front.transform.GetSiblingIndex() < backIndex)
                {
                    front.transform.SetSiblingIndex(backIndex);
                }
            }

            try
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    ct.ThrowIfCancellationRequested();
                    elapsed += Time.deltaTime;
                    float t = StoryMotionUtility.EaseInOutCubic(elapsed / duration);
                    front.color = new Color(1f, 1f, 1f, t);
                    await Awaitable.NextFrameAsync(ct);
                }
            }
            finally
            {
                if (front != null)
                {
                    front.color = new Color(1f, 1f, 1f, sprite != null ? 1f : 0f);
                }
                SetImageSpriteImmediate(back, null, 0f);
            }
        }

        public StoryCharacterSlotView FindSlotByCharId(int charId)
        {
            return FindSlotByActorId(CharacterExpressionDatabase.ToPlayableProfileId(charId));
        }

        public StoryCharacterSlotView FindSlotByActorId(string actorId)
        {
            string normalized = CharacterExpressionDatabase.NormalizeProfileId(actorId);
            if (characterSlots == null || string.IsNullOrEmpty(normalized)) return null;
            foreach (var slot in characterSlots)
            {
                if (slot != null && slot.IsVisible && slot.MatchesActor(normalized))
                {
                    return slot;
                }
            }
            return null;
        }

        public StoryCharacterSlotView GetOrAllocateSlot(int charId)
        {
            return GetOrAllocateSlot(CharacterExpressionDatabase.ToPlayableProfileId(charId));
        }

        public StoryCharacterSlotView GetOrAllocateSlot(string actorId)
        {
            var existing = FindSlotByActorId(actorId);
            if (existing != null) return existing;

            if (characterSlots == null) return null;
            foreach (var slot in characterSlots)
            {
                if (slot != null && !slot.IsVisible)
                {
                    return slot;
                }
            }
            return characterSlots.Length > 0 ? characterSlots[0] : null;
        }

        public static Sprite LoadSpriteSafe(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            return SpriteManager.Instance.LoadSprite(path);
        }

        public string ResolveSpeakerName(StoryStep step)
        {
            if (step == null) return string.Empty;
            if (step.speakerCharId > 0)
            {
                if (DataManager.Instance != null)
                {
                    var charData = DataManager.Instance.GetData<CharData>("Char", step.speakerCharId);
                    if (charData != null)
                    {
                        return charData.GetLocalizedName();
                    }
                }

#if UNITY_EDITOR
                string key = GetEditorCharNameKey(step.speakerCharId);
                if (!string.IsNullOrEmpty(key))
                {
                    return LocalizationManager.Get(key);
                }
#endif
                return $"Char {step.speakerCharId}";
            }

            string customSpeaker = step.GetLocalizedCustomSpeaker();
            if (!string.IsNullOrEmpty(customSpeaker))
            {
                return customSpeaker;
            }

            if (!string.IsNullOrWhiteSpace(step.speakerActorId) && CharacterExpressionDatabase.Instance != null)
            {
                var profile = CharacterExpressionDatabase.Instance.GetProfile(step.speakerActorId);
                if (profile != null && !string.IsNullOrWhiteSpace(profile.displayName))
                {
                    return profile.displayName;
                }
                return step.speakerActorId.Trim();
            }

            return string.Empty;
        }

        private void CacheOriginalFonts()
        {
            if (_narrationOrigFont == null && narrationBodyText != null) _narrationOrigFont = narrationBodyText.font;
        }

        private static void ApplyLocalizedFont(TMP_Text text, TMP_FontAsset originalFont)
        {
            if (text == null || originalFont == null) return;
            TMP_FontAsset resolved = LocalizationManager.ResolveFont(originalFont);
            if (resolved != null && text.font != resolved)
            {
                text.font = resolved;
            }
        }

        private static void SetImageSpriteImmediate(Image img, Sprite sprite, float alpha)
        {
            if (img == null) return;
            img.sprite = sprite;
            img.enabled = sprite != null && alpha > 0f;
            SyncAspectRatio(img, sprite);
            img.color = new Color(1f, 1f, 1f, alpha);
        }

        private static void SyncAspectRatio(Image img, Sprite sprite)
        {
            if (img == null || sprite == null || sprite.rect.height <= 0f) return;
            if (img.TryGetComponent<AspectRatioFitter>(out var fitter))
            {
                fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
            }
        }

#if UNITY_EDITOR
        private static string GetEditorCharNameKey(int charId)
        {
            if (_editorCharNameKeys == null)
            {
                _editorCharNameKeys = new Dictionary<int, string>();
                string path = Path.Combine(Application.dataPath, "Data", "Scavenger - Char.tsv");
                if (File.Exists(path))
                {
                    string[] lines = File.ReadAllLines(path);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        if (string.IsNullOrWhiteSpace(lines[i])) continue;
                        string[] cols = lines[i].Split('\t');
                        if (cols.Length >= 2 && int.TryParse(cols[0].Trim(), out int id))
                        {
                            _editorCharNameKeys[id] = cols[1].Trim();
                        }
                    }
                }
            }
            return _editorCharNameKeys.TryGetValue(charId, out string nameKey) ? nameKey : string.Empty;
        }
#endif
    }
}
