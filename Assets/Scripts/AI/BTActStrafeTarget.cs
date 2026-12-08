using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 타겟을 계속 바라보면서 좌/우 측면으로 일정 시간 게걸음(Strafe) 이동하는 BT 액션입니다.
/// </summary>
[Serializable]
public class BTActStrafeTarget : BTActionLogic
{
    public string mySelfKey = "MySelf";
    public string targetPositionKey = "Player/LastPos";
    [Min(0.5f)] public float strafeDistance = 3.2f;
    [Min(0.5f)] public float preferredMinRange = 4.5f;
    [Min(1f)] public float preferredMaxRange = 8.5f;
    [Min(0.1f)] public float maxDuration = 1.25f;
    [Min(0.1f)] public float stuckTimeout = 0.45f;
    [Min(0f)] public float speedOverride = 0f;

    [NonSerialized] private bool _isStrafing;
    [NonSerialized] private bool _preferRight = true;
    [NonSerialized] private Vector3 _strafeGoal;
    [NonSerialized] private float _endTime;
    [NonSerialized] private Vector3 _lastProgressPos;
    [NonSerialized] private float _lastProgressTime;
    [NonSerialized] private float _lastEvalTime;

    public override void ResetState()
    {
        base.ResetState();
        _isStrafing = false;
    }

    public override string GetDescription(AIBrain brain)
    {
        string self = GetKeyValueString<BTSharedGameObject>(brain, mySelfKey);
        string target = GetKeyValueString<BTSharedVector3>(brain, targetPositionKey);
        return $"{self}가 {target}을 바라보며 좌/우 측면으로 {strafeDistance:0.#}m(최대 {maxDuration:0.##}초) 이동합니다.";
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        var selfProp = brain.GetVariable<BTSharedGameObject>(mySelfKey);
        var targetProp = brain.GetVariable<BTSharedVector3>(targetPositionKey);
        if (selfProp == null || selfProp.value == null || targetProp == null)
            return NodeState.FAILURE;

        var movement = selfProp.value.GetComponent<EntityMovement>();
        if (movement == null) return NodeState.FAILURE;

        Vector3 myPos = selfProp.value.transform.position;
        Vector3 targetPos = targetProp.value;

        if (_isStrafing && Time.time - _lastEvalTime > 0.25f)
            _isStrafing = false;
        _lastEvalTime = Time.time;

        if (!_isStrafing)
        {
            if (!TryPickStrafeGoal(myPos, targetPos, out _strafeGoal))
                return NodeState.FAILURE;

            _isStrafing = true;
            _endTime = Time.time + Mathf.Max(0.1f, maxDuration);
            _lastProgressPos = myPos;
            _lastProgressTime = Time.time;
            _preferRight = !_preferRight;
        }

        movement.SyncMovementAndFacing = false;
        movement.SetLookAtPosition(targetPos);

        if (Time.time >= _endTime || HorizontalDistance(myPos, _strafeGoal) <= 0.25f)
            return Finish(movement, NodeState.SUCCESS);

        if (!movement.SmartMoveTo(_strafeGoal, speedOverride > 0f ? speedOverride : -1f))
            return Finish(movement, NodeState.FAILURE);

        if (HorizontalDistance(myPos, _lastProgressPos) >= 0.1f)
        {
            _lastProgressPos = myPos;
            _lastProgressTime = Time.time;
        }
        else if (Time.time - _lastProgressTime >= stuckTimeout)
        {
            return Finish(movement, NodeState.SUCCESS);
        }

        return NodeState.RUNNING;
    }

    private NodeState Finish(EntityMovement movement, NodeState result)
    {
        movement.Stop();
        movement.ClearLookAtPosition();
        movement.SyncMovementAndFacing = true;
        _isStrafing = false;
        return result;
    }

    private bool TryPickStrafeGoal(Vector3 myPos, Vector3 targetPos, out Vector3 goal)
    {
        goal = myPos;
        Vector3 toTarget = targetPos - myPos;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        if (dist < 0.05f) return false;

        Vector3 forward = toTarget / dist;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        float radialNudge = dist < preferredMinRange ? -1.0f : (dist > preferredMaxRange ? 1.0f : 0f);

        Vector3 firstDir = (_preferRight ? right : -right) * strafeDistance + forward * radialNudge;
        Vector3 secondDir = (_preferRight ? -right : right) * strafeDistance + forward * radialNudge;

        return TrySampleValidNavPoint(myPos, myPos + firstDir, out goal)
            || TrySampleValidNavPoint(myPos, myPos + secondDir, out goal);
    }

    private static bool TrySampleValidNavPoint(Vector3 origin, Vector3 candidate, out Vector3 validPoint)
    {
        validPoint = origin;
        if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            return false;

        NavMeshPath path = new NavMeshPath();
        if (!NavMesh.CalculatePath(origin, hit.position, NavMesh.AllAreas, path)
            || path.status != NavMeshPathStatus.PathComplete)
            return false;

        validPoint = hit.position;
        return HorizontalDistance(origin, validPoint) >= 0.6f;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}
