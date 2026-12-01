using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class BTRandomSelector : BTNode
{
    [SerializeReference]
    public List<BTNode> children = new List<BTNode>();

    public bool avoidImmediateRepeat = true;

    [NonSerialized] private bool _hasRunningChild;
    [NonSerialized] private int _runningChildIndex;
    [NonSerialized] private bool _hasLastSucceeded;
    [NonSerialized] private int _lastSucceededIndex;
    [NonSerialized] private List<int> _candidateIndices;

    public BTRandomSelector()
    {
        nodeName = "Random Selector";
    }

    public BTRandomSelector(List<BTNode> children, bool avoidImmediateRepeat = true)
    {
        nodeName = "Random Selector";
        this.children = children ?? new List<BTNode>();
        this.avoidImmediateRepeat = avoidImmediateRepeat;
    }

    public override void ResetState()
    {
        base.ResetState();
        _hasRunningChild = false;
        _runningChildIndex = 0;

        if (children == null) return;
        foreach (var child in children)
        {
            if (child != null) child.ResetState();
        }
    }

    public override NodeState Evaluate(AIBrain brain)
    {
        if (children == null || children.Count == 0)
        {
            _hasRunningChild = false;
            state = NodeState.FAILURE;
            return state;
        }

        if (_hasRunningChild)
        {
            if (_runningChildIndex >= 0 && _runningChildIndex < children.Count && children[_runningChildIndex] != null)
            {
                NodeState runningResult = children[_runningChildIndex].Evaluate(brain);
                if (runningResult == NodeState.RUNNING)
                {
                    state = NodeState.RUNNING;
                    return state;
                }

                _hasRunningChild = false;
                if (runningResult == NodeState.SUCCESS)
                {
                    _hasLastSucceeded = true;
                    _lastSucceededIndex = _runningChildIndex;
                }

                state = runningResult;
                return state;
            }

            _hasRunningChild = false;
        }

        _candidateIndices ??= new List<int>();
        _candidateIndices.Clear();
        for (int i = 0; i < children.Count; i++)
        {
            _candidateIndices.Add(i);
        }

        for (int i = _candidateIndices.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            int temp = _candidateIndices[i];
            _candidateIndices[i] = _candidateIndices[swapIndex];
            _candidateIndices[swapIndex] = temp;
        }

        if (avoidImmediateRepeat && children.Count > 1 && _hasLastSucceeded
            && _lastSucceededIndex >= 0 && _lastSucceededIndex < children.Count)
        {
            int repeatPos = _candidateIndices.IndexOf(_lastSucceededIndex);
            if (repeatPos >= 0 && repeatPos < _candidateIndices.Count - 1)
            {
                _candidateIndices.RemoveAt(repeatPos);
                _candidateIndices.Add(_lastSucceededIndex);
            }
        }

        for (int i = 0; i < _candidateIndices.Count; i++)
        {
            int idx = _candidateIndices[i];
            BTNode child = children[idx];
            if (child == null) continue;

            switch (child.Evaluate(brain))
            {
                case NodeState.RUNNING:
                    _hasRunningChild = true;
                    _runningChildIndex = idx;
                    state = NodeState.RUNNING;
                    return state;
                case NodeState.SUCCESS:
                    _hasLastSucceeded = true;
                    _lastSucceededIndex = idx;
                    state = NodeState.SUCCESS;
                    return state;
                case NodeState.FAILURE:
                default:
                    continue;
            }
        }

        state = NodeState.FAILURE;
        return state;
    }
}
