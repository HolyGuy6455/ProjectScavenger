using System.Collections.Generic;
using Scavenger.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Unity.Netcode;

public class FieldItem : NetworkBehaviour
{
    public struct SpawnArcState : INetworkSerializable, System.IEquatable<SpawnArcState>
    {
        public bool HasArc;
        public Vector3 StartPosition;
        public Vector3 TargetPosition;
        public double LaunchServerTime;
        public float Duration;
        public float PeakHeight;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref HasArc);
            serializer.SerializeValue(ref StartPosition);
            serializer.SerializeValue(ref TargetPosition);
            serializer.SerializeValue(ref LaunchServerTime);
            serializer.SerializeValue(ref Duration);
            serializer.SerializeValue(ref PeakHeight);
        }

        public bool Equals(SpawnArcState other)
        {
            return HasArc == other.HasArc
                && StartPosition.Equals(other.StartPosition)
                && TargetPosition.Equals(other.TargetPosition)
                && LaunchServerTime.Equals(other.LaunchServerTime)
                && Duration.Equals(other.Duration)
                && PeakHeight.Equals(other.PeakHeight);
        }
    }

    [Header("Item Info")]
    public NetworkVariable<int> itemId = new NetworkVariable<int>(0);
    public NetworkVariable<int> quantity = new NetworkVariable<int>(1);
    public NetworkVariable<SpawnArcState> spawnArc = new NetworkVariable<SpawnArcState>();

    private static FieldItem _activeDraggedItem;
    private static int _lastPointerEvalFrame = -1;
    private static RaycastHit[] _raycastHits = new RaycastHit[64];
    private static readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>();

    public static bool IsAnyItemDragging =>
        _activeDraggedItem != null && _activeDraggedItem._isDragging && _activeDraggedItem.isActiveAndEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticDragState()
    {
        _activeDraggedItem = null;
        _lastPointerEvalFrame = -1;
    }

    private Plane _dragPlane;
    private Vector3 _offset;
    private Vector3 _dragStartPosition;
    private bool _isDragging = false;
    private bool _usingTouch = false;
    private int _activeTouchId = 0;
    private bool _pickupPending = false;
    private float _pickupPendingUntil = 0f;
    public bool IsPickupPending => _pickupPending && Time.unscaledTime < _pickupPendingUntil;
    
    // 짧은 탭(클릭) 판정을 위한 변수
    private float _pressTime;
    private Vector2 _pressPosition;
    private const float SHORT_CLICK_TIME = 0.25f; // 0.25초 이내
    private const float SHORT_CLICK_DIST = 10f; // 10 픽셀 이내 이동
    
    // 현재 마우스가 올라가 있는 슬롯을 기억하기 위한 변수
    private InventorySlot _currentlyHoveredSlot;
    
    private SpriteRenderer _spriteRenderer;
    private bool _isPlayingSpawnArc;
    private SpawnArcState _activeArc;
    private bool _arcUsesLocalTime;
    private float _localArcStartTime;
    private bool _hasTargetLandingPosition;
    private Vector3 _targetLandingPosition;
    private bool _deferServerArcUntilStarted;

    private void Awake()
    {
        foreach (var col in GetComponentsInChildren<Collider>(true))
        {
            col.isTrigger = true;
        }
    }

    public override void OnNetworkSpawn()
    {
        _pickupPending = false;
        _pickupPendingUntil = 0f;
        _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        UpdateSprite();
        
        // 아이템 ID/수량/스폰 아크 변경 시 클라이언트 상태 갱신
        itemId.OnValueChanged += OnItemIdChanged;
        quantity.OnValueChanged += OnQuantityChanged;
        spawnArc.OnValueChanged += OnSpawnArcChanged;

        if (!(IsServer && _deferServerArcUntilStarted))
        {
            ApplySpawnArcState(spawnArc.Value, false);
        }
    }

    public override void OnNetworkDespawn()
    {
        CancelDrag(false);
        itemId.OnValueChanged -= OnItemIdChanged;
        quantity.OnValueChanged -= OnQuantityChanged;
        spawnArc.OnValueChanged -= OnSpawnArcChanged;
        _pickupPending = false;
        _pickupPendingUntil = 0f;
        _isPlayingSpawnArc = false;
        _deferServerArcUntilStarted = false;
        _hasTargetLandingPosition = false;
        base.OnNetworkDespawn();
    }

    public override void OnNetworkObjectParentChanged(NetworkObject parentNetworkObject)
    {
        base.OnNetworkObjectParentChanged(parentNetworkObject);
        if (_isPlayingSpawnArc)
        {
            UpdateSpawnArc();
        }
    }

    private void OnDisable()
    {
        CancelDrag(false);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused && _isDragging)
        {
            CancelDrag(true);
        }
    }

    private void OnItemIdChanged(int oldValue, int newValue)
    {
        UpdateSprite();
    }

    private void OnQuantityChanged(int oldValue, int newValue)
    {
        _pickupPending = false;
        _pickupPendingUntil = 0f;
    }

    private void OnSpawnArcChanged(SpawnArcState previousValue, SpawnArcState newValue)
    {
        if (!(IsServer && _deferServerArcUntilStarted))
        {
            ApplySpawnArcState(newValue, false);
        }
    }

    public void Setup(int newId, int newQuantity)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return; // 호스트(서버)만 값을 세팅할 수 있음
        itemId.Value = newId;
        quantity.Value = newQuantity;
    }

    public void PrepareServerSpawn(int newId, int newQuantity, SpawnArcState arcState)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
        _deferServerArcUntilStarted = true;
        itemId.Value = newId;
        quantity.Value = newQuantity;
        spawnArc.Value = arcState;
        _hasTargetLandingPosition = arcState.HasArc;
        _targetLandingPosition = arcState.TargetPosition;
    }

    public void BeginServerSpawnArc()
    {
        _deferServerArcUntilStarted = false;
        ApplySpawnArcState(spawnArc.Value, false);
    }

    public void SetupOffline(int newId, int newQuantity, SpawnArcState arcState)
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) return;
        itemId.Value = newId;
        quantity.Value = newQuantity;
        UpdateSprite();
        ApplySpawnArcState(arcState, true);
    }

    private void ApplySpawnArcState(SpawnArcState state, bool useLocalTime)
    {
        if (!state.HasArc || state.Duration <= 0.001f)
        {
            _isPlayingSpawnArc = false;
            return;
        }

        _activeArc = state;
        _arcUsesLocalTime = useLocalTime;
        _hasTargetLandingPosition = true;
        _targetLandingPosition = state.TargetPosition;
        if (useLocalTime)
        {
            _localArcStartTime = Time.time;
        }

        _isPlayingSpawnArc = true;
        UpdateSpawnArc();
    }

    private void UpdateSpawnArc()
    {
        if (!_isPlayingSpawnArc) return;
        if (_isDragging && _activeDraggedItem == this)
        {
            _isPlayingSpawnArc = false;
            return;
        }

        float elapsed;
        if (_arcUsesLocalTime || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            elapsed = Time.time - _localArcStartTime;
        }
        else
        {
            elapsed = (float)(NetworkManager.Singleton.ServerTime.Time - _activeArc.LaunchServerTime);
        }

        if (elapsed < 0f) elapsed = 0f;

        float progress = elapsed / Mathf.Max(0.001f, _activeArc.Duration);
        if (progress >= 1f)
        {
            transform.position = _activeArc.TargetPosition;
            _isPlayingSpawnArc = false;
            return;
        }

        transform.position = EvaluateArcPosition(_activeArc, progress);
    }

    private static Vector3 EvaluateArcPosition(in SpawnArcState arc, float u)
    {
        const float MainHopPortion = 0.76f;
        const float MainHopHorizontalShare = 0.86f;

        if (u <= MainHopPortion)
        {
            float t = u / MainHopPortion;
            float horizT = MainHopHorizontalShare * t;
            Vector3 pos = Vector3.Lerp(arc.StartPosition, arc.TargetPosition, horizT);
            pos.y = Mathf.Lerp(arc.StartPosition.y, arc.TargetPosition.y, t) + 4f * arc.PeakHeight * t * (1f - t);
            return pos;
        }

        float bounceT = (u - MainHopPortion) / (1f - MainHopPortion);
        float bounceHorizT = Mathf.Lerp(MainHopHorizontalShare, 1f, bounceT);
        Vector3 bouncePos = Vector3.Lerp(arc.StartPosition, arc.TargetPosition, bounceHorizT);
        float bounceHeight = arc.PeakHeight * 0.18f;
        bouncePos.y = arc.TargetPosition.y + 4f * bounceHeight * bounceT * (1f - bounceT);
        return bouncePos;
    }

    private void UpdateSprite()
    {
        if (itemId.Value <= 0) return;

        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId.Value);
        if (data != null && !string.IsNullOrEmpty(data.uiResource))
        {
            Sprite loadedSprite = SpriteManager.Instance.LoadSprite(data.uiResource);
            
            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (_spriteRenderer != null && loadedSprite != null)
            {
                _spriteRenderer.sprite = loadedSprite;
            }
        }
    }

    public bool TryPickup(int targetSlotIndex = -1)
    {
        PlayerInventory inventory = PlayerInventory.Instance;
        if (inventory == null) return false;

        if (_pickupPending && Time.unscaledTime >= _pickupPendingUntil)
        {
            _pickupPending = false;
        }
        if (_pickupPending) return false;

        int currentItemId = itemId.Value;
        int currentQuantity = quantity.Value;
        if (currentItemId <= 0 || currentQuantity <= 0) return false;

        int addable = inventory.GetAddableQuantity(currentItemId, currentQuantity);
        if (addable <= 0)
        {
            Debug.Log("[FieldItem] 인벤토리가 가득 차 아이템을 주울 수 없습니다.");
            return false;
        }

        // 오프라인(비네트워크) 테스트 환경 폴백
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening || !IsSpawned)
        {
            int added = inventory.TryAddItem(currentItemId, addable, targetSlotIndex);
            if (added <= 0) return false;
            SoundManager.Play(SoundKey.ItemPickup);
            if (added >= currentQuantity)
            {
                Destroy(gameObject);
            }
            return true;
        }

        _pickupPending = true;
        _pickupPendingUntil = Time.unscaledTime + 1.0f;
        RequestPickupServerRpc(addable, targetSlotIndex);
        return true;
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestPickupServerRpc(int requestedQuantity, int targetSlotIndex, ServerRpcParams rpcParams = default)
    {
        if (requestedQuantity <= 0 || NetworkObject == null || !NetworkObject.IsSpawned) return;
        if (itemId.Value <= 0 || quantity.Value <= 0) return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (NetworkManager.Singleton == null
            || !NetworkManager.Singleton.ConnectedClients.TryGetValue(senderClientId, out var senderClient)
            || senderClient.PlayerObject == null)
        {
            return;
        }

        PlayerInventory playerInventory = senderClient.PlayerObject.GetComponent<PlayerInventory>();
        if (playerInventory == null) return;

        int grantedItemId = itemId.Value;
        int grantedAmount = Mathf.Min(requestedQuantity, quantity.Value);
        int remaining = quantity.Value - grantedAmount;
        quantity.Value = remaining;

        var targetRpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { senderClientId } }
        };
        playerInventory.GrantPickupClientRpc(grantedItemId, grantedAmount, targetSlotIndex, targetRpcParams);

        if (remaining <= 0)
        {
            NetworkObject.Despawn(true);
        }
    }

    private void Update()
    {
        UpdateSpawnArc();

        Camera mainCam = Camera.main;
        if (mainCam == null) return;

        // 인벤토리가 켜져 있을 때만 필드 아이템과 상호작용(드래그) 할 수 있게 합니다.
        if (InventoryOrSkillPanelToggleManager.Instance != null && !InventoryOrSkillPanelToggleManager.Instance.IsInventoryActive)
        {
            if (_isDragging)
            {
                CancelDrag(true);
            }
            return;
        }

        if (_activeDraggedItem != null && !_activeDraggedItem.isActiveAndEnabled)
        {
            _activeDraggedItem = null;
        }

        if (_activeDraggedItem != null)
        {
            if (_activeDraggedItem == this)
            {
                UpdateActiveDrag(mainCam);
            }
            return;
        }

        // 모든 FieldItem이 각자 Raycast하지 않고 프레임당 1회만 최적의 단일 아이템을 선택합니다.
        if (_lastPointerEvalFrame == Time.frameCount) return;
        _lastPointerEvalFrame = Time.frameCount;

        TryBeginPointerDrag(mainCam);
    }

    private static void TryBeginPointerDrag(Camera mainCam)
    {
        if (InventorySlot.IsAnySlotDragging) return;

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (!touch.press.wasPressedThisFrame) continue;

                Vector2 touchPos = touch.position.ReadValue();
                if (IsPointerOverInteractiveUI(touchPos)) continue;

                FieldItem best = SelectBestFieldItem(mainCam, touchPos);
                if (best != null)
                {
                    best.BeginDrag(mainCam, touchPos, true, touch.touchId.ReadValue());
                    return;
                }
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            Vector2 mousePos = mouse.position.ReadValue();
            if (IsPointerOverInteractiveUI(mousePos)) return;

            FieldItem best = SelectBestFieldItem(mainCam, mousePos);
            if (best != null)
            {
                best.BeginDrag(mainCam, mousePos, false, 0);
            }
        }
    }

    private static FieldItem SelectBestFieldItem(Camera mainCam, Vector2 screenPos)
    {
        Ray ray = mainCam.ScreenPointToRay(screenPos);
        int hitCount = RaycastAllHits(ray);

        FieldItem bestItem = null;
        float bestScreenDistSq = float.MaxValue;
        float bestRayDist = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _raycastHits[i];
            FieldItem candidate = hit.collider != null ? hit.collider.GetComponentInParent<FieldItem>() : null;
            if (candidate == null || !candidate.isActiveAndEnabled || candidate.IsPickupPending) continue;

            Vector3 projected = mainCam.WorldToScreenPoint(candidate.transform.position);
            if (projected.z <= 0f) continue;

            float dx = projected.x - screenPos.x;
            float dy = projected.y - screenPos.y;
            float screenDistSq = dx * dx + dy * dy;
            float rayDist = hit.distance;

            if (candidate == bestItem)
            {
                if (rayDist < bestRayDist) bestRayDist = rayDist;
                continue;
            }

            bool isBetter = bestItem == null
                || screenDistSq < bestScreenDistSq - 1f
                || (Mathf.Abs(screenDistSq - bestScreenDistSq) <= 1f && (rayDist < bestRayDist - 0.001f
                    || (Mathf.Abs(rayDist - bestRayDist) <= 0.001f && candidate.GetInstanceID() < bestItem.GetInstanceID())));

            if (isBetter)
            {
                bestItem = candidate;
                bestScreenDistSq = screenDistSq;
                bestRayDist = rayDist;
            }
        }

        return bestItem;
    }

    private static int RaycastAllHits(Ray ray)
    {
        while (true)
        {
            int hitCount = Physics.RaycastNonAlloc(
                ray,
                _raycastHits,
                float.PositiveInfinity,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Collide);
            if (hitCount < _raycastHits.Length || _raycastHits.Length >= 512)
            {
                return hitCount;
            }
            _raycastHits = new RaycastHit[_raycastHits.Length * 2];
        }
    }

    private static bool IsPointerOverInteractiveUI(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;

        PointerEventData pointerData = new PointerEventData(EventSystem.current)
        {
            position = screenPos
        };

        _uiRaycastResults.Clear();
        EventSystem.current.RaycastAll(pointerData, _uiRaycastResults);

        bool blocked = false;
        for (int i = 0; i < _uiRaycastResults.Count; i++)
        {
            GameObject go = _uiRaycastResults[i].gameObject;
            if (go == null) continue;
            if (go.GetComponentInParent<VirtualJoystick>() != null) continue;

            if (go.GetComponentInParent<InventorySlot>() != null || go.GetComponentInParent<Selectable>() != null)
            {
                blocked = true;
                break;
            }
        }

        _uiRaycastResults.Clear();
        return blocked;
    }

    private void BeginDrag(Camera mainCam, Vector2 screenPos, bool usingTouch, int touchId)
    {
        _isPlayingSpawnArc = false;
        _activeDraggedItem = this;
        _isDragging = true;
        _usingTouch = usingTouch;
        _activeTouchId = touchId;
        _dragStartPosition = _hasTargetLandingPosition ? _targetLandingPosition : transform.position;
        _pressTime = Time.time;
        _pressPosition = screenPos;
        _dragPlane = new Plane(Vector3.up, new Vector3(0f, _dragStartPosition.y, 0f));

        Ray ray = mainCam.ScreenPointToRay(screenPos);
        if (_dragPlane.Raycast(ray, out float distance))
        {
            Vector3 hitPoint = ray.GetPoint(distance);
            _offset = transform.position - hitPoint;
        }
        else
        {
            _offset = Vector3.zero;
        }
    }

    private void UpdateActiveDrag(Camera mainCam)
    {
        if (_usingTouch)
        {
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null)
            {
                CancelDrag(true);
                return;
            }

            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (touch.touchId.ReadValue() != _activeTouchId) continue;

                Vector2 touchPos = touch.position.ReadValue();
                var phase = touch.phase.ReadValue();
                if (phase == UnityEngine.InputSystem.TouchPhase.Canceled)
                {
                    CancelDrag(true);
                    return;
                }
                if (touch.press.wasReleasedThisFrame || phase == UnityEngine.InputSystem.TouchPhase.Ended)
                {
                    CompleteDrag(mainCam, touchPos);
                    return;
                }
                if (touch.press.isPressed
                    || phase == UnityEngine.InputSystem.TouchPhase.Began
                    || phase == UnityEngine.InputSystem.TouchPhase.Moved
                    || phase == UnityEngine.InputSystem.TouchPhase.Stationary)
                {
                    MoveDraggedPosition(mainCam, touchPos);
                    UpdateHoverEffect(touchPos);
                    return;
                }

                CancelDrag(true);
                return;
            }

            CancelDrag(true);
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            CancelDrag(true);
            return;
        }

        Vector2 mousePos = mouse.position.ReadValue();
        if (mouse.leftButton.wasReleasedThisFrame)
        {
            CompleteDrag(mainCam, mousePos);
        }
        else if (mouse.leftButton.isPressed)
        {
            MoveDraggedPosition(mainCam, mousePos);
            UpdateHoverEffect(mousePos);
        }
        else
        {
            CancelDrag(true);
        }
    }

    private void MoveDraggedPosition(Camera mainCam, Vector2 screenPos)
    {
        Ray ray = mainCam.ScreenPointToRay(screenPos);
        if (_dragPlane.Raycast(ray, out float distance))
        {
            Vector3 hitPoint = ray.GetPoint(distance);
            transform.position = hitPoint + _offset;
        }
    }

    private void CompleteDrag(Camera mainCam, Vector2 screenPos)
    {
        float pressElapsed = Time.time - _pressTime;
        Vector2 pressOrigin = _pressPosition;
        CancelDrag(true);

        // 짧은 클릭(탭)인지 검사합니다.
        bool isShortClick = pressElapsed <= SHORT_CLICK_TIME &&
                            Vector2.Distance(screenPos, pressOrigin) <= SHORT_CLICK_DIST;

        if (isShortClick)
        {
            TryPickup(-1); // 자동 인벤토리 습득
            return;
        }

        // 마우스를 놓은 위치에 UI 요소(InventorySlot)가 있는지 확인합니다.
        if (EventSystem.current != null)
        {
            PointerEventData pointerData = new PointerEventData(EventSystem.current)
            {
                position = screenPos
            };

            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(pointerData, _uiRaycastResults);

            for (int i = 0; i < _uiRaycastResults.Count; i++)
            {
                InventorySlot slot = _uiRaycastResults[i].gameObject.GetComponentInParent<InventorySlot>();
                if (slot != null)
                {
                    // 인벤토리 특정 슬롯 위에 드롭되었으므로 획득 처리
                    TryPickup(slot.SlotIndex);
                    break;
                }
            }

            _uiRaycastResults.Clear();
        }
    }

    private void CancelDrag(bool restorePosition)
    {
        bool wasDragging = _isDragging;
        _isDragging = false;
        _usingTouch = false;
        _activeTouchId = 0;

        if (wasDragging && restorePosition)
        {
            transform.position = _dragStartPosition;
        }

        if (_currentlyHoveredSlot != null)
        {
            _currentlyHoveredSlot.SetHighlight(false);
            _currentlyHoveredSlot = null;
        }

        if (_activeDraggedItem == this)
        {
            _activeDraggedItem = null;
        }
    }

    private void UpdateHoverEffect(Vector2 screenPos)
    {
        if (EventSystem.current == null) return;

        PointerEventData pointerData = new PointerEventData(EventSystem.current)
        {
            position = screenPos
        };

        _uiRaycastResults.Clear();
        EventSystem.current.RaycastAll(pointerData, _uiRaycastResults);

        InventorySlot hoveredSlot = null;
        for (int i = 0; i < _uiRaycastResults.Count; i++)
        {
            hoveredSlot = _uiRaycastResults[i].gameObject.GetComponentInParent<InventorySlot>();
            if (hoveredSlot != null) break;
        }

        _uiRaycastResults.Clear();

        // 이전 슬롯과 다르다면, 이전 슬롯 하이라이트 끄고 새 슬롯 하이라이트 켜기
        if (_currentlyHoveredSlot != hoveredSlot)
        {
            if (_currentlyHoveredSlot != null)
            {
                _currentlyHoveredSlot.SetHighlight(false);
            }

            _currentlyHoveredSlot = hoveredSlot;

            if (_currentlyHoveredSlot != null)
            {
                _currentlyHoveredSlot.SetHighlight(true);
            }
        }
    }
}
