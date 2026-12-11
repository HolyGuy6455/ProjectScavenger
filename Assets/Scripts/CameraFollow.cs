using System.Collections.Generic;
using Cinemachine;
using Scavenger.Audio;
using UnityEngine;

/// <summary>
/// 쿼터뷰 카메라 추적 스크립트
/// 시작 시 플레이어와의 오프셋을 기억하고, 매 프레임 그 오프셋을 유지하며 따라갑니다.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    public static CameraFollow ActiveInstance { get; private set; }

    public static CameraFollow ResolveActive()
        => ActiveInstance != null ? ActiveInstance : FindAnyObjectByType<CameraFollow>();

    [SerializeField] private Transform target;
    [SerializeField] private float smoothSpeed = 8f;
    [SerializeField] private float lookOffsetMultiplier = 3f; // 조이스틱 입력에 따라 카메라가 이동하는 최대 거리
    [SerializeField] private Transform playerOffsetPosition; // 인스펙터에서 직접 할당할 수 있는 오프셋 기준 오브젝트

    [Header("Ultimate Subtle Zoom Settings")]
    [SerializeField, Range(0.75f, 1f)] private float ultimateZoomFovScale = 0.9f;
    [SerializeField, Min(0.1f)] private float ultimateZoomInSpeed = 10f;
    [SerializeField, Min(0.1f)] private float ultimateZoomOutSpeed = 6f;

    [Header("Wall Occlusion Settings")]
    [SerializeField, Min(0.1f)] private float wallOcclusionRadius = 1.6f;
    [SerializeField, Min(0.5f)] private float wallLookAheadDistance = 7.0f;
    [SerializeField] private float wallLookAheadRayHeightOffset = 0.6f;

    private Vector3 _offset;
    private bool _hasOffset;
    private bool _isSpectating;
    public Transform Target => target;
    public bool IsSpectating => _isSpectating;
    private Camera _camera;
    private CinemachineVirtualCameraBase _virtualCamera;
    private CinemachineVirtualCamera _framingCamera;
    private float _baseFieldOfView = 40f;
    private bool _hasBaseFieldOfView;
    private readonly HashSet<Object> _ultimateZoomSources = new HashSet<Object>();
    private CinemachineBrain _listenerBrain;
    private PlayerController _playerController;
    private Camera _activeOutputCamera;
    private bool _isCinematicCameraActive;
    private Vector3 _lastOcclusionCamPos;
    private bool _hasLastOcclusionCamPos;
    private System.Collections.Generic.HashSet<Scavenger.Environment.ObscurableCeiling> obscuredCeilings = new System.Collections.Generic.HashSet<Scavenger.Environment.ObscurableCeiling>();

    private void Awake()
    {
        _virtualCamera = GetComponent<CinemachineVirtualCameraBase>();
        _framingCamera = GetComponent<CinemachineVirtualCamera>();
        if (_framingCamera != null)
        {
            _baseFieldOfView = _framingCamera.m_Lens.FieldOfView;
            _hasBaseFieldOfView = true;
        }
    }

    private void OnEnable()
    {
        ActiveInstance = this;
        CinemachineCore.CameraUpdatedEvent.AddListener(OnCameraUpdated);
    }

    public void BeginUltimateZoom(Object source)
    {
        if (source != null) _ultimateZoomSources.Add(source);
    }

    public void EndUltimateZoom(Object source)
    {
        if (source != null) _ultimateZoomSources.Remove(source);
    }

    private void Start()
    {
        // 씬에서 무조건 태그로 찾지 않고, 외부에서 SetTarget()을 호출해주길 기다립니다.
        if (target != null)
        {
            SetTarget(target);
        }
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        if (target == null)
        {
            _playerController = null;
            ClearSoundListener();
            return;
        }
        
        if (!_hasOffset)
        {
            if (playerOffsetPosition != null)
            {
                _offset = transform.position - playerOffsetPosition.position;
            }
            else
            {
                _offset = transform.position - target.position;
            }
            _hasOffset = true;
        }
        
        _playerController = target.GetComponent<PlayerController>();
    }

    public void SetSpectateTarget(Transform spectateTarget)
    {
        _isSpectating = spectateTarget != null;
        SetTarget(spectateTarget);
        if (spectateTarget != null && _hasOffset)
        {
            Vector3 desiredPos = spectateTarget.position + _offset;
            if ((transform.position - desiredPos).sqrMagnitude > 1600f)
            {
                transform.position = desiredPos;
            }
        }
    }

    private void LateUpdate()
    {
        UpdateUltimateZoom();

        if (target == null)
        {
            ClearSoundListener();
            return;
        }

        Vector3 desiredPos = target.position + _offset;
        
        if (_playerController != null && !_isSpectating && _playerController.IsOwner)
        {
            Vector2 rotInput = _playerController.JoystickRotationInput;
            desiredPos += new Vector3(rotInput.x, 0f, rotInput.y) * lookOffsetMultiplier;
        }

        float lerpAlpha = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, desiredPos, lerpAlpha);

        if (_activeOutputCamera == null || !_activeOutputCamera.isActiveAndEnabled)
        {
            HandleOcclusion(Camera.main != null ? Camera.main.transform : transform);
        }

        // Brain이 꺼져 갱신 콜백이 오지 않는 경우에도 기존 리스너를 해제합니다.
        if (!CanOwnSoundListener()
            || ((_camera != null || _listenerBrain != null)
                && (_listenerBrain == null || !_listenerBrain.isActiveAndEnabled
                    || _camera == null || !_camera.isActiveAndEnabled)))
            ClearSoundListener();
    }

    private bool CanOwnSoundListener()
    {
        // 소리를 내는 대상과 별개로, 듣는 카메라만 로컬 플레이어 소유(또는 관전 중)인지 확인합니다.
        return SoundManager.IsAudioEnabled && isActiveAndEnabled && target != null
            && _playerController != null && _playerController.IsSpawned
            && _playerController.IsClient && (_playerController.IsOwner || _isSpectating)
            && _playerController.isActiveAndEnabled;
    }

    private void OnCameraUpdated(CinemachineBrain brain)
    {
        if (brain != null && brain.isActiveAndEnabled && brain.OutputCamera != null && brain.OutputCamera.isActiveAndEnabled)
        {
            _activeOutputCamera = brain.OutputCamera;
            _isCinematicCameraActive = _virtualCamera != null && !brain.IsLive(_virtualCamera);
            HandleOcclusion(brain.OutputCamera.transform);
        }

        if (!CanOwnSoundListener())
        {
            ClearSoundListener();
            return;
        }

        if (brain == null || !brain.isActiveAndEnabled)
            return;

        if (_listenerBrain == null)
        {
            // 이 가상 카메라를 실제 출력하는 Brain만 연결합니다.
            if (_virtualCamera == null || !brain.IsLive(_virtualCamera))
                return;
            _listenerBrain = brain;
        }
        else if (_listenerBrain != brain)
            return;

        // 연출 카메라로 전환되어도 같은 Brain의 실제 출력 화면을 계속 따라갑니다.
        Camera outputCamera = brain.OutputCamera;
        if (outputCamera == null || !outputCamera.isActiveAndEnabled)
        {
            ClearSoundListener();
            return;
        }
        if (_camera != outputCamera)
        {
            SoundManager.ClearWorldListener(_camera);
            _camera = outputCamera;
        }

        // CameraUpdatedEvent는 최종 위치, 회전, 렌즈와 블렌드 적용 후 호출됩니다.
        // 시네마틱 카메라 활성(또는 진입 블렌드) 중에는 연출 카메라 위치를 감쇠 기준점으로 사용합니다.
        bool useCinematicFocus = _virtualCamera != null
            && (!brain.IsLive(_virtualCamera)
                || (brain.ActiveVirtualCamera != null
                    && !ReferenceEquals(brain.ActiveVirtualCamera, _virtualCamera)));
        Vector3 focus = useCinematicFocus
            ? _camera.transform.position
            : SoundListenerFocus.Calculate(_camera, _playerController.transform.position);
        SoundManager.SetWorldListener(_camera, focus);
    }

    private void OnDisable()
    {
        _isSpectating = false;
        if (ActiveInstance == this) ActiveInstance = null;
        _ultimateZoomSources.Clear();
        if (_hasBaseFieldOfView && _framingCamera != null)
        {
            _framingCamera.m_Lens.FieldOfView = _baseFieldOfView;
        }
        CinemachineCore.CameraUpdatedEvent.RemoveListener(OnCameraUpdated);
        ClearSoundListener();
        foreach (var oc in obscuredCeilings)
        {
            if (oc != null) oc.SetObscured(false);
        }
        obscuredCeilings.Clear();
        _activeOutputCamera = null;
        _isCinematicCameraActive = false;
        _hasLastOcclusionCamPos = false;
    }

    private void UpdateUltimateZoom()
    {
        if (!_hasBaseFieldOfView || _framingCamera == null) return;

        _ultimateZoomSources.RemoveWhere(source => source == null);
        bool zoomActive = _ultimateZoomSources.Count > 0;
        float targetFov = zoomActive ? _baseFieldOfView * ultimateZoomFovScale : _baseFieldOfView;
        float currentFov = _framingCamera.m_Lens.FieldOfView;

        if (Mathf.Abs(currentFov - targetFov) <= 0.01f)
        {
            _framingCamera.m_Lens.FieldOfView = targetFov;
            return;
        }

        float speed = zoomActive ? ultimateZoomInSpeed : ultimateZoomOutSpeed;
        float lerpAlpha = 1f - Mathf.Exp(-speed * Time.deltaTime);
        _framingCamera.m_Lens.FieldOfView = Mathf.Lerp(currentFov, targetFov, lerpAlpha);
    }

    private void ClearSoundListener()
    {
        SoundManager.ClearWorldListener(_camera);
        _camera = null;
        _listenerBrain = null;
    }

    private void HandleOcclusion(Transform viewTransform)
    {
        if (target == null || viewTransform == null) return;

        Vector3 camPos = viewTransform.position;
        Vector3 playerPos = target.position + Vector3.up * 1.5f; // Aim at chest/head
        Vector3 dir = playerPos - camPos;
        float dist = dir.magnitude;
        if (dist <= 0.001f) return;

        bool isCameraCut = _hasLastOcclusionCamPos && (camPos - _lastOcclusionCamPos).sqrMagnitude > 25f;
        _lastOcclusionCamPos = camPos;
        _hasLastOcclusionCamPos = true;

        Vector3 dirNorm = dir / dist;
        Vector3 camHorizFwd = Vector3.ProjectOnPlane(viewTransform.forward, Vector3.up);
        if (camHorizFwd.sqrMagnitude < 0.0001f)
            camHorizFwd = Vector3.ProjectOnPlane(dirNorm, Vector3.up);
        camHorizFwd.Normalize();

        var currentHits = new HashSet<Scavenger.Environment.ObscurableCeiling>();

        AddRayObscuredCeilings(camPos, dirNorm, dist, dist - 0.1f, currentHits);

        float playerSphereDist = Mathf.Max(0.1f, dist - wallOcclusionRadius - 0.1f);
        foreach (var hit in Physics.SphereCastAll(camPos, wallOcclusionRadius, dirNorm, playerSphereDist))
        {
            var oc = hit.collider.GetComponent<Scavenger.Environment.ObscurableCeiling>();
            if (oc == null || !oc.useWideOcclusionCheck) continue;
            if (Vector3.Dot(hit.point - target.position, camHorizFwd) >= -0.2f) continue;
            if (currentHits.Add(oc))
            {
                oc.SetObscured(true);
            }
        }

        if (!_isCinematicCameraActive)
        {
            Vector3 aimRayOrigin = target.position + Vector3.up * wallLookAheadRayHeightOffset;
            AddUpwardObscuredCeilings(aimRayOrigin, 8f, currentHits);

            if (_playerController != null && _playerController.JoystickRotationInput.sqrMagnitude > 0.01f)
            {
                Vector2 rotInput = _playerController.JoystickRotationInput.normalized;
                Vector3 aimHorizDir = new Vector3(rotInput.x, 0f, rotInput.y);
                float lookDist = wallLookAheadDistance;
                foreach (var wallHit in Physics.RaycastAll(aimRayOrigin, aimHorizDir, wallLookAheadDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (wallHit.collider.transform.IsChildOf(target)) continue;
                    if (wallHit.collider.GetComponentInParent<Health>() != null) continue;
                    lookDist = Mathf.Min(lookDist, Mathf.Max(0f, wallHit.distance - 0.4f));
                }

                Vector3 aimPoint = aimRayOrigin + aimHorizDir * lookDist;
                Vector3 aimDir = aimPoint - camPos;
                float aimDist = aimDir.magnitude;
                if (aimDist > 0.001f)
                {
                    Vector3 aimDirNorm = aimDir / aimDist;

                    // Fade ceilings between camera and aimed look-ahead position
                    AddRayObscuredCeilings(camPos, aimDirNorm, aimDist, aimDist - 0.1f, currentHits);

                    // Fade room ceiling directly above unobstructed aimPoint (even when camera rays enter sideways)
                    AddUpwardObscuredCeilings(aimPoint, 8f, currentHits);

                    float aimRadius = wallOcclusionRadius * 0.85f;
                    float aimSphereDist = Mathf.Max(0.1f, aimDist - aimRadius - 0.1f);
                    foreach (var hit in Physics.SphereCastAll(camPos, aimRadius, aimDirNorm, aimSphereDist))
                    {
                        var oc = hit.collider.GetComponent<Scavenger.Environment.ObscurableCeiling>();
                        if (oc == null || !oc.useWideOcclusionCheck) continue;
                        if (Vector3.Dot(hit.point - aimPoint, camHorizFwd) >= -0.2f) continue;
                        if (currentHits.Add(oc))
                        {
                            oc.SetObscured(true);
                        }
                    }
                }
            }
        }

        foreach (var oc in obscuredCeilings)
        {
            if (!currentHits.Contains(oc) && oc != null)
            {
                if (isCameraCut)
                {
                    oc.SetObscuredImmediate(false);
                }
                else
                {
                    oc.SetObscured(false);
                }
            }
        }

        obscuredCeilings = currentHits;
    }

    private static void AddUpwardObscuredCeilings(
        Vector3 origin,
        float maxDist,
        HashSet<Scavenger.Environment.ObscurableCeiling> currentHits)
    {
        foreach (var hit in Physics.RaycastAll(origin, Vector3.up, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            var oc = hit.collider.GetComponent<Scavenger.Environment.ObscurableCeiling>();
            if (oc == null || oc.useWideOcclusionCheck) continue;
            if (currentHits.Add(oc))
            {
                oc.SetObscured(true);
            }
        }
    }

    private static void AddRayObscuredCeilings(
        Vector3 origin,
        Vector3 dirNorm,
        float maxDist,
        float wideSkipMinDist,
        HashSet<Scavenger.Environment.ObscurableCeiling> currentHits)
    {
        foreach (var hit in Physics.RaycastAll(origin, dirNorm, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
        {
            var oc = hit.collider.GetComponent<Scavenger.Environment.ObscurableCeiling>();
            if (oc == null) continue;
            if (oc.useWideOcclusionCheck && hit.distance >= wideSkipMinDist) continue;
            if (currentHits.Add(oc))
            {
                oc.SetObscured(true);
            }
        }
    }
}
