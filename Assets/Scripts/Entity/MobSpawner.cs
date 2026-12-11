using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

public class MobSpawner : MonoBehaviour
{
    [Header("Spawner Settings")]
    [Tooltip("이 스포너에서 등장할 수 있는 몹 그룹 ID 목록입니다. 1개면 확정 소환, 여러 개면 무작위로 1개를 소환합니다.")]
    public List<string> SpawnGroupIds = new List<string>();

    [Header("Patrol Settings (Optional)")]
    [Tooltip("2~4개의 순찰 지점 Transform을 지정하면 스폰된 몹 중 순찰 블랙보드를 가진 개체가 해당 경로를 순찰합니다.")]
    public List<Transform> PatrolWaypoints = new List<Transform>();

    private readonly List<GameObject> _spawnedMobs = new List<GameObject>();
    public IReadOnlyList<GameObject> SpawnedMobs => _spawnedMobs;

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.45f);
        Gizmos.DrawSphere(transform.position, 0.6f);
        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, 0.6f);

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

        if (SpawnGroupIds == null || SpawnGroupIds.Count == 0)
        {
            Debug.LogWarning($"[MobSpawner] '{name}'에 지정된 SpawnGroupIds가 없습니다.", this);
            return;
        }

        // 💡 실제 몬스터 스폰 로직은 중앙 집중화된 MobManager에게 위임합니다.
        _spawnedMobs.RemoveAll(mob => mob == null);
        List<GameObject> spawned = MobManager.Instance.SpawnMobGroup(SpawnGroupIds, transform.position);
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
