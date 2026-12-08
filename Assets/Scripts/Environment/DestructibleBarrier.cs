using System.Collections;
using Scavenger.Audio;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Scavenger.Environment
{
    /// <summary>
    /// Networked destructible wall/door barrier with ankle-height occlusion split,
    /// progressive damage tint, subtle hit shake, collapse transition, and NavMesh carving.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(Health))]
    [RequireComponent(typeof(NavMeshObstacle))]
    public class DestructibleBarrier : NetworkBehaviour
    {
        [Header("Structure References")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform basePart;
        [SerializeField] private Transform upperPart;
        [SerializeField, Min(0.05f)] private float baseHeight = 0.35f;

        [Header("Damage & Collapse Feedback")]
        [SerializeField] private Color damagedTint = new Color(0.45f, 0.28f, 0.20f, 1f);
        [SerializeField, Min(0.01f)] private float shakeDuration = 0.12f;
        [SerializeField, Min(0f)] private float shakeAmplitude = 0.08f;
        [SerializeField, Min(0.05f)] private float collapseDuration = 0.25f;

        [Header("Break Animation")]
        [SerializeField] private Transform breakVisualRoot;
        [SerializeField] private Animator breakAnimator;
        [SerializeField] private string breakTriggerName = "Break";
        [SerializeField] private Vector3 breakReferenceSize = new Vector3(2.66f, 2.55f, 0.14f);
        [SerializeField, Min(0.1f)] private float breakAnimDuration = 0.95f;
        [SerializeField, Min(0f)] private float debrisHoldDuration = 0.65f;
        [SerializeField, Min(0.05f)] private float debrisSinkDuration = 0.35f;

        [Header("Audio")]
        [SerializeField] private SoundKey breakSoundKey = SoundKey.None;

        public NetworkVariable<Vector3> SyncedSize = new NetworkVariable<Vector3>(new Vector3(4f, 2.6f, 0.25f));
        public NetworkVariable<float> SyncedMaxHealth = new NetworkVariable<float>(0f);
        public NetworkVariable<sbyte> SyncedBreakDirection = new NetworkVariable<sbyte>(1);

        private Health _health;
        private NavMeshObstacle _navObstacle;
        private MeshRenderer _baseRenderer;
        private ObscurableCeiling _upperCeiling;
        private HitFlashEffect _hitFlash;
        private MaterialPropertyBlock _basePropBlock;
        private Vector3 _visualBasePos;
        private Vector3 _breakVisualBasePos;
        private float _shakeTimer;
        private bool _collapsed;
        private sbyte _lastBreakDirection = 1;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _navObstacle = GetComponent<NavMeshObstacle>();
            _hitFlash = GetComponent<HitFlashEffect>();
            _basePropBlock = new MaterialPropertyBlock();

            if (visualRoot != null)
            {
                _visualBasePos = visualRoot.localPosition;
            }
            if (breakVisualRoot != null)
            {
                _breakVisualBasePos = breakVisualRoot.localPosition;
                breakVisualRoot.gameObject.SetActive(false);
            }
            if (basePart != null)
            {
                _baseRenderer = basePart.GetComponent<MeshRenderer>();
            }
            if (upperPart != null)
            {
                _upperCeiling = upperPart.GetComponent<ObscurableCeiling>();
            }
        }

        /// <summary>
        /// Server-side configuration called by MapSpawner before NetworkObject.Spawn().
        /// </summary>
        public void ConfigureServer(Vector3 size, float maxHpOverride = 0f)
        {
            SyncedSize.Value = size;
            if (maxHpOverride > 0f)
            {
                SyncedMaxHealth.Value = maxHpOverride;
            }
            ApplyDimensions(size);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            _collapsed = false;
            _shakeTimer = 0f;
            _lastBreakDirection = 1;
            if (visualRoot != null)
            {
                visualRoot.gameObject.SetActive(true);
                visualRoot.localPosition = _visualBasePos;
            }
            if (breakVisualRoot != null)
            {
                breakVisualRoot.gameObject.SetActive(false);
                breakVisualRoot.localPosition = _breakVisualBasePos;
                breakVisualRoot.localEulerAngles = Vector3.zero;
            }

            SyncedSize.OnValueChanged += HandleSizeChanged;
            if (_health != null)
            {
                _health.OnDamageTaken += HandleDamageTaken;
                _health.OnHealthChanged += HandleHealthChanged;
                _health.OnDeath += HandleDeath;

                if (IsServer && SyncedMaxHealth.Value > 0f)
                {
                    _health.SetHealth(SyncedMaxHealth.Value, SyncedMaxHealth.Value);
                }
            }

            ApplyDimensions(SyncedSize.Value);
            UpdateDamageTint(_health != null ? _health.CurrentHealth : 1f, _health != null ? _health.MaxHealth : 1f);
        }

        public override void OnNetworkDespawn()
        {
            SyncedSize.OnValueChanged -= HandleSizeChanged;
            if (_health != null)
            {
                _health.OnDamageTaken -= HandleDamageTaken;
                _health.OnHealthChanged -= HandleHealthChanged;
                _health.OnDeath -= HandleDeath;
            }
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (_collapsed || visualRoot == null || _shakeTimer <= 0f) return;

            _shakeTimer -= Time.deltaTime;
            if (_shakeTimer <= 0f)
            {
                visualRoot.localPosition = _visualBasePos;
                return;
            }

            float ratio = _shakeTimer / shakeDuration;
            Vector2 jitter = Random.insideUnitCircle * (shakeAmplitude * ratio);
            visualRoot.localPosition = _visualBasePos + new Vector3(jitter.x, 0f, jitter.y);
        }

        private void HandleSizeChanged(Vector3 previousValue, Vector3 newValue)
        {
            ApplyDimensions(newValue);
        }

        private void ApplyDimensions(Vector3 size)
        {
            float w = Mathf.Max(0.1f, size.x);
            float h = Mathf.Max(0.2f, size.y);
            float t = Mathf.Max(0.05f, size.z);
            float bh = Mathf.Min(baseHeight, h * 0.5f);
            float uh = Mathf.Max(0.05f, h - bh);

            if (basePart != null)
            {
                basePart.localScale = new Vector3(w, bh, t);
                basePart.localPosition = new Vector3(0f, bh * 0.5f, 0f);
            }

            if (upperPart != null)
            {
                upperPart.localScale = new Vector3(w, uh, t);
                upperPart.localPosition = new Vector3(0f, bh + uh * 0.5f, 0f);
            }

            if (breakVisualRoot != null)
            {
                float sx = w / Mathf.Max(0.1f, breakReferenceSize.x);
                float sy = h / Mathf.Max(0.1f, breakReferenceSize.y);
                breakVisualRoot.localScale = new Vector3(sx, sy, 1f);
            }

            if (_navObstacle != null)
            {
                _navObstacle.shape = NavMeshObstacleShape.Box;
                _navObstacle.carving = true;
                _navObstacle.carveOnlyStationary = false;
                _navObstacle.center = new Vector3(0f, h * 0.5f, 0f);
                _navObstacle.size = new Vector3(w, h, t);
                _navObstacle.enabled = !_collapsed;
            }

            if (_hitFlash != null)
            {
                _hitFlash.RefreshRenderers();
            }
        }

        private void HandleDamageTaken(DamageInfo info)
        {
            if (_collapsed) return;
            _shakeTimer = shakeDuration;
            UpdateBreakDirectionFromHit(info);
            if (_health != null)
            {
                UpdateDamageTint(_health.CurrentHealth, _health.MaxHealth);
            }
        }

        private void UpdateBreakDirectionFromHit(DamageInfo info)
        {
            Vector3? origin = info.sourcePosition;
            if (!origin.HasValue && info.attacker != null)
            {
                origin = info.attacker.transform.position;
            }

            float dot = 0f;
            if (origin.HasValue)
            {
                Vector3 pushDir = transform.position - origin.Value;
                pushDir.y = 0f;
                if (pushDir.sqrMagnitude > 0.0001f)
                {
                    dot = Vector3.Dot(pushDir, transform.forward);
                }
            }
            else if (info.hitNormal.sqrMagnitude > 0.0001f)
            {
                // hitNormal points toward attacker, so debris bursts opposite to hitNormal
                dot = Vector3.Dot(-info.hitNormal, transform.forward);
            }

            if (Mathf.Abs(dot) > 0.001f)
            {
                _lastBreakDirection = dot >= 0f ? (sbyte)1 : (sbyte)-1;
                if (IsServer && IsSpawned)
                {
                    SyncedBreakDirection.Value = _lastBreakDirection;
                }
            }
        }

        private void HandleHealthChanged(float currentHp, float maxHp)
        {
            if (_collapsed) return;
            UpdateDamageTint(currentHp, maxHp);
        }

        private void UpdateDamageTint(float currentHp, float maxHp)
        {
            float ratio = maxHp > 0.001f ? Mathf.Clamp01(currentHp / maxHp) : 1f;
            Color tint = Color.Lerp(damagedTint, Color.white, ratio);

            if (_baseRenderer != null)
            {
                Material[] sharedMats = _baseRenderer.sharedMaterials;
                for (int i = 0; i < sharedMats.Length; i++)
                {
                    Material mat = sharedMats[i];
                    if (mat == null) continue;
                    string prop = mat.HasProperty("_BaseColor")
                        ? "_BaseColor"
                        : (mat.HasProperty("_Color") ? "_Color" : null);
                    if (prop == null) continue;
                    _basePropBlock.Clear();
                    Color c = mat.GetColor(prop);
                    c.r *= tint.r;
                    c.g *= tint.g;
                    c.b *= tint.b;
                    _basePropBlock.SetColor(prop, c);
                    _baseRenderer.SetPropertyBlock(_basePropBlock, i);
                }
            }

            if (_upperCeiling != null)
            {
                _upperCeiling.SetTintMultiplier(tint);
            }
        }

        private void HandleDeath(DamageInfo info)
        {
            if (_collapsed) return;
            _collapsed = true;
            if (breakSoundKey != SoundKey.None && SoundManager.IsWorldListenerReady)
            {
                SoundManager.PlayAt(breakSoundKey, transform.position);
            }
            _shakeTimer = 0f;
            UpdateBreakDirectionFromHit(info);

            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
            }

            if (_navObstacle != null)
            {
                _navObstacle.enabled = false;
            }

            if (_hitFlash != null)
            {
                _hitFlash.StopFlash();
            }

            if (breakVisualRoot != null && breakAnimator != null)
            {
                sbyte breakDir = IsSpawned ? SyncedBreakDirection.Value : _lastBreakDirection;
                if (breakDir == 0) breakDir = 1;

                if (visualRoot != null)
                {
                    visualRoot.gameObject.SetActive(false);
                }

                breakVisualRoot.gameObject.SetActive(true);
                breakVisualRoot.localPosition = _breakVisualBasePos;
                // FBX break animations burst along local -Z (Blender +Y -> Unity -Z), so rotate 180 deg when pushing along +Z
                breakVisualRoot.localEulerAngles = breakDir > 0 ? new Vector3(0f, 180f, 0f) : Vector3.zero;

                breakAnimator.Rebind();
                breakAnimator.Update(0f);
                if (!string.IsNullOrEmpty(breakTriggerName))
                {
                    breakAnimator.SetTrigger(breakTriggerName);
                }

                StartCoroutine(BreakAnimationRoutine());
                return;
            }

            StartCoroutine(CollapseRoutine());
        }

        private IEnumerator BreakAnimationRoutine()
        {
            float waitTime = breakAnimDuration + debrisHoldDuration;
            if (waitTime > 0f)
            {
                yield return new WaitForSeconds(waitTime);
            }

            if (breakVisualRoot != null && debrisSinkDuration > 0.01f)
            {
                Vector3 startPos = breakVisualRoot.localPosition;
                Vector3 startScale = breakVisualRoot.localScale;
                float elapsed = 0f;
                while (elapsed < debrisSinkDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / debrisSinkDuration);
                    breakVisualRoot.localPosition = startPos + new Vector3(0f, -0.35f * t, 0f);
                    breakVisualRoot.localScale = new Vector3(startScale.x, Mathf.Lerp(startScale.y, 0.05f, t), startScale.z);
                    yield return null;
                }
            }

            if (IsServer)
            {
                if (IsSpawned)
                {
                    NetworkObject.Despawn();
                }
                else
                {
                    Destroy(gameObject);
                }
            }
            else if (!IsSpawned)
            {
                Destroy(gameObject);
            }
        }

        private IEnumerator CollapseRoutine()
        {
            if (visualRoot != null)
            {
                Vector3 startScale = visualRoot.localScale;
                float elapsed = 0f;
                while (elapsed < collapseDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / collapseDuration);
                    float yScale = Mathf.Lerp(startScale.y, 0.04f, t);
                    visualRoot.localScale = new Vector3(startScale.x, yScale, startScale.z);
                    visualRoot.localPosition = _visualBasePos + new Vector3(0f, -0.15f * t, 0f);
                    yield return null;
                }
            }

            if (IsServer)
            {
                if (IsSpawned)
                {
                    NetworkObject.Despawn();
                }
                else
                {
                    Destroy(gameObject);
                }
            }
        }
    }
}
