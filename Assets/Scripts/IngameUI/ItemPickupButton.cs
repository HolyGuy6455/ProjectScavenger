using System;
using System.Collections;
using System.Collections.Generic;
using Scavenger.Environment;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using UnityFigmaBridge.Runtime.UI;

public class ItemPickupButton : MonoBehaviour
{
    internal readonly struct InteractTarget : IEquatable<InteractTarget>
    {
        public readonly FieldItem FieldItem;
        public readonly IWorldInteractable WorldInteractable;

        public InteractTarget(FieldItem fieldItem)
        {
            FieldItem = fieldItem;
            WorldInteractable = null;
        }

        public InteractTarget(IWorldInteractable worldInteractable)
        {
            FieldItem = null;
            WorldInteractable = worldInteractable;
        }

        public bool IsValid => FieldItem != null || WorldInteractable != null;

        public bool IsActiveTarget()
        {
            if (FieldItem != null)
                return FieldItem.isActiveAndEnabled && FieldItem.ItemId > 0 && FieldItem.Quantity > 0;

            if (WorldInteractable != null)
                return WorldInteractable.IsInteractableActive;

            return false;
        }

        public bool Equals(InteractTarget other)
        {
            return ReferenceEquals(FieldItem, other.FieldItem)
                && ReferenceEquals(WorldInteractable, other.WorldInteractable);
        }

        public override bool Equals(object obj) => obj is InteractTarget other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h1 = FieldItem != null ? FieldItem.GetHashCode() : 0;
                int h2 = WorldInteractable != null ? WorldInteractable.GetHashCode() : 0;
                return (h1 * 397) ^ h2;
            }
        }

        public static bool operator ==(InteractTarget left, InteractTarget right) => left.Equals(right);
        public static bool operator !=(InteractTarget left, InteractTarget right) => !left.Equals(right);
    }

    [Serializable]
    public class PickupButtonSlot
    {
        public Button button;
        public Image itemIcon;
        public TextMeshProUGUI itemText;
        public CanvasGroup canvasGroup;
        public FigmaImage backgroundFrame;

        [NonSerialized] internal InteractTarget Target;
        [NonSerialized] public RectTransform ButtonRect;
        [NonSerialized] public Vector2 BaseAnchoredPosition;
        [NonSerialized] public bool HasBasePosition;
        [NonSerialized] public Color DefaultTextColor = Color.white;
        [NonSerialized] public bool HasDefaultTextColor;
        [NonSerialized] public Coroutine ShakeCoroutine;
        [NonSerialized] public FigmaFrameVisualBackup FrameVisualBackup;
    }

    private struct InteractCandidate
    {
        public InteractTarget Target;
        public float SortScore;
        public ulong TieBreakId;
    }

    [SerializeField] private PickupButtonSlot[] slots;

    [Header("Settings")]
    [SerializeField] private float detectionRadius = 3f;
    [SerializeField] private LayerMask itemLayer = Physics.AllLayers;
    [SerializeField] private float updateInterval = 0.1f; // 매 프레임 Physics 연산을 방지하기 위한 간격
    [SerializeField] private float reorderHysteresis = 0.15f; // 비슷한 거리일 때 버튼 위아래 깜빡임 방지 여유값

    [Header("Disabled Feedback")]
    [SerializeField, Range(0.1f, 1f)] private float disabledAlpha = 0.45f;
    [SerializeField] private Color disabledTextColor = new Color(0.92f, 0.52f, 0.48f, 1f);
    [SerializeField] private float shakeDuration = 0.22f;
    [SerializeField] private float shakeMagnitude = 10f;
    [SerializeField] private float shakeFrequency = 35f;

    private static readonly Comparison<InteractCandidate> CandidateComparison = CompareCandidates;

    private Collider[] _overlapBuffer = new Collider[64];
    private readonly List<InteractCandidate> _candidates = new List<InteractCandidate>(16);
    private readonly List<InteractTarget> _nearbyTargets = new List<InteractTarget>(8);
    private GameObject _player;
    private float _nextUpdateTime;
    private PlayerInventory _boundInventory;
    private CanvasGroup _parentCanvasGroup;

    private void Start()
    {
        _parentCanvasGroup = GetComponentInParent<CanvasGroup>();
        BindInventoryIfNeeded();

        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            PickupButtonSlot slot = slots[i];
            if (slot == null) continue;

            InitializeSlotVisuals(slot);

            if (slot.button != null)
            {
                int capturedIndex = i;
                slot.button.onClick.AddListener(() => OnSlotClicked(capturedIndex));
                slot.button.gameObject.SetActive(false); // 초기엔 숨김
            }
        }
    }

    private void Update()
    {
        // 0.1초마다 주변 아이템 탐색
        if (Time.time >= _nextUpdateTime)
        {
            _nextUpdateTime = Time.time + updateInterval;
            BindInventoryIfNeeded();
            FindClosestItems();
            UpdateUI();
        }

        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
        {
            TryPickupPrimarySlotByHotkey();
        }
    }

    private void TryPickupPrimarySlotByHotkey()
    {
        if (_parentCanvasGroup != null && !_parentCanvasGroup.interactable) return;
        if (PlayerController.LocalInstance == null || PlayerController.LocalInstance.IsInputLocked) return;
        if (slots == null || slots.Length == 0 || slots[0] == null || !slots[0].Target.IsValid) return;
        if (slots[0].button == null || !slots[0].button.gameObject.activeInHierarchy) return;

        OnSlotClicked(0);
    }

    private void FindClosestItems()
    {
        _nearbyTargets.Clear();
        _candidates.Clear();

        if (slots == null || slots.Length == 0 || PlayerController.LocalInstance == null)
        {
            return;
        }

        _player = PlayerController.LocalInstance.gameObject;
        Vector3 playerPos = _player.transform.position;

        // 플레이어 주변 반경 내 콜라이더 검색 (NonAlloc 버퍼가 꽉 차면 확장해 누락 방지)
        int hitCount = Physics.OverlapSphereNonAlloc(playerPos, detectionRadius, _overlapBuffer, itemLayer, QueryTriggerInteraction.Collide);
        while (hitCount == _overlapBuffer.Length && _overlapBuffer.Length < 1024)
        {
            _overlapBuffer = new Collider[_overlapBuffer.Length * 2];
            hitCount = Physics.OverlapSphereNonAlloc(playerPos, detectionRadius, _overlapBuffer, itemLayer, QueryTriggerInteraction.Collide);
        }

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = _overlapBuffer[i];
            if (col == null) continue;

            FieldItem item = col.GetComponent<FieldItem>();
            if (item == null) item = col.GetComponentInParent<FieldItem>();

            if (item != null)
            {
                // 활성화되어 있고 유효한 수량이 남은 로컬 아이템만 후보에 포함
                if (!item.isActiveAndEnabled || item.ItemId <= 0 || item.Quantity <= 0)
                    continue;

                InteractTarget target = new InteractTarget(item);
                if (ContainsCandidate(target))
                    continue;

                float dist = Vector3.Distance(playerPos, item.transform.position);
                if (dist > detectionRadius)
                    continue;

                int prevSlotIndex = GetCurrentSlotIndex(target);
                float bonus = prevSlotIndex >= 0
                    ? reorderHysteresis * (slots.Length - prevSlotIndex) / slots.Length
                    : 0f;

                _candidates.Add(new InteractCandidate
                {
                    Target = target,
                    SortScore = dist - bonus,
                    TieBreakId = (ulong)(uint)item.GetInstanceID()
                });
                continue;
            }

            IWorldInteractable interactable = col.GetComponent<IWorldInteractable>();
            if (interactable == null) interactable = col.GetComponentInParent<IWorldInteractable>();
            if (interactable == null || !interactable.IsInteractableActive)
                continue;

            InteractTarget interactTarget = new InteractTarget(interactable);
            if (ContainsCandidate(interactTarget))
                continue;

            if (!interactable.IsWithinInteractRange(playerPos, detectionRadius))
                continue;

            Vector3 closest = (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
                ? col.ClosestPoint(playerPos)
                : col.ClosestPointOnBounds(playerPos);
            float interactDist = Vector3.Distance(playerPos, closest);

            int prevInteractSlot = GetCurrentSlotIndex(interactTarget);
            float interactBonus = prevInteractSlot >= 0
                ? reorderHysteresis * (slots.Length - prevInteractSlot) / slots.Length
                : 0f;

            _candidates.Add(new InteractCandidate
            {
                Target = interactTarget,
                SortScore = interactDist - interactBonus,
                TieBreakId = interactable.GetInteractSortId()
            });
        }

        _candidates.Sort(CandidateComparison);

        int limit = Mathf.Min(_candidates.Count, slots.Length);
        for (int i = 0; i < limit; i++)
        {
            _nearbyTargets.Add(_candidates[i].Target);
        }
    }

    private static int CompareCandidates(InteractCandidate a, InteractCandidate b)
    {
        int cmp = a.SortScore.CompareTo(b.SortScore);
        if (cmp != 0) return cmp;
        return a.TieBreakId.CompareTo(b.TieBreakId);
    }

    private bool ContainsCandidate(InteractTarget target)
    {
        for (int i = 0; i < _candidates.Count; i++)
        {
            if (_candidates[i].Target == target)
                return true;
        }
        return false;
    }

    private int GetCurrentSlotIndex(InteractTarget target)
    {
        if (slots == null) return -1;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].Target == target)
                return i;
        }
        return -1;
    }

    private void OnEnable()
    {
        LocalizationManager.OnLanguageChanged += UpdateUI;
        BindInventoryIfNeeded();
    }

    private void OnDisable()
    {
        LocalizationManager.OnLanguageChanged -= UpdateUI;
        UnbindInventory();
        StopAllShakes();
    }

    private void OnDestroy()
    {
        UnbindInventory();
    }

    private void UpdateUI()
    {
        for (int i = _nearbyTargets.Count - 1; i >= 0; i--)
        {
            if (!_nearbyTargets[i].IsActiveTarget())
            {
                _nearbyTargets.RemoveAt(i);
            }
        }

        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            PickupButtonSlot slot = slots[i];
            if (slot == null) continue;

            InteractTarget target = i < _nearbyTargets.Count ? _nearbyTargets[i] : default;
            if (slot.Target != target)
            {
                StopSlotShake(slot);
                slot.Target = target;
            }

            UpdateSlotUI(slot);
        }
    }

    private void UpdateSlotUI(PickupButtonSlot slot)
    {
        if (slot == null || slot.button == null) return;

        InteractTarget target = slot.Target;
        if (target.FieldItem != null && target.IsActiveTarget())
        {
            FieldItem fieldItem = target.FieldItem;
            if (!slot.button.gameObject.activeSelf)
                slot.button.gameObject.SetActive(true);

            ItemRarity? rarity = null;
            if (DataManager.Instance != null)
            {
                ItemData data = DataManager.Instance.GetData<ItemData>("Item", fieldItem.ItemId);
                if (data != null)
                {
                    rarity = data.Rarity;

                    // 텍스트 설정
                    if (slot.itemText != null)
                    {
                        Scavenger.UI.LocalizedText.ApplyFont(slot.itemText);
                        slot.itemText.text = LocalizationManager.Get("UI_INGAME_PICKUP_ITEM", data.GetLocalizedName());
                    }

                    // 아이콘 설정
                    if (slot.itemIcon != null && !string.IsNullOrEmpty(data.uiResource) && SpriteManager.Instance != null)
                    {
                        Sprite sprite = SpriteManager.Instance.LoadSprite(data.uiResource);

                        slot.itemIcon.sprite = sprite;
                        slot.itemIcon.enabled = sprite != null;
                    }
                }
            }

            bool canPickup = CanPickupItem(fieldItem);
            ApplySlotVisualState(slot, canPickup, rarity);
            if (canPickup)
            {
                StopSlotShake(slot);
            }
        }
        else if (target.WorldInteractable != null && target.IsActiveTarget())
        {
            IWorldInteractable interactable = target.WorldInteractable;
            if (!slot.button.gameObject.activeSelf)
                slot.button.gameObject.SetActive(true);

            if (slot.itemText != null)
            {
                Scavenger.UI.LocalizedText.ApplyFont(slot.itemText);
                slot.itemText.text = interactable.GetInteractPrompt();
            }

            if (slot.itemIcon != null)
            {
                Sprite sprite = interactable.GetInteractIcon();
                slot.itemIcon.sprite = sprite;
                slot.itemIcon.enabled = sprite != null;
            }

            bool canInteract = interactable.CanInteract;
            ApplySlotVisualState(slot, canInteract, null);
            if (canInteract)
            {
                StopSlotShake(slot);
            }
        }
        else
        {
            slot.Target = default;
            StopSlotShake(slot);
            ItemRarityPalette.ApplyToFigmaFrame(slot.backgroundFrame, ref slot.FrameVisualBackup, null);
            if (slot.button.gameObject.activeSelf)
                slot.button.gameObject.SetActive(false);
        }
    }

    private void OnSlotClicked(int slotIndex)
    {
        if (slots == null || slotIndex < 0 || slotIndex >= slots.Length) return;

        PickupButtonSlot slot = slots[slotIndex];
        if (slot == null) return;

        InteractTarget target = slot.Target;
        if (!target.IsActiveTarget())
        {
            FindClosestItems();
            UpdateUI();
            return;
        }

        if (target.FieldItem != null)
        {
            FieldItem fieldItem = target.FieldItem;
            if (!CanPickupItem(fieldItem))
            {
                UpdateSlotUI(slot);
                PlaySlotShake(slot);
                return;
            }

            if (fieldItem.TryPickup())
            {
                // 줍기가 진행된 경우 즉시 목록을 다시 정리해 아래 버튼으로 빈자리를 채움
                StopSlotShake(slot);
                FindClosestItems();
                UpdateUI();
            }
            else if (!CanPickupItem(fieldItem))
            {
                UpdateSlotUI(slot);
                PlaySlotShake(slot);
            }
            return;
        }

        IWorldInteractable interactable = target.WorldInteractable;
        if (interactable != null)
        {
            if (!interactable.CanInteract)
            {
                UpdateSlotUI(slot);
                PlaySlotShake(slot);
                return;
            }

            if (interactable.TryInteract())
            {
                StopSlotShake(slot);
                FindClosestItems();
                UpdateUI();
            }
            else if (!interactable.CanInteract)
            {
                UpdateSlotUI(slot);
                PlaySlotShake(slot);
            }
        }
    }

    private void InitializeSlotVisuals(PickupButtonSlot slot)
    {
        if (slot == null) return;

        if (slot.button != null)
        {
            if (slot.ButtonRect == null)
                slot.ButtonRect = slot.button.GetComponent<RectTransform>();

            if (slot.ButtonRect != null && !slot.HasBasePosition)
            {
                slot.BaseAnchoredPosition = slot.ButtonRect.anchoredPosition;
                slot.HasBasePosition = true;
            }

            if (slot.canvasGroup == null)
            {
                slot.canvasGroup = slot.button.GetComponent<CanvasGroup>();
                if (slot.canvasGroup == null)
                    slot.canvasGroup = slot.button.gameObject.AddComponent<CanvasGroup>();
            }

            if (slot.backgroundFrame == null)
            {
                slot.backgroundFrame = slot.button.GetComponent<FigmaImage>();
            }
            slot.FrameVisualBackup.CaptureIfNeeded(slot.backgroundFrame);
        }

        if (slot.itemText != null && !slot.HasDefaultTextColor)
        {
            slot.DefaultTextColor = slot.itemText.color;
            slot.HasDefaultTextColor = true;
        }
    }

    private void BindInventoryIfNeeded()
    {
        PlayerInventory current = PlayerInventory.Instance;
        if (_boundInventory == current) return;

        UnbindInventory();

        if (current != null)
        {
            _boundInventory = current;
            _boundInventory.OnInventoryChanged += UpdateUI;
        }
    }

    private void UnbindInventory()
    {
        if (_boundInventory != null)
        {
            _boundInventory.OnInventoryChanged -= UpdateUI;
            _boundInventory = null;
        }
    }

    private bool CanPickupItem(FieldItem item)
    {
        if (item == null || !item.isActiveAndEnabled)
            return false;

        int itemId = item.ItemId;
        int quantity = item.Quantity;
        if (itemId <= 0 || quantity <= 0)
            return false;

        PlayerInventory inventory = PlayerInventory.Instance;
        if (inventory == null)
            return false;

        return inventory.GetAddableQuantity(itemId, 1) > 0;
    }

    private void ApplySlotVisualState(PickupButtonSlot slot, bool canPickup, ItemRarity? rarity = null)
    {
        InitializeSlotVisuals(slot);

        if (slot.canvasGroup != null)
            slot.canvasGroup.alpha = canPickup ? 1f : disabledAlpha;

        if (slot.itemText != null && slot.HasDefaultTextColor)
            slot.itemText.color = canPickup ? slot.DefaultTextColor : disabledTextColor;

        ItemRarityPalette.ApplyToFigmaFrame(slot.backgroundFrame, ref slot.FrameVisualBackup, rarity);
    }

    private void PlaySlotShake(PickupButtonSlot slot)
    {
        InitializeSlotVisuals(slot);
        StopSlotShake(slot);

        if (slot == null || slot.ButtonRect == null || !gameObject.activeInHierarchy || shakeDuration <= 0f)
            return;

        slot.ShakeCoroutine = StartCoroutine(ShakeSlotRoutine(slot));
    }

    private void StopSlotShake(PickupButtonSlot slot)
    {
        if (slot == null) return;

        if (slot.ShakeCoroutine != null)
        {
            StopCoroutine(slot.ShakeCoroutine);
            slot.ShakeCoroutine = null;
        }

        if (slot.ButtonRect != null && slot.HasBasePosition)
            slot.ButtonRect.anchoredPosition = slot.BaseAnchoredPosition;
    }

    private void StopAllShakes()
    {
        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            StopSlotShake(slots[i]);
        }
    }

    private IEnumerator ShakeSlotRoutine(PickupButtonSlot slot)
    {
        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / shakeDuration);
            float damper = 1f - progress;
            float offsetX = Mathf.Sin(elapsed * shakeFrequency) * shakeMagnitude * damper;

            if (slot.ButtonRect != null && slot.HasBasePosition)
                slot.ButtonRect.anchoredPosition = slot.BaseAnchoredPosition + new Vector2(offsetX, 0f);

            yield return null;
        }

        if (slot.ButtonRect != null && slot.HasBasePosition)
            slot.ButtonRect.anchoredPosition = slot.BaseAnchoredPosition;

        slot.ShakeCoroutine = null;
    }
}
