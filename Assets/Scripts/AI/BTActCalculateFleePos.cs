using System;
using UnityEngine;
using UnityEngine.AI;

[Serializable]
public class BTActCalculateFleePos : BTActionLogic
{
    public string mySelfKey = "MySelf";
    public string threatPositionKey = "Threat/Pos";
    public string attackerKey = "Attacker";
    public string outFleePosKey = "Target/Pos"; // 도망칠 목적지를 저장할 키

    [Min(0.5f)] public float fleeDistance = 9f; // 얼마나 멀리 도망칠지
    [Range(0f, 90f)] public float randomAngleJitter = 25f;

    private static readonly float[] AngleOffsets = { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 150f, -150f };
    private static readonly float[] DistanceRatios = { 1f, 0.6f };

    public override string GetDescription(AIBrain brain)
    {
        string threatDesc = !string.IsNullOrEmpty(threatPositionKey) ? $"[{threatPositionKey}]" : $"[{attackerKey}]";
        return $"{threatDesc}의 반대 방향(±{randomAngleJitter:0}° 분산)으로 {fleeDistance}m NavMesh 도망 위치를 계산해 [{outFleePosKey}]에 저장합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (brain == null) return NodeState.FAILURE;

        var mySelfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        var outFleePosProp = brain.GetVariable<BTSharedVector3>(outFleePosKey);
        if (mySelfProp == null || mySelfProp.value == null || outFleePosProp == null)
        {
            return NodeState.FAILURE;
        }

        if (!TryResolveThreatPosition(brain, out Vector3 threatPos))
        {
            return NodeState.FAILURE;
        }

        GameObject mySelf = mySelfProp.value;
        Vector3 myPos = mySelf.transform.position;

        Vector3 baseDir = Vector3.ProjectOnPlane(myPos - threatPos, Vector3.up);
        if (baseDir.sqrMagnitude <= 0.0001f)
        {
            baseDir = Vector3.ProjectOnPlane(mySelf.transform.forward, Vector3.up);
            if (baseDir.sqrMagnitude <= 0.0001f)
                baseDir = Vector3.forward;
        }

        float jitter = randomAngleJitter > 0f ? UnityEngine.Random.Range(-randomAngleJitter, randomAngleJitter) : 0f;
        Vector3 primaryDir = Quaternion.AngleAxis(jitter, Vector3.up) * baseDir.normalized;

        if (!NavMesh.SamplePosition(myPos, out NavMeshHit startHit, 2f, NavMesh.AllAreas))
        {
            outFleePosProp.value = myPos + primaryDir * fleeDistance;
            return NodeState.SUCCESS;
        }

        float sign = UnityEngine.Random.value < 0.5f ? 1f : -1f;
        float currentThreatDistSqr = HorizontalSqrDistance(myPos, threatPos);
        bool hasFallback = false;
        Vector3 bestFallbackPos = myPos;
        float bestFallbackDistSqr = -1f;
        NavMeshPath path = new NavMeshPath();

        foreach (float ratio in DistanceRatios)
        {
            float dist = Mathf.Max(1.5f, fleeDistance * ratio);
            foreach (float rawOffset in AngleOffsets)
            {
                Vector3 dir = Quaternion.AngleAxis(rawOffset * sign, Vector3.up) * primaryDir;
                Vector3 candidateTarget = myPos + dir * dist;

                if (!NavMesh.SamplePosition(candidateTarget, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    continue;
                if (HorizontalSqrDistance(myPos, hit.position) < 1.2f * 1.2f)
                    continue;
                if (!NavMesh.CalculatePath(startHit.position, hit.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete)
                    continue;

                float hitThreatDistSqr = HorizontalSqrDistance(hit.position, threatPos);
                if (hitThreatDistSqr > currentThreatDistSqr)
                {
                    outFleePosProp.value = hit.position;
                    return NodeState.SUCCESS;
                }

                if (!hasFallback || hitThreatDistSqr > bestFallbackDistSqr)
                {
                    hasFallback = true;
                    bestFallbackDistSqr = hitThreatDistSqr;
                    bestFallbackPos = hit.position;
                }
            }
        }

        outFleePosProp.value = hasFallback ? bestFallbackPos : myPos;
        return NodeState.SUCCESS;
    }

    private bool TryResolveThreatPosition(AIBrain brain, out Vector3 threatPos)
    {
        if (!string.IsNullOrEmpty(threatPositionKey))
        {
            var threatPosProp = brain.GetVariable<BTSharedVector3>(threatPositionKey);
            if (threatPosProp != null)
            {
                threatPos = threatPosProp.value;
                return true;
            }
        }

        if (!string.IsNullOrEmpty(attackerKey))
        {
            var attackerProp = brain.GetVariable<BTSharedGameObject>(attackerKey);
            if (attackerProp != null && attackerProp.value != null)
            {
                threatPos = attackerProp.value.transform.position;
                return true;
            }
        }

        threatPos = Vector3.zero;
        return false;
    }

    private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
