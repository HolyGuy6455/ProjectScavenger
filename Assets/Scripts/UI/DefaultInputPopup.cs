using System;
using System.Collections;
using Scavenger.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Scavenger.UI
{
    public class DefaultInputPopup : MonoBehaviour
    {
        [Header("텍스트")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI descriptionText;

        [Header("입력 필드")]
        [SerializeField] private TMP_InputField inputField;
        [SerializeField] private TextMeshProUGUI placeholderText;
        [SerializeField] private TextMeshProUGUI charCountText;
        [SerializeField] private TextMeshProUGUI errorText;

        [Header("버튼")]
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private TextMeshProUGUI confirmButtonText;
        [SerializeField] private TextMeshProUGUI cancelButtonText;

        [Header("애니메이션")]
        [SerializeField] private RectTransform cardRect;
        [SerializeField] private float shakeDuration = 0.28f;
        [SerializeField] private float shakeMagnitude = 14f;
        [SerializeField] private int shakeOscillations = 3;

        private Action<string> _onConfirm;
        private Action _onCancel;
        private Func<string, string> _validator;
        private InputCharacterFilter _inputFilter;
        private int _characterLimit;
        private bool _closeOnConfirm = true;
        private bool _isAwaitingResponse;
        private bool _isSubmitting;
        private Vector2 _cardBasePosition;
        private bool _hasCardBasePosition;
        private Coroutine _shakeCoroutine;
        private Keyboard _subscribedKeyboard;
        private string _imeComposition = string.Empty;

        private void OnEnable()
        {
            _isAwaitingResponse = true;
            SetSubmitting(false);

            if (cardRect != null)
            {
                if (!_hasCardBasePosition)
                {
                    _cardBasePosition = cardRect.anchoredPosition;
                    _hasCardBasePosition = true;
                }
                else
                {
                    cardRect.anchoredPosition = _cardBasePosition;
                }
            }

            _imeComposition = string.Empty;
            _subscribedKeyboard = Keyboard.current;
            if (_subscribedKeyboard != null)
            {
                _subscribedKeyboard.onIMECompositionChange += OnImeCompositionChanged;
            }

            if (confirmButton != null) confirmButton.onClick.AddListener(Confirm);
            if (cancelButton != null) cancelButton.onClick.AddListener(Cancel);
            if (inputField != null)
            {
                inputField.onValueChanged.AddListener(OnValueChanged);
                inputField.onSubmit.AddListener(OnSubmit);
                FocusInputField();
            }
        }

        private void OnDisable()
        {
            if (_subscribedKeyboard != null)
            {
                _subscribedKeyboard.onIMECompositionChange -= OnImeCompositionChanged;
                _subscribedKeyboard = null;
            }
            _imeComposition = string.Empty;

            if (_shakeCoroutine != null)
            {
                StopCoroutine(_shakeCoroutine);
                _shakeCoroutine = null;
            }
            if (cardRect != null && _hasCardBasePosition)
            {
                cardRect.anchoredPosition = _cardBasePosition;
            }

            if (confirmButton != null) confirmButton.onClick.RemoveListener(Confirm);
            if (cancelButton != null) cancelButton.onClick.RemoveListener(Cancel);
            if (inputField != null)
            {
                inputField.onValueChanged.RemoveListener(OnValueChanged);
                inputField.onSubmit.RemoveListener(OnSubmit);
            }

            SetSubmitting(false);
            ClearCallbacks();
        }

        public void Configure(
            string title,
            Action<string> onConfirm,
            string initialText = "",
            string placeholder = "",
            int characterLimit = 20,
            string description = null,
            Func<string, string> validator = null,
            Action onCancel = null,
            string confirmLabel = "확인",
            string cancelLabel = "취소",
            InputCharacterFilter inputFilter = null,
            bool closeOnConfirm = true)
        {
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _validator = validator;
            _inputFilter = inputFilter;
            _characterLimit = Mathf.Max(0, characterLimit);
            _closeOnConfirm = closeOnConfirm;
            _isAwaitingResponse = true;
            _isSubmitting = false;

            if (titleText != null) titleText.text = title ?? string.Empty;
            if (descriptionText != null)
            {
                descriptionText.text = description ?? string.Empty;
                descriptionText.gameObject.SetActive(!string.IsNullOrWhiteSpace(description));
            }
            if (placeholderText != null) placeholderText.text = placeholder ?? string.Empty;
            if (confirmButtonText != null)
            {
                LocalizedText.ApplyFont(confirmButtonText);
                confirmButtonText.text = string.IsNullOrEmpty(confirmLabel) || confirmLabel == "확인"
                    ? LocalizationManager.Get("UI_COMMON_CONFIRM")
                    : confirmLabel;
            }
            if (cancelButtonText != null)
            {
                LocalizedText.ApplyFont(cancelButtonText);
                cancelButtonText.text = string.IsNullOrEmpty(cancelLabel) || cancelLabel == "취소"
                    ? LocalizationManager.Get("UI_COMMON_CANCEL")
                    : cancelLabel;
            }

            string initial = initialText ?? string.Empty;
            if (_inputFilter != null)
            {
                initial = _inputFilter.Filter(initial);
            }
            if (_characterLimit > 0 && initial.Length > _characterLimit)
            {
                initial = initial.Substring(0, _characterLimit);
            }
            if (inputField != null)
            {
                inputField.characterLimit = _characterLimit;
                inputField.SetTextWithoutNotify(initial);
            }

            UpdateCharCount(initial);
            ClearError();
        }

        public void SetSubmitting(bool isSubmitting)
        {
            _isSubmitting = isSubmitting;
            bool interactable = !isSubmitting;
            if (confirmButton != null) confirmButton.interactable = interactable;
            if (cancelButton != null) cancelButton.interactable = interactable;
            if (inputField != null) inputField.interactable = interactable;
        }

        public void ShowError(string message, bool shake = true)
        {
            if (errorText != null)
            {
                errorText.text = message ?? string.Empty;
                errorText.gameObject.SetActive(!string.IsNullOrEmpty(message));
            }

            if (shake && !string.IsNullOrEmpty(message))
            {
                PlayShake();
            }

            FocusInputField();
        }

        public void Confirm()
        {
            if (!_isAwaitingResponse || _isSubmitting || !isActiveAndEnabled) return;

            string value = inputField != null ? inputField.text : string.Empty;
            if (_inputFilter != null)
            {
                string filtered = _inputFilter.Filter(value);
                if (filtered != value)
                {
                    value = filtered;
                    if (inputField != null) inputField.SetTextWithoutNotify(value);
                    UpdateCharCount(value);
                }
            }

            if (_validator != null)
            {
                string error = _validator(value);
                if (!string.IsNullOrEmpty(error))
                {
                    ShowError(error);
                    return;
                }
            }

            SoundManager.Play(SoundKey.UIClick);
            if (_closeOnConfirm)
            {
                Action<string> callback = _onConfirm;
                Close();
                callback?.Invoke(value);
            }
            else
            {
                _onConfirm?.Invoke(value);
            }
        }

        public void Cancel()
        {
            if (!_isAwaitingResponse || _isSubmitting || !isActiveAndEnabled) return;

            SoundManager.Play(SoundKey.UIClick);
            Action callback = _onCancel;
            Close();
            callback?.Invoke();
        }

        public void Close()
        {
            ClearCallbacks();
            if (OutGameUIManager.Instance != null)
                OutGameUIManager.Instance.ClosePopup(gameObject);
            else
                gameObject.SetActive(false);
        }

        private void OnImeCompositionChanged(IMECompositionString composition)
        {
            _imeComposition = composition.ToString();
        }

        private void OnValueChanged(string value)
        {
            if (_inputFilter != null && string.IsNullOrEmpty(_imeComposition))
            {
                string filtered = _inputFilter.Filter(value);
                if (filtered != value && inputField != null)
                {
                    int oldCaret = Mathf.Clamp(inputField.caretPosition, 0, value.Length);
                    int newCaret = 0;
                    for (int i = 0; i < oldCaret; i++)
                    {
                        if (_inputFilter.IsAllowed(value[i])) newCaret++;
                    }

                    inputField.SetTextWithoutNotify(filtered);
                    inputField.caretPosition = newCaret;
                    inputField.selectionAnchorPosition = newCaret;
                    inputField.selectionFocusPosition = newCaret;
                    value = filtered;
                }
            }

            UpdateCharCount(value);
            ClearError();
        }

        private void OnSubmit(string _) => Confirm();

        private void PlayShake()
        {
            if (cardRect == null || !isActiveAndEnabled) return;

            if (!_hasCardBasePosition)
            {
                _cardBasePosition = cardRect.anchoredPosition;
                _hasCardBasePosition = true;
            }

            if (_shakeCoroutine != null)
            {
                StopCoroutine(_shakeCoroutine);
            }
            _shakeCoroutine = StartCoroutine(ShakeRoutine());
        }

        private IEnumerator ShakeRoutine()
        {
            float elapsed = 0f;
            float duration = Mathf.Max(0.05f, shakeDuration);

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float damping = 1f - t;
                float offsetX = Mathf.Sin(t * shakeOscillations * Mathf.PI * 2f) * shakeMagnitude * damping;
                cardRect.anchoredPosition = new Vector2(_cardBasePosition.x + offsetX, _cardBasePosition.y);
                yield return null;
            }

            cardRect.anchoredPosition = _cardBasePosition;
            _shakeCoroutine = null;
        }

        private void UpdateCharCount(string value)
        {
            if (charCountText == null) return;

            int len = value != null ? value.Length : 0;
            if (_characterLimit > 0)
            {
                charCountText.text = $"{len} / {_characterLimit}";
                charCountText.gameObject.SetActive(true);
            }
            else
            {
                charCountText.gameObject.SetActive(false);
            }
        }

        private void ClearError()
        {
            if (errorText != null)
            {
                errorText.text = string.Empty;
                errorText.gameObject.SetActive(false);
            }
        }

        private void FocusInputField()
        {
            if (inputField == null || !inputField.interactable) return;
            inputField.Select();
            inputField.ActivateInputField();
            inputField.MoveTextEnd(false);
        }

        private void ClearCallbacks()
        {
            _isAwaitingResponse = false;
            _isSubmitting = false;
            _onConfirm = null;
            _onCancel = null;
            _validator = null;
            _inputFilter = null;
            _closeOnConfirm = true;
        }
    }
}
