using System;
using UnityEngine;
using UnityEngine.AI;

[Serializable]
public class BTActPickRandomPosAround : BTActionLogic
{
    public string mySelfKey = "MySelf";
    public string centerPositionKey = "Start/Pos";
    public string outPositionKey = "Wander/Pos";

    [Min(0f)] public float minRadius = 1.0f;
    [Min(0.1f)] public float maxRadius = 3.5f;

    private const int MaxSampleAttempts = 10;
    private const float MinStepDistanceSqr = 0.6f * 0.6f;

    public override string GetDescription(AIBrain brain)
    {
        string centerStr = GetKeyValueString<BTSharedVector3>(brain, centerPositionKey);
        string outStr = GetKeyValueString<BTSharedVector3>(brain, outPositionKey);
        return $"{centerStr} 주변 {minRadius:0.##}~{maxRadius:0.##}m 반경 내 이동 가능한 NavMesh 좌표를 골라 {outStr}에 저장합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (brain == null) return NodeState.FAILURE;

        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        var centerPosProp = brain.GetVariable<BTSharedVector3>(centerPositionKey);
        var outPosProp = brain.GetVariable<BTSharedVector3>(outPositionKey);

        if (mySelfProp == null || mySelfProp.value == null || centerPosProp == null || outPosProp == null)
        {
            Debug.LogError("[BTActPickRandomPosAround] Blackboard keys are missing or MySelf is null.");
            return NodeState.FAILURE;
        }

        Vector3 myPos = mySelfProp.value.transform.position;
        Vector3 centerPos = centerPosProp.value;
        float minR = Mathf.Max(0f, Mathf.Min(minRadius, maxRadius));
        float maxR = Mathf.Max(minR, maxRadius);
        float maxCenterDistSqr = maxR * maxR;

        if (!NavMesh.SamplePosition(myPos, out NavMeshHit startHit, 2f, NavMesh.AllAreas))
        {
            outPosProp.value = SampleAnnulusPoint(centerPos, minR, maxR);
            return NodeState.SUCCESS;
        }

        NavMeshPath path = new NavMeshPath();
        for (int i = 0; i < MaxSampleAttempts; i++)
        {
            Vector3 candidate = SampleAnnulusPoint(centerPos, minR, maxR);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                continue;
            if (HorizontalSqrDistance(hit.position, centerPos) > maxCenterDistSqr)
                continue;
            if (HorizontalSqrDistance(hit.position, myPos) < MinStepDistanceSqr)
                continue;
            if (NavMesh.CalculatePath(startHit.position, hit.position, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete)
            {
                outPosProp.value = hit.position;
                return NodeState.SUCCESS;
            }
        }

        outPosProp.value = myPos;
        return NodeState.SUCCESS;
    }

    private static Vector3 SampleAnnulusPoint(Vector3 center, float minR, float maxR)
    {
        float angle = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
        float radius = Mathf.Sqrt(UnityEngine.Random.Range(minR * minR, maxR * maxR));
        return center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
    }

    private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
