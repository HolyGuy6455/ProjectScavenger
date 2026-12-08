using UnityEngine;

/// <summary>
/// 작업, 휴식, 춤, 놀람 등 비전투/감정 표현 애니메이션과 선택적 소품 표시를 제어하는 범용 스킬입니다.
/// </summary>
public class EnemyEmoteSkill : EnemySkill
{
    [SerializeField] private string skillId = "Emote";

    public override string SkillId => skillId;

    [Header("Emote Settings")]
    [SerializeField] private string emoteStateName = "Base Layer.Work";
    [SerializeField, Min(0.05f)] private float minDuration = 3.2f;
    [SerializeField, Min(0.05f)] private float maxDuration = 6.4f;
    [SerializeField] private bool faceTargetOnStart = false;
    [SerializeField] private bool stopMovementWhileExecuting = true;
    [SerializeField] private bool isInterruptible = true;

    public override bool IsInterruptible => isInterruptible;

    [Header("Optional Prop")]
    [Tooltip("지정한 애니메이션 재생 중에만 활성화할 소품 오브젝트 (네트워크 클라이언트 포함 동기화)")]
    [SerializeField] private GameObject activePropDuringEmote;

    private EntityMovement _movement;
    private Rigidbody _body;
    private Health _health;
    private EnemyAnimator _enemyAnimator;

    private float _endTime;

    private void Awake()
    {
        _movement = GetComponent<EntityMovement>();
        _body = GetComponent<Rigidbody>();
        _health = GetComponent<Health>();
        _enemyAnimator = GetComponent<EnemyAnimator>();
    }

    private void OnEnable()
    {
        if (_enemyAnimator != null)
        {
            _enemyAnimator.OnSkillAnimationStarted += HandleSkillAnimationStarted;
            _enemyAnimator.OnSkillAnimationEnded += HandleSkillAnimationEnded;
        }
    }

    private void OnDisable()
    {
        if (_enemyAnimator != null)
        {
            _enemyAnimator.OnSkillAnimationStarted -= HandleSkillAnimationStarted;
            _enemyAnimator.OnSkillAnimationEnded -= HandleSkillAnimationEnded;
        }
        CancelSkill();
        SetPropActive(false);
    }

    public override void ExecuteSkill(GameObject targetObj, Vector3 targetPos)
    {
        if (IsExecuting || !isActiveAndEnabled || !CanExecute()) return;

        IsExecuting = true;

        if (stopMovementWhileExecuting && _movement != null)
        {
            _movement.Stop();
        }

        if (faceTargetOnStart)
        {
            Vector3 lookTarget = targetObj != null ? targetObj.transform.position : targetPos;
            if (lookTarget != Vector3.zero)
            {
                Vector3 dir = lookTarget - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    Quaternion rot = Quaternion.LookRotation(dir.normalized);
                    if (_body != null) _body.rotation = rot;
                    else transform.rotation = rot;
                }
            }
        }

        float duration = Random.Range(minDuration, Mathf.Max(minDuration, maxDuration));
        _endTime = Time.time + duration;

        if (_enemyAnimator != null && !string.IsNullOrEmpty(emoteStateName))
        {
            _enemyAnimator.PlaySkillAnimation(emoteStateName);
        }
        else
        {
            SetPropActive(true);
        }
    }

    private bool CanExecute()
    {
        return _health != null && _health.IsSpawned && _health.IsServer && !_health.IsDead;
    }

    private void Update()
    {
        if (!IsExecuting) return;
        if (!CanExecute() || Time.time >= _endTime)
        {
            CancelSkill();
        }
    }

    public override void CancelSkill()
    {
        if (!IsExecuting) return;

        IsExecuting = false;
        SetPropActive(false);

        if (_enemyAnimator != null)
            _enemyAnimator.EndSkillAnimation();
    }

    private void HandleSkillAnimationStarted(string stateName)
    {
        bool isMine = !string.IsNullOrEmpty(emoteStateName) && stateName == emoteStateName;
        if (!isMine && IsExecuting)
        {
            IsExecuting = false;
        }
        SetPropActive(isMine);
    }

    private void HandleSkillAnimationEnded()
    {
        SetPropActive(false);
    }

    private void SetPropActive(bool active)
    {
        if (activePropDuringEmote != null && activePropDuringEmote.activeSelf != active)
        {
            activePropDuringEmote.SetActive(active);
        }
    }
}
