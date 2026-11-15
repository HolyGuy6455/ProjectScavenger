using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 서버에서 총성·폭발·발걸음 등 소음 자극을 반경 내 적 AI에게 전달합니다.
/// </summary>
public static class AINoiseSystem
{
    private static readonly HashSet<AIBrainStimulusLinker> NotifiedBuffer = new HashSet<AIBrainStimulusLinker>();

    public static int EmitNoise(Vector3 position, float radius, GameObject source = null)
    {
        if (radius <= 0f) return 0;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsServer)
            return 0;

        int count = 0;
        NotifiedBuffer.Clear();
        try
        {
            foreach (var candidate in Physics.OverlapSphere(position, radius,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!Bullet.TryGetTarget(candidate.transform, out var target) || target != BulletTarget.Enemy)
                    continue;

                var linker = candidate.GetComponentInParent<AIBrainStimulusLinker>();
                if (linker == null || !NotifiedBuffer.Add(linker))
                    continue;

                if (source != null && (linker.gameObject == source || source.transform.IsChildOf(linker.transform)))
                    continue;

                var brain = linker.GetComponent<AIBrain>();
                // 공격자 오브젝트만 처리하는 구형 AI의 피격 기억을 빈 소리 자극으로 덮어쓰지 않습니다.
                if (brain == null || brain.GetVariable<BTSharedNumeric>(linker.typeKey) == null
                    || brain.GetVariable<BTSharedVector3>(linker.positionKey) == null)
                    continue;

                if (linker.ReportStimulus(AIStimulusType.Noise, position, null))
                    count++;
            }
        }
        finally
        {
            NotifiedBuffer.Clear();
        }

        return count;
    }
}
