using Scavenger.Audio;
using UnityEngine;

/// <summary>Plays locally from the movement animations already evaluated on every client.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class CharacterFootstepSound : MonoBehaviour
{
    [SerializeField] private SoundKey soundKey = SoundKey.Footstep;
    [SerializeField, Min(0f)] private float aiNoiseRadius = 4.5f;
    [SerializeField, Min(0f)] private float noiseMultiplier = 1f;

    public float AiNoiseRadius
    {
        get => aiNoiseRadius;
        set => aiNoiseRadius = Mathf.Max(0f, value);
    }

    public float NoiseMultiplier
    {
        get => noiseMultiplier;
        set => noiseMultiplier = Mathf.Max(0f, value);
    }

    public float EffectiveNoiseMultiplier
        => Mathf.Max(0f, noiseMultiplier * (player != null ? player.FootstepNoiseMultiplier : 1f));

    public float EffectiveAiNoiseRadius => aiNoiseRadius * EffectiveNoiseMultiplier;

    public event System.Action<Vector3, float> FootstepEmitted;

    private Animator animator;
    private PlayerController player;
    private CharacterAnimationPresenter presenter;
    private Vector3 previousPosition;
    private float lastMovementTime;
    private float lastStepTime;
    private readonly int[] lastFootCycles = { int.MinValue, int.MinValue };

    private void OnEnable()
    {
        animator = GetComponent<Animator>();
        presenter = GetComponent<CharacterAnimationPresenter>();
        player = GetComponentInParent<PlayerController>();
        previousPosition = player != null ? player.transform.position : transform.position;
        lastMovementTime = lastStepTime = float.NegativeInfinity;
        ResetStepCycles();
    }

    private void LateUpdate()
    {
        if (player == null) return;
        SampleMovement();
        if (!CanWalk()) ResetStepCycles();
    }

    private void SampleMovement()
    {
        Vector3 position = player.transform.position;
        Vector3 delta = position - previousPosition;
        delta.y = 0f;
        previousPosition = position;
        // Ignore spawn/teleport jumps; a short grace period accommodates network interpolation.
        if (delta.sqrMagnitude > 4f)
            lastMovementTime = float.NegativeInfinity;
        else if (delta.sqrMagnitude > .000001f)
            lastMovementTime = Time.time;
    }

    private bool CanWalk()
    {
        if (!isActiveAndEnabled || player == null || !player.IsSpawned || (!player.IsClient && !player.IsServer)
            || player.IsInputLocked || player.IsRolling || animator == null || !animator.isActiveAndEnabled
            || (presenter != null && (presenter.IsDeathPresented || presenter.IsFullBodyPlaying)))
            return false;

        GameObject activeModel = player.GetActiveCharacterModel();
        if (activeModel == null || !transform.IsChildOf(activeModel.transform)) return false;
        float x = animator.GetFloat("InputX");
        float y = animator.GetFloat("InputY");
        return x * x + y * y > .001f;
    }

    // intParameter identifies the foot (0 or 1); all directional clips share contact phases.
    public void OnFootstep(AnimationEvent animationEvent)
    {
        if (!CanWalk() || animationEvent == null || !animationEvent.isFiredByAnimator) return;
        if (!animationEvent.animatorStateInfo.IsName("Movement")) return;

        SampleMovement();
        float movementGrace = player.IsOwner ? .12f : .25f;
        if (Time.time - lastMovementTime > movementGrace || Time.time - lastStepTime < .08f) return;

        int foot = animationEvent.intParameter;
        if (foot < 0 || foot >= lastFootCycles.Length) return;
        int cycle = Mathf.FloorToInt(animationEvent.animatorStateInfo.normalizedTime);
        // Blended walk/run/directional clips can emit the same contact several times.
        if (lastFootCycles[foot] == cycle) return;
        lastFootCycles[foot] = cycle;
        lastStepTime = Time.time;

        EmitFootstep();
    }

    private void EmitFootstep()
    {
        float mult = EffectiveNoiseMultiplier;
        if (mult <= 0f) return;

        float effectiveRadius = aiNoiseRadius * mult;
        if (player.IsServer && effectiveRadius > 0f)
        {
            AINoiseSystem.EmitNoise(player.transform.position, effectiveRadius, player.gameObject);
        }

        if (player.IsClient && soundKey != SoundKey.None && SoundManager.IsWorldListenerReady)
        {
            SoundManager.PlayAt(soundKey, player.transform.position);
        }

        if (player.IsClient && effectiveRadius > 0f)
        {
            FootstepEmitted?.Invoke(player.transform.position, effectiveRadius);
        }
    }

    private void ResetStepCycles()
    {
        lastFootCycles[0] = lastFootCycles[1] = int.MinValue;
    }
}
