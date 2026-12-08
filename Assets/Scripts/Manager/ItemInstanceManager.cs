using System.Collections.Generic;
using Scavenger.Environment;
using Unity.Netcode;
using UnityEngine;

public class ItemInstanceManager : NetworkBehaviour
{
    public static ItemInstanceManager Instance { get; private set; }

    private const int MaxBurstPrefabsPerCall = 32;
    private const float GroundClearanceY = 0.35f;
    private const float WallMargin = 0.25f;

    private static readonly RaycastHit[] _envRaycastHits = new RaycastHit[32];

    private NetworkObject _itemContainerNetObj;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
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
            // 수량을 0으로 초기화하거나, 기본 1로 둘지 여부는 호출부에서 재설정합니다.
            // 여기서는 기본적으로 0으로 생성하여 호출부가 정확히 분배하도록 유도합니다.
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
            // 데이터 변환이 누락되어 maxQuantity가 0일 경우 무한루프 방지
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
    /// 맵(월드) 상에 공용 FieldItem 프리팹을 생성합니다. 
    /// 클라이언트에서 호출 시 자동으로 서버에 생성을 요청(ServerRpc)합니다.
    /// 주의: 클라이언트가 호출했을 경우 반환값은 즉시 획득할 수 없으므로 null을 반환합니다.
    /// </summary>
    public GameObject SpawnFieldItem(int itemId, int quantity, Vector3 position, Vector3 throwVelocity = default, ulong parentNetworkId = 0)
    {
        if (quantity <= 0) return null;

        if (fieldItemPrefab == null)
        {
            Debug.LogWarning("[ItemInstanceManager] 공용 fieldItemPrefab이 할당되지 않았습니다.");
            return null;
        }

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            // 서버(호스트)라면 즉시 스폰
            return SpawnFieldItemInternal(itemId, quantity, position, throwVelocity, parentNetworkId, true);
        }
        else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsClient)
        {
            // 클라이언트라면 서버에 요청
            RequestSpawnFieldItemServerRpc(itemId, quantity, position, throwVelocity, parentNetworkId);
            return null;
        }

        // 오프라인(비네트워크) 테스트 환경 폴백
        return SpawnFieldItemInternal(itemId, quantity, position, throwVelocity, parentNetworkId, false);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestSpawnFieldItemServerRpc(int itemId, int quantity, Vector3 position, Vector3 throwVelocity, ulong parentNetworkId)
    {
        if (quantity <= 0 || fieldItemPrefab == null) return;
        SpawnFieldItemInternal(itemId, quantity, position, throwVelocity, parentNetworkId, true);
    }

    private GameObject SpawnFieldItemInternal(int itemId, int quantity, Vector3 position, Vector3 throwVelocity, ulong parentNetworkId, bool isNetworked)
    {
        ItemData data = DataManager.Instance != null ? DataManager.Instance.GetData<ItemData>("Item", itemId) : null;
        int spawnCount = (data != null && data.QuantityShowType == QuantityShowType.Fraction)
            ? 1
            : Mathf.Clamp(quantity, 1, MaxBurstPrefabsPerCall);

        bool hasBaseGround = TryFindGroundY(position, out float baseGroundY);
        float wallProbeY = (hasBaseGround ? baseGroundY : position.y) + 0.45f;

        float baseAngleDeg = Random.Range(0f, 360f);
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
        double serverNow = (isNetworked && NetworkManager.Singleton != null) ? NetworkManager.Singleton.ServerTime.Time : 0.0;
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
                float jitter = spawnCount > 1 ? Random.Range(-angleStepDeg * 0.38f, angleStepDeg * 0.38f) : 0f;
                float rad = (baseAngleDeg + i * angleStepDeg + jitter) * Mathf.Deg2Rad;
                horizDir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            }

            float desiredDist;
            if (spawnCount > 1)
            {
                float maxRadius = Mathf.Min(1.65f, 0.85f + spawnCount * 0.07f);
                desiredDist = Random.Range(0.45f, maxRadius);
            }
            else if (throwVelocity != default)
            {
                float flatSpeed = new Vector2(throwVelocity.x, throwVelocity.z).magnitude;
                desiredDist = Mathf.Clamp(0.45f + flatSpeed * 0.16f, 0.45f, 1.25f);
            }
            else
            {
                desiredDist = Random.Range(0.45f, 0.95f);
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
                LaunchServerTime = serverNow,
                Duration = spawnCount > 1 ? Random.Range(0.45f, 0.58f) : Random.Range(0.44f, 0.54f),
                PeakHeight = spawnCount > 1 ? Random.Range(0.85f, 1.35f) : Random.Range(0.75f, 1.15f)
            };

            GameObject spawned = Instantiate(fieldItemPrefab, targetPos, Quaternion.identity);
            if (firstSpawned == null) firstSpawned = spawned;

            FieldItem fieldItem = spawned.GetComponent<FieldItem>();
            if (fieldItem == null)
            {
                Debug.LogWarning($"[ItemInstanceManager] 스폰된 프리팹 '{fieldItemPrefab.name}'에 FieldItem 컴포넌트가 없습니다.");
            }

            NetworkObject netObj = isNetworked ? spawned.GetComponent<NetworkObject>() : null;
            if (isNetworked && netObj != null)
            {
                if (fieldItem != null)
                {
                    fieldItem.PrepareServerSpawn(itemId, unitQuantity, arcState);
                }

                netObj.Spawn(true);
                AttachFieldItemParent(netObj, parentNetworkId);

                if (fieldItem != null)
                {
                    fieldItem.BeginServerSpawnArc();
                }
            }
            else if (fieldItem != null)
            {
                fieldItem.SetupOffline(itemId, unitQuantity, arcState);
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

    private void AttachFieldItemParent(NetworkObject netObj, ulong parentNetworkId)
    {
        if (parentNetworkId != 0
            && NetworkManager.Singleton != null
            && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(parentNetworkId, out var parentNetObj))
        {
            netObj.TrySetParent(parentNetObj.transform, true);
            return;
        }

        // 최적화를 위해 GameObject.Find 결과를 캐싱하여 재사용합니다.
        if (_itemContainerNetObj == null)
        {
            GameObject itemContainer = GameObject.Find("ItemContainer");
            if (itemContainer != null)
            {
                _itemContainerNetObj = itemContainer.GetComponent<NetworkObject>();
            }
        }

        if (_itemContainerNetObj != null && _itemContainerNetObj.IsSpawned)
        {
            netObj.TrySetParent(_itemContainerNetObj.transform, true);
        }
    }
}
