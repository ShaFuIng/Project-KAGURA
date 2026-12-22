using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Tests
{
    /// <summary>
    /// Recompiling scripts during Play keeps the components but drops non-serialized state (System.Random) and does not call
    /// Awake / Start again. The fields must rebuild themselves instead of throwing a NullReferenceException every frame
    /// (seen in the user's Editor log 2026-12-17: 657,057 LeafField exceptions, 2,271 SakuraPetalField).
    /// </summary>
    public class LabRecompileGuardPlayModeTests
    {
        static void DropRng(object field)
        {
            var f = field.GetType().GetField("_rng", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, "private _rng field not found");
            f.SetValue(field, null);
        }

        IEnumerator Open(string scene)
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Editor only"); yield break;
#endif
            yield return null; yield return null;
        }

        [UnityTest]
        public IEnumerator Leaf_Field_Survives_Lost_Random()
        {
            yield return Open(ParticleArtLabPaths.LeafScenePath);
            var f = Object.FindFirstObjectByType<LeafField>();
            Assert.IsNotNull(f);
            f.autoStep = false;
            DropRng(f);
            Assert.DoesNotThrow(() => f.Step(1f / 30f));
            for (int i = 0; i < 300; i++) f.Step(1f / 30f);
            Assert.Greater(f.EmittedTotal, 0, "leaf field did not emit after rebuilding");
            f.autoStep = true; DropRng(f);
            for (int i = 0; i < 10; i++) yield return null; // Update path; an exception would fail the test via LogAssert
        }

        [UnityTest]
        public IEnumerator Sakura_Field_Survives_Lost_Random()
        {
            yield return Open(ParticleArtLabPaths.ScenePath);
            var f = Object.FindFirstObjectByType<SakuraPetalField>();
            Assert.IsNotNull(f);
            f.autoStep = false;
            DropRng(f);
            Assert.DoesNotThrow(() => f.Step(1f / 30f));
            for (int i = 0; i < 300; i++) f.Step(1f / 30f);
            Assert.Greater(f.AliveCount, 0, "sakura field has no petals after rebuilding");
            f.autoStep = true; DropRng(f);
            for (int i = 0; i < 10; i++) yield return null;
        }
    }
}
