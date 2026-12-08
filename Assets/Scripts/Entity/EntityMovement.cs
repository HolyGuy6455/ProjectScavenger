using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class EntityMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float rotationSpeed = 720f;
    [SerializeField] private float stoppingDistance = 0.1f;
    [SerializeField]
    [Tooltip("활성화하면 이동 방향을 바라봅니다. 비활성화하면 SetLookAtPosition으로 지정한 월드 위치를 바라봅니다.")]
    private bool syncMovementAndFacing = true;

    private Rigidbody _rb;
    private Vector3 _targetPosition;
    private bool _isMoving = false;
    
    // 길찾기용 변수
    private Queue<Vector3> _pathCorners = new Queue<Vector3>();
    private bool _isSmartMoving = false;

    // 방향 기반 이동 (스킬용)
    private bool _isMovingInDirection = false;
    private Vector3 _moveDirection;
    private float _customSpeed;

    // 넉백/밀침 처리용
    private Vector3 _knockbackDirection;
    private float _knockbackSpeed;
    private float _knockbackEndTime;

    private Vector3 _lookAtPosition;
    private bool _hasLookAtPosition;
    private float _activeSpeedOverride = -1f;
    private BuffController _buffController;

    /// <summary>이동 방향을 바라볼지, 별도 위치를 바라볼지 설정합니다.</summary>
    public bool SyncMovementAndFacing
    {
        get => syncMovementAndFacing;
        set => syncMovementAndFacing = value;
    }

    public bool IsMoving => _isMoving || _isMovingInDirection;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _buffController = GetComponent<BuffController>();
        // Rigidbody 설정 (물리 충돌 등 원치 않는 회전 방지)
        _rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
    }

    private float GetMoveSpeedMultiplier()
    {
        if (_buffController == null) return 1f;
        return Mathf.Max(0.1f, _buffController.GetTotalMoveSpeedMultiplier(0));
    }

    /// <summary>별도 시선 대상을 해제합니다. 동기화가 꺼져 있으면 현재 방향을 유지합니다.</summary>
    public void ClearLookAtPosition()
    {
        _hasLookAtPosition = false;
    }


    /// <summary>
    /// 외부(AI 등)에서 목표 좌표를 지정해 장애물을 무시하고 직진합니다.
    /// </summary>
    public void DumbMoveTo(Vector3 targetPos, float speedOverride = -1f)
    {
        _targetPosition = targetPos;
        _activeSpeedOverride = speedOverride;
        _isMoving = true;
        _isSmartMoving = false;
        _isMovingInDirection = false;
    }

    /// <summary>
    /// 완전한 NavMesh 경로가 있으면 이동합니다. 경로가 없거나 끊겨 있으면 정지하고 false를 반환합니다.
    /// </summary>
    public bool SmartMoveTo(Vector3 targetPos, float speedOverride = -1f)
    {
        NavMeshPath path = new NavMeshPath();
        if (!NavMesh.CalculatePath(_rb.position, targetPos, NavMesh.AllAreas, path)
            || path.status != NavMeshPathStatus.PathComplete)
        {
            Stop();
            return false;
        }

        var corners = path.corners;
        if (corners.Length < 2)
        {
            Stop();
            return false;
        }

        _pathCorners.Clear();
        // 0번은 현재 위치이므로 다음 지점부터 이동합니다.
        for (int i = 1; i < corners.Length; i++)
            _pathCorners.Enqueue(corners[i]);

        _activeSpeedOverride = speedOverride;
        _isMoving = true;
        _isSmartMoving = true;
        _isMovingInDirection = false;
        _targetPosition = _pathCorners.Dequeue();
        return true;
    }

    /// <summary>
    /// 목표물이 아닌 특정 방향으로 지정된 속도로 이동시킵니다. (돌진 스킬 등에 사용)
    /// </summary>
    public void MoveInDirection(Vector3 direction, float speed)
    {
        _moveDirection = direction.normalized;
        _customSpeed = speed;
        _isMovingInDirection = true;
        _isMoving = false;
    }

    /// <summary>
    /// 이동을 멈춥니다.
    /// </summary>
    public void Stop()
    {
        _isMoving = false;
        _isSmartMoving = false;
        _pathCorners.Clear();
        _isMovingInDirection = false;
        _activeSpeedOverride = -1f;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
    }

    /// <summary>
    /// 별도로 바라볼 월드 위치를 설정합니다.
    /// SyncMovementAndFacing이 false일 때 이동 중이나 정지 중에도 적용됩니다.
    /// </summary>
    public void SetLookAtPosition(Vector3 worldPosition)
    {
        _lookAtPosition = worldPosition;
        _hasLookAtPosition = true;
    }


    /// <summary>
    /// 외부 충격으로 대상을 지정 방향으로 잠시 밀어냅니다.
    /// </summary>
    public void ApplyKnockback(Vector3 direction, float speed, float duration)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.0001f || speed <= 0f || duration <= 0f) return;
        _knockbackDirection = direction.normalized;
        _knockbackSpeed = speed;
        _knockbackEndTime = Time.time + duration;
    }

    private void FixedUpdate()
    {
        if (Time.time < _knockbackEndTime)
        {
            _rb.MovePosition(_rb.position + _knockbackDirection * (_knockbackSpeed * Time.fixedDeltaTime));
            return;
        }

        Vector3 movementDirection = Vector3.zero;

        if (_isMovingInDirection)
        {
            movementDirection = _moveDirection;
            movementDirection.y = 0f;
            _rb.MovePosition(_rb.position + movementDirection * (_customSpeed * GetMoveSpeedMultiplier() * Time.fixedDeltaTime));
        }
        else if (_isMoving)
        {
            Vector3 dir = _targetPosition - _rb.position;
            dir.y = 0f;

            if (dir.magnitude <= stoppingDistance)
            {
                if (_isSmartMoving && _pathCorners.Count > 0)
                {
                    _targetPosition = _pathCorners.Dequeue();
                }
                else
                {
                    Stop();
                }
            }
            else
            {
                movementDirection = dir.normalized;
                float currentSpeed = _activeSpeedOverride > 0f ? _activeSpeedOverride : moveSpeed;
                _rb.MovePosition(_rb.position + movementDirection * (currentSpeed * GetMoveSpeedMultiplier() * Time.fixedDeltaTime));
            }
        }

        UpdateFacing(movementDirection);
    }


    private void UpdateFacing(Vector3 movementDirection)
    {
        Vector3 facingDirection;
        if (syncMovementAndFacing)
        {
            facingDirection = movementDirection;
        }
        else if (_hasLookAtPosition)
        {
            facingDirection = _lookAtPosition - _rb.position;
        }
        else
        {
            return;
        }

        facingDirection.y = 0f;
        if (facingDirection.sqrMagnitude <= 0.001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(facingDirection);
        _rb.rotation = Quaternion.RotateTowards(
            _rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
    }
}
