using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>지정한 스포너의 보스를 찾아 입장 연출을 시작하는 고정 지역입니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class BossRoomTrigger : MonoBehaviour
{
    private const float LocalPlayerPadding = 1.0f;
    private static readonly List<BossRoomTrigger> ActiveTriggers = new List<BossRoomTrigger>();

    [Tooltip("이 구역에서 등장할 보스를 생성하는 씬의 MobSpawner를 연결하세요.")]
    [SerializeField] private MobSpawner bossSpawner;

    private BoxCollider _boxCollider;
    private bool _activated;

    /// <summary>로컬 플레이어가 현재 이 보스방 범위 안에 있는지 여부입니다.</summary>
    public bool IsLocalPlayerInside { get; private set; }

    /// <summary>로컬 플레이어의 보스방 진입/이탈 상태가 바뀔 때 호출됩니다.</summary>
    public event Action<bool> LocalPlayerPresenceChanged;

    private void Awake()
    {
        _boxCollider = GetComponent<BoxCollider>();
    }

    private void Reset()
    {
        // 입장 구역이 플레이어 조준/바닥 검사 레이캐스트에 잡히지 않게 합니다.
        gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        var box = GetComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = new Vector3(10f, 4f, 10f);
        box.center = new Vector3(0f, 2f, 0f);
    }

    private void OnEnable()
    {
        if (!ActiveTriggers.Contains(this))
            ActiveTriggers.Add(this);
        RefreshLocalPlayerPresence();
    }

    private void OnDisable()
    {
        ActiveTriggers.Remove(this);
        if (IsLocalPlayerInside)
        {
            IsLocalPlayerInside = false;
            LocalPlayerPresenceChanged?.Invoke(false);
        }
    }

    private void Start()
    {
        if (_boxCollider == null) _boxCollider = GetComponent<BoxCollider>();
        if (_boxCollider != null) _boxCollider.isTrigger = true;
        if (bossSpawner == null)
            Debug.LogWarning("[BossRoomTrigger] Boss Spawner에 브라우니를 생성하는 MobSpawner를 연결하세요.", this);
    }

    private void Update()
    {
        RefreshLocalPlayerPresence();
    }

    /// <summary>로컬 플레이어의 보스방 진입/이탈 상태를 즉시 갱신합니다.</summary>
    public void RefreshLocalPlayerPresence()
    {
        bool inside = CheckLocalPlayerInside();
        if (inside == IsLocalPlayerInside) return;
        IsLocalPlayerInside = inside;
        LocalPlayerPresenceChanged?.Invoke(inside);
    }

    private bool CheckLocalPlayerInside()
    {
        var player = PlayerController.LocalInstance;
        return player != null
            && player.isActiveAndEnabled
            && player.IsSpawned
            && ContainsPoint(player.transform.position + Vector3.up * 0.5f, LocalPlayerPadding);
    }

    /// <summary>지정한 월드 좌표가 이 트리거의 박스 영역 안에 있는지 검사합니다.</summary>
    public bool ContainsPoint(Vector3 worldPoint, float worldPadding = 0f)
    {
        if (_boxCollider == null) _boxCollider = GetComponent<BoxCollider>();
        if (_boxCollider == null) return false;
        var local = transform.InverseTransformPoint(worldPoint) - _boxCollider.center;
        var half = _boxCollider.size * 0.5f;
        if (worldPadding > 0f)
        {
            var scale = transform.lossyScale;
            half.x += worldPadding / Mathf.Max(0.001f, Mathf.Abs(scale.x));
            half.y += worldPadding / Mathf.Max(0.001f, Mathf.Abs(scale.y));
            half.z += worldPadding / Mathf.Max(0.001f, Mathf.Abs(scale.z));
        }
        return Mathf.Abs(local.x) <= half.x
            && Mathf.Abs(local.y) <= half.y
            && Mathf.Abs(local.z) <= half.z;
    }

    /// <summary>트리거 원점 또는 보스 위치를 기준으로 해당하는 활성 보스방 트리거를 찾습니다.</summary>
    public static BossRoomTrigger FindForPosition(Vector3 worldPosition, bool matchTriggerOrigin)
    {
        if (matchTriggerOrigin)
        {
            BossRoomTrigger best = null;
            float bestSqr = 0.01f;
            for (int i = 0; i < ActiveTriggers.Count; i++)
            {
                var trigger = ActiveTriggers[i];
                if (trigger == null) continue;
                float sqr = (trigger.transform.position - worldPosition).sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = trigger;
                }
            }
            if (best != null) return best;
        }

        Vector3 probe = worldPosition + Vector3.up * 0.5f;
        for (int i = 0; i < ActiveTriggers.Count; i++)
        {
            var trigger = ActiveTriggers[i];
            if (trigger != null && trigger.ContainsPoint(probe, LocalPlayerPadding))
                return trigger;
        }
        if (ActiveTriggers.Count == 1)
            return ActiveTriggers[0];
        return null;
    }

    private void OnTriggerEnter(Collider other)
    {
        TryActivate(other);
        if (PlayerController.LocalInstance != null && other.GetComponentInParent<PlayerController>() == PlayerController.LocalInstance)
            RefreshLocalPlayerPresence();
    }

    private void OnTriggerStay(Collider other)
    {
        // 플레이어가 먼저 들어온 뒤 보스가 스폰되는 경우에도 다시 진입할 필요가 없습니다.
        TryActivate(other);
        if (PlayerController.LocalInstance != null && other.GetComponentInParent<PlayerController>() == PlayerController.LocalInstance)
            RefreshLocalPlayerPresence();
    }

    private void TryActivate(Collider other)
    {
        var manager = NetworkManager.Singleton;
        if (!isActiveAndEnabled || _activated || bossSpawner == null || manager == null || !manager.IsListening || !manager.IsServer)
            return;

        var player = other.GetComponentInParent<PlayerController>();
        if (player == null || !player.IsSpawned) return;

        foreach (var mob in bossSpawner.SpawnedMobs)
        {
            if (mob == null) continue;
            var intro = mob.GetComponent<BossIntroController>();
            if (intro != null && intro.TryBeginIntro(this))
            {
                _activated = true;
                return;
            }
        }
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        var previousMatrix = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.55f, 0.05f, 0.15f);
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = new Color(1f, 0.55f, 0.05f, 0.9f);
        Gizmos.DrawWireCube(box.center, box.size);
        Gizmos.matrix = previousMatrix;
    }
}
