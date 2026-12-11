using System.Collections;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Health))]
public class ObstacleController : NetworkBehaviour, ILootTableProvider
{
    [Header("Break Feedback")]
    [SerializeField] private SoundKey breakSoundKey = SoundKey.DestructibleDoorBreak;
    [SerializeField, Min(0.2f)] private float deathDespawnDelay = 1.25f;

    [Header("Combat & Placement")]
    [SerializeField] private bool passThroughPlayerBullets;
    [SerializeField, Min(1f)] private float dropGravity = 28f;

    private ObstacleData myData;
    private Health _health;
    private bool _isBroken;
    private readonly NetworkVariable<bool> _hasDropTarget = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<float> _dropTargetY = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private bool _hasPendingDrop;
    private float _pendingDropTargetY;
    private float _dropVelocity;

    public bool PassThroughPlayerBullets => passThroughPlayerBullets;

    private void Awake()
    {
        _health = GetComponent<Health>();
        if (_health != null)
        {
            _health.OnDeath += HandleDeath;
        }
    }

    public override void OnDestroy()
    {
        if (_health != null)
        {
            _health.OnDeath -= HandleDeath;
        }
        base.OnDestroy();
    }

    private void HandleDeath(DamageInfo info)
    {
        if (_isBroken) return;
        _isBroken = true;

        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            col.enabled = false;
        }

        if (breakSoundKey != SoundKey.None && SoundManager.IsWorldListenerReady)
        {
            SoundManager.PlayAt(breakSoundKey, transform.position);
        }

        StartCoroutine(DespawnAfterBreakRoutine());
    }

    private IEnumerator DespawnAfterBreakRoutine()
    {
        yield return new WaitForSeconds(deathDespawnDelay);
        if (this != null && _health != null)
        {
            _health.DeathAnimationDone();
        }
    }

    public void ConfigureGroundDrop(float targetGroundY)
    {
        _hasPendingDrop = true;
        _pendingDropTargetY = targetGroundY;
        _dropVelocity = 0f;

        if (IsServer && IsSpawned)
        {
            _dropTargetY.Value = targetGroundY;
            _hasDropTarget.Value = true;
            _hasPendingDrop = false;
        }
    }

    private void Update()
    {
        if (_isBroken || !_hasDropTarget.Value) return;

        float targetY = _dropTargetY.Value;
        Vector3 pos = transform.position;
        if (pos.y > targetY + 0.001f)
        {
            _dropVelocity += dropGravity * Time.deltaTime;
            pos.y = Mathf.Max(targetY, pos.y - _dropVelocity * Time.deltaTime);
            transform.position = pos;
        }
        else if (pos.y > targetY)
        {
            pos.y = targetY;
            transform.position = pos;
            _dropVelocity = 0f;
        }
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        if (_hasPendingDrop)
        {
            _dropTargetY.Value = _pendingDropTargetY;
            _hasDropTarget.Value = true;
            _hasPendingDrop = false;
        }

        // 자신의 프리팹 이름을 기반으로 DataManager에서 데이터를 검색합니다.
        // 유니티 인스턴스화 시 붙는 " (Clone)" 등을 제거합니다.
        string cleanName = gameObject.name.Replace("(Clone)", "").Trim().Split(' ')[0];
        
        var allObstacles = DataManager.Instance.GetAllData<ObstacleData>("Obstacle");
        foreach (var obs in allObstacles)
        {
            if (obs.prefabName == cleanName)
            {
                myData = obs;
                break;
            }
        }

        if (myData != null)
        {
            var health = GetComponent<Health>();
            if (health != null)
            {
                health.SetHealth(myData.hp, myData.hp);
            }
        }
        else
        {
            Debug.LogWarning($"[ObstacleController] '{cleanName}'에 해당하는 ObstacleData를 찾을 수 없습니다.");
        }
    }

    public int GetLootTableId()
    {
        if (myData != null)
        {
            return myData.lootTable;
        }
        return 0;
    }
}
