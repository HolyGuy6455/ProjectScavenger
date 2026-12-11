using System;
using System.Collections;
using System.Collections.Generic;
using Scavenger.Audio;
using Scavenger.Manager;
using UnityEngine;

/// <summary>
/// char008(소나)의 궁극기 '초집중 청음' 제어 컴포넌트입니다.
/// - Intro (Ultimate): 시네마틱 카메라 + 집중 연출
/// - Marking: 자유 이동 + 부채꼴 조준선에 포착된 사선 통과 적을 순서대로 최대 N명 마킹
/// - PreFireDelay: 짧은 호흡 후 연속 사격 전환
/// - Firing: 자유 이동 유지 + 마킹 순번 라운드로빈으로 총 N발 연속 저격 (벽 충돌 허용)
/// </summary>
[DisallowMultipleComponent]
public sealed class Char008SonarUltimate : BaseUltimateSkill, ICharacterControlOverride
{
    public enum UltimatePhase
    {
        None = 0,
        Intro = 1,
        Marking = 2,
        PreFireDelay = 3,
        Firing = 4
    }

    [Header("Fallback & Tuning")]
    [SerializeField, Min(0.1f)] private float defaultMarkingDuration = 5f;
    [SerializeField, Min(1)] private int defaultMaxMarks = 3;
    [SerializeField, Min(1f)] private float defaultShotDamage = 80f;
    [SerializeField, Min(1f)] private float defaultMarkRange = 28f;
    [SerializeField, Min(0.05f)] private float defaultFireInterval = 0.42f;
    [SerializeField, Min(0f)] private float preFireDelaySeconds = 0.4f;
    [SerializeField, Min(0f)] private float postFireSettleSeconds = 0.15f;
    [SerializeField, Range(0f, 1f)] private float activeMoveSpeedMultiplier = 0.6f;
    [SerializeField, Min(1)] private int ultimateAmmoId = 14;
    [SerializeField, Min(1)] private int ultimateMagazineSize = 5;

    private UltimatePhase _phase = UltimatePhase.None;
    private bool _temporaryMagazineActive;
    private bool _earlyFireRequested;
    private Coroutine _sequenceRoutine;

    private PlayerController _player;
    private Health _health;
    private Shooter _shooter;
    private PlayerSkillController _skillRouter;
    private Char008MarkIndicatorUI _markUI;

    private float _markingDuration;
    private int _maxMarks;
    private float _shotDamage;
    private float _markRange;
    private float _fireInterval;

    private Transform _currentFiringTarget;
    private readonly List<Char008MarkIndicatorUI.TargetEntry> _markedTargets =
        new List<Char008MarkIndicatorUI.TargetEntry>(8);
    private int[] _remainingShotsPerIndex = Array.Empty<int>();

    public UltimatePhase CurrentPhase => _phase;
    public int MarkedCount => _markedTargets.Count;
    public override bool IsPresentationPlaying => base.IsPresentationPlaying || _phase != UltimatePhase.None;

    // ICharacterControlOverride 구현
    public bool IsControlOverrideActive =>
        _phase == UltimatePhase.Marking || _phase == UltimatePhase.PreFireDelay || _phase == UltimatePhase.Firing;
    public bool BlocksCharacterSwitch => _phase != UltimatePhase.None;
    public bool BlocksRoll => _phase == UltimatePhase.Intro;
    public bool BlocksHitAnimation => _phase == UltimatePhase.Intro;
    public bool IsDeferringDeathAnimation => false;

    /// <summary>마킹된 인원 수와 총 발사 수에 따른 라운드로빈 타겟 인덱스 순서를 생성합니다.</summary>
    public static List<int> BuildRoundRobinSchedule(int markedCount, int maxShots)
    {
        var schedule = new List<int>(Mathf.Max(0, maxShots));
        if (markedCount <= 0 || maxShots <= 0) return schedule;
        for (int i = 0; i < maxShots; i++)
        {
            schedule.Add(i % markedCount);
        }
        return schedule;
    }

    private void OnEnable()
    {
        CacheOwnerComponents();
        BindAimReleaseListener(true);
        if (_skillRouter != null) _skillRouter.ActiveActionsCancelled += AbortUltimate;
    }

    protected override void OnDisable()
    {
        BindAimReleaseListener(false);
        if (_skillRouter != null) _skillRouter.ActiveActionsCancelled -= AbortUltimate;
        AbortUltimate();
        base.OnDisable();
    }

    public override void CancelPresentation()
    {
        AbortUltimate();
        base.CancelPresentation();
    }

    public override void OnServerBegin(SkillData data) => base.OnServerBegin(data);

    public override void OnServerExecute(SkillData data, int eventId)
    {
        // 연속 저격 발사는 Char008SonarUltimate의 Owner 루틴이 Shooter.FireBonusShot을 통해 서버로 요청합니다.
    }

    public override void OnClientExecute(SkillData data, bool isOwner)
    {
        if (IsPresentationPlaying) return;

        CacheOwnerComponents();
        BindAimReleaseListener(true);
        ResolveParameters(data);

        int previousVersion = PresentationVersion;
        base.OnClientExecute(data, isOwner);
        if (!base.IsPresentationPlaying || PresentationVersion == previousVersion) return;

        _phase = UltimatePhase.Intro;
        _player?.SetCinematicInputLocked(this, true);
        _player?.StopWeaponForSkillAim();
    }

    protected override void OnUltimateCinematicEndClient()
    {
        _player?.SetCinematicInputLocked(this, false);

        if (_player != null && _player.IsOwner && !IsPlayerUnavailable())
        {
            _sequenceRoutine = StartCoroutine(MarkAndExecuteRoutine());
        }
        else
        {
            _phase = UltimatePhase.None;
        }
    }

    protected override void OnUltimateCinematicCancelledClient()
    {
        AbortUltimate();
    }

    public bool TryOverrideMovement(
        PlayerController player,
        Rigidbody rb,
        Vector2 rawMoveInput,
        float baseMoveSpeed,
        float fixedDeltaTime,
        out Vector3 worldMoveDirection,
        out Vector2 animInput)
    {
        if (player == null || rb == null)
        {
            worldMoveDirection = Vector3.zero;
            animInput = Vector2.zero;
            return false;
        }

        float multiplier = Mathf.Clamp01(activeMoveSpeedMultiplier);
        worldMoveDirection = new Vector3(rawMoveInput.x, 0f, rawMoveInput.y);
        player.MoveWithCollision(worldMoveDirection * (baseMoveSpeed * multiplier * fixedDeltaTime));

        Vector3 localMoveDir = player.transform.InverseTransformDirection(worldMoveDirection) * multiplier;
        animInput = new Vector2(localMoveDir.x, localMoveDir.z);
        return true;
    }

    public bool TryOverrideAimAndRotation(
        PlayerController player,
        Rigidbody rb,
        Vector3 worldMoveDirection,
        Vector2 rotationInput,
        float baseRotationSpeed,
        float fixedDeltaTime)
    {
        if (player == null || rb == null) return false;

        if (_shooter != null && _shooter.IsTriggerPulled)
        {
            _shooter.SetTrigger(false);
        }

        Vector3 lookDir = Vector3.zero;
        float turnSpeed = baseRotationSpeed;

        if (_phase == UltimatePhase.Marking)
        {
            if (rotationInput.sqrMagnitude > 0.001f)
            {
                Vector3 inputDir = new Vector3(rotationInput.x, 0f, rotationInput.y).normalized;
                float scaledRadius = _markRange * Mathf.Clamp01(rotationInput.magnitude);
                float searchAngle = (_shooter != null && _shooter.CurrentAmmoData != null && _shooter.CurrentAmmoData.SearchAngle > 0f)
                    ? _shooter.CurrentAmmoData.SearchAngle
                    : 20f;

                Transform lastVisible = ScanAndMarkEnemiesInSector(player, rb, inputDir, scaledRadius, searchAngle);
                player.SectorIndicator?.DrawSector(scaledRadius, searchAngle, inputDir, lastVisible);
                lookDir = inputDir;
            }
            else
            {
                player.SectorIndicator?.Hide();
                if (worldMoveDirection.sqrMagnitude > 0.001f)
                    lookDir = worldMoveDirection;
            }
        }
        else if (_phase == UltimatePhase.PreFireDelay)
        {
            player.SectorIndicator?.Hide();
            Transform firstAlive = FindFirstAliveMarkedTransform();
            if (firstAlive != null)
            {
                Vector3 toFirst = firstAlive.position - rb.position;
                toFirst.y = 0f;
                if (toFirst.sqrMagnitude > 0.001f) lookDir = toFirst.normalized;
            }
            else if (worldMoveDirection.sqrMagnitude > 0.001f)
            {
                lookDir = worldMoveDirection;
            }
        }
        else if (_phase == UltimatePhase.Firing)
        {
            player.SectorIndicator?.Hide();
            turnSpeed = baseRotationSpeed * 3f;
            if (_currentFiringTarget != null)
            {
                Vector3 toTarget = _currentFiringTarget.position - rb.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.001f) lookDir = toTarget.normalized;
            }
            else if (worldMoveDirection.sqrMagnitude > 0.001f)
            {
                lookDir = worldMoveDirection;
            }
        }

        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir, Vector3.up);
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, targetRot, turnSpeed * fixedDeltaTime));
        }
        return true;
    }

    public void OnBeforeRoll(PlayerController player)
    {
        // 자유 이동·구르기 시 마킹 상태를 유지합니다.
    }

    public void OnCharacterCollision(PlayerController player, Collision collision)
    {
    }

    public bool TryHandleCustomDeathSequence(PlayerController player, Action playDefaultDeath) => false;

    private IEnumerator MarkAndExecuteRoutine()
    {
        _phase = UltimatePhase.Marking;
        if (_player != null)
        {
            SoundManager.PlayAt(SoundKey.SonarPulse, _player.transform.position);
        }
        _earlyFireRequested = false;
        _markedTargets.Clear();
        _currentFiringTarget = null;
        EnsureMarkUI();

        AmmoData ultAmmo = DataManager.Instance != null ? DataManager.Instance.GetData<AmmoData>("Ammo", ultimateAmmoId) : null;
        if (_shooter != null && ultAmmo != null)
        {
            _temporaryMagazineActive = _shooter.BeginTemporaryMagazine(ultAmmo, ultimateMagazineSize);
        }

        float elapsed = 0f;
        while (elapsed < _markingDuration && !_earlyFireRequested)
        {
            if (IsPlayerUnavailable())
            {
                AbortUltimate();
                yield break;
            }

            PruneDeadMarkedTargets();
            RefreshPlannedShotsArray();
            _markUI?.SyncMarks(_markedTargets, _remainingShotsPerIndex);
            _markUI?.SetStatus(_player.transform, $"LOCK {_markedTargets.Count}/{_maxMarks}  {Mathf.Max(0f, _markingDuration - elapsed):F1}s", true);

            elapsed += Time.deltaTime;
            yield return null;
        }

        PruneDeadMarkedTargets();
        if (_markedTargets.Count == 0 || IsPlayerUnavailable())
        {
            AbortUltimate();
            yield break;
        }

        _player?.SectorIndicator?.Hide();
        _phase = UltimatePhase.PreFireDelay;
        RefreshPlannedShotsArray();
        _markUI?.SyncMarks(_markedTargets, _remainingShotsPerIndex);
        _markUI?.SetStatus(_player.transform, "LOCKED!", true);

        yield return new WaitForSeconds(preFireDelaySeconds);
        if (IsPlayerUnavailable())
        {
            AbortUltimate();
            yield break;
        }

        _markUI?.SetStatus(_player.transform, string.Empty, false);
        _phase = UltimatePhase.Firing;

        int cursor = 0;
        for (int shot = 0; shot < _maxMarks; shot++)
        {
            if (IsPlayerUnavailable())
            {
                AbortUltimate();
                yield break;
            }

            int chosenIdx = FindNextAliveIndex(ref cursor);
            if (chosenIdx < 0) break;

            var entry = _markedTargets[chosenIdx];
            _currentFiringTarget = entry.Transform;

            Vector3 aimPoint = entry.Collider != null
                ? entry.Collider.bounds.center
                : entry.Transform.position + Vector3.up * 1.1f;

            Rigidbody rb = _player.GetComponent<Rigidbody>();
            Vector3 bodyPos = rb != null ? rb.position : _player.transform.position;
            Vector3 fireOrigin = (_shooter != null && _shooter.FirePoint != null)
                ? _shooter.FirePoint.position
                : bodyPos + Vector3.up * 0.8f;

            Vector3 flatFacing = aimPoint - bodyPos;
            flatFacing.y = 0f;
            if (flatFacing.sqrMagnitude > 0.0001f && rb != null)
            {
                rb.MoveRotation(Quaternion.LookRotation(flatFacing.normalized, Vector3.up));
            }

            Vector3 shotDir = (aimPoint - fireOrigin);
            Vector3 flatShotDir = shotDir;
            flatShotDir.y = 0f;
            if (flatFacing.sqrMagnitude > 0.0001f && Vector3.Dot(flatShotDir, flatFacing.normalized) <= 0.1f)
            {
                shotDir = aimPoint - new Vector3(bodyPos.x, fireOrigin.y, bodyPos.z);
            }
            if (shotDir.sqrMagnitude > 0.0001f && _shooter != null)
            {
                _shooter.FireBonusShot(shotDir.normalized, _shotDamage);
                SoundManager.PlayAt(SoundKey.SonarVolleyFire, fireOrigin);
            }

            if (_remainingShotsPerIndex != null && chosenIdx < _remainingShotsPerIndex.Length)
            {
                _remainingShotsPerIndex[chosenIdx] = Mathf.Max(0, _remainingShotsPerIndex[chosenIdx] - 1);
            }
            _markUI?.SyncMarks(_markedTargets, _remainingShotsPerIndex);
            _markUI?.FlashTarget(entry.Transform);

            if (shot < _maxMarks - 1)
            {
                yield return new WaitForSeconds(_fireInterval);
            }
        }

        yield return new WaitForSeconds(postFireSettleSeconds);
        AbortUltimate();
    }

    private Transform ScanAndMarkEnemiesInSector(
        PlayerController player,
        Rigidbody rb,
        Vector3 forwardDir,
        float radius,
        float angle)
    {
        Transform lastVisibleEnemy = null;
        Collider[] colliders = Physics.OverlapSphere(rb.position, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Vector3 rayOrigin = rb.position + Vector3.up * 0.5f;
        float halfAngle = angle * 0.5f;

        for (int c = 0; c < colliders.Length; c++)
        {
            Collider col = colliders[c];
            if (col == null || !col.CompareTag("Enemy")) continue;

            var targetHealth = col.GetComponentInParent<Health>();
            if (!IsAliveEntry(col.transform, targetHealth)) continue;

            Vector3 targetPos = col.bounds.center;
            Vector3 dirToTarget = targetPos - rb.position;
            dirToTarget.y = 0f;
            float distance = dirToTarget.magnitude;
            if (distance <= 0.001f) continue;

            if (Vector3.Angle(forwardDir, dirToTarget / distance) > halfAngle) continue;

            if (IsLineOfSightBlocked(player.transform.root, col, rayOrigin, targetPos)) continue;

            Transform enemyRoot = targetHealth != null ? targetHealth.transform : col.transform;
            lastVisibleEnemy = col.transform;

            if (_markedTargets.Count < _maxMarks && !ContainsTarget(enemyRoot))
            {
                _markedTargets.Add(new Char008MarkIndicatorUI.TargetEntry
                {
                    Transform = enemyRoot,
                    Collider = col,
                    Health = targetHealth
                });
                SoundManager.Play(SoundKey.SonarMark);
            }
        }

        return lastVisibleEnemy;
    }

    private static bool IsLineOfSightBlocked(Transform playerRoot, Collider targetCol, Vector3 rayOrigin, Vector3 targetPos)
    {
        Vector3 toTarget = targetPos - rayOrigin;
        float rayDist = toTarget.magnitude;
        if (rayDist <= 0.001f) return false;

        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, toTarget / rayDist, rayDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCol = hits[i].collider;
            if (hitCol == null || hitCol == targetCol || hitCol.transform.root == playerRoot) continue;
            if (hitCol.GetComponentInParent<IDamageable>() != null) continue;
            return true;
        }
        return false;
    }

    private bool ContainsTarget(Transform enemyRoot)
    {
        for (int i = 0; i < _markedTargets.Count; i++)
        {
            if (_markedTargets[i].Transform == enemyRoot) return true;
        }
        return false;
    }

    private void PruneDeadMarkedTargets()
    {
        for (int i = _markedTargets.Count - 1; i >= 0; i--)
        {
            if (!IsAliveEntry(_markedTargets[i].Transform, _markedTargets[i].Health))
            {
                _markedTargets.RemoveAt(i);
            }
        }
    }

    private void RefreshPlannedShotsArray()
    {
        int count = _markedTargets.Count;
        if (_remainingShotsPerIndex == null || _remainingShotsPerIndex.Length != count)
            _remainingShotsPerIndex = count > 0 ? new int[count] : Array.Empty<int>();
        else
            Array.Clear(_remainingShotsPerIndex, 0, count);

        var schedule = BuildRoundRobinSchedule(count, _maxMarks);
        for (int i = 0; i < schedule.Count; i++)
        {
            _remainingShotsPerIndex[schedule[i]]++;
        }
    }

    private int FindNextAliveIndex(ref int cursor)
    {
        int count = _markedTargets.Count;
        if (count == 0) return -1;

        for (int attempt = 0; attempt < count; attempt++)
        {
            int idx = (cursor + attempt) % count;
            var entry = _markedTargets[idx];
            if (IsAliveEntry(entry.Transform, entry.Health))
            {
                cursor = (idx + 1) % count;
                return idx;
            }
        }
        return -1;
    }

    private Transform FindFirstAliveMarkedTransform()
    {
        for (int i = 0; i < _markedTargets.Count; i++)
        {
            if (IsAliveEntry(_markedTargets[i].Transform, _markedTargets[i].Health))
                return _markedTargets[i].Transform;
        }
        return null;
    }

    private static bool IsAliveEntry(Transform tr, Health health)
    {
        if (tr == null || !tr.gameObject.activeInHierarchy) return false;
        if (health != null && (health.IsDead || health.CurrentHealth <= 0f)) return false;
        return true;
    }

    private void AbortUltimate()
    {
        if (_sequenceRoutine != null)
        {
            StopCoroutine(_sequenceRoutine);
            _sequenceRoutine = null;
        }

        _phase = UltimatePhase.None;
        _earlyFireRequested = false;
        _currentFiringTarget = null;
        _markedTargets.Clear();
        _remainingShotsPerIndex = Array.Empty<int>();

        _player?.SetCinematicInputLocked(this, false);
        _player?.SectorIndicator?.Hide();
        if (_markUI != null) _markUI.ClearAll();
        if (_temporaryMagazineActive)
        {
            _temporaryMagazineActive = false;
            _shooter?.EndTemporaryMagazine();
        }
    }

    private void ResolveParameters(SkillData data)
    {
        _markingDuration = data != null && data.duration > 0f ? data.duration : defaultMarkingDuration;
        float[] fv = data != null ? data.funcValue : null;
        _maxMarks = fv != null && fv.Length > 0 && fv[0] >= 1f ? Mathf.RoundToInt(fv[0]) : defaultMaxMarks;
        _shotDamage = fv != null && fv.Length > 1 && fv[1] > 0f ? fv[1] : defaultShotDamage;
        _markRange = fv != null && fv.Length > 2 && fv[2] > 0f ? fv[2] : defaultMarkRange;
        _fireInterval = fv != null && fv.Length > 3 && fv[3] > 0.05f ? fv[3] : defaultFireInterval;
    }

    private void BindAimReleaseListener(bool subscribe)
    {
        if (_player != null)
        {
            _player.AimPointerReleased -= HandleAimPointerReleased;
            if (subscribe)
            {
                _player.AimPointerReleased += HandleAimPointerReleased;
            }
        }
    }

    private void HandleAimPointerReleased(Vector2 finalInput)
    {
        if (_phase != UltimatePhase.Marking) return;

        PruneDeadMarkedTargets();
        if (_markedTargets.Count > 0)
        {
            _earlyFireRequested = true;
        }
    }

    private void CacheOwnerComponents()
    {
        if (_player == null) _player = GetComponentInParent<PlayerController>();
        if (_health == null) _health = _player != null ? _player.GetComponent<Health>() : GetComponentInParent<Health>();
        if (_shooter == null) _shooter = _player != null ? _player.GetComponent<Shooter>() : GetComponentInParent<Shooter>();
        if (_skillRouter == null) _skillRouter = _player != null ? _player.GetComponent<PlayerSkillController>() : GetComponentInParent<PlayerSkillController>();
    }

    private void EnsureMarkUI()
    {
        if (_markUI == null)
        {
            _markUI = GetComponent<Char008MarkIndicatorUI>() ?? gameObject.AddComponent<Char008MarkIndicatorUI>();
        }
    }

    private bool IsPlayerUnavailable()
    {
        return _player == null || _health == null
            || _player.IsDeathPresented || _health.IsDead || _health.CurrentHealth <= 0f
            || _health.IsClearProtected
            || (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentState != GameResultState.None);
    }
}
