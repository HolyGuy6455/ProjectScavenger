using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class SkillPanel : MonoBehaviour
{
    [SerializeField] private List<SkillSlot> slots = new List<SkillSlot>();

    private CharacterStateManager _subscribedStateManager;
    private Coroutine _waitAndRefreshRoutine;

    private void OnEnable()
    {
        _subscribedStateManager = CharacterStateManager.Instance;
        if (_subscribedStateManager != null)
        {
            _subscribedStateManager.OnCharacterChanged -= HandleCharacterChanged;
            _subscribedStateManager.OnCharacterChanged += HandleCharacterChanged;
        }

        if (_waitAndRefreshRoutine != null)
        {
            StopCoroutine(_waitAndRefreshRoutine);
            _waitAndRefreshRoutine = null;
        }

        if (!TryRefreshCurrentCharacter())
        {
            _waitAndRefreshRoutine = StartCoroutine(WaitAndRefreshRoutine());
        }
    }

    private void OnDisable()
    {
        if (_waitAndRefreshRoutine != null)
        {
            StopCoroutine(_waitAndRefreshRoutine);
            _waitAndRefreshRoutine = null;
        }

        if (_subscribedStateManager != null)
        {
            _subscribedStateManager.OnCharacterChanged -= HandleCharacterChanged;
            _subscribedStateManager = null;
        }
    }

    private IEnumerator WaitAndRefreshRoutine()
    {
        while (!TryRefreshCurrentCharacter())
        {
            yield return null;
        }

        _waitAndRefreshRoutine = null;
    }

    public bool TryRefreshCurrentCharacter()
    {
        if (_subscribedStateManager == null)
        {
            _subscribedStateManager = CharacterStateManager.Instance;
        }

        if (PlayerSkillController.Instance == null
            || _subscribedStateManager == null
            || _subscribedStateManager.CurrentCharData == null)
        {
            return false;
        }

        CharacterState state = PlayerSkillController.Instance.GetSkillState(_subscribedStateManager.CurrentCharData.id);
        if (state == null)
        {
            return false;
        }

        ApplyCharacterSkills(state);
        return true;
    }

    private void HandleCharacterChanged(CharData charData)
    {
        if (charData == null)
        {
            ClearSlots();
            return;
        }

        if (PlayerSkillController.Instance == null)
        {
            if (isActiveAndEnabled && _waitAndRefreshRoutine == null)
            {
                _waitAndRefreshRoutine = StartCoroutine(WaitAndRefreshRoutine());
            }
            return;
        }

        CharacterState state = PlayerSkillController.Instance.GetSkillState(charData.id);
        ApplyCharacterSkills(state);
    }

    private void ApplyCharacterSkills(CharacterState state)
    {
        if (state == null || state.normalSkills == null)
        {
            ClearSlots();
            return;
        }

        for (int i = 0; i < slots.Count; i++)
        {
            SkillInstance skill = i < state.normalSkills.Length ? state.normalSkills[i] : null;
            slots[i]?.Setup(skill, i);
        }
    }

    private void ClearSlots()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            slots[i]?.Setup(null, i);
        }
    }
}
