using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class MobSpawner : MonoBehaviour
{
    [Header("Spawner Settings")]
    public MobCategory AllowedCategories = MobCategory.Animal | MobCategory.Robot;
    
    [Range(1, 10)]
    public int MaxDangerLevel = 3;
    
    public float SpawnRadius = 5f;

    [Tooltip("지정하면 랜덤 카테고리 매칭 대신 해당 GroupID의 몹 그룹을 확정 소환합니다. (보스 스포너 등)")]
    public string FixedGroupId = "";

    [Tooltip("지정하면 일반 카테고리 매칭 대신 해당 SpawnTag를 가진 몹 그룹들 중에서만 랜덤 소환합니다. (예: Stage002_Warehouse)")]
    public string RequiredTag = "";

    [Header("Patrol Settings (Optional)")]
    [Tooltip("2~4개의 순찰 지점 Transform을 지정하면 스폰된 몹 중 순찰 블랙보드를 가진 개체가 해당 경로를 순찰합니다.")]
    public List<Transform> PatrolWaypoints = new List<Transform>();

    private readonly List<GameObject> _spawnedMobs = new List<GameObject>();
    public IReadOnlyList<GameObject> SpawnedMobs => _spawnedMobs;

    private void OnDrawGizmos()
    {
        // Danger Level에 따라 기즈모 색상을 서서히 변경 (1=초록, 5=노랑, 10=빨강)
        float t = (MaxDangerLevel - 1) / 9f;
        Gizmos.color = Color.Lerp(new Color(0f, 1f, 0f, 0.5f), new Color(1f, 0f, 0f, 0.5f), t);
        
        // 스폰 가능 반경 표시
        Gizmos.DrawSphere(transform.position, SpawnRadius);

        DrawPatrolGizmos();
    }

    private void DrawPatrolGizmos()
    {
        if (PatrolWaypoints == null || PatrolWaypoints.Count == 0) return;

        Gizmos.color = Color.cyan;
        Transform first = null;
        Transform prev = null;
        int validCount = 0;

        for (int i = 0; i < PatrolWaypoints.Count; i++)
        {
            Transform wp = PatrolWaypoints[i];
            if (wp == null) continue;

            Gizmos.DrawSphere(wp.position, 0.35f);
            if (prev != null) Gizmos.DrawLine(prev.position, wp.position);
            else first = wp;

            prev = wp;
            validCount++;
        }

        if (validCount >= 3 && first != null && prev != null)
            Gizmos.DrawLine(prev.position, first.position);
    }

    /// <summary>
    /// 외부 매니저(예: 웨이브 매니저, 트리거 영역)가 이 스포너를 작동시킬 때 호출하는 전용 함수입니다.
    /// </summary>
    public void SpawnMobs()
    {
        // NGO 멀티플레이 환경: 몹 소환은 서버에서만 권한을 가짐
        if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsServer)
        {
            Debug.LogWarning("[MobSpawner] 몹 스폰은 서버에서만 실행될 수 있습니다.");
            return;
        }

        if (MobManager.Instance == null)
        {
            Debug.LogError("[MobSpawner] 씬에 MobManager가 존재하지 않습니다!");
            return;
        }

        // 💡 실제 몬스터 스폰 로직은 중앙 집중화된 MobManager에게 위임합니다.
        _spawnedMobs.RemoveAll(mob => mob == null);
        List<GameObject> spawned = !string.IsNullOrWhiteSpace(FixedGroupId)
            ? MobManager.Instance.SpawnMobGroupById(FixedGroupId.Trim(), transform.position)
            : MobManager.Instance.SpawnMobGroup(AllowedCategories, MaxDangerLevel, SpawnRadius, transform.position, RequiredTag);
        _spawnedMobs.AddRange(spawned);
        ApplyPatrolWaypoints(spawned);
    }

    private void ApplyPatrolWaypoints(List<GameObject> spawned)
    {
        if (spawned == null || spawned.Count == 0 || PatrolWaypoints == null || PatrolWaypoints.Count < 2)
            return;

        Vector3[] points = new Vector3[4];
        int count = 0;
        for (int i = 0; i < PatrolWaypoints.Count && count < points.Length; i++)
        {
            if (PatrolWaypoints[i] != null)
                points[count++] = PatrolWaypoints[i].position;
        }
        if (count < 2) return;

        for (int i = 0; i < spawned.Count; i++)
        {
            GameObject mob = spawned[i];
            if (mob == null) continue;

            AIBrain brain = mob.GetComponent<AIBrain>();
            if (brain == null) continue;

            var hasRoute = brain.GetVariable<BTSharedBoolean>("Patrol/HasRoute");
            var countVar = brain.GetVariable<BTSharedNumeric>("Patrol/Count");
            if (hasRoute == null || countVar == null) continue;

            for (int p = 0; p < count; p++)
            {
                var ptVar = brain.GetVariable<BTSharedVector3>($"Patrol/Point{p}");
                if (ptVar != null) ptVar.value = points[p];
            }

            var indexVar = brain.GetVariable<BTSharedNumeric>("Patrol/Index");
            if (indexVar != null) indexVar.value = 0;

            var hasTarget = brain.GetVariable<BTSharedBoolean>("Patrol/HasTarget");
            if (hasTarget != null) hasTarget.value = false;

            countVar.value = count;
            hasRoute.value = true;
        }
    }
}
