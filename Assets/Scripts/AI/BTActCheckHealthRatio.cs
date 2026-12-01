using System;
using UnityEngine;

[Serializable]
public class BTActCheckHealthRatio : BTActionLogic
{
    public string mySelfKey = "MySelf";
    [Range(0f, 1f)] public float ratioThreshold = 0.5f;
    public bool successIfLessOrEqual = true;

    public override string GetDescription(AIBrain brain)
    {
        string selfStr = GetKeyValueString<BTSharedGameObject>(brain, mySelfKey);
        string cmpStr = successIfLessOrEqual ? "이하면" : "초과면";
        return $"{selfStr}의 현재 체력 비율이 {ratioThreshold * 100f:0.#}% {cmpStr} Success, 아니면 Failure를 반환합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        if (mySelfProp == null || mySelfProp.value == null)
        {
            Debug.LogError("[BTActCheckHealthRatio] MySelf GameObject is null or missing.");
            return NodeState.FAILURE;
        }

        Health health = mySelfProp.value.GetComponent<Health>();
        if (health == null)
        {
            Debug.LogError("[BTActCheckHealthRatio] Health component is missing on MySelf.");
            return NodeState.FAILURE;
        }

        float ratio = health.MaxHealth > 0f ? health.CurrentHealth / health.MaxHealth : 0f;
        bool met = successIfLessOrEqual ? ratio <= ratioThreshold : ratio > ratioThreshold;
        return met ? NodeState.SUCCESS : NodeState.FAILURE;
    }
}
