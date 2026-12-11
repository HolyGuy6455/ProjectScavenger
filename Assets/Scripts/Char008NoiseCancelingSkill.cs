using Scavenger.Audio;
using UnityEngine;

/// <summary>char008(소나)의 일반 스킬 '노이즈 캔슬링'. 적 시야 시각화 및 발소리 소음 축소·파동을 활성화합니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterAnimationPresenter))]
public sealed class Char008NoiseCancelingSkill : BaseCharacterSkill
{
    private const float DefaultDetectRange = 32f;
    private const float DefaultFootstepNoiseMultiplier = 0.25f;

    private float _serverRemaining;
    private bool _serverActive;
    private float _clientRemaining;
    private bool _clientActive;
    private Char008TacticalVisionOverlay _overlay;

    private bool CanUse => isActiveAndEnabled && IsSpawned && !IsPlayerUnavailable
        && Player.GetLocalDeck().GetCharId(Player.ActiveSlotIndex) == 8
        && Player.GetActiveCharacterModel() == gameObject
        && !Player.IsInputLocked && !Player.IsRolling
        && !SkillRouter.IsReloading();

    public override bool HandlesSkill(SkillData data)
        => data != null && data.charId == 8 && data.func == 10;

    public override bool TryUseSkill(SkillData data)
    {
        if (!IsOwner || !CanUse || !ValidateSkillData(data)) return false;
        if (!PlayAnimation()) return false;
        SkillRouter.RequestCharacterSkill(data.id);
        return true;
    }

    public override bool TryAcceptOnServer(SkillData data, Vector3 target, Vector3 origin)
    {
        if (!CanUse || !ValidateSkillData(data)) return false;

        _serverActive = true;
        _serverRemaining = data.duration;
        Player.FootstepNoiseMultiplier = GetFootstepNoiseMultiplier(data);
        return true;
    }

    public override void OnClientAccepted(SkillData data, Vector3 target, bool isOwner)
    {
        if (!isOwner && !IsPlayerUnavailable) PlayAnimation();
        if (!ValidateSkillData(data) || Player == null) return;

        SoundManager.PlayAt(SoundKey.SonarNoiseCancel, Player.transform.position);

        _clientActive = true;
        _clientRemaining = data.duration;
        if (!IsServer)
        {
            Player.FootstepNoiseMultiplier = GetFootstepNoiseMultiplier(data);
        }

        if (isOwner)
        {
            if (_overlay == null)
            {
                _overlay = GetComponent<Char008TacticalVisionOverlay>()
                    ?? gameObject.AddComponent<Char008TacticalVisionOverlay>();
            }
            _overlay.Activate(
                Player.transform,
                GetComponent<CharacterFootstepSound>(),
                GetDetectRange(data),
                data.duration);
        }
    }

    public override void OnServerCancel()
    {
        EndServerEffect();
        if (SkillRouter != null && SkillRouter.IsClient) EndClientEffect();
    }

    public override void OnLocalAndServerCancel()
    {
        EndServerEffect();
        EndClientEffect();
    }

    private void Update()
    {
        if (_serverActive)
        {
            _serverRemaining -= Time.deltaTime;
            if (_serverRemaining <= 0f) EndServerEffect();
        }

        if (_clientActive)
        {
            _clientRemaining -= Time.deltaTime;
            if (_clientRemaining <= 0f) EndClientEffect();
        }
    }

    private void EndServerEffect()
    {
        if (!_serverActive) return;
        _serverActive = false;
        _serverRemaining = 0f;
        if (Player != null) Player.FootstepNoiseMultiplier = 1f;
    }

    private void EndClientEffect()
    {
        if (!_clientActive) return;
        _clientActive = false;
        _clientRemaining = 0f;
        if (!IsServer && Player != null) Player.FootstepNoiseMultiplier = 1f;
        if (_overlay != null) _overlay.Deactivate();
    }

    private bool PlayAnimation()
    {
        var presenter = GetComponent<CharacterAnimationPresenter>();
        if (presenter != null && presenter.PlayUpperBodySkill()) return true;
        Debug.LogError("[Char008NoiseCancelingSkill] Cannot play char008's upper-body Skill animation.", this);
        return false;
    }

    private bool ValidateSkillData(SkillData data)
    {
        if (HandlesSkill(data) && IsPositiveFinite(data.duration)
            && data.funcValue != null && data.funcValue.Length >= 1
            && IsPositiveFinite(data.funcValue[0]))
            return true;

        Debug.LogError($"[Char008NoiseCancelingSkill] Invalid SkillData {data?.id}: duration and funcValue[0] (Range) must be positive.", this);
        return false;
    }

    private static float GetDetectRange(SkillData data)
        => data != null && data.funcValue != null && data.funcValue.Length >= 1 && IsPositiveFinite(data.funcValue[0])
            ? data.funcValue[0]
            : DefaultDetectRange;

    private static float GetFootstepNoiseMultiplier(SkillData data)
        => data != null && data.funcValue != null && data.funcValue.Length > 1
            && data.funcValue[1] >= 0f && !float.IsNaN(data.funcValue[1]) && !float.IsInfinity(data.funcValue[1])
            ? data.funcValue[1]
            : DefaultFootstepNoiseMultiplier;

    private static bool IsPositiveFinite(float value)
        => value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
}
