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

    private ObstacleData myData;
    private Health _health;
    private bool _isBroken;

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

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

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
