using System;
using UnityEngine;

/// <summary>
/// 실행 중인 중단 가능(IsInterruptible) EnemySkill을 즉시 취소합니다.
/// </summary>
[Serializable]
public class BTActCancelInterruptibleSkills : BTActionLogic
{
    public string mySelfKey = "MySelf";

    public override string GetDescription(AIBrain brain)
    {
        string selfStr = GetKeyValueString<BTSharedGameObject>(brain, mySelfKey);
        return $"{selfStr}에서 실행 중인 중단 가능 스킬을 취소하고 Success를 반환합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (brain == null) return NodeState.FAILURE;

        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        if (mySelfProp == null || mySelfProp.value == null)
        {
            return NodeState.FAILURE;
        }

        EnemySkill[] skills = mySelfProp.value.GetComponents<EnemySkill>();
        for (int i = 0; i < skills.Length; i++)
        {
            EnemySkill skill = skills[i];
            if (skill != null && skill.IsExecuting && skill.IsInterruptible)
            {
                skill.CancelSkill();
            }
        }

        return NodeState.SUCCESS;
    }
}
