using System.Collections;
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

        public NetworkVariable<Vector3> SyncedSize = new NetworkVariable<Vector3>(new Vector3(4f, 2.6f, 0.25f));
        public NetworkVariable<float> SyncedMaxHealth = new NetworkVariable<float>(0f);

        private Health _health;
        private NavMeshObstacle _navObstacle;
        private MeshRenderer _baseRenderer;
        private ObscurableCeiling _upperCeiling;
        private HitFlashEffect _hitFlash;
        private MaterialPropertyBlock _basePropBlock;
        private Vector3 _visualBasePos;
        private float _shakeTimer;
        private bool _collapsed;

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
            if (_health != null)
            {
                UpdateDamageTint(_health.CurrentHealth, _health.MaxHealth);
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

            if (_baseRenderer != null && _baseRenderer.sharedMaterial != null)
            {
                Material mat = _baseRenderer.sharedMaterial;
                string prop = mat.HasProperty("_BaseColor")
                    ? "_BaseColor"
                    : (mat.HasProperty("_Color") ? "_Color" : null);
                if (prop != null)
                {
                    Color c = mat.GetColor(prop);
                    c.r *= tint.r;
                    c.g *= tint.g;
                    c.b *= tint.b;
                    _basePropBlock.SetColor(prop, c);
                    _baseRenderer.SetPropertyBlock(_basePropBlock);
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
            _shakeTimer = 0f;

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

            StartCoroutine(CollapseRoutine());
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
