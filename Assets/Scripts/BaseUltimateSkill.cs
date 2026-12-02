using UnityEngine;
using System.Collections;
using Scavenger.Manager;

public abstract class BaseUltimateSkill : MonoBehaviour
{
    [Header("Cinematic Settings")]

    [Tooltip("시네마틱 연출 시간 (0 이하로 설정 시 애니메이션 길이를 자동 계산합니다)")]
    [SerializeField] protected float cinematicDuration = -1f;

    [Tooltip("궁극기 사용 중 메인 UI를 잠시 숨길지 여부입니다.")]
    [SerializeField] protected bool hideUIDuringUltimate = true;

    [Tooltip("궁극기 발동 시 재생할 필수 애니메이션 상태 이름")]
    [SerializeField] protected string ultimateAnimStateName = "Ultimate";

    protected SkillData currentData;
    private Coroutine presentationRoutine;
    private bool presentationPlaying;
    private bool presentationIsOwner;
    private CharacterAnimationPresenter animationPresenter;
    private CharacterCinematicController cinematicController;
    private Health cachedOwnerHealth;
    private int animationToken;
    private int cinematicToken;
    private bool hidUIDuringPresentation;
    private CameraFollow activeZoomCamera;

    protected CharacterCinematicController UltimateCinematicController
        => cinematicController != null ? cinematicController : (cinematicController = GetComponent<CharacterCinematicController>());

    public virtual bool IsPresentationPlaying => presentationPlaying;
    public SkillData CurrentData => currentData;
    public bool LastPresentationCompleted { get; private set; }
    public int PresentationVersion { get; private set; }

    protected Health ResolveOwnerHealth()
        => cachedOwnerHealth != null ? cachedOwnerHealth : (cachedOwnerHealth = GetComponentInParent<Health>());

    protected virtual void Awake()
    {
        // 시네마틱 카메라는 CharacterCinematicController에서 관리합니다.
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출할 트리거 함수입니다.
    /// 이 함수가 호출되면 클라이언트는 서버로 실제 로직 실행을 요청(RPC)합니다.
    /// 여러 개의 타이밍이 필요하다면 eventId로 구분합니다.
    /// </summary>
    public void TriggerAnimationEvent(int eventId = 0)
    {
        // 원격 캐릭터의 이벤트도 자신의 플레이어에게 전달합니다. 소유자만 RPC를 보냅니다.
        if (presentationPlaying)
            GetComponentInParent<PlayerSkillController>()?.OnUltimateAnimationEvent(eventId);
    }

    /// <summary>서버에서 이번 시전의 스킬 데이터를 보관하고 효과를 준비합니다.</summary>
    public virtual void OnServerBegin(SkillData data) => currentData = data;

    /// <summary>
    /// 클라이언트(모든 플레이어 화면)에서 실행되는 연출용 로직입니다.
    /// (파티클 재생, 시네마틱 카메라 켜기 등)
    /// </summary>
    public virtual void OnClientExecute(SkillData data, bool isOwner)
    {
        // A request already in transit must not start a new ultimate after the game ends.
        if (GameFlowManager.Instance != null
            && GameFlowManager.Instance.CurrentState != GameResultState.None) return;
        if (presentationPlaying)
        {
            Debug.LogError($"[BaseUltimateSkill] {name}: 궁극기 실행 요청이 중복되었습니다. 현재 연출을 유지하고 새 요청을 무시합니다.", this);
            return;
        }
        LastPresentationCompleted = false;
        if (!isActiveAndEnabled)
        {
            Debug.LogError($"[BaseUltimateSkill] {name}: 비활성화된 캐릭터에 궁극기 실행을 요청했습니다.", this);
            return;
        }
        animationPresenter = CharacterAnimationPresenter.GetOrCreate(gameObject);
        if (animationPresenter == null || string.IsNullOrWhiteSpace(ultimateAnimStateName))
        {
            Debug.LogError($"[BaseUltimateSkill] {name}: 궁극기 연출을 시작할 수 없습니다. 캐릭터의 Animator와 궁극기 상태 이름('{ultimateAnimStateName}') 설정을 확인하세요.", this);
            return;
        }

        unchecked { PresentationVersion++; }
        int version = PresentationVersion;
        currentData = data;
        presentationPlaying = true;
        presentationIsOwner = isOwner;
        if (isOwner)
        {
            float initialInvincibleSeconds = cinematicDuration > 0f ? cinematicDuration + 1.5f : 8f;
            ResolveOwnerHealth()?.SetInvincible(this, true, initialInvincibleSeconds);
        }
        animationPresenter.PresentationDisabled += OnPresenterDisabled;
        animationToken = animationPresenter.PlayFullBody(ultimateAnimStateName);
        if (animationToken == 0)
        {
            FailPresentation($"궁극기 상태 '{ultimateAnimStateName}'를 재생하지 못했습니다. Animator Controller의 Base Layer 상태와 캐릭터 활성/사망 상태를 확인하세요.");
            return;
        }
        BeginUltimatePresentation(data, isOwner, ultimateAnimStateName);

        Coroutine routine = StartCoroutine(UltimateSequenceRoutine(isOwner));
        if (presentationPlaying && PresentationVersion == version) presentationRoutine = routine;
        else if (routine != null) StopCoroutine(routine);
    }

    /// <summary>
    /// 설정 및 시청 이력에 따라 궁극기 클로즈업 카메라/HUD 숨김 또는 쿼터뷰 미세 줌 연출을 시작합니다.
    /// 클로즈업 카메라가 실제로 재생된 경우 true를 반환합니다.
    /// </summary>
    protected bool BeginUltimatePresentation(SkillData data, bool isOwner, string stateName)
    {
        EndUltimatePresentation();
        if (!isOwner) return false;

        int charId = ResolveCharacterId(data);
        CharacterCinematicController camController = UltimateCinematicController;
        bool hasCloseUpCamera = camController != null && camController.CinematicCamera != null;
        bool playCloseUp = hasCloseUpCamera && SettingManager.ShouldPlayUltimateCamera(charId);

        if (playCloseUp)
        {
            cinematicToken = camController.BeginCinematic(stateName, true);
            if (cinematicToken != 0)
            {
                if (charId > 0) SettingManager.MarkUltimateCameraPlayedToday(charId);
                if (hideUIDuringUltimate && MenuToggleController.Instance != null)
                {
                    MenuToggleController.Instance.SetUIVisibility(false);
                    hidUIDuringPresentation = true;
                }
                return true;
            }
        }

        CameraFollow camFollow = CameraFollow.ResolveActive();
        if (camFollow != null)
        {
            camFollow.BeginUltimateZoom(this);
            activeZoomCamera = camFollow;
        }
        return false;
    }

    /// <summary>리턴 리드 등으로 궁극기 카메라나 쿼터뷰 줌만 먼저 해제해야 할 때 호출합니다.</summary>
    protected void ReleaseUltimateCameraEarly()
    {
        if (cinematicToken != 0)
        {
            cinematicController?.EndCinematic(cinematicToken);
            cinematicToken = 0;
        }
        if (activeZoomCamera != null)
        {
            activeZoomCamera.EndUltimateZoom(this);
            activeZoomCamera = null;
        }
    }

    /// <summary>궁극기 연출로 변경된 카메라/줌 및 숨겨진 HUD를 모두 원복합니다.</summary>
    protected void EndUltimatePresentation()
    {
        ReleaseUltimateCameraEarly();
        if (hidUIDuringPresentation)
        {
            hidUIDuringPresentation = false;
            if (MenuToggleController.Instance != null)
            {
                MenuToggleController.Instance.SetUIVisibility(true);
            }
        }
    }

    protected int ResolveCharacterId(SkillData data)
    {
        if (data != null && data.charId > 0) return data.charId;

        string objName = gameObject != null ? gameObject.name : string.Empty;
        int parsed = 0;
        bool readingDigits = false;
        for (int i = 0; i < objName.Length; i++)
        {
            char ch = objName[i];
            if (ch >= '0' && ch <= '9')
            {
                readingDigits = true;
                parsed = (parsed * 10) + (ch - '0');
            }
            else if (readingDigits)
            {
                break;
            }
        }
        return parsed > 0 ? parsed : 0;
    }

    protected virtual IEnumerator UltimateSequenceRoutine(bool isOwner)
    {
        int version = PresentationVersion;
        CharacterAnimationPresenter presenter = animationPresenter;
        int playbackToken = animationToken;

        float waitTime = cinematicDuration;

        // cinematicDuration이 0 이하로 설정되어 있다면 애니메이션 길이 자동 계산
        if (waitTime <= 0f)
        {
            if (presenter != null && playbackToken != 0)
            {
                yield return presenter.WaitForDuration(playbackToken, duration => waitTime = duration);
            }
            else
            {
                yield return null;
            }
            if (!IsCurrentPresentation(version)) yield break;
            if (!IsPlaybackAvailable())
            {
                FailPresentation("길이를 확인하는 동안 궁극기 애니메이션 재생이 중단되었습니다.");
                yield break;
            }
            if (waitTime > 0f)
            {
                Debug.Log($"[BaseUltimateSkill] 궁극기 애니메이션({ultimateAnimStateName}) 자동 길이 계산: {waitTime}초");
            }
            else
            {
                waitTime = 2.0f; // 상태를 찾지 못했을 때의 기본값
                Debug.LogError($"[BaseUltimateSkill] {name}: 궁극기 상태 '{ultimateAnimStateName}'의 재생 시간을 확인할 수 없어 임시값 2.0초를 사용합니다. 애니메이션 클립과 상태 설정을 확인하세요.", this);
            }
        }
        else
        {
            // 수동으로 설정된 시간이 있다면 해당 시간을 사용
            // 단, 프레임 동기화를 위해 한 프레임 쉬어주는 것이 안전합니다.
            yield return null;
        }

        if (isOwner)
        {
            ResolveOwnerHealth()?.SetInvincible(this, true, waitTime + 1.5f);
        }

        float elapsed = 0f;
        while (elapsed < waitTime)
        {
            if (!IsCurrentPresentation(version)) yield break;
            if (!IsPlaybackAvailable())
            {
                FailPresentation("정상 완료 전에 궁극기 애니메이션 재생이 중단되었습니다.");
                yield break;
            }
            yield return null;
            elapsed += Time.deltaTime;
        }

        CompletePresentation(version);
    }

    private bool IsCurrentPresentation(int version)
    {
        return presentationPlaying && PresentationVersion == version;
    }

    private bool IsPlaybackAvailable()
    {
        return animationPresenter != null && animationPresenter.IsCurrentPlayback(animationToken);
    }

    private void FailPresentation(string reason)
    {
        Debug.LogError($"[BaseUltimateSkill] {name}: {reason}", this);
        CancelPresentation();
    }

    private void OnPresenterDisabled(CharacterAnimationPresenter presenter)
    {
        if (presentationPlaying && presenter == animationPresenter) CancelPresentation();
    }

    private void CompletePresentation(int version)
    {
        if (!IsCurrentPresentation(version)) return;
        if (!IsPlaybackAvailable())
        {
            FailPresentation("궁극기 완료 처리 시 애니메이션 재생 상태가 유효하지 않습니다.");
            return;
        }
        if (animationPresenter != null) animationPresenter.FinishFullBody(animationToken, true);
        if (!IsCurrentPresentation(version)) return;
        EndUltimatePresentation();

        if (!IsCurrentPresentation(version)) return;
        ClearPresentationState();
        LastPresentationCompleted = true;
        OnUltimateCinematicEndClient();
    }

    private void ClearPresentationState()
    {
        ResolveOwnerHealth()?.SetInvincible(this, false);
        if (animationPresenter != null) animationPresenter.PresentationDisabled -= OnPresenterDisabled;
        presentationPlaying = false;
        presentationRoutine = null;
        presentationIsOwner = false;
        animationPresenter = null;
        animationToken = 0;
    }

    /// <summary>Ends presentation and effects without replacing a death or hit pose.</summary>
    public virtual void CancelPresentation()
    {
        ResolveOwnerHealth()?.SetInvincible(this, false);
        unchecked { PresentationVersion++; }
        LastPresentationCompleted = false;
        EndUltimatePresentation();
        if (!presentationPlaying) return;

        Coroutine routine = presentationRoutine;
        CharacterAnimationPresenter presenter = animationPresenter;
        int playbackToken = animationToken;
        ClearPresentationState();

        if (routine != null) StopCoroutine(routine);
        if (presenter != null) presenter.CancelFullBody(playbackToken);
        OnUltimateCinematicCancelledClient();
    }

    /// <summary>
    /// 캐릭터 교체나 사망 등으로 도중에 컴포넌트가 꺼지면 코루틴이 멈추므로,
    /// 강제로 카메라 우선순위를 초기화하여 메인 카메라로 돌아가게 합니다.
    /// </summary>
    protected virtual void OnDisable()
    {
        CancelPresentation();
    }

    /// <summary>
    /// 서버에서만 실행되는 실제 물리적 스킬 판정입니다. (데미지, 스폰 등)
    /// </summary>
    public abstract void OnServerExecute(SkillData data, int eventId);

    /// <summary>
    /// 시네마틱 연출이 끝났을 때 클라이언트에서 할 후처리입니다.
    /// </summary>
    protected virtual void OnUltimateCinematicEndClient()
    {
        // 기본적으로 아무것도 하지 않음. 필요한 자식 클래스에서 오버라이드.
    }

    /// <summary>Releases visual effects after interruption without reporting completion.</summary>
    protected virtual void OnUltimateCinematicCancelledClient()
    {
    }
}
