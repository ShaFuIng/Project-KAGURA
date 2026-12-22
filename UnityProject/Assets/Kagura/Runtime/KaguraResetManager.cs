using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace Kagura
{
    /// <summary>Anything that must return to its default state when the user presses R.</summary>
    public interface IKaguraResettable
    {
        void ResetToDefault();
    }

    /// <summary>
    /// Central Reset (R): kills all running tweens, then calls ResetToDefault on every
    /// IKaguraResettable MonoBehaviour in the loaded scenes (inactive ones included).
    /// </summary>
    public sealed class KaguraResetManager : MonoBehaviour
    {
        public const string ResetMessage = "[KAGURA] Reset";

        public int ResetCount { get; private set; }
        public event Action ResetPerformed;

        public void ResetAll()
        {
            DOTween.KillAll(false);
            var targets = new List<IKaguraResettable>();
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb is IKaguraResettable r) targets.Add(r);
            }
            foreach (var r in targets) r.ResetToDefault();
            ResetCount++;
            Debug.Log($"{ResetMessage} #{ResetCount} ({targets.Count} targets)");
            ResetPerformed?.Invoke();
        }
    }
}
