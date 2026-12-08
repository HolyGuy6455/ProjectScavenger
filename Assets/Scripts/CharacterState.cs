using UnityEngine;
using Unity.Netcode;



[System.Serializable]
public class CharacterState : INetworkSerializable
{
    public const float ThirstRegenDelay = 0.5f;
    public const float ThirstRegenRate = 35f;
    public const float ActiveMaxThirstDrainRate = 0.35f;

    public int charId;
    public SkillInstance[] normalSkills;
    
    public float currentHealth;
    public float maxHealth;
    
    public float currentHunger;
    public float maxHunger;

    public float currentThirst;
    public float currentMaxThirst;
    public float maxThirst;

    [System.NonSerialized] public float thirstRegenDelayTimer;
    
    public System.Collections.Generic.List<AmmoGroup> savedChamber = new System.Collections.Generic.List<AmmoGroup>();

    public CharacterState() : this(new CharData()) { }

    // Only authoritative survival values cross the network; skills and ammunition
    // retain their existing local state when a server update arrives.
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref charId);
        serializer.SerializeValue(ref currentHealth);
        serializer.SerializeValue(ref maxHealth);
        serializer.SerializeValue(ref currentHunger);
        serializer.SerializeValue(ref maxHunger);
        serializer.SerializeValue(ref currentThirst);
        serializer.SerializeValue(ref currentMaxThirst);
        serializer.SerializeValue(ref maxThirst);
    }

    public void CopyVitalsFrom(CharacterState source)
    {
        currentHealth = source.currentHealth;
        maxHealth = source.maxHealth;
        currentHunger = source.currentHunger;
        maxHunger = source.maxHunger;
        currentThirst = source.currentThirst;
        currentMaxThirst = source.currentMaxThirst;
        maxThirst = source.maxThirst;
    }

    public CharacterState(CharData charData)
    {
        charId = charData.id;
        
        currentHealth = 100f;
        maxHealth = 100f;
        
        currentHunger = 100f;
        maxHunger = 100f;

        currentThirst = 100f;
        currentMaxThirst = 100f;
        maxThirst = 100f;
        thirstRegenDelayTimer = 0f;
        
        // Initialize empty array; will be populated by SetEquippedSkills
        normalSkills = new SkillInstance[4];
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
        bool changed = false;
        
        float oldHealth = currentHealth;
        float oldHunger = currentHunger;
        float oldThirst = currentThirst;
        float oldCurrentMaxThirst = currentMaxThirst;

        float hungerPercentage = maxHunger > 0 ? (currentHunger / maxHunger) * 100f : 0f;

        if (isActiveCharacter)
        {
            currentMaxThirst -= ActiveMaxThirstDrainRate * deltaTime * Mathf.Clamp01(thirstDrainMultiplier);
        }
        currentMaxThirst = Mathf.Clamp(currentMaxThirst, 0f, maxThirst);

        if (thirstRegenDelayTimer > 0f)
        {
            thirstRegenDelayTimer = Mathf.Max(0f, thirstRegenDelayTimer - deltaTime);
        }
        else if (currentThirst < currentMaxThirst)
        {
            currentThirst = Mathf.Min(currentMaxThirst, currentThirst + ThirstRegenRate * deltaTime);
        }

        // 배고픔이 90이상이면 1초에 배고픔을 0.1씩 깎는다.
        if (hungerPercentage >= 90f)
        {
            currentHunger -= 0.1f * deltaTime;
        }

        // 배고픔이 0%라면 1초에 체력을 1씩 깎는다.
        if (currentHunger <= 0f)
        {
            currentHunger = 0f;
            currentHealth -= 1f * deltaTime;
        }
        else if (currentHealth < maxHealth) // 체력이 가득 차있지 않으면 배고픔을 소비해 체력을 회복한다.
        {
            if (hungerPercentage >= 30f)
            {
                // 배고픔이 30% 이상이라면 1초에 배고픔 1씩 소비해 체력을 1씩 채워준다.
                currentHunger -= 1f * deltaTime;
                currentHealth += 1f * deltaTime;
            }
            else
            {
                // 배고픔이 30% 이하라면 1초에 배고픔 1씩 소비해 체력을 0.5씩 채워준다.
                currentHunger -= 1f * deltaTime;
                currentHealth += 0.5f * deltaTime;
            }
        }

        currentThirst = Mathf.Clamp(currentThirst, 0f, currentMaxThirst);
        currentHunger = Mathf.Clamp(currentHunger, 0f, maxHunger);
        currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);

        // 변경 사항이 있는지 확인
        if (Mathf.Abs(oldHealth - currentHealth) > 0.001f || 
            Mathf.Abs(oldHunger - currentHunger) > 0.001f ||
            Mathf.Abs(oldThirst - currentThirst) > 0.001f ||
            Mathf.Abs(oldCurrentMaxThirst - currentMaxThirst) > 0.001f)
        {
            changed = true;
        }

        return changed;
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
