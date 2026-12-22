using System;
using UnityEngine;

namespace Kagura
{
    /// <summary>
    /// Visibility state for the control panel (Tab). The panel UI itself is built in T08 and
    /// subscribes to VisibilityChanged; this keeps the input contract stable before then.
    /// </summary>
    public sealed class KaguraPanelState : MonoBehaviour, IKaguraResettable
    {
        public bool visibleByDefault = true;

        public bool Visible { get; private set; }
        public event Action<bool> VisibilityChanged;

        private void Awake() => Visible = visibleByDefault;

        public void ToggleVisible() => SetVisible(!Visible);

        public void SetVisible(bool visible)
        {
            if (Visible == visible) return;
            Visible = visible;
            VisibilityChanged?.Invoke(visible);
        }

        // Reset restores parameters, not the panel visibility the user chose.
        public void ResetToDefault() { }
    }
}
