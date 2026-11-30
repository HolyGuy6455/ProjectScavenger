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
        [SerializeField] private Image bgImageA;
        [SerializeField] private Image bgImageB;

        [Header("Character Slots (5)")]
        [SerializeField] private StoryCharacterSlotView[] characterSlots;

        [Header("Screen Overlays")]
        [SerializeField] private Image fadeOverlay;
        [SerializeField] private Image flashOverlay;

        [Header("Dialogue Box")]
        [SerializeField] private GameObject dialoguePanelRoot;
        [SerializeField] private CanvasGroup dialogueCanvasGroup;
        [SerializeField] private GameObject speakerTagRoot;
        [SerializeField] private TMP_Text speakerNameText;
        [SerializeField] private TMP_Text dialogueBodyText;
        [SerializeField] private GameObject nextIndicator;

        [Header("Narration Box")]
        [SerializeField] private GameObject narrationPanelRoot;
        [SerializeField] private CanvasGroup narrationCanvasGroup;
        [SerializeField] private TMP_Text narrationBodyText;

        [Header("Controls")]
        [SerializeField] private Button advanceHitArea;
        [SerializeField] private Button skipButton;

        private bool _usingBgA = true;
        private TMP_FontAsset _speakerOrigFont;
        private TMP_FontAsset _dialogueOrigFont;
        private TMP_FontAsset _narrationOrigFont;

#if UNITY_EDITOR
        private static Dictionary<int, string> _editorCharNameKeys;
#endif

        public event Action OnAdvanceClicked;
        public event Action OnSkipClicked;

        public RectTransform StageContainer => stageContainer;
        public Image FadeOverlay => fadeOverlay;
        public Image FlashOverlay => flashOverlay;
        public StoryCharacterSlotView[] CharacterSlots => characterSlots;

        private void Awake()
        {
            CacheOriginalFonts();
            if (advanceHitArea != null) advanceHitArea.onClick.AddListener(HandleAdvanceClick);
            if (skipButton != null) skipButton.onClick.AddListener(HandleSkipClick);
        }

        private void OnDestroy()
        {
            if (advanceHitArea != null) advanceHitArea.onClick.RemoveListener(HandleAdvanceClick);
            if (skipButton != null) skipButton.onClick.RemoveListener(HandleSkipClick);
        }

        private void HandleAdvanceClick() => OnAdvanceClicked?.Invoke();
        private void HandleSkipClick() => OnSkipClicked?.Invoke();

        public void BindReferences(
            RectTransform stage,
            Image bgA,
            Image bgB,
            StoryCharacterSlotView[] slots,
            Image fade,
            Image flash,
            GameObject dialogueRoot,
            CanvasGroup dialogueGroup,
            GameObject speakerRoot,
            TMP_Text speakerText,
            TMP_Text dialogueText,
            GameObject nextArrow,
            GameObject narrationRoot,
            CanvasGroup narrationGroup,
            TMP_Text narrationText,
            Button advanceBtn,
            Button skipBtn)
        {
            stageContainer = stage;
            bgImageA = bgA;
            bgImageB = bgB;
            characterSlots = slots;
            fadeOverlay = fade;
            flashOverlay = flash;
            dialoguePanelRoot = dialogueRoot;
            dialogueCanvasGroup = dialogueGroup;
            speakerTagRoot = speakerRoot;
            speakerNameText = speakerText;
            dialogueBodyText = dialogueText;
            nextIndicator = nextArrow;
            narrationPanelRoot = narrationRoot;
            narrationCanvasGroup = narrationGroup;
            narrationBodyText = narrationText;
            advanceHitArea = advanceBtn;
            skipButton = skipBtn;
        }

        public static Vector2 GetSlotBasePosition(StorySlot slot)
        {
            return slot switch
            {
                StorySlot.Left => new Vector2(-560f, 0f),
                StorySlot.MidLeft => new Vector2(-280f, 0f),
                StorySlot.Center => new Vector2(0f, 0f),
                StorySlot.MidRight => new Vector2(280f, 0f),
                StorySlot.Right => new Vector2(560f, 0f),
                _ => Vector2.zero
            };
        }

        public void ResetVisualState()
        {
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
        }

        public void HideTextBoxes()
        {
            if (dialoguePanelRoot != null) dialoguePanelRoot.SetActive(false);
            if (narrationPanelRoot != null) narrationPanelRoot.SetActive(false);
            if (nextIndicator != null) nextIndicator.SetActive(false);
        }

        public void ApplySnapshotImmediate(StoryStageSnapshot snapshot, StoryStep activeStep = null)
        {
            ResetVisualState();
            if (snapshot == null) return;

            if (!string.IsNullOrEmpty(snapshot.bgPath))
            {
                Sprite bg = LoadSpriteSafe(snapshot.bgPath);
                SetImageSpriteImmediate(bgImageA, bg, bg != null ? 1f : 0f);
            }

            string speakerActorId = GetFocusedSpeakerActorId(activeStep);
            bool hasActiveSpeaker = !string.IsNullOrEmpty(speakerActorId);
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
            if (nextIndicator != null)
            {
                nextIndicator.SetActive(true);
            }
        }

        public TMP_Text PrepareStepTextBox(StoryStep step)
        {
            if (narrationPanelRoot != null) narrationPanelRoot.SetActive(false);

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

            if (dialoguePanelRoot != null) dialoguePanelRoot.SetActive(true);
            if (dialogueCanvasGroup != null) dialogueCanvasGroup.alpha = 1f;
            if (nextIndicator != null) nextIndicator.SetActive(false);

            string speaker = step.stepType == StoryStepType.Dialogue
                ? ResolveSpeakerName(step)
                : string.Empty;
            bool hasSpeaker = !string.IsNullOrEmpty(speaker);
            if (speakerTagRoot != null) speakerTagRoot.SetActive(hasSpeaker);
            if (speakerNameText != null && hasSpeaker)
            {
                ApplyLocalizedFont(speakerNameText, _speakerOrigFont);
                speakerNameText.text = speaker;
            }

            if (dialogueBodyText != null)
            {
                ApplyLocalizedFont(dialogueBodyText, _dialogueOrigFont);
                dialogueBodyText.text = content;
                dialogueBodyText.maxVisibleCharacters = 0;
            }
            return dialogueBodyText;
        }

        public void SetNextIndicatorVisible(bool visible)
        {
            if (nextIndicator != null) nextIndicator.SetActive(visible);
        }

        public void UpdateSpeakerFocus(StoryStep step, bool immediate)
        {
            if (characterSlots == null || step == null) return;

            string speakerActorId = GetFocusedSpeakerActorId(step);
            bool focusBySpeaker = !string.IsNullOrEmpty(speakerActorId);
            foreach (var slot in characterSlots)
            {
                if (slot == null || !slot.IsVisible) continue;
                bool focused = !focusBySpeaker || slot.MatchesActor(speakerActorId);
                slot.SetFocused(focused, immediate);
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
            if (_speakerOrigFont == null && speakerNameText != null) _speakerOrigFont = speakerNameText.font;
            if (_dialogueOrigFont == null && dialogueBodyText != null) _dialogueOrigFont = dialogueBodyText.font;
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
