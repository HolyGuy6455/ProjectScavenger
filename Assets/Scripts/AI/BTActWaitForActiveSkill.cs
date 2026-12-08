using System;
using UnityEngine;

[Serializable]
public class BTActWaitForActiveSkill : BTActionLogic
{
    public string mySelfKey = "MySelf";
    public bool ignoreInterruptibleSkills = false;

    [NonSerialized] private GameObject _cachedOwner;
    [NonSerialized] private EnemySkill[] _cachedSkills;

    public override string GetDescription(AIBrain brain)
    {
        string selfStr = GetKeyValueString<BTSharedGameObject>(brain, mySelfKey);
        return $"{selfStr}에서 실행 중인 EnemySkill이 있으면 완료될 때까지 Running을 유지하고, 없으면 Failure를 반환합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        if (mySelfProp == null || mySelfProp.value == null)
        {
            return NodeState.FAILURE;
        }

        GameObject owner = mySelfProp.value;
        if (_cachedOwner != owner || _cachedSkills == null)
        {
            _cachedOwner = owner;
            _cachedSkills = owner.GetComponents<EnemySkill>();
        }

        for (int i = 0; i < _cachedSkills.Length; i++)
        {
            EnemySkill skill = _cachedSkills[i];
            if (skill != null && skill.IsExecuting && !(ignoreInterruptibleSkills && skill.IsInterruptible))
            {
                return NodeState.RUNNING;
            }
        }

        return NodeState.FAILURE;
    }
}
