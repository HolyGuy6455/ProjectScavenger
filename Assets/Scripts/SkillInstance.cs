using UnityEngine;
using Scavenger.Audio;

[System.Serializable]
public class SkillInstance
{
    public int skillId;
    public float currentCooldown;
    public bool isToggledOn;
    public bool isCharging;
    public bool isContinuousRunning;
    public float continuousTimer;
    public int remainAmount;
    public bool isInstantOffExecuted;
    private bool continuousReloadInsertedAny;

    public SkillInstance(int id)
    {
        skillId = id;
        currentCooldown = 0f;
        isToggledOn = false;
        isCharging = false;
        isContinuousRunning = false;
        continuousTimer = 0f;
        isInstantOffExecuted = false;
        
        var data = Data;
        remainAmount = data != null ? data.remain : 0;
    }

    public SkillData Data => skillId > 0 && DataManager.Instance != null ? DataManager.Instance.GetData<SkillData>("Skill", skillId) : null;

    public bool IsReady => currentCooldown <= 0f;

    public float AimRange => GetAimRange(PlayerSkillController.Instance);
    public float AimRadius => GetAimRadius(PlayerSkillController.Instance);

    public float GetAimRange(PlayerSkillController router)
        => ResolveCharacterSkill(router, out var data)?.GetAimRange(data) ?? 0f;

    public float GetAimRadius(PlayerSkillController router)
        => ResolveCharacterSkill(router, out var data)?.GetAimRadius(data) ?? 0f;

    public bool CanCancelAim(PlayerSkillController router)
        => ResolveCharacterSkill(router, out var data)?.CanCancelAim(data) ?? true;

    public bool DeferAimCost(PlayerSkillController router)
        => ResolveCharacterSkill(router, out var data)?.DeferAimCost(data) ?? false;

    public bool TryBeginAim(Shooter shooter)
    {
        var skill = ResolveCharacterSkill(shooter, out var data);
        if (skill != null) return skill.TryBeginAim(data);
        Debug.LogError($"[SkillInstance] 활성 캐릭터에서 조준 스킬 ID {skillId}을 처리할 BaseCharacterSkill을 찾을 수 없습니다.", shooter);
        return false;
    }

    public bool TryExecuteAim(Shooter shooter, Vector3 target)
    {
        var skill = ResolveCharacterSkill(shooter, out var data);
        if (skill != null) return skill.TryCommitAim(data, target);
        Debug.LogError($"[SkillInstance] 활성 캐릭터에서 조준 확정 스킬 ID {skillId}을 처리할 BaseCharacterSkill을 찾을 수 없습니다.", shooter);
        return false;
    }

    public void OnAimCancelled(Shooter shooter)
    {
        var router = shooter != null ? shooter.GetComponent<PlayerSkillController>() : PlayerSkillController.Instance;
        if (router == null) return;
        var activeSkill = router.FindActiveCharacterSkill(skillId, out _);
        if (activeSkill != null) activeSkill.OnAimCancelled();
        else router.CancelCharacterSkillAim(Data);
    }

    private BaseCharacterSkill ResolveCharacterSkill(Shooter shooter, out SkillData data)
    {
        var router = shooter != null ? shooter.GetComponent<PlayerSkillController>() : PlayerSkillController.Instance;
        return ResolveCharacterSkill(router, out data);
    }

    private BaseCharacterSkill ResolveCharacterSkill(PlayerSkillController router, out SkillData data)
    {
        if (router != null) return router.FindActiveCharacterSkill(skillId, out data);
        data = Data;
        return null;
    }

    public bool CanUse(CharacterState state, Shooter shooter)
    {
        var data = Data;
        if (data == null || data.activeType == SkillActiveType.Passive) return false;
        if (currentCooldown > 0f && data.activeType != SkillActiveType.Toggle) return false;

        bool isTurningOffToggle = data.activeType == SkillActiveType.Toggle && isToggledOn;
        if (!isTurningOffToggle)
        {
            if (remainAmount <= 0) return false;
            if (!HasEnoughThirst(state, shooter)) return false;
            if (data.func != 0 && !CanExecuteSkillFunc(data.func, shooter)) return false;
        }

        if (data.activeType == SkillActiveType.Continuous && isContinuousRunning) return false;
        return true;
    }

    public bool Use(CharacterState state, Shooter shooter)
    {
        var data = Data;
        if (data == null || data.activeType == SkillActiveType.Passive) return false;

        // 준비 버튼의 재입력은 비용이나 실행 함수 없이 취소만 처리합니다.
        var aim = shooter != null ? shooter.GetComponent<SkillAimController>() : null;
        if (data.activeType == SkillActiveType.Aim && aim != null && aim.IsPreparedSkill(this))
        {
            aim.CancelPreparation();
            return false;
        }

        if (currentCooldown > 0f && data.activeType != SkillActiveType.Toggle) 
        {
            Debug.Log($"[SkillInstance] 쿨타임 중입니다: {currentCooldown:F1}초 남음");
            return false;
        }

        bool isTurningOffToggle = (data.activeType == SkillActiveType.Toggle && isToggledOn);
        if (!isTurningOffToggle)
        {
            if (remainAmount <= 0)
            {
                Debug.Log($"[SkillInstance] 스킬 사용 횟수/탄창이 부족합니다.");
                return false;
            }

            if (!HasEnoughThirst(state, shooter))
            {
                Debug.Log($"[SkillInstance] 목마름이 부족하여 스킬을 사용할 수 없습니다.");
                return false;
            }

            if (data.func != 0 && !CanExecuteSkillFunc(data.func, shooter))
            {
                Debug.Log($"[SkillInstance] 스킬 실행 조건을 만족하지 않습니다.");
                return false;
            }
        }

        switch (data.activeType)
        {
            case SkillActiveType.Aim:
                return aim != null && aim.Prepare(this, state); // 비용과 쿨타임은 조준을 확정했을 때만 적용합니다.
            case SkillActiveType.Instant:
                if (!ExecuteSkillBeginFunc(data.func, shooter, data.funcValue)) return false;
                if (data.func != 5 || data.remainCostType != RemainCostType.Ammo)
                    ReduceRemain(shooter);
                isInstantOffExecuted = false;
                currentCooldown = data.cooltime;
                break;
            case SkillActiveType.Charge:
                if (!ExecuteSkillBeginFunc(data.func, shooter, data.funcValue)) return false;
                isCharging = true;
                ReduceRemain(shooter);
                break;
            case SkillActiveType.Toggle:
                if (!isToggledOn)
                {
                    if (!ExecuteSkillBeginFunc(data.func, shooter, data.funcValue)) return false;
                    isToggledOn = true;
                    ReduceRemain(shooter);
                }
                else
                {
                    isToggledOn = false;
                    ExecuteSkillFinishFunc(data.func, shooter, data.funcValue);
                }
                currentCooldown = data.cooltime;
                break;
            case SkillActiveType.Continuous:
                if (isContinuousRunning || !CanExecuteSkillFunc(data.func, shooter))
                    return false;
                // The first shell includes the opening pose; ammunition is committed at Finish.
                if (data.func == 6 && !ExecuteSkillBeginFunc(data.func, shooter, data.funcValue)) return false;
                continuousReloadInsertedAny = false;
                isContinuousRunning = true;
                continuousTimer = data.func == 6 ? 0f : data.duration;
                break;
            default:
                if (!ExecuteSkillBeginFunc(data.func, shooter, data.funcValue)) return false;
                ReduceRemain(shooter);
                currentCooldown = data.cooltime;
                break;
        }

        if (!isTurningOffToggle)
        {
            ConsumeThirst(state, shooter, data.thirst);
        }

        return true;
    }

    public void ReleaseUse(Shooter shooter)
    {
        var data = Data;
        if (data != null && data.activeType == SkillActiveType.Charge)
        {
            if (isCharging)
            {
                isCharging = false;
                currentCooldown = data.cooltime; // 손을 뗐을 때 쿨타임 시작
                ExecuteSkillFinishFunc(data.func, shooter, data.funcValue);
            }
        }
    }

    public bool CommitAim(CharacterState state, Shooter shooter, Vector3 target)
    {
        var data = Data;
        if (data == null || data.activeType != SkillActiveType.Aim || !IsReady
            || !HasEnoughThirst(state, shooter)
            || !CanExecuteSkillFunc(data.func, shooter) || !TryExecuteAim(shooter, target)) return false;
        var router = shooter != null ? shooter.GetComponent<PlayerSkillController>() : PlayerSkillController.Instance;
        if (!DeferAimCost(router)) ConsumeAimCost(state, shooter);
        return true;
    }

    public void ConsumeAimCost(CharacterState state, Shooter shooter)
    {
        var data = Data;
        if (data == null) return;
        ReduceRemain(shooter);
        currentCooldown = data.cooltime;
        ConsumeThirst(state, shooter, data.thirst);
    }

    public float GetEffectiveThirstCost(CharacterState state, Shooter shooter)
    {
        var data = Data;
        if (data == null || data.thirst <= 0f) return 0f;

        float cost = data.thirst;
        if (state != null && CharacterStateManager.Instance != null)
        {
            int slot = CharacterStateManager.Instance.GetSlotIndex(state.charId);
            BuffController buffs = shooter != null ? shooter.GetComponent<BuffController>() : null;
            if (buffs == null && PlayerController.LocalInstance != null)
            {
                buffs = PlayerController.LocalInstance.GetComponent<BuffController>();
            }
            if (buffs != null && slot >= 0)
            {
                cost *= buffs.GetThirstDrainMultiplier(slot);
            }
        }
        return cost;
    }

    public bool HasEnoughThirst(CharacterState state, Shooter shooter)
    {
        float cost = GetEffectiveThirstCost(state, shooter);
        if (cost <= 0f || state == null) return true;
        return state.currentThirst >= cost;
    }

    private static void ConsumeThirst(CharacterState state, Shooter shooter, float thirstCost)
    {
        if (state == null || thirstCost <= 0f) return;
        var player = shooter != null ? shooter.GetComponent<PlayerController>() : null;
        if (player != null) player.ModifyCharacterSurvivalStats(state.charId, 0f, -thirstCost);
        else if (CharacterStateManager.Instance != null) CharacterStateManager.Instance.ModifyThirst(state.charId, -thirstCost);
        else state.ConsumeThirstForSkill(thirstCost);
    }

    /// <summary>Abandons pending effects without firing release/completion logic or refunding costs.</summary>
    public void CancelActiveAction(Shooter shooter = null)
    {
        if ((isContinuousRunning && Data?.func == 6)
            || (!isInstantOffExecuted && currentCooldown > 0f && Data?.func == 5))
        {
            shooter?.CancelReloadAnimation();
        }
        isCharging = false;
        isContinuousRunning = false;
        continuousReloadInsertedAny = false;
        isToggledOn = false;
        continuousTimer = 0f;
        isInstantOffExecuted = true;
    }

    public bool ExecuteSkillBeginFunc(int funcCode, Shooter playerShooter, params float[] funcValues)
    {
        if (funcCode == 0) return true;

        switch (funcCode)
        {
            case 1: // 궁극기
                var ultRouter = (playerShooter != null ? playerShooter.GetComponent<PlayerSkillController>() : null)
                    ?? PlayerSkillController.Instance;
                if (ultRouter != null)
                {
                    ultRouter.CmdUseUltimateServerRpc(skillId);
                }
                break;
            case 3: // 구르기
                if (PlayerController.LocalInstance != null)
                {
                    // Data.duration: 구르기 시간, funcValues[0]: 이동 거리, funcValues[1]: 무적 시간
                    PlayerController.LocalInstance.StartRoll(Data.duration, funcValues[0], funcValues[1]);
                }
                break;
            case 5: // 재장전 (전체)
                if (playerShooter != null)
                {
                    bool started = true;
                    if (Data != null && Data.duration > 0f)
                        started = playerShooter.TriggerReloadAnimation(Data.duration);
                    else
                        playerShooter.TriggerReloadAnimation();

                    if (started)
                        playerShooter.PlayReloadSound(SoundKey.RemoveMagazine);
                    return started;
                }
                break;
            case 6: // 재장전 (1발)
                return playerShooter != null && Data != null
                    && playerShooter.TriggerReloadAnimation(Data.duration, !isContinuousRunning);
            default:
                var customSkill = ResolveCharacterSkill(playerShooter, out var skillData);
                if (customSkill != null)
                    return customSkill.TryUseSkill(skillData);
                Debug.LogError($"[SkillInstance] 활성 캐릭터에서 스킬 ID {skillId} (func={funcCode})을 처리할 BaseCharacterSkill을 찾을 수 없습니다.", playerShooter);
                return false;
        }
        return true;
    }

    private void RefundChamberAmmo(Shooter playerShooter)
    {
        if (playerShooter == null || playerShooter.chamberAmmoQueue == null) return;
        var selfData = Data;
        CharacterState state = (PlayerSkillController.Instance != null
            && CharacterStateManager.Instance != null
            && CharacterStateManager.Instance.CurrentCharData != null)
            ? PlayerSkillController.Instance.GetSkillState(CharacterStateManager.Instance.CurrentCharData.id)
            : null;

        foreach (var group in playerShooter.chamberAmmoQueue)
        {
            if (group.ammoId <= 0) continue;

            if (selfData != null && (selfData.func == 5 || selfData.func == 6)
                && selfData.funcValue != null && selfData.funcValue.Length > 1
                && (int)selfData.funcValue[1] == group.ammoId)
            {
                remainAmount += group.count;
                continue;
            }

            if (state == null || state.normalSkills == null) continue;

            // 이 ammoId를 장전하는 스킬을 찾아서 remainAmount 환불
            foreach (var skill in state.normalSkills)
            {
                if (skill == null) continue;
                var data = skill.Data;
                
                // 장전 스킬(func 5 또는 6)이면서 해당 ammoId를 장전하는 스킬인지 확인
                if (data != null && (data.func == 5 || data.func == 6) && data.funcValue != null && data.funcValue.Length > 1)
                {
                    if ((int)data.funcValue[1] == group.ammoId)
                    {
                        skill.remainAmount += group.count;
                        break; // 해당 묶음 환불 완료, 다음 묶음으로
                    }
                }
            }
        }
    }

    public void ExecuteSkillFinishFunc(int funcCode, Shooter playerShooter, params float[] funcValues)
    {
        if (funcCode == 0) return;

        switch (funcCode)
        {
            case 5: // 재장전 (전체)
                if (playerShooter != null)
                {
                    int ammoId = (funcValues != null && funcValues.Length > 1) ? (int)funcValues[1] : -1;
                    int amount = (funcValues != null && funcValues.Length > 0 && funcValues[0] > 0) ? (int)funcValues[0] : -1;
                    var data = Data;
                    
                    // 챔버를 비우기 전에 남은 탄환들을 각각의 스킬 인벤토리로 환불
                    RefundChamberAmmo(playerShooter);
                    
                    if (data != null && data.remainCostType == RemainCostType.Ammo && playerShooter.CurrentAmmoData != null)
                    {
                        int maxLoad = amount > 0
                            ? amount
                            : playerShooter.CurrentAmmoData.maxAmmo;
                        int toLoad = Mathf.Min(remainAmount, maxLoad);
                        if (toLoad > 0)
                        {
                            remainAmount -= toLoad;
                            playerShooter.Reload(toLoad, ammoId);
                        }
                    }
                    else
                    {
                        playerShooter.Reload(amount, ammoId);
                    }
                }
                break;
            case 6: // 재장전 (1발): 삽입 동작이 끝난 시점에만 탄약 추가
                if (playerShooter != null)
                {
                    int amount = GetShellLoadAmount(funcValues);
                    if (Data?.remainCostType == RemainCostType.Ammo) amount = Mathf.Min(amount, remainAmount);
                    int ammoId = (funcValues != null && funcValues.Length > 1) ? (int)funcValues[1] : -1;
                    playerShooter.LoadAmmo(amount, ammoId);
                }
                break;
        }
    }

    public bool CanExecuteSkillFunc(int funcCode, Shooter playerShooter)
    {
        if (remainAmount <= 0) return false;
        if (funcCode == 0) return false;
        if (playerShooter == null) return false;

        switch (funcCode)
        {
            case 5: // 재장전 (전체)
                return playerShooter.CurrentAmmoData != null && playerShooter.CurrentAmmo < GetMagazineReloadCapacity(playerShooter);
            case 6: // 재장전 (1발)
                return playerShooter.CurrentAmmoData != null && playerShooter.CurrentAmmo < playerShooter.CurrentAmmoData.maxAmmo;
            default:
                return true;
        }
    }

    private int GetMagazineReloadCapacity(Shooter playerShooter)
    {
        var data = Data;
        if (data != null && data.funcValue != null && data.funcValue.Length > 0 && data.funcValue[0] > 0f)
            return (int)data.funcValue[0];
        return playerShooter?.CurrentAmmoData != null ? playerShooter.CurrentAmmoData.maxAmmo : 0;
    }

    public void UpdateInstant(Shooter shooter)
    {
        var data = Data;
        if (data == null || data.activeType != SkillActiveType.Instant) return;

        if (!isInstantOffExecuted && currentCooldown > 0f)
        {
            float elapsed = data.cooltime - currentCooldown;
            if (elapsed >= data.duration)
            {
                ExecuteSkillFinishFunc(data.func, shooter, data.funcValue);
                isInstantOffExecuted = true;
            }
        }
    }

    public void UpdateContinuous(float deltaTime, Shooter shooter)
    {
        if (!isContinuousRunning) return;
        
        var data = Data;
        if (data == null) return;

        continuousTimer += deltaTime;
        if (continuousTimer >= data.duration)
        {
            continuousTimer = 0f;

            if (data.func == 6)
            {
                if (!CanExecuteSkillFunc(data.func, shooter))
                {
                    FinishContinuousReload(shooter, data);
                    return;
                }

                int space = shooter.CurrentAmmoData.maxAmmo - shooter.CurrentAmmo;
                int loaded = Mathf.Min(GetShellLoadAmount(data.funcValue), space);
                if (data.remainCostType == RemainCostType.Ammo) loaded = Mathf.Min(loaded, remainAmount);
                // A client receives the updated ammo queue later, so decide fullness before the RPC.
                bool fillsMagazine = loaded >= space;
                ExecuteSkillFinishFunc(data.func, shooter, data.funcValue);
                if (loaded > 0) continuousReloadInsertedAny = true;
                if (data.remainCostType == RemainCostType.Ammo) remainAmount -= loaded;
                else ReduceRemain(shooter);

                if (fillsMagazine || !CanExecuteSkillFunc(data.func, shooter)
                    || !ExecuteSkillBeginFunc(data.func, shooter, data.funcValue))
                    FinishContinuousReload(shooter, data);
                return;
            }

            if (CanExecuteSkillFunc(data.func, shooter))
            {
                ExecuteSkillBeginFunc(data.func, shooter, data.funcValue);
                ReduceRemain(shooter);

                // 실행 직후 조건을 다시 확인하여 (예: 장전 완료) 더 이상 실행할 필요 없으면 즉시 종료
                if (!CanExecuteSkillFunc(data.func, shooter))
                {
                    isContinuousRunning = false;
                    currentCooldown = data.cooltime;
                }
            }
            else
            {
                isContinuousRunning = false;
                currentCooldown = data.cooltime; // 종료 후 쿨타임 시작
            }
        }
    }

    private static int GetShellLoadAmount(float[] values) =>
        values != null && values.Length > 0 && values[0] >= 1f ? (int)values[0] : 1;

    private void FinishContinuousReload(Shooter shooter, SkillData data)
    {
        bool shouldPump = continuousReloadInsertedAny
            && shooter?.CurrentAmmoData != null
            && shooter.CurrentAmmoData.fireSoundKey == SoundKey.ShotgunFire;
        continuousReloadInsertedAny = false;
        isContinuousRunning = false;
        currentCooldown = data.cooltime;
        shooter?.FinishReloadAnimation();
        if (shouldPump)
            shooter.ScheduleShotgunPumpSound();
    }

    public void UpdateCooldown(float deltaTime)
    {
        if (currentCooldown > 0f)
        {
            currentCooldown -= deltaTime;
            if (currentCooldown < 0f) currentCooldown = 0f;
        }
    }

    private void ReduceRemain(Shooter shooter)
    {
        var data = Data;
        if (data == null) return;

        switch (data.remainCostType)
        {
            case RemainCostType.OneByOne:
                remainAmount -= 1;
                break;
            case RemainCostType.Ammo:
                if (shooter != null && shooter.CurrentAmmoData != null)
                {
                    int ammoCost = shooter.CurrentAmmoData.maxAmmo - shooter.CurrentAmmo;
                    if (ammoCost > 0)
                    {
                        remainAmount -= ammoCost;
                    }
                }
                break;
            case RemainCostType.Infinity:
                break;
            case RemainCostType.None:
                if (data.func == 1 && data.remain > 0)
                {
                    Debug.LogWarning($"[SkillInstance] 궁극기 SkillData {data.id}의 remainCostType이 None(0)입니다. 안전장치로 1회 차감합니다.");
                    remainAmount -= 1;
                }
                break;
        }

        if (remainAmount < 0) remainAmount = 0;
    }
}
