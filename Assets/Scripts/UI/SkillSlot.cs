using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class SkillSlot : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TextMeshProUGUI cooltimeCounter;
    [SerializeField] private GuageBarUI guageBar;
    [SerializeField] private KeyPromptBadge hotkeyBadge;

    private SkillInstance currentSkill;
    private int slotIndex;
    private Sprite normalSprite;
    private Sprite toggledSprite;

    private void Awake()
    {
        if (hotkeyBadge == null) hotkeyBadge = GetComponentInChildren<KeyPromptBadge>(true);

        Button btn = GetComponentInChildren<Button>();
        if (btn != null)
        {
            EventTrigger trigger = btn.gameObject.GetComponent<EventTrigger>();
            if (trigger == null) trigger = btn.gameObject.AddComponent<EventTrigger>();

            EventTrigger.Entry downEntry = new EventTrigger.Entry();
            downEntry.eventID = EventTriggerType.PointerDown;
            downEntry.callback.AddListener((data) => { OnPointerDown(); });
            trigger.triggers.Add(downEntry);

            EventTrigger.Entry upEntry = new EventTrigger.Entry();
            upEntry.eventID = EventTriggerType.PointerUp;
            upEntry.callback.AddListener((data) => { OnPointerUp(); });
            trigger.triggers.Add(upEntry);
        }
    }

    private void OnPointerDown()
    {
        if (PlayerSkillController.Instance != null && currentSkill != null && currentSkill.skillId != 0)
        {
            PlayerSkillController.Instance.OnSkillPointerDown(slotIndex);
        }
    }

    private void OnPointerUp()
    {
        if (PlayerSkillController.Instance != null && currentSkill != null && currentSkill.skillId != 0)
        {
            PlayerSkillController.Instance.OnSkillPointerUp(slotIndex);
        }
    }

    public void Setup(SkillInstance skill, int index)
    {
        currentSkill = skill;
        slotIndex = index;
        if (skill == null || skill.skillId == 0)
        {
            normalSprite = null;
            toggledSprite = null;
            if (icon != null)
            {
                icon.enabled = false;
                icon.color = Color.white;
            }
            if (cooltimeCounter != null) cooltimeCounter.gameObject.SetActive(false);
            if (guageBar != null) guageBar.UpdateGuage(0f, 1f);
            hotkeyBadge?.SetContextVisible(false);
            return;
        }

        if (icon != null) icon.enabled = true;
        hotkeyBadge?.SetContextVisible(true);

        SkillData data = skill.Data;
        normalSprite = null;
        toggledSprite = null;

        if (data != null && SpriteManager.Instance != null)
        {
            if (!string.IsNullOrEmpty(data.resourceIcon))
            {
                normalSprite = SpriteManager.Instance.LoadSprite(data.resourceIcon);
            }
            if (!string.IsNullOrEmpty(data.resourceIcon2))
            {
                toggledSprite = SpriteManager.Instance.LoadSprite(data.resourceIcon2);
            }
        }

        RefreshVisualState();
    }

    private void Update()
    {
        RefreshVisualState();
    }

    private void RefreshVisualState()
    {
        if (currentSkill == null || currentSkill.skillId == 0) return;

        bool isAiming = PlayerController.LocalInstance != null
            && PlayerController.LocalInstance.GetComponent<SkillAimController>()?.IsPreparedSkill(currentSkill) == true;

        if (icon != null)
        {
            if ((currentSkill.isToggledOn || isAiming) && toggledSprite != null)
            {
                icon.sprite = toggledSprite;
            }
            else if (normalSprite != null)
            {
                icon.sprite = normalSprite;
            }
            else if (SpriteManager.Instance != null)
            {
                icon.sprite = SpriteManager.Instance.LoadSprite("skill_reload_nothing");
            }
        }

        float cd = currentSkill.currentCooldown;
        if (guageBar != null)
        {
            float currentRemain = currentSkill.remainAmount;
            float maxRemain = currentSkill.Data != null ? currentSkill.Data.remain : 1f;

            if (maxRemain > 0f)
            {
                guageBar.UpdateGuage(currentRemain, maxRemain);
            }
            else
            {
                guageBar.UpdateGuage(0f, 1f);
            }
        }

        if (cd > 0f)
        {
            if (cooltimeCounter != null) cooltimeCounter.gameObject.SetActive(true);
            if (icon != null) icon.color = Color.gray;

            if (cooltimeCounter != null)
            {
                if (cd >= 10f)
                {
                    cooltimeCounter.text = Mathf.CeilToInt(cd).ToString();
                }
                else
                {
                    cooltimeCounter.text = cd.ToString("F1");
                }
            }
        }
        else
        {
            if (cooltimeCounter != null) cooltimeCounter.gameObject.SetActive(false);

            CharacterState currentState = CharacterStateManager.Instance != null
                ? CharacterStateManager.Instance.GetState(CharacterStateManager.Instance.CurrentCharId)
                : null;
            Shooter localShooter = PlayerController.LocalInstance != null
                ? PlayerController.LocalInstance.GetComponent<Shooter>()
                : null;
            bool lacksThirst = currentState != null
                && !currentSkill.isToggledOn
                && !currentSkill.HasEnoughThirst(currentState, localShooter);

            if (icon != null)
            {
                icon.color = isAiming
                    ? new Color(1f, .8f, .3f)
                    : (lacksThirst ? new Color(0.45f, 0.45f, 0.45f, 1f) : Color.white);
            }
        }
    }
}
