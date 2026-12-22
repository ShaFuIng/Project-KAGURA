using System.Collections;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Kagura.Tests
{
    /// <summary>
    /// T04: real keyboard input through the Input System test fixture drives the character
    /// state machine, Reset and the panel flag. Covers A03 state rules (without rain) and the
    /// A08 stability pattern (rapid presses / 10 reset rounds without object accumulation).
    /// </summary>
    public class KaguraT04PlayModeTests : InputTestFixture
    {
        private Keyboard _kb;
        private KaguraCharacterController _ch;
        private KaguraPanelState _panel;
        private KaguraResetManager _reset;

        private const float Open = 0.05f, Close = 0.05f, Cast = 0.1f;

        private IEnumerator LoadScene()
        {
            _kb = InputSystem.AddDevice<Keyboard>();
            yield return SceneManager.LoadSceneAsync("KaguraShowcase", LoadSceneMode.Single);
            yield return null;
            _ch = Object.FindFirstObjectByType<KaguraCharacterController>();
            _panel = Object.FindFirstObjectByType<KaguraPanelState>();
            _reset = Object.FindFirstObjectByType<KaguraResetManager>();
            Assert.IsNotNull(_ch, "character controller missing");
            Assert.IsNotNull(_panel, "panel state missing");
            Assert.IsNotNull(_reset, "reset manager missing");
            _ch.openDuration = Open; _ch.closeDuration = Close; _ch.castDuration = Cast;
            // DOTween creates its singleton "[DOTween]" object on first use; create it before any
            // object-count baseline so it is not mistaken for accumulation.
            DOTween.Init();
            yield return null;
        }

        private IEnumerator Tap(KeyControl key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        private static int SceneObjectCount() =>
            Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        [UnityTest]
        public IEnumerator Q_OpensAndClosesUmbrella_TenTimes()
        {
            yield return LoadScene();
            int baseline = SceneObjectCount();
            for (int i = 0; i < 10; i++)
            {
                yield return Tap(_kb.qKey);
                Assert.AreEqual(KaguraCharacterState.Opening, _ch.State, $"round {i}: opening");
                yield return new WaitForSeconds(Open + 0.05f);
                Assert.AreEqual(KaguraCharacterState.Holding, _ch.State, $"round {i}: holding");
                Assert.AreEqual(1f, _ch.UmbrellaOpenAmount, 1e-4f);
                Assert.IsTrue(_ch.umbrellaVisual.gameObject.activeSelf, "umbrella visible while holding");

                yield return Tap(_kb.qKey);
                Assert.AreEqual(KaguraCharacterState.Closing, _ch.State, $"round {i}: closing");
                yield return new WaitForSeconds(Close + 0.05f);
                Assert.AreEqual(KaguraCharacterState.Idle, _ch.State, $"round {i}: idle");
                Assert.AreEqual(0f, _ch.UmbrellaOpenAmount, 1e-4f);
            }
            Assert.AreEqual(baseline, SceneObjectCount(), "objects accumulated");
        }

        [UnityTest]
        public IEnumerator RapidPresses_AreIgnoredMidTransition_AndCastIsExclusive()
        {
            yield return LoadScene();
            _ch.openDuration = 0.5f;
            int baseline = SceneObjectCount();

            yield return Tap(_kb.qKey);
            for (int i = 0; i < 5; i++) yield return Tap(_kb.qKey);   // spam while opening
            Assert.AreEqual(KaguraCharacterState.Opening, _ch.State, "extra Q presses must not reverse/restart opening");
            yield return Tap(_kb.kKey);
            Assert.AreEqual(KaguraCharacterState.Opening, _ch.State, "K is ignored unless Idle");

            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(KaguraCharacterState.Holding, _ch.State);
            yield return Tap(_kb.kKey);
            Assert.AreEqual(KaguraCharacterState.Holding, _ch.State, "K is ignored while holding");

            yield return Tap(_kb.digit1Key);
            Assert.AreEqual(KaguraCharacterState.Idle, _ch.State, "1 forces Idle");
            Assert.AreEqual(0f, _ch.UmbrellaOpenAmount, 1e-4f);

            int casts = 0;
            _ch.CastStarted += () => casts++;
            yield return Tap(_kb.kKey);
            Assert.AreEqual(KaguraCharacterState.Casting, _ch.State);
            for (int i = 0; i < 4; i++) yield return Tap(_kb.kKey);
            Assert.AreEqual(1, casts, "spamming K must not restart the cast");
            yield return Tap(_kb.qKey);
            Assert.AreEqual(KaguraCharacterState.Casting, _ch.State, "Q is ignored while casting");
            yield return new WaitForSeconds(Cast + 0.05f);
            Assert.AreEqual(KaguraCharacterState.Idle, _ch.State);

            Assert.AreEqual(baseline, SceneObjectCount(), "objects accumulated");
        }

        [UnityTest]
        public IEnumerator L_TogglesBarrier_Tab_TogglesPanel()
        {
            yield return LoadScene();
            Assert.IsFalse(_ch.BarrierActive);
            yield return Tap(_kb.lKey);
            Assert.IsTrue(_ch.BarrierActive);
            yield return Tap(_kb.lKey);
            Assert.IsFalse(_ch.BarrierActive);

            bool visible = _panel.Visible;
            yield return Tap(_kb.tabKey);
            Assert.AreEqual(!visible, _panel.Visible);
            yield return Tap(_kb.tabKey);
            Assert.AreEqual(visible, _panel.Visible);
        }

        [UnityTest]
        public IEnumerator R_ResetsEverything_TenRounds_WithoutAccumulation()
        {
            yield return LoadScene();
            int baseline = SceneObjectCount();
            for (int i = 0; i < 10; i++)
            {
                yield return Tap(_kb.qKey);   // mid-opening
                yield return Tap(_kb.lKey);   // barrier on
                _ch.transform.DOScale(1.1f, 5f); // a running tween that Reset must kill
                Assert.Greater(DOTween.TotalPlayingTweens(), 0);

                yield return Tap(_kb.rKey);
                Assert.AreEqual(KaguraCharacterState.Idle, _ch.State, $"round {i}");
                Assert.IsFalse(_ch.BarrierActive, $"round {i}");
                Assert.AreEqual(0f, _ch.UmbrellaOpenAmount, 1e-4f);
                Assert.AreEqual(0, DOTween.TotalPlayingTweens(), $"round {i}: tweens not killed");
                _ch.transform.localScale = Vector3.one;
            }
            Assert.AreEqual(10, _reset.ResetCount);
            Assert.AreEqual(baseline, SceneObjectCount(), "objects accumulated");
        }
    }
}
