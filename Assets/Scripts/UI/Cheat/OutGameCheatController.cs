#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;

namespace Scavenger.UI
{
    /// <summary>
    /// 개발 빌드/에디터 전용 아웃게임 치트 오버레이의 입력 트리거(PC: F4, 모바일: 4손가락 동시 터치)를 감지합니다.
    /// </summary>
    public sealed class OutGameCheatController : MonoBehaviour
    {
        private const float FourFingerHoldThresholdSeconds = 0.2f;

        private static OutGameCheatController _instance;

        private OutGameCheatOverlayView _view;
        private float _fourFingerHoldTimer;
        private bool _fourFingerLatched;

        public static bool IsOpen => _instance != null && _instance._view != null && _instance._view.IsVisible;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(this);
                return;
            }
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            if (_view != null)
            {
                Destroy(_view);
                _view = null;
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f4Key.wasPressedThisFrame)
            {
                Toggle();
                return;
            }

            if (CheckFourFingerTouchTrigger())
            {
                Toggle();
            }
        }

        public static bool TryCloseIfOpen()
        {
            if (_instance == null || _instance._view == null || !_instance._view.IsVisible)
            {
                return false;
            }

            _instance._view.Hide();
            return true;
        }

        public void Toggle()
        {
            if (_view == null)
            {
                _view = gameObject.AddComponent<OutGameCheatOverlayView>();
            }
            _view.Toggle();
        }

        private bool CheckFourFingerTouchTrigger()
        {
            var touchscreen = Touchscreen.current;
            if (touchscreen == null)
            {
                _fourFingerHoldTimer = 0f;
                _fourFingerLatched = false;
                return false;
            }

            int pressedCount = 0;
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                if (touches[i].press.isPressed)
                {
                    pressedCount++;
                }
            }

            if (pressedCount >= 4)
            {
                if (_fourFingerLatched) return false;

                _fourFingerHoldTimer += Time.unscaledDeltaTime;
                if (_fourFingerHoldTimer >= FourFingerHoldThresholdSeconds)
                {
                    _fourFingerLatched = true;
                    return true;
                }
            }
            else
            {
                _fourFingerHoldTimer = 0f;
                _fourFingerLatched = false;
            }

            return false;
        }
    }
}
#endif
