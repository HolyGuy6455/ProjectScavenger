using System;
using UnityEngine;

[Serializable]
public abstract class BTActionLogic
{
    public static bool IsDeadTarget(GameObject target)
    {
        if (target == null) return true;
        var health = target.GetComponentInParent<Health>();
        if (health != null && (health.IsDead || health.CurrentHealth <= 0f)) return true;
        var player = target.GetComponentInParent<PlayerController>();
        if (player != null && player.IsDeathPresented) return true;
        return false;
    }

    public virtual string GetDescription(AIBrain brain) { return "No description available."; }

    protected string GetKeyValueString<T>(AIBrain brain, string key) where T : BTSharedVariable
    {
        if (string.IsNullOrEmpty(key)) return "[비어있음]";
        if (brain == null) return key;
        var prop = brain.GetVariable<T>(key);
        if (prop == null) return key;

        if (prop is BTSharedNumeric num) return $"{key}({num.value})";
        if (prop is BTSharedBoolean bln) return $"{key}({bln.value})";
        if (prop is BTSharedGameObject go) return $"{key}({(go.value != null ? go.value.name : "null")})";
        if (prop is BTSharedString str) return $"{key}({str.value})";
        if (prop is BTSharedVector3 vec) return $"{key}({vec.value})";
        return key;
    }

    public virtual void ResetState() { }

    public abstract NodeState Evaluate(AIBrain brain);
}
