using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Scavenger.UI
{
    /// <summary>
    /// Renders a double green/olive ring ripple and popping leaf-fragment trail
    /// on touch/click and drag exclusively in LoginScene and OutgameScene.
    /// </summary>
    public class UI_TouchLeafEffect : MonoBehaviour
    {
        private struct RingSlot
        {
            public RectTransform Root;
            public RectTransform HaloRect;
            public Image HaloImage;
            public Image RingImage;
            public bool Active;
            public float Delay;
            public float Age;
            public float Life;
            public float StartDiameter;
            public float EndDiameter;
            public Color RingColor;
        }

        private struct DotSlot
        {
            public RectTransform Rect;
            public Image Image;
            public bool Active;
            public float Age;
            public float Life;
            public float StartDiameter;
            public float EndDiameter;
            public Color Color;
        }

        private struct LeafSlot
        {
            public RectTransform Rect;
            public Image Image;
            public bool Active;
            public float Age;
            public float Life;
            public Vector2 Pos;
            public Vector2 Vel;
            public float RotDeg;
            public float VRotDeg;
            public float SwayPhase;
            public float SwayFreq;
            public float SwayAmp;
            public float BaseSize;
            public Color Color;
        }

        private static readonly HashSet<string> ActiveScenes = new HashSet<string>
        {
            "LoginScene",
            "OutgameScene"
        };

        // Preset 3: 연두·올리브 믹스 (Sunlit Breeze)
        private static readonly Color OuterRingColor = new Color(0.369f, 0.557f, 0.286f, 1f);  // #5E8E49
        private static readonly Color InnerRingColor = new Color(0.663f, 0.878f, 0.420f, 1f);  // #A9E06B
        private static readonly Color RingHaloColor = new Color(0.086f, 0.110f, 0.063f, 0.30f);
        private static readonly Color FlashColor = new Color(0.800f, 0.949f, 0.584f, 0.55f);     // #CCF295
        private static readonly Color TrailDotColor = new Color(0.663f, 0.878f, 0.420f, 0.45f);
        private static readonly Color[] LeafPalette =
        {
            new Color(0.557f, 0.820f, 0.337f, 1f), // #8ED156
            new Color(0.318f, 0.467f, 0.267f, 1f), // #517744
            new Color(0.733f, 0.902f, 0.514f, 1f), // #BBE683
            new Color(0.922f, 0.827f, 0.600f, 1f), // #EBD399
        };

        private const int RingPoolSize = 16;
        private const int DotPoolSize = 32;
        private const int LeafPoolSize = 64;
        private const float DragSpawnInterval = 28f;
        private const int MaxDragStepsPerFrame = 4;

        private static UI_TouchLeafEffect _instance;

        private Canvas _overlayCanvas;
        private RectTransform _containerRect;

        private Sprite _ringSprite;
        private Sprite _dotSprite;
        private Sprite[] _leafSprites;

        private RingSlot[] _rings;
        private DotSlot[] _dots;
        private LeafSlot[] _leaves;

        private bool _isPointerDown;
        private bool _activePointerIsTouch;
        private Vector2 _lastLocalPos;
        private float _dragAccum;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureInitialized()
        {
            if (_instance != null) return;

            var go = new GameObject("UITouchEffectOverlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<UI_TouchLeafEffect>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;

            if (!LoadSprites())
            {
                enabled = false;
                return;
            }

            BuildOverlayCanvas();
            BuildPools();

            SceneManager.sceneLoaded += HandleSceneLoaded;
            ApplySceneState(SceneManager.GetActiveScene().name);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (_instance == this)
                _instance = null;
        }

        private bool LoadSprites()
        {
            _ringSprite = Resources.Load<Sprite>("UI/TouchEffect/fx_ring_thin");
            _dotSprite = Resources.Load<Sprite>("UI/TouchEffect/fx_soft_dot");
            var teardrop = Resources.Load<Sprite>("UI/TouchEffect/fx_leaf_teardrop");
            var blade = Resources.Load<Sprite>("UI/TouchEffect/fx_leaf_blade");
            var clover = Resources.Load<Sprite>("UI/TouchEffect/fx_leaf_clover");

            if (_ringSprite == null || _dotSprite == null || teardrop == null || blade == null || clover == null)
            {
                Debug.LogWarning("[UI_TouchLeafEffect] TouchEffect sprites not found in Resources/UI/TouchEffect/.");
                return false;
            }

            _leafSprites = new[] { teardrop, teardrop, blade, clover };
            return true;
        }

        private void BuildOverlayCanvas()
        {
            _overlayCanvas = gameObject.AddComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = 32760;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var containerGo = new GameObject("PoolRoot", typeof(RectTransform));
            containerGo.transform.SetParent(transform, false);
            _containerRect = containerGo.GetComponent<RectTransform>();
            _containerRect.anchorMin = Vector2.zero;
            _containerRect.anchorMax = Vector2.one;
            _containerRect.offsetMin = Vector2.zero;
            _containerRect.offsetMax = Vector2.zero;
        }

        private void BuildPools()
        {
            _dots = new DotSlot[DotPoolSize];
            for (int i = 0; i < DotPoolSize; i++)
            {
                var img = CreatePooledImage("Dot", _containerRect, _dotSprite);
                img.gameObject.SetActive(false);
                _dots[i] = new DotSlot { Rect = img.rectTransform, Image = img };
            }

            _rings = new RingSlot[RingPoolSize];
            for (int i = 0; i < RingPoolSize; i++)
            {
                var rootGo = new GameObject("Ring", typeof(RectTransform));
                rootGo.transform.SetParent(_containerRect, false);
                var rootRt = rootGo.GetComponent<RectTransform>();
                var haloImg = CreatePooledImage("Halo", rootRt, _ringSprite);
                var ringImg = CreatePooledImage("Main", rootRt, _ringSprite);
                rootGo.SetActive(false);
                _rings[i] = new RingSlot
                {
                    Root = rootRt,
                    HaloRect = haloImg.rectTransform,
                    HaloImage = haloImg,
                    RingImage = ringImg
                };
            }

            _leaves = new LeafSlot[LeafPoolSize];
            for (int i = 0; i < LeafPoolSize; i++)
            {
                var img = CreatePooledImage("Leaf", _containerRect, _leafSprites[0]);
                img.gameObject.SetActive(false);
                _leaves[i] = new LeafSlot { Rect = img.rectTransform, Image = img };
            }
        }

        private static Image CreatePooledImage(string name, Transform parent, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.preserveAspect = true;
            return img;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplySceneState(scene.name);
        }

        private void ApplySceneState(string sceneName)
        {
            ClearAllEffects();
            bool shouldBeActive = ActiveScenes.Contains(sceneName);
            if (_overlayCanvas != null)
                _overlayCanvas.enabled = shouldBeActive;
            enabled = shouldBeActive;
        }

        private void ClearAllEffects()
        {
            _isPointerDown = false;
            _dragAccum = 0f;

            if (_rings != null)
            {
                for (int i = 0; i < _rings.Length; i++)
                {
                    _rings[i].Active = false;
                    if (_rings[i].Root != null) _rings[i].Root.gameObject.SetActive(false);
                }
            }
            if (_dots != null)
            {
                for (int i = 0; i < _dots.Length; i++)
                {
                    _dots[i].Active = false;
                    if (_dots[i].Rect != null) _dots[i].Rect.gameObject.SetActive(false);
                }
            }
            if (_leaves != null)
            {
                for (int i = 0; i < _leaves.Length; i++)
                {
                    _leaves[i].Active = false;
                    if (_leaves[i].Rect != null) _leaves[i].Rect.gameObject.SetActive(false);
                }
            }
        }

        private void Update()
        {
            if (_overlayCanvas == null || !_overlayCanvas.enabled) return;

            ProcessPointerInput();
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            UpdateDots(dt);
            UpdateRings(dt);
            UpdateLeaves(dt);
        }

        private void ProcessPointerInput()
        {
            if (TryReadTouchInput(out bool touchBegan, out bool touchHeld, out Vector2 touchScreenPos))
            {
                HandlePointerState(true, touchBegan, touchHeld, touchScreenPos);
                return;
            }

            if (_isPointerDown && _activePointerIsTouch)
            {
                _isPointerDown = false;
                _dragAccum = 0f;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool pressed = mouse.leftButton.wasPressedThisFrame;
                bool held = mouse.leftButton.isPressed;
                HandlePointerState(false, pressed, held, mouse.position.ReadValue());
            }
        }

        private static bool TryReadTouchInput(out bool began, out bool held, out Vector2 screenPos)
        {
            began = false;
            held = false;
            screenPos = Vector2.zero;

            var touchscreen = Touchscreen.current;
            if (touchscreen == null) return false;

            var touch = touchscreen.primaryTouch;
            TouchPhase phase = touch.phase.ReadValue();
            if (phase == TouchPhase.None || phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
                return false;

            began = phase == TouchPhase.Began;
            held = phase == TouchPhase.Began || phase == TouchPhase.Moved || phase == TouchPhase.Stationary;
            screenPos = touch.position.ReadValue();
            return true;
        }

        private void HandlePointerState(bool isTouch, bool began, bool held, Vector2 screenPos)
        {
            if (!held)
            {
                _isPointerDown = false;
                _dragAccum = 0f;
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_containerRect, screenPos, null, out Vector2 localPos))
                return;

            if (began || !_isPointerDown)
            {
                _isPointerDown = true;
                _activePointerIsTouch = isTouch;
                _lastLocalPos = localPos;
                _dragAccum = 0f;
                SpawnTap(localPos);
                return;
            }

            Vector2 delta = localPos - _lastLocalPos;
            float dist = delta.magnitude;
            if (dist < 1f) return;

            _dragAccum += dist;
            Vector2 dir = delta / dist;
            int steps = 0;
            while (_dragAccum >= DragSpawnInterval && steps < MaxDragStepsPerFrame)
            {
                _dragAccum -= DragSpawnInterval;
                SpawnDragStep(localPos, dir);
                steps++;
            }
            if (_dragAccum >= DragSpawnInterval)
                _dragAccum = 0f;

            _lastLocalPos = localPos;
        }

        private void SpawnTap(Vector2 pos)
        {
            SpawnRing(pos, 0f, 0.42f, 20f, 124f, OuterRingColor);
            SpawnRing(pos, 0.055f, 0.36f, 14f, 82f, InnerRingColor);
            SpawnDot(pos, 0.16f, 12f, 38f, FlashColor);

            int count = Random.Range(5, 7);
            float baseAngle = Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.32f, 0.32f);
                float speed = Random.Range(110f, 230f);
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 10f;
                Vector2 vel = new Vector2(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + Random.Range(25f, 55f));
                SpawnLeaf(pos + offset, vel, Random.Range(18f, 26f));
            }
        }

        private void SpawnDragStep(Vector2 pos, Vector2 dir)
        {
            SpawnDot(pos, 0.22f, 10f, 5f, TrailDotColor);

            Vector2 normal = new Vector2(-dir.y, dir.x);
            int count = Random.value < 0.45f ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                float sideSign = Random.value < 0.5f ? -1f : 1f;
                Vector2 scatterPos = pos + normal * (sideSign * Random.Range(4f, 14f));
                float scatterAngle = Mathf.Atan2(normal.y * sideSign, normal.x * sideSign) + Random.Range(-0.6f, 0.6f);
                float scatterSpeed = Random.Range(35f, 95f);
                Vector2 vel = new Vector2(Mathf.Cos(scatterAngle), Mathf.Sin(scatterAngle)) * scatterSpeed
                              + dir * 24f
                              + new Vector2(0f, Random.Range(16f, 45f));
                SpawnLeaf(scatterPos, vel, Random.Range(14f, 22f));
            }
        }

        private void SpawnRing(Vector2 pos, float delay, float life, float startDiameter, float endDiameter, Color color)
        {
            int idx = AcquireRingSlot();
            ref RingSlot s = ref _rings[idx];
            s.Active = true;
            s.Delay = delay;
            s.Age = 0f;
            s.Life = life;
            s.StartDiameter = startDiameter;
            s.EndDiameter = endDiameter;
            s.RingColor = color;
            s.Root.anchoredPosition = pos;
            s.Root.sizeDelta = new Vector2(startDiameter, startDiameter);
            s.HaloRect.sizeDelta = new Vector2(startDiameter + 3f, startDiameter + 3f);
            s.HaloImage.color = RingHaloColor;
            s.RingImage.color = color;
            s.Root.gameObject.SetActive(delay <= 0f);
        }

        private void SpawnDot(Vector2 pos, float life, float startDiameter, float endDiameter, Color color)
        {
            int idx = AcquireDotSlot();
            ref DotSlot s = ref _dots[idx];
            s.Active = true;
            s.Age = 0f;
            s.Life = life;
            s.StartDiameter = startDiameter;
            s.EndDiameter = endDiameter;
            s.Color = color;
            s.Rect.anchoredPosition = pos;
            s.Rect.sizeDelta = new Vector2(startDiameter, startDiameter);
            s.Image.color = color;
            s.Rect.gameObject.SetActive(true);
        }

        private void SpawnLeaf(Vector2 pos, Vector2 vel, float size)
        {
            int idx = AcquireLeafSlot();
            ref LeafSlot s = ref _leaves[idx];
            s.Active = true;
            s.Age = 0f;
            s.Life = Random.Range(0.45f, 0.68f);
            s.Pos = pos;
            s.Vel = vel;
            s.RotDeg = Random.Range(0f, 360f);
            s.VRotDeg = Random.Range(-360f, 360f);
            s.SwayPhase = Random.Range(0f, Mathf.PI * 2f);
            s.SwayFreq = Random.Range(7f, 12f);
            s.SwayAmp = Random.Range(22f, 48f);
            s.BaseSize = size;
            s.Color = LeafPalette[Random.Range(0, LeafPalette.Length)];

            s.Image.sprite = _leafSprites[Random.Range(0, _leafSprites.Length)];
            s.Image.color = s.Color;
            s.Rect.anchoredPosition = pos;
            s.Rect.sizeDelta = new Vector2(size, size);
            s.Rect.localScale = Vector3.one * 0.4f;
            s.Rect.localRotation = Quaternion.Euler(0f, 0f, s.RotDeg);
            s.Rect.gameObject.SetActive(true);
        }

        private void UpdateDots(float dt)
        {
            for (int i = 0; i < _dots.Length; i++)
            {
                if (!_dots[i].Active) continue;
                ref DotSlot s = ref _dots[i];
                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Active = false;
                    s.Rect.gameObject.SetActive(false);
                    continue;
                }

                float t = s.Age / s.Life;
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float diameter = Mathf.Lerp(s.StartDiameter, s.EndDiameter, ease);
                s.Rect.sizeDelta = new Vector2(diameter, diameter);
                Color c = s.Color;
                c.a = s.Color.a * (1f - t);
                s.Image.color = c;
            }
        }

        private void UpdateRings(float dt)
        {
            for (int i = 0; i < _rings.Length; i++)
            {
                if (!_rings[i].Active) continue;
                ref RingSlot s = ref _rings[i];

                if (s.Delay > 0f)
                {
                    s.Delay -= dt;
                    if (s.Delay <= 0f)
                        s.Root.gameObject.SetActive(true);
                    else
                        continue;
                }

                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Active = false;
                    s.Root.gameObject.SetActive(false);
                    continue;
                }

                float t = s.Age / s.Life;
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float diameter = Mathf.Lerp(s.StartDiameter, s.EndDiameter, ease);
                float alpha = 1f - Mathf.Pow(t, 1.4f);

                s.Root.sizeDelta = new Vector2(diameter, diameter);
                s.HaloRect.sizeDelta = new Vector2(diameter + 3f, diameter + 3f);

                Color rc = s.RingColor;
                rc.a = s.RingColor.a * alpha;
                s.RingImage.color = rc;

                Color hc = RingHaloColor;
                hc.a = RingHaloColor.a * alpha;
                s.HaloImage.color = hc;
            }
        }

        private void UpdateLeaves(float dt)
        {
            float drag = Mathf.Exp(-3.4f * dt);
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (!_leaves[i].Active) continue;
                ref LeafSlot s = ref _leaves[i];

                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Active = false;
                    s.Rect.gameObject.SetActive(false);
                    continue;
                }

                s.Vel.x *= drag;
                s.Vel.y = s.Vel.y * drag - 160f * dt;
                float sway = Mathf.Sin(s.Age * s.SwayFreq + s.SwayPhase) * s.SwayAmp;
                s.Pos.x += (s.Vel.x + sway) * dt;
                s.Pos.y += s.Vel.y * dt;
                s.RotDeg += s.VRotDeg * dt;

                float t = s.Age / s.Life;
                float scale = t < 0.14f
                    ? Mathf.Lerp(0.4f, 1f, t / 0.14f)
                    : 1f - 0.35f * Mathf.Max(0f, (t - 0.55f) / 0.45f);
                float alpha = t < 0.15f ? 1f : Mathf.Max(0f, 1f - Mathf.Pow((t - 0.15f) / 0.85f, 1.5f));

                s.Rect.anchoredPosition = s.Pos;
                s.Rect.localScale = Vector3.one * scale;
                s.Rect.localRotation = Quaternion.Euler(0f, 0f, s.RotDeg);

                Color c = s.Color;
                c.a = alpha;
                s.Image.color = c;
            }
        }

        private int AcquireRingSlot()
        {
            int oldestIdx = 0;
            float oldestAge = -1f;
            for (int i = 0; i < _rings.Length; i++)
            {
                if (!_rings[i].Active) return i;
                if (_rings[i].Age > oldestAge)
                {
                    oldestAge = _rings[i].Age;
                    oldestIdx = i;
                }
            }
            return oldestIdx;
        }

        private int AcquireDotSlot()
        {
            int oldestIdx = 0;
            float oldestAge = -1f;
            for (int i = 0; i < _dots.Length; i++)
            {
                if (!_dots[i].Active) return i;
                if (_dots[i].Age > oldestAge)
                {
                    oldestAge = _dots[i].Age;
                    oldestIdx = i;
                }
            }
            return oldestIdx;
        }

        private int AcquireLeafSlot()
        {
            int oldestIdx = 0;
            float oldestAge = -1f;
            for (int i = 0; i < _leaves.Length; i++)
            {
                if (!_leaves[i].Active) return i;
                if (_leaves[i].Age > oldestAge)
                {
                    oldestAge = _leaves[i].Age;
                    oldestIdx = i;
                }
            }
            return oldestIdx;
        }
    }
}
