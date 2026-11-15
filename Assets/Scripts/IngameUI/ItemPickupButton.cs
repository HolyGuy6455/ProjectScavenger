using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

public class ItemPickupButton : MonoBehaviour
{
    [Serializable]
    public class PickupButtonSlot
    {
        public Button button;
        public Image itemIcon;
        public TextMeshProUGUI itemText;
        public CanvasGroup canvasGroup;

        [NonSerialized] public FieldItem TargetItem;
        [NonSerialized] public RectTransform ButtonRect;
        [NonSerialized] public Vector2 BaseAnchoredPosition;
        [NonSerialized] public bool HasBasePosition;
        [NonSerialized] public Color DefaultTextColor = Color.white;
        [NonSerialized] public bool HasDefaultTextColor;
        [NonSerialized] public Coroutine ShakeCoroutine;
    }

    private struct ItemCandidate
    {
        public FieldItem Item;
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

    private static readonly Comparison<ItemCandidate> CandidateComparison = CompareCandidates;

    private Collider[] _overlapBuffer = new Collider[64];
    private readonly List<ItemCandidate> _candidates = new List<ItemCandidate>(16);
    private readonly List<FieldItem> _nearbyItems = new List<FieldItem>(8);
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
        if (slots == null || slots.Length == 0 || slots[0] == null || slots[0].TargetItem == null) return;
        if (slots[0].button == null || !slots[0].button.gameObject.activeInHierarchy) return;

        OnSlotClicked(0);
    }

    private void FindClosestItems()
    {
        _nearbyItems.Clear();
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

            // 스폰되어 있고 줍기 요청 대기 중이 아닌 아이템만 후보에 포함
            if (item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned || item.IsPickupPending)
                continue;

            if (ContainsCandidate(item))
                continue;

            float dist = Vector3.Distance(playerPos, item.transform.position);
            if (dist > detectionRadius)
                continue;

            int prevSlotIndex = GetCurrentSlotIndex(item);
            float bonus = prevSlotIndex >= 0
                ? reorderHysteresis * (slots.Length - prevSlotIndex) / slots.Length
                : 0f;

            _candidates.Add(new ItemCandidate
            {
                Item = item,
                SortScore = dist - bonus,
                TieBreakId = item.NetworkObject.NetworkObjectId
            });
        }

        _candidates.Sort(CandidateComparison);

        int limit = Mathf.Min(_candidates.Count, slots.Length);
        for (int i = 0; i < limit; i++)
        {
            _nearbyItems.Add(_candidates[i].Item);
        }
    }

    private static int CompareCandidates(ItemCandidate a, ItemCandidate b)
    {
        int cmp = a.SortScore.CompareTo(b.SortScore);
        if (cmp != 0) return cmp;
        return a.TieBreakId.CompareTo(b.TieBreakId);
    }

    private bool ContainsCandidate(FieldItem item)
    {
        for (int i = 0; i < _candidates.Count; i++)
        {
            if (_candidates[i].Item == item)
                return true;
        }
        return false;
    }

    private int GetCurrentSlotIndex(FieldItem item)
    {
        if (slots == null) return -1;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null && slots[i].TargetItem == item)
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
        for (int i = _nearbyItems.Count - 1; i >= 0; i--)
        {
            FieldItem item = _nearbyItems[i];
            if (item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned || item.IsPickupPending)
            {
                _nearbyItems.RemoveAt(i);
            }
        }

        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            PickupButtonSlot slot = slots[i];
            if (slot == null) continue;

            FieldItem target = i < _nearbyItems.Count ? _nearbyItems[i] : null;
            if (slot.TargetItem != target)
            {
                StopSlotShake(slot);
                slot.TargetItem = target;
            }

            UpdateSlotUI(slot);
        }
    }

    private void UpdateSlotUI(PickupButtonSlot slot)
    {
        if (slot == null || slot.button == null) return;

        FieldItem target = slot.TargetItem;
        if (target != null && target.NetworkObject != null && target.NetworkObject.IsSpawned && !target.IsPickupPending)
        {
            if (!slot.button.gameObject.activeSelf)
                slot.button.gameObject.SetActive(true);

            if (DataManager.Instance != null)
            {
                ItemData data = DataManager.Instance.GetData<ItemData>("Item", target.itemId.Value);
                if (data != null)
                {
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

            bool canPickup = CanPickupItem(target);
            ApplySlotVisualState(slot, canPickup);
            if (canPickup)
            {
                StopSlotShake(slot);
            }
        }
        else
        {
            slot.TargetItem = null;
            StopSlotShake(slot);
            if (slot.button.gameObject.activeSelf)
                slot.button.gameObject.SetActive(false);
        }
    }

    private void OnSlotClicked(int slotIndex)
    {
        if (slots == null || slotIndex < 0 || slotIndex >= slots.Length) return;

        PickupButtonSlot slot = slots[slotIndex];
        if (slot == null) return;

        FieldItem target = slot.TargetItem;
        if (target == null || target.NetworkObject == null || !target.NetworkObject.IsSpawned || target.IsPickupPending)
        {
            FindClosestItems();
            UpdateUI();
            return;
        }

        if (!CanPickupItem(target))
        {
            UpdateSlotUI(slot);
            PlaySlotShake(slot);
            return;
        }

        if (target.TryPickup())
        {
            // 줍기가 진행된 경우 즉시 목록을 다시 정리해 아래 버튼으로 빈자리를 채움
            StopSlotShake(slot);
            FindClosestItems();
            UpdateUI();
        }
        else if (!CanPickupItem(target))
        {
            UpdateSlotUI(slot);
            PlaySlotShake(slot);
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
        if (item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned)
            return false;

        int itemId = item.itemId.Value;
        int quantity = item.quantity.Value;
        if (itemId <= 0 || quantity <= 0)
            return false;

        PlayerInventory inventory = PlayerInventory.Instance;
        if (inventory == null)
            return false;

        return inventory.GetAddableQuantity(itemId, 1) > 0;
    }

    private void ApplySlotVisualState(PickupButtonSlot slot, bool canPickup)
    {
        InitializeSlotVisuals(slot);

        if (slot.canvasGroup != null)
            slot.canvasGroup.alpha = canPickup ? 1f : disabledAlpha;

        if (slot.itemText != null && slot.HasDefaultTextColor)
            slot.itemText.color = canPickup ? slot.DefaultTextColor : disabledTextColor;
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
