using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[Serializable]
public class BTActPickPatrolPoint : BTActionLogic
{
    public string anchorPositionKey = "Patrol/AnchorPos";
    public string point0Key = "Patrol/Offset0";
    public string point1Key = "Patrol/Offset1";
    public string point2Key = "Patrol/Offset2";
    public string point3Key = "Patrol/Offset3";
    public string indexKey = "Patrol/Index";
    public string outPositionKey = "Patrol/TargetPos";
    public bool useRelativeOffset = true;
    [Min(0f)] public float navMeshSampleRadius = 6f;

    [NonSerialized] private List<Vector3> _pointsBuffer;

    public override string GetDescription(AIBrain brain)
    {
        string modeStr = useRelativeOffset
            ? $"기준점 {GetKeyValueString<BTSharedVector3>(brain, anchorPositionKey)} 기준 오프셋"
            : "월드 좌표";
        string outStr = GetKeyValueString<BTSharedVector3>(brain, outPositionKey);
        return $"순찰 지점 4개를 순서대로 선택해 {modeStr}으로 계산한 좌표를 {outStr}에 저장하고 인덱스를 전진시킵니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        var indexProp = brain.GetVariable<BTSharedNumeric>(indexKey);
        var outPosProp = brain.GetVariable<BTSharedVector3>(outPositionKey);
        if (indexProp == null || outPosProp == null)
        {
            Debug.LogError("[BTActPickPatrolPoint] Index or OutPosition Blackboard key is missing.");
            return NodeState.FAILURE;
        }

        Vector3 anchorPos = Vector3.zero;
        if (useRelativeOffset)
        {
            var anchorProp = brain.GetVariable<BTSharedVector3>(anchorPositionKey);
            if (anchorProp == null)
            {
                Debug.LogError("[BTActPickPatrolPoint] AnchorPosition Blackboard key is missing.");
                return NodeState.FAILURE;
            }
            anchorPos = anchorProp.value;
        }

        _pointsBuffer ??= new List<Vector3>(4);
        _pointsBuffer.Clear();
        CollectPoint(brain, point0Key);
        CollectPoint(brain, point1Key);
        CollectPoint(brain, point2Key);
        CollectPoint(brain, point3Key);

        if (_pointsBuffer.Count == 0)
        {
            Debug.LogError("[BTActPickPatrolPoint] No valid patrol point keys configured.");
            return NodeState.FAILURE;
        }

        int idx = Mathf.Abs((int)indexProp.value) % _pointsBuffer.Count;
        Vector3 candidate = useRelativeOffset ? anchorPos + _pointsBuffer[idx] : _pointsBuffer[idx];

        if (navMeshSampleRadius > 0f && NavMesh.SamplePosition(candidate, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
        {
            candidate = hit.position;
        }

        outPosProp.value = candidate;
        indexProp.value = (idx + 1) % _pointsBuffer.Count;
        return NodeState.SUCCESS;
    }

    private void CollectPoint(AIBrain brain, string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        var vecProp = brain.GetVariable<BTSharedVector3>(key);
        if (vecProp != null) _pointsBuffer.Add(vecProp.value);
    }
}
