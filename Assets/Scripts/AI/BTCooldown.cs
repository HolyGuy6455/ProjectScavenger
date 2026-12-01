using System;
using UnityEngine;

[Serializable]
public class BTCooldown : BTNode
{
    [SerializeReference]
    public BTNode child;

    public float cooldownSeconds = 5f;
    public bool startOnSuccessOnly = true;
    [Tooltip("선택적 Blackboard Numeric 키. 지정하면 같은 키를 쓰는 여러 BTCooldown 노드가 쿨타임을 공유합니다.")]
    public string sharedCooldownKey = "";

    [NonSerialized] private float _readyTime;
    [NonSerialized] private bool _isChildRunning;

    public float RemainingCooldown => Mathf.Max(0f, _readyTime - Time.time);
    public bool IsOnCooldown => !_isChildRunning && Time.time < _readyTime;

    public float GetRemainingCooldown(AIBrain brain) => Mathf.Max(0f, GetReadyTime(brain) - Time.time);
    public bool IsOnCooldownFor(AIBrain brain) => !_isChildRunning && Time.time < GetReadyTime(brain);

    public BTCooldown()
    {
        nodeName = "Cooldown";
    }

    public BTCooldown(BTNode child, float cooldownSeconds = 5f, bool startOnSuccessOnly = true, string sharedCooldownKey = "")
    {
        nodeName = "Cooldown";
        this.child = child;
        this.cooldownSeconds = cooldownSeconds;
        this.startOnSuccessOnly = startOnSuccessOnly;
        this.sharedCooldownKey = sharedCooldownKey;
    }

    public void ClearCooldown(AIBrain brain = null)
    {
        SetReadyTime(brain, 0f);
    }

    public override void ResetState()
    {
        base.ResetState();
        _isChildRunning = false;
        child?.ResetState();
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (child == null)
        {
            _isChildRunning = false;
            state = NodeState.FAILURE;
            return state;
        }

        if (!_isChildRunning && Time.time < GetReadyTime(brain))
        {
            state = NodeState.FAILURE;
            return state;
        }

        NodeState result = child.Evaluate(brain);
        if (result == NodeState.RUNNING)
        {
            _isChildRunning = true;
            state = NodeState.RUNNING;
            return state;
        }

        _isChildRunning = false;
        if (result == NodeState.SUCCESS || !startOnSuccessOnly)
        {
            SetReadyTime(brain, Time.time + Mathf.Max(0f, cooldownSeconds));
        }

        state = result;
        return state;
    }

    private float GetReadyTime(AIBrain brain)
    {
        if (!string.IsNullOrEmpty(sharedCooldownKey) && brain != null)
        {
            var shared = brain.GetVariable<BTSharedNumeric>(sharedCooldownKey);
            if (shared != null) return (float)shared.value;
        }
        return _readyTime;
    }

    private void SetReadyTime(AIBrain brain, float readyTime)
    {
        _readyTime = readyTime;
        if (!string.IsNullOrEmpty(sharedCooldownKey) && brain != null)
        {
            var shared = brain.GetVariable<BTSharedNumeric>(sharedCooldownKey);
            if (shared != null) shared.value = readyTime;
        }
    }
}
