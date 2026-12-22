using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura
{
    /// <summary>
    /// Keyboard bindings for the showcase (PROJECT_SPEC "互動"). Bindings are plain Input System
    /// control paths edited in the Inspector, so keys can be changed without code.
    /// Skills are keyboard-only, so clicking the UI panel never triggers a skill.
    /// A/D (move) and J (slash) are reserved for P1 and only raise events.
    /// </summary>
    public sealed class KaguraShowcaseInput : MonoBehaviour
    {
        [Header("Targets")]
        public KaguraCharacterController character;
        public KaguraResetManager resetManager;
        public KaguraPanelState panel;

        [Header("Bindings (Input System control paths)")]
        public string umbrellaBinding = "<Keyboard>/q";
        public string talismanBinding = "<Keyboard>/k";
        public string barrierBinding = "<Keyboard>/l";
        public string idleBinding = "<Keyboard>/1";
        public string panelBinding = "<Keyboard>/tab";
        public string resetBinding = "<Keyboard>/r";
        public string slashBinding = "<Keyboard>/j";          // P1
        public string moveLeftBinding = "<Keyboard>/a";       // P1
        public string moveRightBinding = "<Keyboard>/d";      // P1

        /// <summary>-1..1 horizontal intent for P1 walking.</summary>
        public float MoveAxis { get; private set; }
        public event Action SlashPressed;

        private InputActionMap _map;

        private void OnEnable()
        {
            _map = new InputActionMap("KaguraShowcase");
            Bind("Umbrella", umbrellaBinding, () => { if (character) character.RequestUmbrellaToggle(); });
            Bind("Talisman", talismanBinding, () => { if (character) character.RequestCast(); });
            Bind("Barrier", barrierBinding, () => { if (character) character.ToggleBarrier(); });
            Bind("Idle", idleBinding, () => { if (character) character.ForceIdle(); });
            Bind("Panel", panelBinding, () => { if (panel) panel.ToggleVisible(); });
            Bind("Reset", resetBinding, () => { if (resetManager) resetManager.ResetAll(); });
            Bind("Slash", slashBinding, () => SlashPressed?.Invoke());

            var move = _map.AddAction("Move", InputActionType.Value);
            move.AddCompositeBinding("1DAxis").With("Negative", moveLeftBinding).With("Positive", moveRightBinding);
            move.performed += ctx => MoveAxis = ctx.ReadValue<float>();
            move.canceled += _ => MoveAxis = 0f;

            _map.Enable();
        }

        private void OnDisable()
        {
            _map?.Disable();
            _map?.Dispose();
            _map = null;
            MoveAxis = 0f;
        }

        private void Bind(string name, string path, Action onPressed)
        {
            var a = _map.AddAction(name, InputActionType.Button, path);
            a.performed += _ => onPressed();
        }
    }
}
