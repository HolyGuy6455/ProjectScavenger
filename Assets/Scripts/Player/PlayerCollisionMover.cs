using UnityEngine;

/// <summary>
/// CapsuleCast 기반 Collide & Slide(사전 차단)와 벽 관통/내부 침투 롤백 가드(사후 복귀)를 결합해
/// 플레이어의 벽뚫을 방지하는 이동 보조 클래스입니다.
/// </summary>
public sealed class PlayerCollisionMover
{
    private const float SkinWidth = 0.03f;
    private const float CastRadiusShrink = 0.015f;
    private const float StepOffset = 0.25f;
    private const float TopClearance = 0.05f;
    private const float WalkableSlopeNormalY = 0.64f;
    private const int MaxSlideIterations = 3;
    private const float EmbeddedCoreRadiusRatio = 0.72f;
    private const float MaxSoftDepenetration = 0.35f;
    private const float GroundedGapEpsilon = 0.05f;
    private const float GroundProbeStartOffset = 0.10f;
    private const float GroundProbeRadiusScale = 0.85f;
    private const float GroundStickMaxUpwardSpeed = 3.5f;

    private static readonly Vector3[] HorizontalProbeDirs =
    {
        new Vector3(1f, 0f, 0f),
        new Vector3(-1f, 0f, 0f),
        new Vector3(0f, 0f, 1f),
        new Vector3(0f, 0f, -1f),
        new Vector3(0.70710678f, 0f, 0.70710678f),
        new Vector3(-0.70710678f, 0f, 0.70710678f),
        new Vector3(0.70710678f, 0f, -0.70710678f),
        new Vector3(-0.70710678f, 0f, -0.70710678f),
    };

    private readonly RaycastHit[] _castHits = new RaycastHit[16];
    private readonly Collider[] _overlapCols = new Collider[16];

    private readonly Transform _ownerRoot;
    private readonly Rigidbody _rb;
    private readonly CapsuleCollider _capsule;
    private readonly int _blockingLayerMask;

    private Vector3 _lastSafePosition;
    private bool _hasSafePosition;
    private bool _wasGrounded;

    public PlayerCollisionMover(Transform ownerRoot, Rigidbody rb, CapsuleCollider capsule)
    {
        _ownerRoot = ownerRoot;
        _rb = rb;
        _capsule = capsule;

        int mask = ~0;
        mask = ExcludeLayer(mask, "UI");
        mask = ExcludeLayer(mask, "Ignore Raycast");
        mask = ExcludeLayer(mask, "TransparentFX");
        mask = ExcludeLayer(mask, "Player");
        mask = ExcludeLayer(mask, "Enemy");
        _blockingLayerMask = mask;
    }

    private static int ExcludeLayer(int mask, string layerName)
    {
        int layer = LayerMask.NameToLayer(layerName);
        return layer >= 0 ? mask & ~(1 << layer) : mask;
    }

    /// <summary>스폰/텔레포트 직후 안전 기준 좌표를 즉시 갱신합니다.</summary>
    public void NotifyTeleported(Vector3 worldPosition)
    {
        _lastSafePosition = worldPosition;
        _hasSafePosition = true;
        _wasGrounded = false;
    }

    /// <summary>안전 기준 좌표를 초기화합니다.</summary>
    public void ResetSafePosition()
    {
        _hasSafePosition = false;
        _wasGrounded = false;
    }

    internal static void ZeroHorizontalVelocity(Rigidbody rb)
    {
        if (rb == null || rb.isKinematic) return;
        Vector3 vel = rb.linearVelocity;
        if (vel.x != 0f || vel.z != 0f)
        {
            rb.linearVelocity = new Vector3(0f, vel.y, 0f);
        }
    }

    internal static void ApplyHorizontalDisplacement(Rigidbody rb, Vector3 startPos, Vector3 targetPos)
    {
        if (rb == null) return;
        if (rb.isKinematic || Time.fixedDeltaTime <= 0f)
        {
            rb.MovePosition(targetPos);
        }
        else
        {
            float invDt = 1f / Time.fixedDeltaTime;
            rb.linearVelocity = new Vector3(
                (targetPos.x - startPos.x) * invDt,
                rb.linearVelocity.y,
                (targetPos.z - startPos.z) * invDt);
        }
    }

    /// <summary>
    /// 수평 이동 벡터를 CapsuleCast Collide & Slide로 처리해 Rigidbody를 이동시킵니다.
    /// 이동 중 벽에 막히면 true와 첫 번째 충돌 정보를 반환합니다.
    /// </summary>
    public bool MoveWithCollision(Vector3 horizontalDisplacement, out RaycastHit firstWallHit)
    {
        firstWallHit = default;
        horizontalDisplacement.y = 0f;

        if (_rb == null)
        {
            return false;
        }

        if (horizontalDisplacement.sqrMagnitude < 1e-8f)
        {
            ZeroHorizontalVelocity(_rb);
            return false;
        }

        Vector3 startPos = _rb.position;
        Vector3 pos = startPos;

        if (TryResolveMinorOverlap(pos, out Vector3 depenPos))
        {
            Vector3 guardFrom = _hasSafePosition ? _lastSafePosition : startPos;
            if (!DidCrossBlockingWall(guardFrom, depenPos, out _))
            {
                pos = depenPos;
            }
        }

        bool hitAnyWall = false;
        bool hasFirstNormal = false;
        Vector3 firstNormal = Vector3.zero;
        Vector3 remaining = horizontalDisplacement;

        for (int iter = 0; iter < MaxSlideIterations; iter++)
        {
            float dist = remaining.magnitude;
            if (dist < 0.0005f)
            {
                break;
            }

            Vector3 dir = remaining / dist;
            GetSweepCapsule(pos, CastRadiusShrink, StepOffset, out Vector3 pBottom, out Vector3 pTop, out float castRadius);

            int hitCount = Physics.CapsuleCastNonAlloc(
                pBottom,
                pTop,
                castRadius,
                dir,
                _castHits,
                dist + SkinWidth,
                _blockingLayerMask,
                QueryTriggerInteraction.Ignore);

            bool foundHit = false;
            float bestDistance = float.PositiveInfinity;
            RaycastHit nearestHit = default;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _castHits[i];
                Collider col = h.collider;
                if (!IsBlockingCollider(col, pos.y))
                {
                    continue;
                }

                // Unity CapsuleCast 초기 겹침(distance == 0, point == Vector3.zero)에서는
                // hit.normal이 부정확하므로 ComputePenetration으로 실제 탈출 법선을 계산합니다.
                if (h.distance <= 0f && h.point == Vector3.zero)
                {
                    if (!TryComputeHorizontalSeparation(pos, col, out Vector3 outwardNormal, out _))
                    {
                        continue;
                    }

                    // 이미 벽에서 멀어지는 방향이라면 가두지 않고 통과시킵니다.
                    if (Vector3.Dot(dir, outwardNormal) >= 0f)
                    {
                        continue;
                    }

                    h.normal = outwardNormal;
                    h.distance = 0f;
                    h.point = pos;
                }
                else if (h.normal.y >= WalkableSlopeNormalY)
                {
                    continue;
                }

                if (h.distance < bestDistance)
                {
                    bestDistance = h.distance;
                    nearestHit = h;
                    foundHit = true;
                }
            }

            if (!foundHit)
            {
                pos += remaining;
                break;
            }

            if (!hitAnyWall)
            {
                hitAnyWall = true;
                firstWallHit = nearestHit;
            }

            float safeDist = Mathf.Max(0f, nearestHit.distance - SkinWidth);
            pos += dir * safeDist;

            Vector3 wallNormal = nearestHit.normal;
            wallNormal.y = 0f;
            if (wallNormal.sqrMagnitude < 0.0001f)
            {
                break;
            }
            wallNormal.Normalize();

            float leftoverDist = Mathf.Max(0f, dist - safeDist);
            Vector3 leftover = dir * leftoverDist;
            remaining = Vector3.ProjectOnPlane(leftover, wallNormal);
            remaining.y = 0f;

            if (Vector3.Dot(remaining, horizontalDisplacement) <= 0f)
            {
                break;
            }

            if (hasFirstNormal && Vector3.Dot(remaining, firstNormal) < -0.001f)
            {
                break;
            }

            if (!hasFirstNormal)
            {
                firstNormal = wallNormal;
                hasFirstNormal = true;
            }
        }

        // Guard C: 이동 결과가 벽을 가로질렀거나 코어가 벽 내부에 박히면 롤백합니다.
        if (DidCrossBlockingWall(startPos, pos, out RaycastHit crossHit))
        {
            if (!hitAnyWall)
            {
                hitAnyWall = true;
                firstWallHit = crossHit;
            }

            pos = (_hasSafePosition && IsCoreEmbeddedInWall(startPos)) ? _lastSafePosition : startPos;
        }
        else if (IsCoreEmbeddedInWall(pos) && !IsCoreEmbeddedInWall(startPos))
        {
            pos = startPos;
        }

        ApplyHorizontalDisplacement(_rb, startPos, pos);

        if (!IsCoreEmbeddedInWall(pos) && (!_hasSafePosition || !DidCrossBlockingWall(_lastSafePosition, pos, out _)))
        {
            _lastSafePosition = pos;
            _hasSafePosition = true;
        }

        return hitAnyWall;
    }

    /// <summary>
    /// 플레이어 전용 추가 중력과 경사/내리막 속도 기반 지면 밀착을 적용합니다.
    /// </summary>
    public void ApplyVerticalPhysics(
        float fixedDeltaTime,
        float extraGravity,
        float maxFallSpeed,
        float groundStickDistance,
        float groundStickSpeed)
    {
        if (_rb == null || _rb.isKinematic || !_rb.useGravity || fixedDeltaTime <= 0f)
        {
            _wasGrounded = false;
            return;
        }

        Vector3 pos = _rb.position;
        Vector3 vel = _rb.linearVelocity;
        bool hasGround = TryProbeWalkableGround(pos, groundStickDistance, out float groundGap);

        if (hasGround && groundGap <= GroundedGapEpsilon)
        {
            _wasGrounded = true;
            if (maxFallSpeed > 0f && vel.y < -maxFallSpeed)
            {
                _rb.linearVelocity = new Vector3(vel.x, -maxFallSpeed, vel.z);
            }
            return;
        }

        if (_wasGrounded
            && hasGround
            && groundStickDistance > GroundedGapEpsilon
            && groundGap <= groundStickDistance
            && vel.y <= GroundStickMaxUpwardSpeed)
        {
            float pullSpeed = Mathf.Max(groundStickSpeed, groundGap / fixedDeltaTime);
            if (maxFallSpeed > 0f)
            {
                pullSpeed = Mathf.Min(pullSpeed, maxFallSpeed);
            }
            _rb.linearVelocity = new Vector3(vel.x, Mathf.Min(vel.y, -pullSpeed), vel.z);
            _wasGrounded = true;
            return;
        }

        _wasGrounded = false;
        float nextVy = vel.y - Mathf.Max(0f, extraGravity) * fixedDeltaTime;
        if (maxFallSpeed > 0f && nextVy < -maxFallSpeed)
        {
            nextVy = -maxFallSpeed;
        }
        _rb.linearVelocity = new Vector3(vel.x, nextVy, vel.z);
    }

    private bool TryProbeWalkableGround(Vector3 pos, float stickDistance, out float groundGap)
    {
        groundGap = float.PositiveInfinity;
        GetCapsuleDimensions(out Vector3 localCenter, out float radius, out float halfHeight);

        float bottomY = (pos.y + localCenter.y) - halfHeight;
        float probeRadius = Mathf.Max(0.05f, radius * GroundProbeRadiusScale);
        Vector3 origin = new Vector3(
            pos.x + localCenter.x,
            bottomY + probeRadius + GroundProbeStartOffset,
            pos.z + localCenter.z);
        float maxDist = GroundProbeStartOffset + Mathf.Max(GroundedGapEpsilon, stickDistance);

        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            probeRadius,
            Vector3.down,
            _castHits,
            maxDist,
            _blockingLayerMask,
            QueryTriggerInteraction.Ignore);

        bool found = false;
        float bestDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = _castHits[i];
            if (!IsBlockingCollider(h.collider, pos.y)) continue;
            if (h.distance <= 0f && h.point == Vector3.zero) continue;
            if (h.normal.y < WalkableSlopeNormalY) continue;

            if (h.distance < bestDistance)
            {
                bestDistance = h.distance;
                found = true;
            }
        }

        if (found)
        {
            groundGap = Mathf.Max(0f, bestDistance - GroundProbeStartOffset);
        }
        return found;
    }

    /// <summary>
    /// 물리 겹침 해소나 외부 힘으로 플레이어가 벽을 가로질렀거나 내부에 끼었을 때 마지막 안전 좌표로 복귀시킵니다.
    /// </summary>
    public void ValidateAndEnforceSafePosition()
    {
        if (_rb == null || _rb.isKinematic)
        {
            return;
        }

        Vector3 currentPos = _rb.position;

        if (!_hasSafePosition)
        {
            if (!IsCoreEmbeddedInWall(currentPos))
            {
                _lastSafePosition = currentPos;
                _hasSafePosition = true;
            }
            return;
        }

        if (DidCrossBlockingWall(_lastSafePosition, currentPos, out _))
        {
            RollbackToSafePosition();
            return;
        }

        if (IsCoreEmbeddedInWall(currentPos))
        {
            if (TryResolveMinorOverlap(currentPos, out Vector3 pushed)
                && !DidCrossBlockingWall(_lastSafePosition, pushed, out _)
                && !IsCoreEmbeddedInWall(pushed))
            {
                _rb.position = pushed;
                _ownerRoot.position = pushed;
                _lastSafePosition = pushed;
                return;
            }

            RollbackToSafePosition();
            return;
        }

        _lastSafePosition = currentPos;
    }

    private void RollbackToSafePosition()
    {
        _rb.position = _lastSafePosition;
        _rb.linearVelocity = new Vector3(0f, Mathf.Min(0f, _rb.linearVelocity.y), 0f);
        if (_ownerRoot != null)
        {
            _ownerRoot.position = _lastSafePosition;
        }
    }

    private bool IsBlockingCollider(Collider col, float referenceCenterY)
    {
        if (col == null || !col.enabled || col.isTrigger)
        {
            return false;
        }

        if (_ownerRoot != null && col.transform.root == _ownerRoot)
        {
            return false;
        }

        if (_capsule != null && Physics.GetIgnoreCollision(_capsule, col))
        {
            return false;
        }

        if (col.GetComponentInParent<PlayerController>() != null)
        {
            return false;
        }

        if (col.GetComponentInParent<EnemyController>() != null)
        {
            return false;
        }

        if (col.GetComponentInParent<Bullet>() != null)
        {
            return false;
        }

        if (col.GetComponentInParent<Scavenger.Environment.ObscurableCeiling>() != null
            && col.bounds.min.y >= referenceCenterY + 0.5f)
        {
            return false;
        }

        return true;
    }

    private void GetCapsuleDimensions(out Vector3 localCenter, out float radius, out float halfHeight)
    {
        Vector3 lossyScale = _ownerRoot != null ? _ownerRoot.lossyScale : Vector3.one;
        float horizScale = Mathf.Max(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.z));
        float vertScale = Mathf.Abs(lossyScale.y);

        if (_capsule != null)
        {
            localCenter = Vector3.Scale(_capsule.center, lossyScale);
            radius = Mathf.Max(0.05f, _capsule.radius * horizScale);
            halfHeight = Mathf.Max(radius, _capsule.height * 0.5f * vertScale);
        }
        else
        {
            localCenter = Vector3.zero;
            radius = 0.5f * horizScale;
            halfHeight = 1f * vertScale;
        }
    }

    private void GetSweepCapsule(
        Vector3 rootPos,
        float radiusShrink,
        float bottomLift,
        out Vector3 pointBottom,
        out Vector3 pointTop,
        out float castRadius)
    {
        GetCapsuleDimensions(out Vector3 localCenter, out float radius, out float halfHeight);
        Vector3 worldCenter = rootPos + localCenter;

        castRadius = Mathf.Max(0.04f, radius - radiusShrink);
        float bottomY = worldCenter.y - halfHeight + bottomLift + castRadius;
        float topY = worldCenter.y + halfHeight - TopClearance - castRadius;
        if (topY < bottomY)
        {
            topY = bottomY;
        }

        pointBottom = new Vector3(worldCenter.x, bottomY, worldCenter.z);
        pointTop = new Vector3(worldCenter.x, topY, worldCenter.z);
    }

    private bool DidCrossBlockingWall(Vector3 from, Vector3 to, out RaycastHit blockingHit)
    {
        blockingHit = default;

        Vector3 horizDelta = new Vector3(to.x - from.x, 0f, to.z - from.z);
        float sqrMag = horizDelta.sqrMagnitude;
        if (sqrMag < 1e-6f)
        {
            return false;
        }

        float dist = Mathf.Sqrt(sqrMag);
        Vector3 dir = horizDelta / dist;

        GetCapsuleDimensions(out Vector3 localCenter, out _, out float halfHeight);
        float capsuleBottomY = from.y + localCenter.y - halfHeight;
        float capsuleTopY = from.y + localCenter.y + halfHeight - TopClearance;
        float probeY1 = Mathf.Clamp(capsuleBottomY + 0.45f, capsuleBottomY + 0.1f, capsuleTopY);
        float probeY2 = Mathf.Clamp(capsuleBottomY + 1.25f, capsuleBottomY + 0.1f, capsuleTopY);

        bool found = false;
        float bestDist = float.PositiveInfinity;

        ProbeSegmentAtHeight(from, probeY1, dir, dist, ref found, ref bestDist, ref blockingHit);
        if (Mathf.Abs(probeY2 - probeY1) > 0.05f)
        {
            ProbeSegmentAtHeight(from, probeY2, dir, dist, ref found, ref bestDist, ref blockingHit);
        }

        return found;
    }

    private void ProbeSegmentAtHeight(
        Vector3 from,
        float worldY,
        Vector3 dir,
        float dist,
        ref bool found,
        ref float bestDist,
        ref RaycastHit bestHit)
    {
        Vector3 origin = new Vector3(from.x, worldY, from.z);
        int hitCount = Physics.RaycastNonAlloc(
            origin,
            dir,
            _castHits,
            dist,
            _blockingLayerMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = _castHits[i];
            if (!IsBlockingCollider(h.collider, origin.y))
            {
                continue;
            }
            if (h.normal.y >= WalkableSlopeNormalY)
            {
                continue;
            }
            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                bestHit = h;
                found = true;
            }
        }
    }

    private bool IsCoreEmbeddedInWall(Vector3 rootPos)
    {
        if (_capsule == null)
        {
            return false;
        }

        GetCapsuleDimensions(out _, out float radius, out _);
        float shrink = radius * (1f - EmbeddedCoreRadiusRatio);
        GetSweepCapsule(rootPos, shrink, StepOffset, out Vector3 pBottom, out Vector3 pTop, out float coreRadius);

        int count = Physics.OverlapCapsuleNonAlloc(
            pBottom,
            pTop,
            coreRadius,
            _overlapCols,
            _blockingLayerMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider col = _overlapCols[i];
            if (!IsBlockingCollider(col, rootPos.y))
            {
                continue;
            }

            if (TryComputeColliderHorizontalSeparation(rootPos, col, radius, out _, out float sepDist)
                && sepDist > shrink)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryComputeHorizontalSeparation(Vector3 rootPos, Collider col, out Vector3 outwardNormal, out float separationDist)
    {
        GetCapsuleDimensions(out _, out float radius, out _);
        return TryComputeColliderHorizontalSeparation(rootPos, col, radius, out outwardNormal, out separationDist);
    }

    private bool TryComputeColliderHorizontalSeparation(
        Vector3 rootPos,
        Collider col,
        float capsuleRadius,
        out Vector3 outwardNormal,
        out float separationDist)
    {
        outwardNormal = Vector3.zero;
        separationDist = 0f;

        if (_capsule == null || col == null)
        {
            return false;
        }

        Quaternion rot = _ownerRoot != null ? _ownerRoot.rotation : Quaternion.identity;
        if (Physics.ComputePenetration(
            _capsule,
            rootPos,
            rot,
            col,
            col.transform.position,
            col.transform.rotation,
            out Vector3 sepDir,
            out float sepDist))
        {
            if (sepDir.y >= WalkableSlopeNormalY)
            {
                return false;
            }

            sepDir.y = 0f;
            if (sepDir.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            outwardNormal = sepDir.normalized;
            separationDist = sepDist;
            return true;
        }

        if (col is MeshCollider mc && !mc.convex)
        {
            return TryProbeNonConvexWallSeparation(rootPos, col, capsuleRadius, out outwardNormal, out separationDist);
        }

        return false;
    }

    private bool TryProbeNonConvexWallSeparation(
        Vector3 rootPos,
        Collider col,
        float capsuleRadius,
        out Vector3 outwardNormal,
        out float separationDist)
    {
        outwardNormal = Vector3.zero;
        separationDist = 0f;

        GetCapsuleDimensions(out Vector3 localCenter, out _, out float halfHeight);
        float capsuleBottomY = rootPos.y + localCenter.y - halfHeight;
        float capsuleTopY = rootPos.y + localCenter.y + halfHeight - TopClearance;
        float probeY1 = Mathf.Clamp(capsuleBottomY + 0.30f, capsuleBottomY + 0.1f, capsuleTopY);
        float probeY2 = Mathf.Clamp(capsuleBottomY + 0.90f, capsuleBottomY + 0.1f, capsuleTopY);

        // Pass 1: 플레이어 중심이 메시 바깥일 때 8방향 외곽 레이로 가장 가까운 벽면 탐색
        bool foundOutward = false;
        float nearestDist = float.PositiveInfinity;
        Vector3 bestNormal = Vector3.zero;

        ProbeOutwardAtHeight(col, rootPos, probeY1, capsuleRadius, ref foundOutward, ref nearestDist, ref bestNormal);
        if (Mathf.Abs(probeY2 - probeY1) > 0.05f)
        {
            ProbeOutwardAtHeight(col, rootPos, probeY2, capsuleRadius, ref foundOutward, ref nearestDist, ref bestNormal);
        }

        if (foundOutward)
        {
            outwardNormal = bestNormal;
            separationDist = Mathf.Max(0.001f, capsuleRadius - nearestDist);
            return true;
        }

        // Pass 2: 중심이 닫힌 Non-Convex 메시 내부에 들어가 뒷면이 무시된 경우 외부에서 안쪽으로 탐지
        if (_hasSafePosition && TryProbeSafeEntryNormal(col, rootPos, probeY2, probeY1, out Vector3 entryNormal))
        {
            outwardNormal = entryNormal;
            separationDist = capsuleRadius;
            return true;
        }

        if (TryProbeInwardAtHeight(col, rootPos, probeY2, capsuleRadius, out Vector3 inwardNormal)
            || (Mathf.Abs(probeY2 - probeY1) > 0.05f
                && TryProbeInwardAtHeight(col, rootPos, probeY1, capsuleRadius, out inwardNormal)))
        {
            outwardNormal = inwardNormal;
            separationDist = capsuleRadius;
            return true;
        }

        return false;
    }

    private static void ProbeOutwardAtHeight(
        Collider col,
        Vector3 rootPos,
        float worldY,
        float capsuleRadius,
        ref bool found,
        ref float nearestDist,
        ref Vector3 bestNormal)
    {
        Vector3 origin = new Vector3(rootPos.x, worldY, rootPos.z);
        for (int i = 0; i < HorizontalProbeDirs.Length; i++)
        {
            Vector3 dir = HorizontalProbeDirs[i];
            if (!col.Raycast(new Ray(origin, dir), out RaycastHit hit, capsuleRadius))
            {
                continue;
            }
            if (hit.normal.y >= WalkableSlopeNormalY)
            {
                continue;
            }

            Vector3 flatNormal = hit.normal;
            flatNormal.y = 0f;
            if (flatNormal.sqrMagnitude < 0.0001f)
            {
                continue;
            }
            flatNormal.Normalize();

            if (Vector3.Dot(flatNormal, dir) >= 0f)
            {
                continue;
            }

            if (hit.distance < nearestDist)
            {
                nearestDist = hit.distance;
                bestNormal = flatNormal;
                found = true;
            }
        }
    }

    private bool TryProbeSafeEntryNormal(
        Collider col,
        Vector3 rootPos,
        float primaryY,
        float secondaryY,
        out Vector3 entryNormal)
    {
        if (TryProbeSegmentForEntry(col, _lastSafePosition, rootPos, primaryY, out entryNormal))
        {
            return true;
        }
        if (Mathf.Abs(primaryY - secondaryY) > 0.05f
            && TryProbeSegmentForEntry(col, _lastSafePosition, rootPos, secondaryY, out entryNormal))
        {
            return true;
        }
        return false;
    }

    private static bool TryProbeSegmentForEntry(
        Collider col,
        Vector3 from,
        Vector3 to,
        float worldY,
        out Vector3 entryNormal)
    {
        entryNormal = Vector3.zero;
        Vector3 start = new Vector3(from.x, worldY, from.z);
        Vector3 delta = new Vector3(to.x - from.x, 0f, to.z - from.z);
        float dist = delta.magnitude;
        if (dist < 0.0005f)
        {
            return false;
        }

        if (!col.Raycast(new Ray(start, delta / dist), out RaycastHit hit, dist))
        {
            return false;
        }
        if (hit.normal.y >= WalkableSlopeNormalY)
        {
            return false;
        }

        Vector3 flatNormal = hit.normal;
        flatNormal.y = 0f;
        if (flatNormal.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        entryNormal = flatNormal.normalized;
        return true;
    }

    private static bool TryProbeInwardAtHeight(
        Collider col,
        Vector3 rootPos,
        float worldY,
        float capsuleRadius,
        out Vector3 inwardNormal)
    {
        inwardNormal = Vector3.zero;
        Vector3 center = new Vector3(rootPos.x, worldY, rootPos.z);
        float probeDist = capsuleRadius + 0.35f;

        for (int i = 0; i < HorizontalProbeDirs.Length; i++)
        {
            Vector3 dir = HorizontalProbeDirs[i];
            Vector3 outsideOrigin = center + dir * probeDist;
            if (!col.Raycast(new Ray(outsideOrigin, -dir), out RaycastHit hit, probeDist))
            {
                continue;
            }
            if (hit.normal.y >= WalkableSlopeNormalY)
            {
                continue;
            }

            Vector3 flatNormal = hit.normal;
            flatNormal.y = 0f;
            if (flatNormal.sqrMagnitude < 0.0001f)
            {
                continue;
            }
            flatNormal.Normalize();

            if (Vector3.Dot(flatNormal, dir) > 0.1f)
            {
                inwardNormal = flatNormal;
                return true;
            }
        }

        return false;
    }

    private bool TryResolveMinorOverlap(Vector3 rootPos, out Vector3 resolvedPos)
    {
        resolvedPos = rootPos;
        if (_capsule == null)
        {
            return false;
        }

        GetCapsuleDimensions(out _, out float radius, out _);
        GetSweepCapsule(rootPos, CastRadiusShrink, StepOffset, out Vector3 pBottom, out Vector3 pTop, out float castRadius);
        int count = Physics.OverlapCapsuleNonAlloc(
            pBottom,
            pTop,
            castRadius,
            _overlapCols,
            _blockingLayerMask,
            QueryTriggerInteraction.Ignore);

        Vector3 totalPush = Vector3.zero;

        for (int i = 0; i < count; i++)
        {
            Collider col = _overlapCols[i];
            if (!IsBlockingCollider(col, rootPos.y))
            {
                continue;
            }

            if (TryComputeColliderHorizontalSeparation(rootPos, col, radius, out Vector3 outwardNormal, out float sepDist))
            {
                totalPush += outwardNormal * sepDist;
            }
        }

        float pushMag = totalPush.magnitude;
        if (pushMag > 0.0001f && pushMag <= MaxSoftDepenetration)
        {
            resolvedPos = rootPos + totalPush;
            return true;
        }

        return false;
    }
}
