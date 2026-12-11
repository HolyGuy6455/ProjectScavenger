using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 디버그/치트용 메서드들을 모아두는 스크립트입니다.
/// UI 버튼의 OnClick 이벤트에 메서드들을 연결하여 사용합니다.
/// </summary>
public class SimpleCheater : MonoBehaviour
{
    private static readonly Color DebugToggleOnColor = new Color(0.68f, 0.94f, 0.72f, 1f);
    private static readonly Color DebugToggleOffColor = Color.white;

    [Header("Target References")]
    [Tooltip("치트를 적용할 플레이어의 Health 컴포넌트입니다. 비워두면 씬에서 자동으로 찾습니다.")]
    [SerializeField] private Health playerHealth;

    [Header("Debug Log Toggle Buttons")]
    [SerializeField] private TMP_Text networkLogButtonLabel;
    [SerializeField] private Image networkLogButtonImage;
    [SerializeField] private TMP_Text soundLogButtonLabel;
    [SerializeField] private Image soundLogButtonImage;

    private void OnEnable()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Scavenger.UI.DevDebugLogOverlay.OnSettingsChanged -= RefreshDebugLogButtons;
        Scavenger.UI.DevDebugLogOverlay.OnSettingsChanged += RefreshDebugLogButtons;
#endif
        RefreshDebugLogButtons();
    }

    private void OnDisable()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Scavenger.UI.DevDebugLogOverlay.OnSettingsChanged -= RefreshDebugLogButtons;
#endif
    }

    private void Start()
    {
        // 인스펙터에서 플레이어를 수동으로 할당하지 않았다면 씬에서 자동으로 찾습니다.
        if (playerHealth == null)
        {
            PlayerController player = FindObjectOfType<PlayerController>();
            if (player != null)
            {
                playerHealth = player.GetComponent<Health>();
            }
        }
    }

    /// <summary>
    /// 플레이어의 체력을 20 깎습니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void DamageSelf()
    {
        if (playerHealth != null)
        {
            // 공격자(attacker)를 이 스크립트가 붙은 오브젝트로 설정하고 20의 피해를 입힙니다.
            DamageInfo cheatDamage = new DamageInfo(20f, gameObject);
            playerHealth.TakeDamage(cheatDamage);
            
            Debug.Log($"[Cheat] 플레이어에게 20의 피해를 입혔습니다! 현재 체력: {playerHealth.CurrentHealth}");
        }
        else
        {
            Debug.LogWarning("[Cheat] 씬에서 플레이어의 Health 컴포넌트를 찾지 못했습니다.");
        }
    }

    /// <summary>
    /// 플레이어의 인벤토리에 감자(아이템 ID: 2)를 1개 추가합니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void AddPotatoToInventory()
    {
        AddItemToInventory(2, "감자");
    }

    /// <summary>
    /// 플레이어의 인벤토리에 카드키(아이템 ID: 3)를 1개 추가합니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void AddKeycardToInventory()
    {
        AddItemToInventory(3, "카드키");
    }

    private static void AddItemToInventory(int itemId, string itemLabel)
    {
        if (PlayerInventory.Instance == null)
        {
            Debug.LogWarning("[SimpleCheater] PlayerInventory.Instance를 찾을 수 없습니다.");
            return;
        }

        bool success = PlayerInventory.Instance.AddItem(itemId, 1);
        if (success)
            Debug.Log($"[SimpleCheater] 인벤토리에 {itemLabel}(ID: {itemId}) 1개를 추가했습니다.");
        else
            Debug.LogWarning($"[SimpleCheater] {itemLabel} 추가 실패 (인벤토리가 꽉 찼거나 아이템 데이터가 없습니다).");
    }

    /// <summary>
    /// 보스 입장 연출(BossIntroController)을 즉시 재생/재재생합니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void PlayBossIntro()
    {
        var intros = FindObjectsByType<BossIntroController>(FindObjectsSortMode.None);
        BossIntroController bestTarget = null;
        float bestDistSqr = float.MaxValue;
        Transform refTr = PlayerController.LocalInstance != null
            ? PlayerController.LocalInstance.transform
            : (playerHealth != null ? playerHealth.transform : null);

        for (int i = 0; i < intros.Length; i++)
        {
            var intro = intros[i];
            if (intro == null || !intro.isActiveAndEnabled || !intro.IsSpawned) continue;

            var health = intro.GetComponent<Health>();
            if (health != null && health.IsDead) continue;

            float distSqr = refTr != null
                ? (intro.transform.position - refTr.position).sqrMagnitude
                : 0f;
            if (bestTarget == null || distSqr < bestDistSqr)
            {
                bestTarget = intro;
                bestDistSqr = distSqr;
            }
        }

        if (bestTarget == null)
        {
            Debug.LogWarning("[Cheat] 씬에서 스폰된 살아있는 보스(BossIntroController)를 찾지 못했습니다.");
            return;
        }

        if (bestTarget.ForcePlayIntro())
            Debug.Log($"[Cheat] '{bestTarget.name}' 보스 입장 연출을 재생합니다.");
        else
            Debug.LogWarning($"[Cheat] '{bestTarget.name}' 보스 입장 연출 재생에 실패했습니다. (서버 권한 또는 재생 중 여부 확인)");
    }

    /// <summary>
    /// 플레이어의 Y 좌표를 즉시 +100 위로 올립니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void SuperJump()
    {
        Transform target = ResolvePlayerTransform();
        if (target == null)
        {
            Debug.LogWarning("[Cheat] 씬에서 플레이어를 찾지 못했습니다.");
            return;
        }

        Vector3 targetPos = target.position + Vector3.up * 100f;
        TeleportPlayerTo(target, targetPos);
        Debug.Log($"[Cheat] 슈퍼점프! 플레이어를 {targetPos} 위치로 이동했습니다.");
    }

    /// <summary>
    /// 플레이어를 스폰 포인트(PlayerSpawnPosition)로 강제 텔레포트 시킵니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void TeleportToSpawnPoint()
    {
        Transform target = ResolvePlayerTransform();
        if (target == null)
        {
            Debug.LogWarning("[Cheat] 씬에서 플레이어의 Health 컴포넌트를 찾지 못했습니다.");
            return;
        }

        Vector3? destination = null;
        if (PlayerController.LocalInstance != null && PlayerController.LocalInstance.HasAssignedSpawnPosition)
        {
            destination = PlayerController.LocalInstance.AssignedSpawnPosition;
        }
        else if (Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint != null)
        {
            destination = Scavenger.Environment.StageSpawnSelector.OfflineSelectedSpawnPoint.GetSlotWorldPosition(0);
        }
        else
        {
            GameObject spawnObj = GameObject.Find("PlayerSpawnPosition");
            if (spawnObj != null)
            {
                destination = spawnObj.transform.position;
            }
        }

        if (!destination.HasValue)
        {
            Debug.LogWarning("[Cheat] 씬에서 스폰 포인트를 찾지 못했습니다.");
            return;
        }

        TeleportPlayerTo(target, destination.Value);
        Debug.Log($"[Cheat] 플레이어를 스폰 포인트({destination.Value})로 텔레포트했습니다.");
    }

    private Transform ResolvePlayerTransform()
    {
        if (PlayerController.LocalInstance != null) return PlayerController.LocalInstance.transform;
        if (playerHealth != null) return playerHealth.transform;
        var player = FindFirstObjectByType<PlayerController>();
        return player != null ? player.transform : null;
    }

    private static void TeleportPlayerTo(Transform target, Vector3 destination)
    {
        var nt = target.GetComponent<Unity.Netcode.Components.NetworkTransform>();
        if (nt != null)
        {
            // 네트워크 환경이라면 NetworkTransform.Teleport를 사용합니다.
            nt.Teleport(destination, target.rotation, target.localScale);
        }
        else
        {
            // 싱글플레이나 권한 문제 등으로 NetworkTransform이 없으면 직접 이동
            target.position = destination;
        }

        // NetworkTransform의 Teleport만 호출할 경우, 물리 엔진(Rigidbody)이 변경된 transform.position을
        // 즉각 반영하지 못해 FixedUpdate에서 과거 위치를 기준으로 연산하게 되고, 
        // 결과적으로 원래 자리로 되돌아가면서 바닥을 뚫고 떨어지는 현상이 발생할 수 있습니다.
        // 이를 방지하기 위해 Rigidbody의 position도 명시적으로 변경해줍니다.
        var rb = target.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.position = destination;
            rb.linearVelocity = Vector3.zero;
        }
        target.GetComponent<PlayerController>()?.NotifyTeleported(destination);
    }

    /// <summary>
    /// 수동으로 'Entering' 시작 연출 시네마틱을 테스트합니다.
    /// 디버그 UI 버튼의 OnClick()에 이 메서드를 연결하세요.
    /// </summary>
    public void TestEnteringCinematic()
    {
        if (PlayerController.LocalInstance != null)
        {
            PlayerController.LocalInstance.PlayCinematic("Entering", true, () =>
            {
                Debug.Log("[Cheat] 수동 테스트: 'Entering' 시네마틱 연출이 종료되었습니다.");
            });
            Debug.Log("[Cheat] 수동 테스트: 'Entering' 시네마틱 재생을 요청했습니다.");
        }
        else
        {
            Debug.LogWarning("[Cheat] PlayerController.LocalInstance를 찾을 수 없습니다.");
        }
    }

    /// <summary>
    /// 네트워크 통신 로그 오버레이 표시를 ON/OFF 토글합니다.
    /// </summary>
    public void ToggleNetworkLog()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool enabled = Scavenger.UI.DevDebugLogOverlay.ToggleNetworkLog();
        RefreshDebugLogButtons();
        Debug.Log($"[Cheat] 네트워크 통신 로그 표시: {(enabled ? "ON" : "OFF")}");
#endif
    }

    /// <summary>
    /// 사운드 재생 로그 오버레이 표시를 ON/OFF 토글합니다.
    /// </summary>
    public void ToggleSoundLog()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool enabled = Scavenger.UI.DevDebugLogOverlay.ToggleSoundLog();
        RefreshDebugLogButtons();
        Debug.Log($"[Cheat] 사운드 로그 표시: {(enabled ? "ON" : "OFF")}");
#endif
    }

    private void RefreshDebugLogButtons()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        ApplyDebugLogButtonVisual(networkLogButtonLabel, networkLogButtonImage, "네트워크 통신 로그", Scavenger.UI.DevDebugLogOverlay.NetworkLogEnabled);
        ApplyDebugLogButtonVisual(soundLogButtonLabel, soundLogButtonImage, "사운드 로그", Scavenger.UI.DevDebugLogOverlay.SoundLogEnabled);
#else
        if (networkLogButtonImage != null) networkLogButtonImage.gameObject.SetActive(false);
        if (soundLogButtonImage != null) soundLogButtonImage.gameObject.SetActive(false);
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private static void ApplyDebugLogButtonVisual(TMP_Text label, Image bg, string title, bool isOn)
    {
        if (label != null) label.text = $"{title} : {(isOn ? "ON" : "OFF")}";
        if (bg != null) bg.color = isOn ? DebugToggleOnColor : DebugToggleOffColor;
    }
#endif
}
