#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Scavenger.Audio;
using Scavenger.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Scavenger.UI
{
    /// <summary>
    /// 화면 좌상단에 네트워크 통신 및 사운드 재생 디버그 로그 띠를 단일 스택으로 표시하는 오버레이입니다.
    /// 개발 빌드 및 에디터에서만 컴파일되며, 모든 그래픽의 레이캐스트를 비활성화해 입력을 가로채지 않습니다.
    /// </summary>
    public sealed class DevDebugLogOverlay : MonoBehaviour
    {
        private const string PrefKeyNetwork = "Scavenger.DevDebugLog.Network";
        private const string PrefKeySound = "Scavenger.DevDebugLog.Sound";
        private const string NetTag = "NET";
        private const string SoundTag = "SND";

        private const int MaxActiveStrips = 10;
        private const float StripWidth = 460f;
        private const float StripHeight = 30f;
        private const float HoldSeconds = 3.5f;
        private const float FadeSeconds = 0.6f;

        private static readonly Color TagBgColor = new Color(0f, 0f, 0f, 0.28f);

        private static readonly Color NetRequestBg = new Color(0.23f, 0.26f, 0.31f, 0.90f);
        private static readonly Color NetRequestAccent = new Color(0.65f, 0.70f, 0.78f, 1f);
        private static readonly Color NetRequestText = new Color(0.95f, 0.96f, 0.98f, 1f);

        private static readonly Color NetSuccessBg = new Color(0.55f, 0.84f, 0.32f, 0.92f);
        private static readonly Color NetSuccessAccent = new Color(0.20f, 0.48f, 0.14f, 1f);
        private static readonly Color NetSuccessText = new Color(0.07f, 0.15f, 0.05f, 1f);

        private static readonly Color NetFailBg = new Color(0.55f, 0.16f, 0.30f, 0.93f);
        private static readonly Color NetFailAccent = new Color(0.95f, 0.45f, 0.60f, 1f);
        private static readonly Color NetFailText = new Color(0.98f, 0.95f, 0.96f, 1f);

        private static readonly Color NetCancelledBg = new Color(0.38f, 0.32f, 0.22f, 0.90f);
        private static readonly Color NetCancelledAccent = new Color(0.86f, 0.68f, 0.34f, 1f);
        private static readonly Color NetCancelledText = new Color(0.98f, 0.94f, 0.84f, 1f);

        private static readonly Color SoundSuccessBg = new Color(0.14f, 0.34f, 0.48f, 0.90f);
        private static readonly Color SoundSuccessAccent = new Color(0.36f, 0.80f, 0.96f, 1f);
        private static readonly Color SoundSuccessText = new Color(0.90f, 0.97f, 1f, 1f);

        private static readonly Color SoundFailBg = new Color(0.58f, 0.27f, 0.14f, 0.92f);
        private static readonly Color SoundFailAccent = new Color(0.98f, 0.60f, 0.32f, 1f);
        private static readonly Color SoundFailText = new Color(1f, 0.95f, 0.90f, 1f);

        private sealed class StripView
        {
            public GameObject Root;
            public CanvasGroup CanvasGroup;
            public Image Background;
            public Image AccentBar;
            public Image TagBg;
            public TMP_Text TagText;
            public Image IconImage;
            public TMP_Text MessageText;

            public string CategoryTag;
            public bool SpinIcon;
            public float Age;
        }

        private static DevDebugLogOverlay _instance;
        private static bool _quitting;
        private static bool _settingsLoaded;
        private static bool _networkLogEnabled;
        private static bool _soundLogEnabled;

        public static event Action OnSettingsChanged;

        public static bool NetworkLogEnabled
        {
            get
            {
                EnsureSettingsLoaded();
                return _networkLogEnabled;
            }
            set => SetFlag(ref _networkLogEnabled, PrefKeyNetwork, NetTag, value);
        }

        public static bool SoundLogEnabled
        {
            get
            {
                EnsureSettingsLoaded();
                return _soundLogEnabled;
            }
            set => SetFlag(ref _soundLogEnabled, PrefKeySound, SoundTag, value);
        }

        public static bool ToggleNetworkLog()
        {
            bool next = !NetworkLogEnabled;
            NetworkLogEnabled = next;
            return next;
        }

        public static bool ToggleSoundLog()
        {
            bool next = !SoundLogEnabled;
            SoundLogEnabled = next;
            return next;
        }

        private readonly List<StripView> _active = new List<StripView>();
        private readonly Queue<StripView> _pool = new Queue<StripView>();
        private Transform _stackContainer;
        private TMP_FontAsset _font;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            NetworkRequestManager.OnDebugRequestStarted -= HandleNetworkStarted;
            NetworkRequestManager.OnDebugRequestFinished -= HandleNetworkFinished;
            SoundManager.OnDebugPlayback -= HandleSoundPlayback;
            OnSettingsChanged = null;
            _instance = null;
            _quitting = false;
            _settingsLoaded = false;
            _networkLogEnabled = false;
            _soundLogEnabled = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeHooks()
        {
            EnsureSettingsLoaded();
            NetworkRequestManager.OnDebugRequestStarted -= HandleNetworkStarted;
            NetworkRequestManager.OnDebugRequestStarted += HandleNetworkStarted;
            NetworkRequestManager.OnDebugRequestFinished -= HandleNetworkFinished;
            NetworkRequestManager.OnDebugRequestFinished += HandleNetworkFinished;
            SoundManager.OnDebugPlayback -= HandleSoundPlayback;
            SoundManager.OnDebugPlayback += HandleSoundPlayback;
        }

        private static void EnsureSettingsLoaded()
        {
            if (_settingsLoaded) return;
            _settingsLoaded = true;
            _networkLogEnabled = PlayerPrefs.GetInt(PrefKeyNetwork, 0) != 0;
            _soundLogEnabled = PlayerPrefs.GetInt(PrefKeySound, 0) != 0;
        }

        private static void SetFlag(ref bool field, string prefKey, string categoryTag, bool value)
        {
            EnsureSettingsLoaded();
            if (field == value) return;

            field = value;
            PlayerPrefs.SetInt(prefKey, value ? 1 : 0);
            PlayerPrefs.Save();

            if (!value && _instance != null)
            {
                _instance.ClearCategory(categoryTag);
            }

            OnSettingsChanged?.Invoke();
        }

        public static void Push(
            string categoryTag,
            string message,
            Color backgroundColor,
            Color textColor,
            Color accentColor,
            DevDebugLogIconKind icon,
            bool spinIcon = false)
        {
            if (_quitting || !Application.isPlaying) return;

            DevDebugLogOverlay overlay = EnsureInstance();
            if (overlay == null) return;
            overlay.PushInternal(categoryTag, message, backgroundColor, textColor, accentColor, icon, spinIcon);
        }

        private static DevDebugLogOverlay EnsureInstance()
        {
            if (_quitting || !Application.isPlaying) return null;
            if (_instance != null) return _instance;

            var go = new GameObject("DevDebugLogCanvas");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DevDebugLogOverlay>();
            _instance.BuildCanvas();
            return _instance;
        }

        private static void HandleNetworkStarted(NetworkRequestHandle handle)
        {
            if (!NetworkLogEnabled || handle == null) return;
            Push(
                NetTag,
                $"#{handle.Id} {handle.Name}",
                NetRequestBg,
                NetRequestText,
                NetRequestAccent,
                DevDebugLogIconKind.Spinner,
                spinIcon: true);
        }

        private static void HandleNetworkFinished(NetworkRequestHandle handle, double elapsedMs)
        {
            if (!NetworkLogEnabled || handle == null) return;

            int ms = Mathf.Max(0, Mathf.RoundToInt((float)elapsedMs));
            switch (handle.Status)
            {
                case NetworkRequestStatus.Succeeded:
                    Push(
                        NetTag,
                        $"#{handle.Id} {handle.Name}  ({ms}ms)",
                        NetSuccessBg,
                        NetSuccessText,
                        NetSuccessAccent,
                        DevDebugLogIconKind.Check);
                    break;

                case NetworkRequestStatus.Cancelled:
                    Push(
                        NetTag,
                        $"#{handle.Id} {handle.Name}  (Cancelled)",
                        NetCancelledBg,
                        NetCancelledText,
                        NetCancelledAccent,
                        DevDebugLogIconKind.Cross);
                    break;

                case NetworkRequestStatus.AlreadyInProgress:
                    Push(
                        NetTag,
                        $"#{handle.Id} {handle.Name}  (Duplicate)",
                        NetCancelledBg,
                        NetCancelledText,
                        NetCancelledAccent,
                        DevDebugLogIconKind.Info);
                    break;

                default:
                    Push(
                        NetTag,
                        $"#{handle.Id} {handle.Name}  ({FormatNetworkFailureReason(handle.Error)})",
                        NetFailBg,
                        NetFailText,
                        NetFailAccent,
                        DevDebugLogIconKind.Cross);
                    break;
            }
        }

        private static string FormatNetworkFailureReason(NetworkError error)
        {
            if (error == null) return "Failed";
            switch (error.Kind)
            {
                case NetworkErrorKind.Timeout:
                    return "Timeout";
                case NetworkErrorKind.Connection:
                    return "Connection";
                case NetworkErrorKind.Http:
                    return error.HttpStatusCode > 0 ? $"HTTP {error.HttpStatusCode}" : "HTTP Error";
                case NetworkErrorKind.Server:
                    return error.ServerCode.HasValue ? $"Server {error.ServerCode.Value}" : "Server Error";
                default:
                    return error.Kind.ToString();
            }
        }

        private static void HandleSoundPlayback(SoundDebugPlaybackEvent evt)
        {
            if (!SoundLogEnabled) return;

            string suffix = FormatSoundKindSuffix(evt.Kind);
            if (evt.Succeeded)
            {
                string msg = string.IsNullOrEmpty(suffix) ? evt.Key.ToString() : $"{evt.Key} {suffix}";
                Push(
                    SoundTag,
                    msg,
                    SoundSuccessBg,
                    SoundSuccessText,
                    SoundSuccessAccent,
                    DevDebugLogIconKind.Speaker);
            }
            else
            {
                string reason = string.IsNullOrEmpty(evt.Detail) ? "Failed" : evt.Detail;
                string msg = string.IsNullOrEmpty(suffix)
                    ? $"{evt.Key} ({reason})"
                    : $"{evt.Key} {suffix} ({reason})";
                Push(
                    SoundTag,
                    msg,
                    SoundFailBg,
                    SoundFailText,
                    SoundFailAccent,
                    DevDebugLogIconKind.Cross);
            }
        }

        private static string FormatSoundKindSuffix(SoundDebugPlaybackKind kind)
        {
            switch (kind)
            {
                case SoundDebugPlaybackKind.OneShot3D: return "[3D]";
                case SoundDebugPlaybackKind.Loop2D: return "[Loop]";
                case SoundDebugPlaybackKind.Loop3D: return "[3D Loop]";
                case SoundDebugPlaybackKind.Music: return "[Music]";
                default: return string.Empty;
            }
        }

        private void BuildCanvas()
        {
            if (_stackContainer != null) return;

            ResolveFont();

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32765;

            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var containerObj = new GameObject("LogStack", typeof(RectTransform));
            containerObj.transform.SetParent(transform, false);
            RectTransform rect = containerObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(14f, -14f);
            rect.sizeDelta = new Vector2(StripWidth, 0f);

            VerticalLayoutGroup layout = containerObj.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = containerObj.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _stackContainer = containerObj.transform;
        }

        private void PushInternal(
            string categoryTag,
            string message,
            Color backgroundColor,
            Color textColor,
            Color accentColor,
            DevDebugLogIconKind icon,
            bool spinIcon)
        {
            if (_stackContainer == null) BuildCanvas();

            while (_active.Count >= MaxActiveStrips)
            {
                RecycleAt(0);
            }

            StripView view = AcquireStrip();
            view.CategoryTag = categoryTag ?? string.Empty;
            view.SpinIcon = spinIcon;
            view.Age = 0f;
            view.CanvasGroup.alpha = 1f;
            view.Background.color = backgroundColor;
            view.AccentBar.color = accentColor;
            view.TagBg.color = TagBgColor;
            view.TagText.text = string.IsNullOrEmpty(view.CategoryTag) ? string.Empty : $"[{view.CategoryTag}]";
            view.TagText.color = textColor;
            view.IconImage.sprite = DevDebugLogIcons.Get(icon);
            view.IconImage.color = icon == DevDebugLogIconKind.Spinner ? accentColor : textColor;
            view.IconImage.rectTransform.localRotation = Quaternion.identity;
            view.MessageText.text = message ?? string.Empty;
            view.MessageText.color = textColor;

            view.Root.transform.SetAsLastSibling();
            view.Root.SetActive(true);
            _active.Add(view);
        }

        private void ClearCategory(string categoryTag)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                if (_active[i].CategoryTag == categoryTag)
                {
                    RecycleAt(i);
                }
            }
        }

        private StripView AcquireStrip()
        {
            if (_pool.Count > 0)
            {
                return _pool.Dequeue();
            }

            GameObject root = new GameObject("LogStrip", typeof(RectTransform));
            root.transform.SetParent(_stackContainer, false);

            LayoutElement rootLe = root.AddComponent<LayoutElement>();
            rootLe.preferredHeight = StripHeight;
            rootLe.minHeight = StripHeight;

            CanvasGroup cg = root.AddComponent<CanvasGroup>();
            cg.interactable = false;
            cg.blocksRaycasts = false;

            Image bg = root.AddComponent<Image>();
            bg.raycastTarget = false;

            HorizontalLayoutGroup layout = root.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(0, 10, 0, 0);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            GameObject accentObj = new GameObject("AccentBar", typeof(RectTransform));
            accentObj.transform.SetParent(root.transform, false);
            LayoutElement accentLe = accentObj.AddComponent<LayoutElement>();
            accentLe.preferredWidth = 5f;
            accentLe.minWidth = 5f;
            accentLe.preferredHeight = StripHeight;
            Image accentImg = accentObj.AddComponent<Image>();
            accentImg.raycastTarget = false;

            GameObject tagObj = new GameObject("CategoryTag", typeof(RectTransform));
            tagObj.transform.SetParent(root.transform, false);
            LayoutElement tagLe = tagObj.AddComponent<LayoutElement>();
            tagLe.preferredWidth = 42f;
            tagLe.minWidth = 42f;
            tagLe.preferredHeight = 20f;
            Image tagBg = tagObj.AddComponent<Image>();
            tagBg.raycastTarget = false;

            TextMeshProUGUI tagTmp = CreateStripText("TagLabel", tagObj.transform, 11.5f, TextAlignmentOptions.Center);
            RectTransform tagTextRect = tagTmp.rectTransform;
            tagTextRect.anchorMin = Vector2.zero;
            tagTextRect.anchorMax = Vector2.one;
            tagTextRect.offsetMin = Vector2.zero;
            tagTextRect.offsetMax = Vector2.zero;

            GameObject iconObj = new GameObject("Icon", typeof(RectTransform));
            iconObj.transform.SetParent(root.transform, false);
            LayoutElement iconLe = iconObj.AddComponent<LayoutElement>();
            iconLe.preferredWidth = 18f;
            iconLe.minWidth = 18f;
            iconLe.preferredHeight = 18f;
            Image iconImg = iconObj.AddComponent<Image>();
            iconImg.raycastTarget = false;
            iconImg.preserveAspect = true;

            TextMeshProUGUI msgTmp = CreateStripText("Message", root.transform, 14.5f, TextAlignmentOptions.MidlineLeft);
            LayoutElement msgLe = msgTmp.gameObject.AddComponent<LayoutElement>();
            msgLe.flexibleWidth = 1f;
            msgLe.preferredHeight = StripHeight;

            return new StripView
            {
                Root = root,
                CanvasGroup = cg,
                Background = bg,
                AccentBar = accentImg,
                TagBg = tagBg,
                TagText = tagTmp,
                IconImage = iconImg,
                MessageText = msgTmp
            };
        }

        private TextMeshProUGUI CreateStripText(string objName, Transform parent, float fontSize, TextAlignmentOptions alignment)
        {
            var go = new GameObject(objName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void RecycleAt(int index)
        {
            StripView view = _active[index];
            _active.RemoveAt(index);
            view.SpinIcon = false;
            view.Root.SetActive(false);
            _pool.Enqueue(view);
        }

        private void Update()
        {
            if (_active.Count == 0) return;

            float dt = Time.unscaledDeltaTime;
            float totalLife = HoldSeconds + FadeSeconds;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                StripView view = _active[i];
                view.Age += dt;

                if (view.Age >= totalLife)
                {
                    RecycleAt(i);
                    continue;
                }

                if (view.Age > HoldSeconds)
                {
                    float fadeT = (view.Age - HoldSeconds) / FadeSeconds;
                    view.CanvasGroup.alpha = 1f - Mathf.Clamp01(fadeT);
                }

                if (view.SpinIcon)
                {
                    view.IconImage.rectTransform.Rotate(0f, 0f, -360f * dt);
                }
            }
        }

        private void ResolveFont()
        {
            TMP_FontAsset baseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/NanumGothic SDF")
                ?? TMP_Settings.defaultFontAsset;
            TMP_FontAsset resolved = baseFont != null
                ? LocalizationManager.ResolveFont(baseFont, LocalizationManager.CurrentLanguage)
                : null;
            _font = resolved != null ? resolved : baseFont;
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }
    }
}
#endif
