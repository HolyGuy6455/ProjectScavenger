using System.Collections.Generic;
using UnityEngine;

public enum ProctorDashMode
{
    Forward,
    Side,
    Back
}

/// <summary>
/// 최근 일정 시간 동안 감독관 주변 위협 반경에 진입한 플레이어 총알 수를 집계합니다.
/// 단발·고화력 무기(전방 대쉬)와 연사·탄막 무기(측면/후방 대쉬)를 구분하기 위해 누적 카운트를 사용합니다.
/// </summary>
public class ProctorBulletSensor : MonoBehaviour
{
    [Header("Threat Detection")]
    [SerializeField, Min(0.5f)] private float detectionRadius = 7.5f;
    [SerializeField, Min(0.1f)] private float windowSeconds = 1.0f;

    [Header("Dash Mode Thresholds")]
    [SerializeField, Min(1)] private int sideDashMinBullets = 3;
    [SerializeField, Min(1)] private int backDashMinBullets = 9;

    private struct TrackedBullet
    {
        public int instanceId;
        public float expireTime;
    }

    private readonly List<TrackedBullet> _recentBullets = new List<TrackedBullet>(32);
    private Health _health;

    public int RecentBulletCount => _recentBullets.Count;

    private void Awake()
    {
        _health = GetComponent<Health>();
    }

    private void OnDisable()
    {
        _recentBullets.Clear();
    }

    private void Update()
    {
        if (_health == null || !_health.IsSpawned || !_health.IsServer || _health.IsDead)
        {
            if (_recentBullets.Count > 0) _recentBullets.Clear();
            return;
        }

        float now = Time.time;
        for (int i = _recentBullets.Count - 1; i >= 0; i--)
        {
            if (_recentBullets[i].expireTime <= now)
                _recentBullets.RemoveAt(i);
        }

        Vector3 myPos = transform.position;
        float radiusSqr = detectionRadius * detectionRadius;
        var bullets = Bullet.ActiveBullets;
        for (int i = 0; i < bullets.Count; i++)
        {
            Bullet bullet = bullets[i];
            if (bullet == null || !bullet.IsInitialized || bullet.TargetType != BulletTarget.Enemy)
                continue;

            Vector3 offset = bullet.transform.position - myPos;
            offset.y = 0f;
            if (offset.sqrMagnitude > radiusSqr) continue;

            int id = bullet.GetInstanceID();
            if (!ContainsTrackedBullet(id))
            {
                _recentBullets.Add(new TrackedBullet
                {
                    instanceId = id,
                    expireTime = now + windowSeconds
                });
            }
        }
    }

    /// <summary>
    /// 현재 누적된 위협 총알 수에 따라 적합한 대쉬 방향 모드를 반환합니다.
    /// </summary>
    public ProctorDashMode EvaluateDashMode()
    {
        int count = _recentBullets.Count;
        if (count >= backDashMinBullets) return ProctorDashMode.Back;
        if (count >= sideDashMinBullets) return ProctorDashMode.Side;
        return ProctorDashMode.Forward;
    }

    private bool ContainsTrackedBullet(int instanceId)
    {
        for (int i = 0; i < _recentBullets.Count; i++)
        {
            if (_recentBullets[i].instanceId == instanceId) return true;
        }
        return false;
    }
}
