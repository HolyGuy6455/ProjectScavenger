using Scavenger.Environment;
using UnityEngine;

/// <summary>
/// 곡사탄 및 투척 스킬의 지면 탐색, 천장(ObscurableCeiling) 무시, 실내 세로 벽 차단 판정을 공통 제공합니다.
/// </summary>
public static class ParabolicObstacleUtility
{
    public const float WallBlockProbeHeight = 2.35f;

    private const float CeilingMinHeight = 2.2f;
    private const float FullWallMinTopY = 2.6f;
    private const float FullWallMaxBottomY = 2.2f;

    private static int GetWaterLayer() => LayerMask.NameToLayer("Water");

    public static bool IsOverheadCeiling(Collider col, Vector3 hitNormal)
    {
        if (col == null) return false;
        if (col.GetComponentInParent<ObscurableCeiling>() == null) return false;

        return col.bounds.min.y >= CeilingMinHeight || Mathf.Abs(hitNormal.y) >= 0.5f;
    }

    public static bool IsFullHeightVerticalWall(Collider col, Vector3 hitNormal)
    {
        if (col == null || col.isTrigger) return false;
        int waterLayer = GetWaterLayer();
        if (waterLayer >= 0 && col.gameObject.layer == waterLayer) return false;
        if (IsOverheadCeiling(col, hitNormal)) return false;
        if (Mathf.Abs(hitNormal.y) >= 0.5f) return false;
        if (Bullet.TryGetTarget(col.transform, out _)) return false;
        if (col.GetComponentInParent<ObstacleController>() != null) return false;
        if (col.GetComponentInParent<Char004ThrowArea>() != null) return false;

        return col.bounds.max.y >= FullWallMinTopY && col.bounds.min.y < FullWallMaxBottomY;
    }

    public static bool TrySampleGroundY(
        Vector3 xzPosition,
        float referenceY,
        Transform ignoreRoot,
        LayerMask layerMask,
        out float groundY)
    {
        Vector3 rayOrigin = new Vector3(xzPosition.x, referenceY + 10f, xzPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 20f, layerMask, QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestHeightDiff = float.PositiveInfinity;
        float bestY = referenceY;
        int waterLayer = GetWaterLayer();

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            Collider col = hit.collider;
            if (col == null || col.isTrigger) continue;
            if (waterLayer >= 0 && col.gameObject.layer == waterLayer) continue;
            if (ignoreRoot != null && col.transform.IsChildOf(ignoreRoot)) continue;
            if (hit.normal.y < 0.5f) continue;
            if (col.GetComponentInParent<ObscurableCeiling>() != null) continue;
            if (Bullet.TryGetTarget(col.transform, out _)) continue;
            if (col.GetComponentInParent<Char004ThrowArea>() != null) continue;

            float heightDiff = Mathf.Abs(hit.point.y - referenceY);
            if (heightDiff < bestHeightDiff)
            {
                bestHeightDiff = heightDiff;
                bestY = hit.point.y;
                found = true;
            }
        }

        groundY = bestY;
        return found;
    }

    public static bool TryCheckParabolicWallBlock(
        Vector3 from,
        Vector3 to,
        float radius,
        LayerMask layerMask,
        Transform ignoreRoot,
        Transform ignoreOwner,
        out RaycastHit nearestWallHit)
    {
        nearestWallHit = default;

        Vector3 horizDelta = new Vector3(to.x - from.x, 0f, to.z - from.z);
        float horizDist = horizDelta.magnitude;
        if (horizDist <= 0.00001f) return false;

        Vector3 origin;
        Vector3 dir;
        float dist;

        if (from.y > WallBlockProbeHeight || to.y > WallBlockProbeHeight)
        {
            origin = new Vector3(from.x, WallBlockProbeHeight, from.z);
            dir = horizDelta / horizDist;
            dist = horizDist;
        }
        else
        {
            Vector3 delta = to - from;
            dist = delta.magnitude;
            if (dist <= 0.00001f) return false;
            origin = from;
            dir = delta / dist;
        }

        RaycastHit[] hits = Physics.SphereCastAll(origin, radius, dir, dist, layerMask, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            Collider col = hit.collider;
            if (col == null || col.isTrigger) continue;
            if (ignoreRoot != null && col.transform.IsChildOf(ignoreRoot)) continue;
            if (ignoreOwner != null && col.transform.IsChildOf(ignoreOwner)) continue;

            Health h = col.GetComponentInParent<Health>();
            if (h != null && (h.IsDead || h.CurrentHealth <= 0f)) continue;

            if (!IsFullHeightVerticalWall(col, hit.normal)) continue;

            if (hit.distance < nearestDistance)
            {
                nearestDistance = hit.distance;
                nearestWallHit = hit;
            }
        }

        return nearestWallHit.collider != null;
    }
}
