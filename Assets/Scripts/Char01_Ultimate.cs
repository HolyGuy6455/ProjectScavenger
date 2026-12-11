using UnityEngine;

/// <summary>char001 궁극기(100% 오렌지 주스!). 시네마틱 종료 시 목마름을 즉시 회복하고 본인 슬롯에 이속·쿨감·목마름 경감 버프를 부여합니다.</summary>
public class Char01_Ultimate : BaseUltimateSkill
{
    private const int BuffSlotCount = 3;

    [Header("Char01 Specific Settings")]
    [SerializeField] private ParticleSystem ultimateEffect;

    private bool _pendingBuffGrant;

    private void OnEnable()
    {
        var skills = GetComponentInParent<PlayerSkillController>();
        if (skills != null) skills.ActiveActionsCancelled += ClearPendingBuffGrant;
    }

    private void ClearPendingBuffGrant() => _pendingBuffGrant = false;

    public override void OnServerBegin(SkillData data)
    {
        base.OnServerBegin(data);
        _pendingBuffGrant = true;
    }

    public override void OnServerExecute(SkillData data, int eventId)
    {
        if (!_pendingBuffGrant || eventId != 0 || data == null || data.funcValue == null) return;

        var player = GetComponentInParent<PlayerController>();
        var buffs = player != null ? player.GetComponent<BuffController>() : null;
        if (player == null || !player.IsServer || !player.IsSpawned || buffs == null) return;

        int slotIndex = FindCharacterSlotIndex(player, data.charId);
        if (slotIndex < 0)
        {
            Debug.LogWarning($"[Char01_Ultimate] charId={data.charId} 슬롯을 찾을 수 없어 버프를 적용하지 못했습니다.", this);
            return;
        }

        _pendingBuffGrant = false;
        int buffCount = Mathf.Min(BuffSlotCount, data.funcValue.Length);
        for (int i = 0; i < buffCount; i++)
        {
            int buffId = Mathf.RoundToInt(data.funcValue[i]);
            if (buffId > 0)
            {
                buffs.AddSlotBuff(slotIndex, buffId, data.duration);
            }
        }

        if (data.funcValue.Length > BuffSlotCount)
        {
            float thirstRestore = data.funcValue[BuffSlotCount];
            if (!float.IsNaN(thirstRestore) && !float.IsInfinity(thirstRestore) && thirstRestore > 0f)
            {
                player.ModifyCharacterSurvivalStats(data.charId, 0f, thirstRestore);
            }
        }
    }

    public override void OnClientExecute(SkillData data, bool isOwner)
    {
        if (IsPresentationPlaying) return;
        int previousVersion = PresentationVersion;
        base.OnClientExecute(data, isOwner);
        if (!IsPresentationPlaying || PresentationVersion == previousVersion) return;

        GetComponentInParent<PlayerController>()?.SetCinematicInputLocked(this, true);
        if (ultimateEffect != null)
        {
            ultimateEffect.Play();
        }
    }

    protected override void OnUltimateCinematicEndClient()
    {
        var player = GetComponentInParent<PlayerController>();
        // OnUltimateAnimationEvent가 CanExecuteUltimateEvent()를 통과할 수 있도록 먼저 입력 잠금을 해제합니다.
        player?.SetCinematicInputLocked(this, false);
        if (ultimateEffect != null)
        {
            ultimateEffect.Stop();
        }
        if (player != null && player.IsOwner)
        {
            GetComponentInParent<PlayerSkillController>()?.OnUltimateAnimationEvent(0);
        }
    }

    protected override void OnUltimateCinematicCancelledClient()
    {
        _pendingBuffGrant = false;
        GetComponentInParent<PlayerController>()?.SetCinematicInputLocked(this, false);
        if (ultimateEffect != null)
        {
            ultimateEffect.Stop();
        }
    }

    protected override void OnDisable()
    {
        var skills = GetComponentInParent<PlayerSkillController>();
        if (skills != null) skills.ActiveActionsCancelled -= ClearPendingBuffGrant;
        _pendingBuffGrant = false;
        base.OnDisable();
        GetComponentInParent<PlayerController>()?.SetCinematicInputLocked(this, false);
        if (ultimateEffect != null)
        {
            ultimateEffect.Stop();
        }
    }

    private static int FindCharacterSlotIndex(PlayerController player, int charId)
    {
        var deck = player.GetLocalDeck();
        for (int i = 0; i < 4; i++)
        {
            if (deck.GetCharId(i) == charId) return i;
        }
        return -1;
    }
}
