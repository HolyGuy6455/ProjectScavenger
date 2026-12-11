using System;
using System.Collections.Generic;
using Scavenger.Environment;
using Scavenger.Network;
using Unity.Netcode;
using UnityEngine;

public struct PersonalLootSpawnEntry : INetworkSerializable, IEquatable<PersonalLootSpawnEntry>
{
    public int ItemId;
    public int Quantity;
    public Vector3 Position;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ItemId);
        serializer.SerializeValue(ref Quantity);
        serializer.SerializeValue(ref Position);
    }

    public bool Equals(PersonalLootSpawnEntry other)
    {
        return ItemId == other.ItemId && Quantity == other.Quantity && Position.Equals(other.Position);
    }
}

public class ItemInstanceManager : NetworkBehaviour
{
    public static ItemInstanceManager Instance { get; private set; }

    /// <summary>
    /// 서버가 특정 클라이언트에게 개인 루팅 아이템을 지급했을 때 호출됩니다. (clientId, itemId, quantity)
    /// 클라이언트가 로컬에서 아이템을 버리는 동작에는 호출되지 않습니다.
    /// </summary>
    public static event Action<ulong, int, int> OnServerPersonalLootGranted;

    private const int MaxBurstPrefabsPerCall = 32;
    private const int MaxInitialLootEntriesPerRpc = 48;
    private const float GroundClearanceY = 0.35f;
    private const float WallMargin = 0.25f;

    private static readonly RaycastHit[] _envRaycastHits = new RaycastHit[32];

    private Transform _itemContainerTransform;
    private readonly HashSet<ulong> _initialMapLootSentClients = new HashSet<ulong>();
    private readonly HashSet<ulong> _pendingInitialMapLootClients = new HashSet<ulong>();
    private readonly List<int> _serverRolledItemIds = new List<int>(8);
    private readonly List<PersonalLootSpawnEntry> _serverRolledMapEntries = new List<PersonalLootSpawnEntry>(64);
    private readonly List<ulong> _pendingFlushBuffer = new List<ulong>(8);
    private int _lastRequestedStageSceneHandle = -1;
    private int _pendingOfflineMapLootSceneHandle = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        _initialMapLootSentClients.Clear();
        _pendingInitialMapLootClients.Clear();
        _lastRequestedStageSceneHandle = -1;
        _pendingOfflineMapLootSceneHandle = -1;

        if (IsServer)
        {
            SessionLootLedger.EnsureInitialized();
        }

        if (IsClient && ItemSpawnArea.ActiveAreas.Count > 0)
        {
            RequestInitialMapLootForScene(ItemSpawnArea.ActiveAreas[0].gameObject.scene.handle);
        }
    }

    public override void OnNetworkDespawn()
    {
        _initialMapLootSentClients.Clear();
        _pendingInitialMapLootClients.Clear();
        _lastRequestedStageSceneHandle = -1;
        _pendingOfflineMapLootSceneHandle = -1;
        if (IsServer)
        {
            SessionLootLedger.Reset();
        }
        base.OnNetworkDespawn();
    }

    private void Update()
    {
        if (_pendingOfflineMapLootSceneHandle != -1
            && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            && IsServerInitialMapLootReady())
        {
            SpawnOfflineInitialMapLoot(_pendingOfflineMapLootSceneHandle);
        }

        if (!IsServer || _pendingInitialMapLootClients.Count == 0) return;
        if (!IsServerInitialMapLootReady()) return;

        _pendingFlushBuffer.Clear();
        foreach (ulong clientId in _pendingInitialMapLootClients)
        {
            _pendingFlushBuffer.Add(clientId);
        }
        _pendingInitialMapLootClients.Clear();

        for (int i = 0; i < _pendingFlushBuffer.Count; i++)
        {
            DispatchInitialMapLootToClient(_pendingFlushBuffer[i]);
        }
    }

    [Header("Common Field Item Prefab")]
    public GameObject fieldItemPrefab;

    /// <summary>
    /// 지정한 개수(count)만큼 아이템 인스턴스를 생성하여 반환합니다.
    /// 생성된 인스턴스들의 수량(Quantity) 설정은 호출부에서 직접 제어합니다.
    /// </summary>
    public List<InventoryItem> CreateItemInstances(int itemId, int count)
    {
        List<InventoryItem> result = new List<InventoryItem>();
        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        
        if (data == null)
        {
            Debug.LogWarning($"[ItemInstanceManager] Item '{itemId}' not found.");
            return result;
        }

        for (int i = 0; i < count; i++)
        {
            result.Add(new InventoryItem(data, 0));
        }

        return result;
    }

    /// <summary>
    /// 총 수량(totalQuantity)을 넣으면 최대 중첩 개수(maxQuantity)를 고려해 
    /// 자동으로 분할된 아이템 인스턴스 리스트를 생성하여 반환합니다.
    /// </summary>
    public List<InventoryItem> CreateItemInstancesByTotalQuantity(int itemId, int totalQuantity)
    {
        List<InventoryItem> result = new List<InventoryItem>();
        ItemData data = DataManager.Instance.GetData<ItemData>("Item", itemId);
        
        if (data == null)
        {
            Debug.LogWarning($"[ItemInstanceManager] Item '{itemId}' not found.");
            return result;
        }

        int remaining = totalQuantity;
        while (remaining > 0)
        {
            int safeMaxQuantity = data.maxQuantity > 0 ? data.maxQuantity : 1;
            int quantityToCreate = Mathf.Min(remaining, safeMaxQuantity);
            
            result.Add(new InventoryItem(data, quantityToCreate));
            remaining -= quantityToCreate;
        }

        return result;
    }

    /// <summary>
    /// 화면 레이(마우스/터치 드롭)에 대응하는 월드 바닥 지점을 계산합니다.
    /// </summary>
    public static bool TryResolveWorldDropPoint(Ray screenRay, Vector3 fallbackPlanePoint, out Vector3 dropPoint)
    {
        RaycastHit[] hits = Physics.RaycastAll(
            screenRay,
            100f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        bool foundSurface = false;
        float nearestDist = float.MaxValue;
        Vector3 bestPoint = default;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (!IsEnvironmentCollider(hit.collider) || hit.normal.y < 0.4f) continue;
            if (hit.collider.GetComponentInParent<ObscurableCeiling>() != null) continue;

            if (hit.distance < nearestDist)
            {
                nearestDist = hit.distance;
                bestPoint = hit.point;
                foundSurface = true;
            }
        }

        if (foundSurface)
        {
            dropPoint = bestPoint;
            return true;
        }

        Plane fallbackPlane = new Plane(Vector3.up, new Vector3(0f, fallbackPlanePoint.y, 0f));
        if (fallbackPlane.Raycast(screenRay, out float planeDistance))
        {
            Vector3 point = screenRay.GetPoint(planeDistance);
            if (TryFindGroundY(point, out float groundY))
            {
                point.y = groundY;
            }

            dropPoint = point;
            return true;
        }

        dropPoint = default;
        return false;
    }

    private static bool IsEnvironmentCollider(Collider col)
    {
        if (col == null || col.isTrigger) return false;
        if (col.GetComponentInParent<Health>() != null || col.GetComponentInParent<PlayerController>() != null) return false;
        if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic) return false;
        return true;
    }

    private static bool TryFindGroundY(Vector3 probePosition, out float groundY)
    {
        Vector3 origin = new Vector3(probePosition.x, probePosition.y + 1.5f, probePosition.z);
        int hitCount = Physics.RaycastNonAlloc(
            origin,
            Vector3.down,
            _envRaycastHits,
            6f,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestY = float.MinValue;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _envRaycastHits[i];
            if (!IsEnvironmentCollider(hit.collider) || hit.normal.y < 0.5f) continue;
            if (hit.collider.GetComponentInParent<ObscurableCeiling>() != null) continue;
            if (hit.point.y > probePosition.y + 0.65f) continue;

            if (hit.point.y > bestY)
            {
                bestY = hit.point.y;
                found = true;
            }
        }

        groundY = found ? bestY : 0f;
        return found;
    }

    /// <summary>
    /// 맵(월드) 상에 로컬 FieldItem 프리팹을 포물선 연출과 함께 생성합니다.
    /// </summary>
    public GameObject SpawnFieldItem(int itemId, int quantity, Vector3 position, Vector3 throwVelocity = default, ulong parentNetworkId = 0)
    {
        if (quantity <= 0) return null;

        if (fieldItemPrefab == null)
        {
            Debug.LogWarning("[ItemInstanceManager] 공용 fieldItemPrefab이 할당되지 않았습니다.");
            return null;
        }

        return SpawnLocalFieldItemInternal(itemId, quantity, position, throwVelocity);
    }

    /// <summary>
    /// 지정 위치 바닥에 포물선 없이 로컬 FieldItem을 즉시 배치합니다.
    /// </summary>
    public GameObject SpawnLocalFieldItemAtPoint(int itemId, int quantity, Vector3 position)
    {
        if (itemId <= 0 || quantity <= 0) return null;

        if (fieldItemPrefab == null)
        {
            Debug.LogWarning("[ItemInstanceManager] 공용 fieldItemPrefab이 할당되지 않았습니다.");
            return null;
        }

        Vector3 spawnPos = TryFindGroundY(position, out float groundY)
            ? new Vector3(position.x, groundY + GroundClearanceY, position.z)
            : position;

        GameObject spawned = Instantiate(fieldItemPrefab, spawnPos, Quaternion.identity);
        AttachLocalFieldItemParent(spawned.transform);

        FieldItem fieldItem = spawned.GetComponent<FieldItem>();
        if (fieldItem != null)
        {
            fieldItem.Initialize(itemId, quantity);
        }
        else
        {
            Debug.LogWarning($"[ItemInstanceManager] 스폰된 프리팹 '{fieldItemPrefab.name}'에 FieldItem 컴포넌트가 없습니다.");
        }

        return spawned;
    }

    /// <summary>
    /// 서버에서 적/오브젝트 사망 루트 테이블을 각 클라이언트별로 독립 추첨해 개별 전송합니다.
    /// </summary>
    public void ServerDistributeDeathLoot(int lootTableId, Vector3 originPosition)
    {
        if (lootTableId <= 0) return;

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            LootResolver.RollLootTable(lootTableId, _serverRolledItemIds);
            SpawnLocalDeathLootBurst(_serverRolledItemIds, originPosition);
            return;
        }

        if (!IsServer) return;

        IReadOnlyList<ulong> clientIds = NetworkManager.Singleton.ConnectedClientsIds;
        for (int c = 0; c < clientIds.Count; c++)
        {
            ulong clientId = clientIds[c];
            if (!IsClient && clientId == NetworkManager.ServerClientId) continue;

            LootResolver.RollLootTable(lootTableId, _serverRolledItemIds);
            if (_serverRolledItemIds.Count == 0) continue;

            for (int i = 0; i < _serverRolledItemIds.Count; i++)
            {
                OnServerPersonalLootGranted?.Invoke(clientId, _serverRolledItemIds[i], 1);
            }

            var rpcParams = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
            };
            SpawnPersonalDeathLootClientRpc(_serverRolledItemIds.ToArray(), originPosition, rpcParams);
        }
    }

    [ClientRpc]
    private void SpawnPersonalDeathLootClientRpc(int[] itemIds, Vector3 originPosition, ClientRpcParams rpcParams = default)
    {
        SpawnLocalDeathLootBurst(itemIds, originPosition);
    }

    private void SpawnLocalDeathLootBurst(IReadOnlyList<int> itemIds, Vector3 originPosition)
    {
        if (itemIds == null || itemIds.Count == 0) return;

        float baseAngleDeg = UnityEngine.Random.Range(0f, 360f);
        float angleStepDeg = 360f / itemIds.Count;

        for (int i = 0; i < itemIds.Count; i++)
        {
            float jitter = itemIds.Count > 1 ? UnityEngine.Random.Range(-angleStepDeg * 0.35f, angleStepDeg * 0.35f) : 0f;
            float rad = (baseAngleDeg + i * angleStepDeg + jitter) * Mathf.Deg2Rad;
            float horizontalSpeed = UnityEngine.Random.Range(2f, 4.5f);
            Vector3 force = new Vector3(Mathf.Cos(rad) * horizontalSpeed, 2f, Mathf.Sin(rad) * horizontalSpeed);
            SpawnFieldItem(itemIds[i], 1, originPosition, force);
        }
    }

    /// <summary>
    /// 클라이언트가 스테이지 씬의 초기 맵 배치 아이템을 서버에 1회 요청합니다.
    /// </summary>
    public void RequestInitialMapLootForScene(int sceneHandle)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            if (_lastRequestedStageSceneHandle == sceneHandle) return;
            if (!IsServerInitialMapLootReady())
            {
                _pendingOfflineMapLootSceneHandle = sceneHandle;
                return;
            }

            SpawnOfflineInitialMapLoot(sceneHandle);
            return;
        }

        if (!IsSpawned || !IsClient) return;
        if (_lastRequestedStageSceneHandle == sceneHandle) return;
        _lastRequestedStageSceneHandle = sceneHandle;

        RequestInitialMapLootServerRpc();
    }

    private void SpawnOfflineInitialMapLoot(int sceneHandle)
    {
        if (_lastRequestedStageSceneHandle == sceneHandle) return;
        _lastRequestedStageSceneHandle = sceneHandle;
        _pendingOfflineMapLootSceneHandle = -1;

        _serverRolledMapEntries.Clear();
        IReadOnlyList<ItemSpawnArea> areas = ItemSpawnArea.ActiveAreas;
        for (int i = 0; i < areas.Count; i++)
        {
            if (areas[i] != null)
            {
                areas[i].RollSpawnsForClient(_serverRolledMapEntries);
            }
        }

        for (int i = 0; i < _serverRolledMapEntries.Count; i++)
        {
            PersonalLootSpawnEntry entry = _serverRolledMapEntries[i];
            SpawnLocalFieldItemAtPoint(entry.ItemId, entry.Quantity, entry.Position);
        }
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestInitialMapLootServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsServer) return;

        ulong clientId = rpcParams.Receive.SenderClientId;
        if (_initialMapLootSentClients.Contains(clientId)) return;

        if (!IsServerInitialMapLootReady())
        {
            _pendingInitialMapLootClients.Add(clientId);
            return;
        }

        DispatchInitialMapLootToClient(clientId);
    }

    private bool IsServerInitialMapLootReady()
    {
        return DataManager.Instance != null
            && DataManager.Instance.IsDataLoaded
            && ItemSpawnArea.ActiveAreas.Count > 0;
    }

    private void DispatchInitialMapLootToClient(ulong clientId)
    {
        if (!IsServer || !_initialMapLootSentClients.Add(clientId)) return;

        _serverRolledMapEntries.Clear();
        IReadOnlyList<ItemSpawnArea> areas = ItemSpawnArea.ActiveAreas;
        for (int i = 0; i < areas.Count; i++)
        {
            if (areas[i] != null)
            {
                areas[i].RollSpawnsForClient(_serverRolledMapEntries);
            }
        }

        if (_serverRolledMapEntries.Count == 0) return;

        for (int i = 0; i < _serverRolledMapEntries.Count; i++)
        {
            PersonalLootSpawnEntry entry = _serverRolledMapEntries[i];
            OnServerPersonalLootGranted?.Invoke(clientId, entry.ItemId, entry.Quantity);
        }

        var rpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
        };

        int total = _serverRolledMapEntries.Count;
        for (int offset = 0; offset < total; offset += MaxInitialLootEntriesPerRpc)
        {
            int count = Mathf.Min(MaxInitialLootEntriesPerRpc, total - offset);
            var chunk = new PersonalLootSpawnEntry[count];
            _serverRolledMapEntries.CopyTo(offset, chunk, 0, count);
            SpawnPersonalMapLootClientRpc(chunk, rpcParams);
        }
    }

    [ClientRpc]
    private void SpawnPersonalMapLootClientRpc(PersonalLootSpawnEntry[] entries, ClientRpcParams rpcParams = default)
    {
        if (entries == null) return;

        for (int i = 0; i < entries.Length; i++)
        {
            SpawnLocalFieldItemAtPoint(entries[i].ItemId, entries[i].Quantity, entries[i].Position);
        }
    }

    private GameObject SpawnLocalFieldItemInternal(int itemId, int quantity, Vector3 position, Vector3 throwVelocity)
    {
        ItemData data = DataManager.Instance != null ? DataManager.Instance.GetData<ItemData>("Item", itemId) : null;
        int spawnCount = (data != null && data.QuantityShowType == QuantityShowType.Fraction)
            ? 1
            : Mathf.Clamp(quantity, 1, MaxBurstPrefabsPerCall);

        bool hasBaseGround = TryFindGroundY(position, out float baseGroundY);
        float wallProbeY = (hasBaseGround ? baseGroundY : position.y) + 0.45f;

        float baseAngleDeg = UnityEngine.Random.Range(0f, 360f);
        float angleStepDeg = 360f / spawnCount;

        bool hasExplicitHorizontalDir = false;
        Vector3 explicitHorizDir = Vector3.zero;
        if (spawnCount == 1 && throwVelocity != default)
        {
            Vector3 flatVel = new Vector3(throwVelocity.x, 0f, throwVelocity.z);
            if (flatVel.sqrMagnitude > 0.001f)
            {
                hasExplicitHorizontalDir = true;
                explicitHorizDir = flatVel.normalized;
            }
        }

        int baseQty = quantity / spawnCount;
        int remainder = quantity % spawnCount;
        GameObject firstSpawned = null;

        for (int i = 0; i < spawnCount; i++)
        {
            int unitQuantity = (spawnCount == 1) ? quantity : (baseQty + (i < remainder ? 1 : 0));

            Vector3 horizDir;
            if (hasExplicitHorizontalDir)
            {
                horizDir = explicitHorizDir;
            }
            else
            {
                float jitter = spawnCount > 1 ? UnityEngine.Random.Range(-angleStepDeg * 0.38f, angleStepDeg * 0.38f) : 0f;
                float rad = (baseAngleDeg + i * angleStepDeg + jitter) * Mathf.Deg2Rad;
                horizDir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            }

            float desiredDist;
            if (spawnCount > 1)
            {
                float maxRadius = Mathf.Min(1.65f, 0.85f + spawnCount * 0.07f);
                desiredDist = UnityEngine.Random.Range(0.45f, maxRadius);
            }
            else if (throwVelocity != default)
            {
                float flatSpeed = new Vector2(throwVelocity.x, throwVelocity.z).magnitude;
                desiredDist = Mathf.Clamp(0.45f + flatSpeed * 0.16f, 0.45f, 1.25f);
            }
            else
            {
                desiredDist = UnityEngine.Random.Range(0.45f, 0.95f);
            }

            desiredDist = ClampScatterDistanceAgainstWalls(position, wallProbeY, horizDir, desiredDist);

            Vector3 landingXZ = new Vector3(position.x, 0f, position.z) + horizDir * desiredDist;
            Vector3 targetPos;
            Vector3 startPos;

            if (hasBaseGround)
            {
                float probeY = baseGroundY + 0.5f;
                float landingGroundY = TryFindGroundY(new Vector3(landingXZ.x, probeY, landingXZ.z), out float foundLandingY)
                    ? foundLandingY
                    : baseGroundY;
                targetPos = new Vector3(landingXZ.x, landingGroundY + GroundClearanceY, landingXZ.z);
                float startY = Mathf.Clamp(position.y, baseGroundY + GroundClearanceY + 0.12f, baseGroundY + 0.85f);
                startPos = new Vector3(position.x, startY, position.z);
            }
            else
            {
                targetPos = new Vector3(landingXZ.x, position.y, landingXZ.z);
                startPos = position;
            }

            FieldItem.SpawnArcState arcState = new FieldItem.SpawnArcState
            {
                HasArc = true,
                StartPosition = startPos,
                TargetPosition = targetPos,
                Duration = spawnCount > 1 ? UnityEngine.Random.Range(0.45f, 0.58f) : UnityEngine.Random.Range(0.44f, 0.54f),
                PeakHeight = spawnCount > 1 ? UnityEngine.Random.Range(0.85f, 1.35f) : UnityEngine.Random.Range(0.75f, 1.15f)
            };

            GameObject spawned = Instantiate(fieldItemPrefab, targetPos, Quaternion.identity);
            if (firstSpawned == null) firstSpawned = spawned;
            AttachLocalFieldItemParent(spawned.transform);

            FieldItem fieldItem = spawned.GetComponent<FieldItem>();
            if (fieldItem != null)
            {
                fieldItem.Initialize(itemId, unitQuantity, arcState);
            }
            else
            {
                Debug.LogWarning($"[ItemInstanceManager] 스폰된 프리팹 '{fieldItemPrefab.name}'에 FieldItem 컴포넌트가 없습니다.");
            }
        }

        return firstSpawned;
    }

    private float ClampScatterDistanceAgainstWalls(Vector3 originXZ, float wallProbeY, Vector3 horizDir, float desiredDist)
    {
        if (desiredDist <= 0f || horizDir.sqrMagnitude < 0.001f) return 0f;

        Vector3 rayOrigin = new Vector3(originXZ.x, wallProbeY, originXZ.z);
        int hitCount = Physics.RaycastNonAlloc(
            rayOrigin,
            horizDir,
            _envRaycastHits,
            desiredDist + WallMargin,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        float nearestHitDist = float.MaxValue;
        bool hitWall = false;

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = _envRaycastHits[i];
            if (!IsEnvironmentCollider(hit.collider)) continue;

            if (hit.distance < nearestHitDist)
            {
                nearestHitDist = hit.distance;
                hitWall = true;
            }
        }

        if (!hitWall) return desiredDist;
        return Mathf.Max(0f, Mathf.Min(desiredDist, nearestHitDist - WallMargin));
    }

    private void AttachLocalFieldItemParent(Transform itemTransform)
    {
        if (itemTransform == null) return;

        if (_itemContainerTransform == null)
        {
            GameObject itemContainer = GameObject.Find("ItemContainer");
            if (itemContainer != null)
            {
                _itemContainerTransform = itemContainer.transform;
            }
        }

        if (_itemContainerTransform != null)
        {
            itemTransform.SetParent(_itemContainerTransform, true);
        }
    }
}
