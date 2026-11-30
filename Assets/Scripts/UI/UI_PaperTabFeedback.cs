using UnityEngine;
using UnityEngine.EventSystems;

namespace Scavenger.UI
{
    /// <summary>
    /// Adds subtle paper-lift hover and press micro-interactions to a UI tab card.
    /// </summary>
    public class UI_PaperTabFeedback : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private RectTransform shadowRect;
        [SerializeField] private float hoverLiftY = 5f;
        [SerializeField] private float hoverTiltDelta = -1.0f;
        [SerializeField] private float pressScale = 0.96f;
        [SerializeField] private float pressSinkY = -2f;
        [SerializeField] private Vector2 shadowRestOffset = new Vector2(4f, -8f);
        [SerializeField] private Vector2 shadowHoverOffset = new Vector2(7f, -13f);
        [SerializeField] private Vector2 shadowPressOffset = new Vector2(2f, -3f);
        [SerializeField] private float transitionSpeed = 16f;

        private bool _initialized;
        private bool _hovered;
        private bool _pressed;

        private Vector2 _baseAnchoredPos;
        private float _baseZRotation;
        private Vector3 _baseScale;

        private float _currentLiftY;
        private float _currentTilt;
        private float _currentScale = 1f;
        private Vector2 _currentShadowOffset;

        private void Awake()
        {
            EnsureInitialized();
            enabled = false;
        }

        private void OnDisable()
        {
            _hovered = false;
            _pressed = false;
            if (!_initialized) return;

            _currentLiftY = 0f;
            _currentTilt = 0f;
            _currentScale = 1f;
            _currentShadowOffset = shadowRestOffset;
            ApplyPose();
            enabled = false;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            ActivateLoop();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
            ActivateLoop();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressed = true;
            ActivateLoop();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            ActivateLoop();
        }

        private void Update()
        {
            float targetLiftY = _pressed ? pressSinkY : (_hovered ? hoverLiftY : 0f);
            float targetTilt = _pressed ? 0f : (_hovered ? hoverTiltDelta : 0f);
            float targetScale = _pressed ? pressScale : 1f;
            Vector2 targetShadow = _pressed ? shadowPressOffset : (_hovered ? shadowHoverOffset : shadowRestOffset);

            float lerpT = 1f - Mathf.Exp(-transitionSpeed * Time.unscaledDeltaTime);
            _currentLiftY = Mathf.Lerp(_currentLiftY, targetLiftY, lerpT);
            _currentTilt = Mathf.Lerp(_currentTilt, targetTilt, lerpT);
            _currentScale = Mathf.Lerp(_currentScale, targetScale, lerpT);
            _currentShadowOffset = Vector2.Lerp(_currentShadowOffset, targetShadow, lerpT);

            ApplyPose();

            bool settled =
                Mathf.Abs(_currentLiftY - targetLiftY) < 0.01f &&
                Mathf.Abs(_currentTilt - targetTilt) < 0.01f &&
                Mathf.Abs(_currentScale - targetScale) < 0.001f &&
                (_currentShadowOffset - targetShadow).sqrMagnitude < 0.01f;

            if (settled)
            {
                _currentLiftY = targetLiftY;
                _currentTilt = targetTilt;
                _currentScale = targetScale;
                _currentShadowOffset = targetShadow;
                ApplyPose();
                enabled = false;
            }
        }

        private void ActivateLoop()
        {
            EnsureInitialized();
            enabled = true;
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;

            if (visualRoot == null)
                visualRoot = transform as RectTransform;

            if (visualRoot != null)
            {
                _baseAnchoredPos = visualRoot.anchoredPosition;
                float z = visualRoot.localEulerAngles.z;
                _baseZRotation = z > 180f ? z - 360f : z;
                _baseScale = visualRoot.localScale;
            }

            _currentShadowOffset = shadowRestOffset;
            _initialized = true;
        }

        private void ApplyPose()
        {
            if (visualRoot != null)
            {
                visualRoot.anchoredPosition = _baseAnchoredPos + new Vector2(0f, _currentLiftY);
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, _baseZRotation + _currentTilt);
                visualRoot.localScale = _baseScale * _currentScale;
            }

            if (shadowRect != null)
            {
                shadowRect.anchoredPosition = _currentShadowOffset;
            }
        }
    }
}
