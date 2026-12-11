using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum AIAwarenessState : byte
{
    Unaware = 0,
    Suspicious = 1,
    Spotted = 2
}

public class AIBrain : NetworkBehaviour
{
    [SerializeReference]
    public BTNode rootNode;

    [SerializeReference]
    public List<BTSharedVariable> blackboard = new List<BTSharedVariable>();

    private readonly NetworkVariable<byte> _awarenessState = new NetworkVariable<byte>(
        (byte)AIAwarenessState.Unaware,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private readonly List<string> _suspiciousBoolKeys = new List<string>(4);
    private BTActFindTarget_LineOfSight _losNode;
    private bool _treeCached;

    public AIAwarenessState AwarenessState => (AIAwarenessState)_awarenessState.Value;

    private void Awake()
    {
        EnsureTreeCache();
    }

    private void OnDisable()
    {
        rootNode?.ResetState();

        if (IsServer && IsSpawned && _awarenessState.Value != (byte)AIAwarenessState.Unaware)
        {
            _awarenessState.Value = (byte)AIAwarenessState.Unaware;
        }
    }

    public bool TryGetVisionProfile(out float maxDistance, out float fieldOfView, out LayerMask obstacleLayer, out string targetTag)
    {
        EnsureTreeCache();
        if (_losNode == null)
        {
            maxDistance = 0f;
            fieldOfView = 0f;
            obstacleLayer = default;
            targetTag = null;
            return false;
        }

        maxDistance = _losNode.maxDistance;
        fieldOfView = _losNode.fieldOfView;
        obstacleLayer = _losNode.obstacleLayer;
        targetTag = _losNode.targetTag;
        return true;
    }

    public T GetVariable<T>(string key) where T : BTSharedVariable
    {
        if (blackboard == null) return null;
        foreach (var v in blackboard)
        {
            if (v.key == key && v is T typedVar)
            {
                return typedVar;
            }
        }
        return null;
    }

    private void Start()
    {
        // Now using the serialized rootNode created in the Editor.
        // We no longer hardcode the tree here.
    }

    private void Update()
    {
        if (!IsServer || Scavenger.Network.MatchStartCoordinator.IsWaitingForMatchStart) return; // 서버에서만 AI 로직 실행

        if (rootNode != null)
        {
            rootNode.Evaluate(this);
        }

        byte nextState = (byte)EvaluateAwarenessState();
        if (IsSpawned && _awarenessState.Value != nextState)
        {
            _awarenessState.Value = nextState;
        }
    }

    private void EnsureTreeCache()
    {
        if (_treeCached) return;
        _treeCached = true;
        _losNode = null;
        _suspiciousBoolKeys.Clear();
        CacheTreeNode(rootNode);
    }

    private void CacheTreeNode(BTNode node)
    {
        if (node == null) return;

        if (node is BTSelector selector && selector.children != null)
        {
            for (int i = 0; i < selector.children.Count; i++)
                CacheTreeNode(selector.children[i]);
            return;
        }

        if (node is BTSequence sequence && sequence.children != null)
        {
            for (int i = 0; i < sequence.children.Count; i++)
                CacheTreeNode(sequence.children[i]);
            return;
        }

        if (node is BTCooldown cooldown)
        {
            CacheTreeNode(cooldown.child);
            return;
        }

        if (node is BTRandomSelector randomSelector && randomSelector.children != null)
        {
            for (int i = 0; i < randomSelector.children.Count; i++)
                CacheTreeNode(randomSelector.children[i]);
            return;
        }

        if (node is BTAction action && action.logic != null)
        {
            if (action.logic is BTActFindTarget_LineOfSight los && _losNode == null)
            {
                _losNode = los;
            }
            else if (action.logic is BTActRememberStimulus stimulus)
            {
                AddSuspiciousKey(stimulus.hasPositionBoolKey);
                AddSuspiciousKey(stimulus.pendingBoolKey);
            }
        }
    }

    private void AddSuspiciousKey(string key)
    {
        if (!string.IsNullOrEmpty(key) && !_suspiciousBoolKeys.Contains(key))
            _suspiciousBoolKeys.Add(key);
    }

    private AIAwarenessState EvaluateAwarenessState()
    {
        EnsureTreeCache();

        if (_losNode != null && !string.IsNullOrEmpty(_losNode.outGameObjectKey))
        {
            var targetProp = GetVariable<BTSharedGameObject>(_losNode.outGameObjectKey);
            if (targetProp != null && !BTActionLogic.IsDeadTarget(targetProp.value))
                return AIAwarenessState.Spotted;
        }

        for (int i = 0; i < _suspiciousBoolKeys.Count; i++)
        {
            var boolProp = GetVariable<BTSharedBoolean>(_suspiciousBoolKeys[i]);
            if (boolProp != null && boolProp.value)
                return AIAwarenessState.Suspicious;
        }

        return AIAwarenessState.Unaware;
    }
}
