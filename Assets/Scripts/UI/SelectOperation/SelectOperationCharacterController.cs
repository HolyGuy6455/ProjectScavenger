using System;
using Scavenger.Audio;
using Scavenger.Network;
using Scavenger.RedDot;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// Controls the interactive character on SelectOperationPanel:
    /// displays the locally selected character, handles swapping via SelectCharacterPopup,
    /// triggers entrance/idle/touch/touch-spam dialogues, and plays expression/motion/sound reactions.
    /// </summary>
    public class SelectOperationCharacterController : MonoBehaviour
    {
        private const string SelectedCharPrefPrefix = "SelectOp_CharId_";

        [Header("View References")]
        [SerializeField] private CharacterPortraitView portraitView;
        [SerializeField] private Button characterHitButton;
        [SerializeField] private Button changeCharacterButton;
        [SerializeField] private SpeechBubbleView speechBubble;

        [Header("Behavior Options")]
        [SerializeField] private int defaultCharId = 2;
        [SerializeField] private int touchSpamThreshold = LobbyDialogueSelector.DefaultTouchSpamThreshold;
        [SerializeField] private float minIdleInterval = LobbyDialogueSelector.DefaultMinIdleIntervalSeconds;
        [SerializeField] private float maxIdleInterval = LobbyDialogueSelector.DefaultMaxIdleIntervalSeconds;
        [SerializeField] private float bubbleTailOffsetX = 0f;
        [SerializeField] private SoundKey fallbackTouchSound = SoundKey.UIClick;

        private LobbyDialogueSelector _selector;
        private LobbyDialogueData _lastDialogueEntry;
        private SelectCharacterPopup _activeSelectPopup;
        private int _currentCharId;

        private bool IsSelectPopupOpen => _activeSelectPopup != null && _activeSelectPopup.gameObject.activeInHierarchy;

        public void BindReferences(
            CharacterPortraitView portrait,
            Button hitButton,
            Button changeButton,
            SpeechBubbleView bubble)
        {
            portraitView = portrait;
            characterHitButton = hitButton;
            changeCharacterButton = changeButton;
            speechBubble = bubble;
        }

        private void Awake()
        {
            EnsureSelector();

            if (characterHitButton != null)
                characterHitButton.onClick.AddListener(HandleCharacterClicked);

            if (changeCharacterButton != null)
                changeCharacterButton.onClick.AddListener(HandleChangeCharacterClicked);
        }

        private void OnEnable()
        {
            EnsureSelector();
            _selector.ResetSession();
            _lastDialogueEntry = null;

            LocalizationManager.OnLanguageChanged += HandleLanguageChanged;
            if (UserDataManager.Instance != null)
                UserDataManager.Instance.OnCharacterDataUpdated += HandleOwnedCharactersUpdated;

            int resolvedCharId = ResolveInitialCharId();
            ApplyCharacter(resolvedCharId);

            if (Application.isPlaying)
            {
                if (RedDotManager.HasInstance)
                    RedDotManager.Instance.EnsureBound();

                LobbyDialogueType enterType = _selector.ResolveEnterDialogueType(
                    GetCurrentUserId(),
                    DateTime.Now,
                    IsRedDotCategoryActive);
                TriggerDialogue(enterType, isTouch: false, playPopIn: true);
            }
        }

        private void OnDisable()
        {
            LocalizationManager.OnLanguageChanged -= HandleLanguageChanged;
            if (UserDataManager.Instance != null)
                UserDataManager.Instance.OnCharacterDataUpdated -= HandleOwnedCharactersUpdated;

            _lastDialogueEntry = null;
        }

        private void Update()
        {
            if (!Application.isPlaying || IsSelectPopupOpen)
                return;

            if (_selector != null && _selector.TickIdle(Time.deltaTime))
                TriggerDialogue(LobbyDialogueType.Casual, isTouch: false, playPopIn: true);
        }

        private void EnsureSelector()
        {
            _selector ??= new LobbyDialogueSelector(touchSpamThreshold, minIdleInterval, maxIdleInterval);
        }

        private void HandleCharacterClicked()
        {
            EnsureSelector();
            LobbyDialogueType type = _selector.RecordTouch();
            TriggerDialogue(type, isTouch: true, playPopIn: true);
        }

        private void HandleChangeCharacterClicked()
        {
            SoundManager.Play(SoundKey.UIClick);

            if (OutGameUIManager.Instance == null)
                return;

            var popup = OutGameUIManager.Instance.ShowPopup<SelectCharacterPopup>(OutGamePopupType.SelectCharacter);
            if (popup == null)
                return;

            _activeSelectPopup = popup;
            popup.Open(HandleCharacterSelected, _currentCharId);
        }

        private void HandleCharacterSelected(CharData charData)
        {
            if (charData == null || charData.id <= 0)
                return;

            PlayerPrefs.SetInt(GetCharacterPrefKey(GetCurrentUserId()), charData.id);
            PlayerPrefs.Save();

            ApplyCharacter(charData.id);
            _selector?.ResetSession();
            TriggerDialogue(LobbyDialogueType.Casual, isTouch: false, playPopIn: true);
        }

        private void HandleOwnedCharactersUpdated()
        {
            int resolvedCharId = ResolveInitialCharId();
            if (resolvedCharId != _currentCharId)
                ApplyCharacter(resolvedCharId);
        }

        private void HandleLanguageChanged()
        {
            if (_lastDialogueEntry == null || speechBubble == null || !speechBubble.IsVisible)
                return;

            string text = _lastDialogueEntry.GetLocalizedText();
            if (string.IsNullOrWhiteSpace(text))
                return;

            speechBubble.ShowImmediate(
                text,
                speakerName: ResolveSpeakerName(_currentCharId),
                showNextIndicator: false,
                playPopIn: false);
            speechBubble.SetTailVisible(true);
            speechBubble.SetTailOffsetX(bubbleTailOffsetX);
        }

        private int ResolveInitialCharId()
        {
            int savedCharId = PlayerPrefs.GetInt(GetCharacterPrefKey(GetCurrentUserId()), 0);
            var userData = UserDataManager.Instance;

            if (userData != null && userData.OwnedCharacters != null && userData.OwnedCharacters.Count > 0)
            {
                if (savedCharId > 0 && userData.GetCharacter(savedCharId) != null)
                    return savedCharId;

                if (defaultCharId > 0 && userData.GetCharacter(defaultCharId) != null)
                    return defaultCharId;

                return userData.OwnedCharacters[0].charId;
            }

            return savedCharId > 0 ? savedCharId : Mathf.Max(1, defaultCharId);
        }

        private void ApplyCharacter(int charId)
        {
            _currentCharId = Mathf.Max(1, charId);
            if (portraitView == null)
                return;

            Sprite standSprite = ResolveStandSprite(_currentCharId);
            portraitView.SetCharacter(_currentCharId, standSprite, CharacterExpressionIds.Default);
        }

        private void TriggerDialogue(LobbyDialogueType type, bool isTouch, bool playPopIn)
        {
            EnsureSelector();
            LobbyDialogueData entry = _selector.Pick(_currentCharId, type);
            _selector.ResetIdleTimer();

            if (entry == null)
            {
                if (isTouch)
                {
                    if (fallbackTouchSound != SoundKey.None)
                        SoundManager.Play(fallbackTouchSound);
                    portraitView?.PlayMotion(CharacterMotionPreset.Bounce);
                }
                return;
            }

            _lastDialogueEntry = entry;

            if (portraitView != null)
            {
                portraitView.SetExpression(entry.expression);
                CharacterMotionPreset motion = entry.motion != CharacterMotionPreset.None
                    ? entry.motion
                    : (isTouch ? CharacterMotionPreset.Bounce : CharacterMotionPreset.None);
                if (motion != CharacterMotionPreset.None)
                    portraitView.PlayMotion(motion);
            }

            SoundKey sfx = entry.soundKey != SoundKey.None
                ? entry.soundKey
                : (isTouch ? fallbackTouchSound : SoundKey.None);
            if (sfx != SoundKey.None && Application.isPlaying)
                SoundManager.Play(sfx);

            if (speechBubble == null)
                return;

            string text = entry.GetLocalizedText();
            if (string.IsNullOrWhiteSpace(text))
            {
                speechBubble.Hide();
                return;
            }

            speechBubble.ShowImmediate(
                text,
                speakerName: ResolveSpeakerName(_currentCharId),
                showNextIndicator: false,
                playPopIn: playPopIn && Application.isPlaying);
            speechBubble.SetTailVisible(true);
            speechBubble.SetTailOffsetX(bubbleTailOffsetX);
        }

        private static Sprite ResolveStandSprite(int charId)
        {
            if (DataManager.Instance != null && DataManager.Instance.IsDataLoaded)
            {
                CharData charData = DataManager.Instance.GetData<CharData>("Char", charId);
                if (charData != null && !string.IsNullOrEmpty(charData.resourceStand) && SpriteManager.Instance != null)
                {
                    Sprite loaded = SpriteManager.Instance.LoadSprite(charData.resourceStand);
                    if (loaded != null)
                        return loaded;
                }
            }

            return CharacterExpressionDatabase.Instance != null
                ? CharacterExpressionDatabase.Instance.ResolveDefaultStandSprite(charId)
                : null;
        }

        private static string ResolveSpeakerName(int charId)
        {
            if (DataManager.Instance != null && DataManager.Instance.IsDataLoaded)
            {
                CharData charData = DataManager.Instance.GetData<CharData>("Char", charId);
                if (charData != null)
                {
                    string localized = charData.GetLocalizedName();
                    if (!string.IsNullOrEmpty(localized))
                        return localized;
                }
            }

            var profile = CharacterExpressionDatabase.Instance != null
                ? CharacterExpressionDatabase.Instance.GetProfile(charId)
                : null;
            return profile != null && !string.IsNullOrWhiteSpace(profile.displayName)
                ? profile.displayName
                : null;
        }

        private static bool IsRedDotCategoryActive(RedDotCategory category)
        {
            return RedDotManager.HasInstance
                && RedDotManager.Instance.IsActive(RedDotNodeKey.ForCategory(category));
        }

        private static int GetCurrentUserId()
        {
            return NetworkAuthManager.Instance != null
                ? Mathf.Max(0, NetworkAuthManager.Instance.UserId)
                : 0;
        }

        private static string GetCharacterPrefKey(int userId)
        {
            return $"{SelectedCharPrefPrefix}{Mathf.Max(0, userId)}";
        }
    }
}
