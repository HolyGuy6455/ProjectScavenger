using UnityEngine;

namespace Scavenger.UI
{
    public class ManualRevivePromptUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private GameObject promptRoot;
        [SerializeField] private CanvasGroup promptCanvasGroup;
        [SerializeField] private CharSelectorUI charSelectorUI;

        [Header("Timing")]
        [SerializeField] private float showDelaySeconds = 2f;
        [SerializeField] private float fadeInDuration = 0.25f;
        [SerializeField] private float pulseSpeed = 4.5f;

        private float _awaitingElapsed;
        private float _fadeAlpha;
        private bool _isPromptVisible;

        private void Awake()
        {
            HideImmediate();
        }

        private void OnDisable()
        {
            HideImmediate();
        }

        private void Update()
        {
            var player = PlayerController.LocalInstance;
            bool awaiting = player != null && player.IsAwaitingManualRevive;
            if (!awaiting)
            {
                if (_awaitingElapsed > 0f || _isPromptVisible)
                {
                    HideImmediate();
                }
                return;
            }

            _awaitingElapsed += Time.deltaTime;
            if (_awaitingElapsed < showDelaySeconds)
            {
                return;
            }

            if (!_isPromptVisible)
            {
                _isPromptVisible = true;
                _fadeAlpha = 0f;
                if (promptRoot != null && !promptRoot.activeSelf)
                {
                    promptRoot.SetActive(true);
                }
            }

            _fadeAlpha = fadeInDuration > 0f
                ? Mathf.MoveTowards(_fadeAlpha, 1f, Time.deltaTime / fadeInDuration)
                : 1f;

            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = _fadeAlpha;
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin((_awaitingElapsed - showDelaySeconds) * pulseSpeed);
            charSelectorUI?.SetManualReviveHighlight(true, pulse * _fadeAlpha);
        }

        private void HideImmediate()
        {
            _awaitingElapsed = 0f;
            _fadeAlpha = 0f;
            _isPromptVisible = false;

            if (promptCanvasGroup != null)
            {
                promptCanvasGroup.alpha = 0f;
            }
            if (promptRoot != null && promptRoot.activeSelf)
            {
                promptRoot.SetActive(false);
            }
            charSelectorUI?.SetManualReviveHighlight(false, 0f);
        }
    }
}
