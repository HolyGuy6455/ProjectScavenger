using System;
using UnityEngine;

/// <summary>
/// 주변에서 살아 있는 동료 오브젝트를 찾아 Blackboard에 저장합니다.
/// </summary>
[Serializable]
public class BTActFindNearbyAlly : BTActionLogic
{
    public string mySelfKey = "MySelf";
    public string allyTag = "Enemy";
    [Tooltip("비어 있지 않으면 이 접두사로 시작하는 오브젝트만 동료로 인정합니다.")]
    public string namePrefix = "WorkerRobot";
    [Min(0.5f)] public float searchRadius = 7.5f;
    public string outAllyKey = "Ally/GameObj";

    public override string GetDescription(AIBrain brain)
    {
        string selfStr = GetKeyValueString<BTSharedGameObject>(brain, mySelfKey);
        string prefixDesc = string.IsNullOrEmpty(namePrefix) ? allyTag : $"{allyTag}({namePrefix}*)";
        return $"{selfStr} 반경 {searchRadius:0.#}m 내 가장 가까운 살아 있는 동료 {prefixDesc}를 찾아 '{outAllyKey}'에 저장합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (brain == null) return NodeState.FAILURE;

        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        var outAllyProp = brain.GetVariable<BTSharedGameObject>(outAllyKey);
        if (mySelfProp == null || mySelfProp.value == null || outAllyProp == null)
        {
            return NodeState.FAILURE;
        }

        outAllyProp.value = null;
        if (string.IsNullOrEmpty(allyTag)) return NodeState.FAILURE;

        GameObject[] candidates;
        try
        {
            candidates = GameObject.FindGameObjectsWithTag(allyTag);
        }
        catch (UnityException)
        {
            return NodeState.FAILURE;
        }

        if (candidates == null || candidates.Length == 0) return NodeState.FAILURE;

        GameObject mySelf = mySelfProp.value;
        Vector3 myPos = mySelf.transform.position;
        float maxDistSqr = searchRadius * searchRadius;
        GameObject closest = null;
        float closestDistSqr = float.MaxValue;

        for (int i = 0; i < candidates.Length; i++)
        {
            GameObject candidate = candidates[i];
            if (candidate == null || candidate == mySelf) continue;

            if (!string.IsNullOrEmpty(namePrefix)
                && !candidate.name.StartsWith(namePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            Health health = candidate.GetComponent<Health>();
            if (health != null && (health.IsDead || health.CurrentHealth <= 0f)) continue;

            Vector3 delta = candidate.transform.position - myPos;
            delta.y = 0f;
            float distSqr = delta.sqrMagnitude;
            if (distSqr <= maxDistSqr && distSqr < closestDistSqr)
            {
                closestDistSqr = distSqr;
                closest = candidate;
            }
        }

        if (closest == null) return NodeState.FAILURE;

        outAllyProp.value = closest;
        return NodeState.SUCCESS;
    }
}
