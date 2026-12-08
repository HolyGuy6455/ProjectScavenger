using UnityEngine;

namespace Scavenger.Player
{
    /// <summary>
    /// Aim-directed tactical flashlight and subtle close-range fill light for dark indoor stages.
    /// Automatically activates only when the active StageVisualEnvironment enables player flashlights.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFlashlight : MonoBehaviour
    {
        [Header("Spot Beam")]
        [SerializeField] private Color spotColor = new Color(1f, 0.957f, 0.878f, 1f);
        [SerializeField, Min(1f)] private float spotRange = 22f;
        [SerializeField, Range(15f, 120f)] private float spotAngle = 68f;
        [SerializeField, Range(5f, 90f)] private float innerSpotAngle = 36f;
        [SerializeField, Min(0f)] private float spotIntensity = 48f;
        [SerializeField] private float spotHeightOffset = 0.55f;
        [SerializeField] private float spotForwardOffset = 0.95f;
        [SerializeField, Range(0f, 30f)] private float downPitchDegrees = 8f;
        [SerializeField, Min(1f)] private float turnSpeed = 18f;

        [Header("Personal Fill")]
        [SerializeField] private Color fillColor = new Color(0.839f, 0.894f, 0.961f, 1f);
        [SerializeField, Min(0.5f)] private float fillRange = 3.8f;
        [SerializeField, Min(0f)] private float fillIntensity = 2.0f;

        private PlayerController _playerController;
        private Transform _rigRoot;
        private Light _spotLight;
        private Light _fillLight;
        private Vector3 _smoothedAimDir;
        private bool _isActive;

        private void Awake()
        {
            _playerController = GetComponent<PlayerController>();
            EnsureLights();
        }

        private void OnEnable()
        {
            StageVisualEnvironment.OnEnvironmentChanged += RefreshState;
            RefreshState();
        }

        private void Start()
        {
            Vector3 initial = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            _smoothedAimDir = initial.sqrMagnitude > 0.001f ? initial.normalized : Vector3.forward;
            RefreshState();
        }

        private void OnDisable()
        {
            StageVisualEnvironment.OnEnvironmentChanged -= RefreshState;
            SetLightsEnabled(false);
        }

        private void LateUpdate()
        {
            if (!_isActive)
            {
                if (StageVisualEnvironment.IsPlayerFlashlightEnabled)
                    RefreshState();
                return;
            }

            if (!StageVisualEnvironment.IsPlayerFlashlightEnabled)
            {
                RefreshState();
                return;
            }

            EnsureLights();
            UpdateShadowOwnership();

            Vector3 targetDir = ResolveAimDirection();
            if (_smoothedAimDir.sqrMagnitude < 0.001f)
                _smoothedAimDir = targetDir;
            else
                _smoothedAimDir = Vector3.Slerp(_smoothedAimDir, targetDir, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime)).normalized;

            Quaternion horizRot = Quaternion.LookRotation(_smoothedAimDir, Vector3.up);
            Quaternion pitchRot = horizRot * Quaternion.Euler(downPitchDegrees, 0f, 0f);
            Vector3 origin = transform.position + Vector3.up * spotHeightOffset;
            float forwardDist = spotForwardOffset;
            foreach (var hit in Physics.RaycastAll(origin, _smoothedAimDir, spotForwardOffset + 0.18f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.collider.GetComponentInParent<Health>() != null) continue;
                forwardDist = Mathf.Min(forwardDist, Mathf.Max(0.10f, hit.distance - 0.18f));
            }
            _spotLight.transform.position = origin + _smoothedAimDir * forwardDist;
            _spotLight.transform.rotation = pitchRot;
        }

        private void RefreshState()
        {
            _isActive = isActiveAndEnabled && StageVisualEnvironment.IsPlayerFlashlightEnabled;
            if (_isActive)
                EnsureLights();
            SetLightsEnabled(_isActive);
            if (_isActive)
                UpdateShadowOwnership();
        }

        private Vector3 ResolveAimDirection()
        {
            if (_playerController != null && _playerController.JoystickRotationInput.sqrMagnitude > 0.01f)
            {
                Vector2 rot = _playerController.JoystickRotationInput;
                Vector3 joyDir = new Vector3(rot.x, 0f, rot.y);
                if (joyDir.sqrMagnitude > 0.0001f)
                    return joyDir.normalized;
            }

            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;
        }

        private void EnsureLights()
        {
            if (_rigRoot == null)
            {
                Transform existing = transform.Find("FlashlightRig");
                if (existing != null)
                {
                    _rigRoot = existing;
                }
                else
                {
                    var go = new GameObject("FlashlightRig");
                    _rigRoot = go.transform;
                    _rigRoot.SetParent(transform, false);
                }
            }

            if (_spotLight == null)
            {
                Transform t = _rigRoot.Find("TacticalSpotLight");
                var go = t != null ? t.gameObject : new GameObject("TacticalSpotLight");
                if (t == null) go.transform.SetParent(_rigRoot, false);
                _spotLight = go.GetComponent<Light>();
                if (_spotLight == null) _spotLight = go.AddComponent<Light>();
                _spotLight.type = LightType.Spot;
                _spotLight.renderMode = LightRenderMode.ForcePixel;
                _spotLight.color = spotColor;
                _spotLight.range = spotRange;
                _spotLight.spotAngle = spotAngle;
                _spotLight.innerSpotAngle = innerSpotAngle;
                _spotLight.intensity = spotIntensity;
                _spotLight.shadowBias = 0.04f;
                _spotLight.shadowNormalBias = 0.25f;
                _spotLight.shadowNearPlane = 0.35f;
            }

            if (_fillLight == null)
            {
                Transform t = _rigRoot.Find("PersonalFillLight");
                var go = t != null ? t.gameObject : new GameObject("PersonalFillLight");
                if (t == null) go.transform.SetParent(_rigRoot, false);
                go.transform.localPosition = new Vector3(0f, 1.35f, 0f);
                _fillLight = go.GetComponent<Light>();
                if (_fillLight == null) _fillLight = go.AddComponent<Light>();
                _fillLight.type = LightType.Point;
                _fillLight.renderMode = LightRenderMode.ForcePixel;
                _fillLight.color = fillColor;
                _fillLight.range = fillRange;
                _fillLight.intensity = fillIntensity;
                _fillLight.shadows = LightShadows.None;
            }
        }

        private void UpdateShadowOwnership()
        {
            if (_spotLight == null) return;
            bool isLocal = _playerController == null || !_playerController.IsSpawned || _playerController.IsOwner;
            LightShadows desired = isLocal ? LightShadows.Soft : LightShadows.None;
            if (_spotLight.shadows != desired)
                _spotLight.shadows = desired;
        }

        private void SetLightsEnabled(bool state)
        {
            if (_spotLight != null) _spotLight.enabled = state;
            if (_fillLight != null) _fillLight.enabled = state;
        }
    }
}
