using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum ActiveInputScheme
{
    Touch,
    KeyboardMouse,
    Gamepad
}

/// <summary>
/// 실시간으로 마지막 활성 입력 장치(Touch / KeyboardMouse / Gamepad)를 추적해 HUD 단축키 배지 표시를 제어한다.
/// </summary>
public class InputDeviceTracker : MonoBehaviour
{
    private const float PostTouchMouseSuppressSeconds = 0.15f;
    private const float GamepadTriggerThreshold = 0.25f;
    private const float GamepadStickSqrDeadzone = 0.05f;
    private const float MouseMoveSqrThreshold = 64f;
    private const float MouseScrollSqrThreshold = 0.01f;

    private static InputDeviceTracker _instance;
    private static ActiveInputScheme _currentScheme;
    private static bool _initialized;
    private static float _lastTouchUnscaledTime = -10f;

    public static ActiveInputScheme CurrentScheme
    {
        get
        {
            EnsureInitialized();
            return _currentScheme;
        }
    }

    public static bool ShouldShowKeyPrompts => CurrentScheme != ActiveInputScheme.Touch;

    public static event Action<ActiveInputScheme> OnSchemeChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _instance = null;
        _initialized = false;
        _lastTouchUnscaledTime = -10f;
        OnSchemeChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInitialize()
    {
        EnsureInstance();
    }

    public static void EnsureInstance()
    {
        EnsureInitialized();
        if (!Application.isPlaying) return;
        if (_instance != null) return;

        GameObject trackerObject = new GameObject("[InputDeviceTracker]");
        _instance = trackerObject.AddComponent<InputDeviceTracker>();
        DontDestroyOnLoad(trackerObject);
    }

    public static void SetSchemeForPreview(ActiveInputScheme scheme)
    {
        _initialized = true;
        if (_currentScheme == scheme) return;
        _currentScheme = scheme;
        OnSchemeChanged?.Invoke(_currentScheme);
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _currentScheme = GetDefaultScheme();
        _initialized = true;
    }

    private static ActiveInputScheme GetDefaultScheme()
    {
        return Application.isMobilePlatform ? ActiveInputScheme.Touch : ActiveInputScheme.KeyboardMouse;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        EnsureInitialized();
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        if (DetectTouchThisFrame())
        {
            SetScheme(ActiveInputScheme.Touch);
            return;
        }

        if (DetectGamepadThisFrame())
        {
            SetScheme(ActiveInputScheme.Gamepad);
            return;
        }

        if (DetectKeyboardOrMouseThisFrame())
        {
            SetScheme(ActiveInputScheme.KeyboardMouse);
        }
    }

    private static void SetScheme(ActiveInputScheme scheme)
    {
        EnsureInitialized();
        if (_currentScheme == scheme) return;
        _currentScheme = scheme;
        OnSchemeChanged?.Invoke(_currentScheme);
    }

    private static bool DetectTouchThisFrame()
    {
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen == null) return false;

        var touches = touchscreen.touches;
        for (int i = 0; i < touches.Count; i++)
        {
            var press = touches[i].press;
            if (press.isPressed || press.wasPressedThisFrame)
            {
                _lastTouchUnscaledTime = Time.unscaledTime;
                return true;
            }
        }

        return false;
    }

    private static bool DetectGamepadThisFrame()
    {
        Gamepad gamepad = Gamepad.current;
        if (gamepad == null) return false;

        if (gamepad.buttonSouth.wasPressedThisFrame
            || gamepad.buttonNorth.wasPressedThisFrame
            || gamepad.buttonEast.wasPressedThisFrame
            || gamepad.buttonWest.wasPressedThisFrame
            || gamepad.leftShoulder.wasPressedThisFrame
            || gamepad.rightShoulder.wasPressedThisFrame
            || gamepad.leftStickButton.wasPressedThisFrame
            || gamepad.rightStickButton.wasPressedThisFrame
            || gamepad.startButton.wasPressedThisFrame
            || gamepad.selectButton.wasPressedThisFrame
            || gamepad.dpad.up.wasPressedThisFrame
            || gamepad.dpad.down.wasPressedThisFrame
            || gamepad.dpad.left.wasPressedThisFrame
            || gamepad.dpad.right.wasPressedThisFrame)
        {
            return true;
        }

        if (gamepad.leftTrigger.ReadValue() > GamepadTriggerThreshold
            || gamepad.rightTrigger.ReadValue() > GamepadTriggerThreshold)
        {
            return true;
        }

        return gamepad.leftStick.ReadValue().sqrMagnitude > GamepadStickSqrDeadzone
            || gamepad.rightStick.ReadValue().sqrMagnitude > GamepadStickSqrDeadzone;
    }

    private static bool DetectKeyboardOrMouseThisFrame()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame)
        {
            // 안드로이드 등 모바일에서는 하드웨어 뒤로가기 버튼이 escapeKey로 들어올 수 있어 제외한다.
            if (!Application.isMobilePlatform || !keyboard.escapeKey.wasPressedThisFrame)
            {
                return true;
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && Time.unscaledTime > _lastTouchUnscaledTime + PostTouchMouseSuppressSeconds)
        {
            if (mouse.leftButton.wasPressedThisFrame
                || mouse.rightButton.wasPressedThisFrame
                || mouse.middleButton.wasPressedThisFrame)
            {
                return true;
            }

            if (mouse.scroll.ReadValue().sqrMagnitude > MouseScrollSqrThreshold)
            {
                return true;
            }

            if (mouse.delta.ReadValue().sqrMagnitude > MouseMoveSqrThreshold)
            {
                return true;
            }
        }

        return false;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }
}
