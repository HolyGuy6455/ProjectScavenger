using UnityEngine;
using Unity.Netcode;



[System.Serializable]
public class CharacterState : INetworkSerializable
{
    public const float HealthRegenDelay = 4f;
    public const float HealthRegenRate = 4f;
    public const float HealthMaxDrainPerRegen = 0.30f;
    public const float MinCurrentMaxHealth = 20f;

    public const float ThirstRegenDelay = 0.5f;
    public const float ThirstRegenRate = 35f;
    public const float ThirstMaxDrainPerRegen = 0.15f;

    public int charId;
    public int level = 1;
    public SkillInstance[] normalSkills;
    
    public float currentHealth;
    public float currentMaxHealth;
    public float maxHealth;

    public float currentThirst;
    public float currentMaxThirst;
    public float maxThirst;

    [System.NonSerialized] public float healthRegenDelayTimer;
    [System.NonSerialized] public float thirstRegenDelayTimer;
    
    public System.Collections.Generic.List<AmmoGroup> savedChamber = new System.Collections.Generic.List<AmmoGroup>();

    public CharacterState() : this(new CharData()) { }

    // Only authoritative survival values cross the network; skills and ammunition
    // retain their existing local state when a server update arrives.
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref charId);
        serializer.SerializeValue(ref currentHealth);
        serializer.SerializeValue(ref currentMaxHealth);
        serializer.SerializeValue(ref maxHealth);
        serializer.SerializeValue(ref currentThirst);
        serializer.SerializeValue(ref currentMaxThirst);
        serializer.SerializeValue(ref maxThirst);
    }

    public void CopyVitalsFrom(CharacterState source)
    {
        currentHealth = source.currentHealth;
        currentMaxHealth = source.currentMaxHealth;
        maxHealth = source.maxHealth;
        currentThirst = source.currentThirst;
        currentMaxThirst = source.currentMaxThirst;
        maxThirst = source.maxThirst;
    }

    public CharacterState(CharData charData)
    {
        charId = charData.id;
        
        currentHealth = 100f;
        currentMaxHealth = 100f;
        maxHealth = 100f;
        healthRegenDelayTimer = 0f;

        currentThirst = 100f;
        currentMaxThirst = 100f;
        maxThirst = 100f;
        thirstRegenDelayTimer = 0f;
        
        // Initialize empty array; will be populated by SetEquippedSkills
        normalSkills = new SkillInstance[4];
    }

    public void NotifyDamaged()
    {
        healthRegenDelayTimer = HealthRegenDelay;
    }

    public void RestoreHealthFromFood(float amount)
    {
        if (amount <= 0f) return;
        currentMaxHealth = Mathf.Clamp(currentMaxHealth + amount, 0f, maxHealth);
        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, currentMaxHealth);
    }

    public void ConsumeThirstForSkill(float cost)
    {
        if (cost <= 0f) return;
        currentThirst = Mathf.Clamp(currentThirst - cost, 0f, currentMaxThirst);
        thirstRegenDelayTimer = ThirstRegenDelay;
    }

    public void RestoreThirst(float amount)
    {
        if (amount <= 0f) return;
        currentMaxThirst = Mathf.Clamp(currentMaxThirst + amount, 0f, maxThirst);
        currentThirst = Mathf.Clamp(currentThirst + amount, 0f, currentMaxThirst);
    }

    public bool UpdateSurvivalStats(float deltaTime, float thirstDrainMultiplier = 1f, bool isActiveCharacter = true)
    {
        if (currentHealth <= 0f) return false;

        float healthFloor = Mathf.Min(MinCurrentMaxHealth, maxHealth);
        bool healthChanged = ApplyRegenWithCapErosion(
            ref currentHealth,
            ref currentMaxHealth,
            maxHealth,
            healthFloor,
            ref healthRegenDelayTimer,
            HealthRegenRate,
            HealthMaxDrainPerRegen,
            deltaTime);

        float effectiveThirstCapDrain = ThirstMaxDrainPerRegen * Mathf.Clamp01(thirstDrainMultiplier);
        bool thirstChanged = ApplyRegenWithCapErosion(
            ref currentThirst,
            ref currentMaxThirst,
            maxThirst,
            0f,
            ref thirstRegenDelayTimer,
            ThirstRegenRate,
            effectiveThirstCapDrain,
            deltaTime);

        return healthChanged || thirstChanged;
    }

    private static bool ApplyRegenWithCapErosion(
        ref float current,
        ref float currentMax,
        float absMax,
        float minCap,
        ref float delayTimer,
        float regenRate,
        float capDrainPerRegen,
        float deltaTime)
    {
        float oldCurrent = current;
        float oldCurrentMax = currentMax;

        currentMax = Mathf.Clamp(currentMax, minCap, absMax);
        current = Mathf.Clamp(current, 0f, currentMax);

        float regenDelta = Mathf.Max(0f, deltaTime);
        if (delayTimer > 0f)
        {
            float consumed = Mathf.Min(delayTimer, regenDelta);
            delayTimer -= consumed;
            regenDelta -= consumed;
        }

        if (regenDelta > 0f && current < currentMax && regenRate > 0f)
        {
            float maxStep = regenRate * regenDelta;
            float k = Mathf.Max(0f, capDrainPerRegen);
            float gap = currentMax - current;
            float maxCapDrainable = Mathf.Max(0f, currentMax - minCap);
            float rBeforeFloor = k > 0f ? Mathf.Min(gap / (1f + k), maxCapDrainable / k) : gap;
            float step1 = Mathf.Min(maxStep, rBeforeFloor);

            current += step1;
            currentMax = Mathf.Clamp(currentMax - step1 * k, minCap, absMax);

            float remainingStep = maxStep - step1;
            if (remainingStep > 0f && current < currentMax)
            {
                current = Mathf.Min(currentMax, current + remainingStep);
            }
        }

        currentMax = Mathf.Clamp(currentMax, minCap, absMax);
        current = Mathf.Clamp(current, 0f, currentMax);

        return Mathf.Abs(oldCurrent - current) > 0.0001f
            || Mathf.Abs(oldCurrentMax - currentMax) > 0.0001f;
    }

    public void UpdateAllCooldowns(float deltaTime, float speedMultiplier = 1f)
    {
        float cooldownValue = deltaTime * Mathf.Max(0f, speedMultiplier);

        foreach (var skill in normalSkills)
        {
            if (skill != null) skill.UpdateCooldown(cooldownValue);
        }
    }

    public void SetEquippedSkills(int[] equippedSkills)
    {
        if (equippedSkills == null) return;
        
        normalSkills = new SkillInstance[4];
        for (int i = 0; i < 4; i++)
        {
            int skillId = i < equippedSkills.Length ? equippedSkills[i] : 0;
            if (skillId > 0)
            {
                var skillData = DataManager.Instance.GetData<SkillData>("Skill", skillId);
                if (skillData != null)
                {
                    normalSkills[i] = new SkillInstance(skillId);
                }
            }
        }
    }
}
