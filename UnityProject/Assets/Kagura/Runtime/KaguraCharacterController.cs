using System;
using UnityEngine;

namespace Kagura
{
    public enum KaguraCharacterState
    {
        Idle,
        Opening,   // umbrella opening (Q from Idle)
        Holding,   // umbrella held open
        Closing,   // umbrella closing (Q from Holding)
        Casting,   // talisman cast (K from Idle)
    }

    /// <summary>
    /// Character state machine (VFX_SPEC: Idle/Open/Hold/Close/Cast are mutually exclusive).
    /// Transition rules:
    ///   Q: Idle -> Opening -> Holding; Holding -> Closing -> Idle. Ignored while Opening/Closing/Casting.
    ///   K: Idle -> Casting -> Idle. Ignored in every other state (close the umbrella first).
    ///   1: any state -> Idle immediately (umbrella snaps closed, cast cancelled).
    ///   L: toggles the barrier flag; independent of the body state.
    ///   R: handled by KaguraResetManager -> ResetToDefault().
    /// Timing is advanced in Update with plain timers (no coroutines), so repeated input can
    /// never stack coroutines or spawn objects.
    /// </summary>
    public sealed class KaguraCharacterController : MonoBehaviour, IKaguraResettable
    {
        [Header("Durations (seconds)")]
        [Min(0.01f)] public float openDuration = 0.35f;
        [Min(0.01f)] public float closeDuration = 0.30f;
        [Min(0.01f)] public float castDuration = 1.20f;

        [Header("Placeholder visuals (optional)")]
        [Tooltip("Transform scaled by UmbrellaOpenAmount. Replaced by real animation in T09.")]
        public Transform umbrellaVisual;
        public Vector3 umbrellaClosedScale = new Vector3(0.15f, 0.6f, 1f);
        public Vector3 umbrellaOpenScale = new Vector3(2.4f, 0.35f, 1f);

        public KaguraCharacterState State { get; private set; } = KaguraCharacterState.Idle;
        /// <summary>0 = closed, 1 = fully open. Used by the rain occluder in T06.</summary>
        public float UmbrellaOpenAmount { get; private set; }
        public bool BarrierActive { get; private set; }
        /// <summary>Normalised progress of the current timed state (Opening/Closing/Casting), else 0.</summary>
        public float StateProgress => _stateDuration > 0f ? Mathf.Clamp01(_stateTime / _stateDuration) : 0f;

        public event Action<KaguraCharacterState, KaguraCharacterState> StateChanged;
        public event Action<bool> BarrierChanged;
        public event Action CastStarted;

        private float _stateTime;
        private float _stateDuration;

        public bool RequestUmbrellaToggle()
        {
            switch (State)
            {
                case KaguraCharacterState.Idle: SetState(KaguraCharacterState.Opening, openDuration); return true;
                case KaguraCharacterState.Holding: SetState(KaguraCharacterState.Closing, closeDuration); return true;
                default: return false;
            }
        }

        public bool RequestCast()
        {
            if (State != KaguraCharacterState.Idle) return false;
            SetState(KaguraCharacterState.Casting, castDuration);
            CastStarted?.Invoke();
            return true;
        }

        public void ForceIdle()
        {
            UmbrellaOpenAmount = 0f;
            ApplyUmbrellaVisual();
            SetState(KaguraCharacterState.Idle, 0f);
        }

        public void ToggleBarrier() => SetBarrier(!BarrierActive);

        public void SetBarrier(bool active)
        {
            if (BarrierActive == active) return;
            BarrierActive = active;
            BarrierChanged?.Invoke(active);
        }

        public void ResetToDefault()
        {
            ForceIdle();
            SetBarrier(false);
        }

        private void Awake() => ApplyUmbrellaVisual();

        private void Update() => Tick(Time.deltaTime);

        /// <summary>Advances timers. Public so tests can step deterministically.</summary>
        public void Tick(float dt)
        {
            if (_stateDuration <= 0f) return;
            _stateTime += dt;
            float t = StateProgress;
            switch (State)
            {
                case KaguraCharacterState.Opening:
                    UmbrellaOpenAmount = t;
                    if (t >= 1f) SetState(KaguraCharacterState.Holding, 0f);
                    break;
                case KaguraCharacterState.Closing:
                    UmbrellaOpenAmount = 1f - t;
                    if (t >= 1f) SetState(KaguraCharacterState.Idle, 0f);
                    break;
                case KaguraCharacterState.Casting:
                    if (t >= 1f) SetState(KaguraCharacterState.Idle, 0f);
                    break;
            }
            ApplyUmbrellaVisual();
        }

        private void SetState(KaguraCharacterState next, float duration)
        {
            var prev = State;
            State = next;
            _stateTime = 0f;
            _stateDuration = duration;
            if (next == KaguraCharacterState.Holding) UmbrellaOpenAmount = 1f;
            if (next == KaguraCharacterState.Idle) UmbrellaOpenAmount = 0f;
            ApplyUmbrellaVisual();
            if (prev != next) StateChanged?.Invoke(prev, next);
        }

        private void ApplyUmbrellaVisual()
        {
            if (umbrellaVisual == null) return;
            umbrellaVisual.gameObject.SetActive(UmbrellaOpenAmount > 0.001f);
            umbrellaVisual.localScale = Vector3.Lerp(umbrellaClosedScale, umbrellaOpenScale, UmbrellaOpenAmount);
        }
    }
}
