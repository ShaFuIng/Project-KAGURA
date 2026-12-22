using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Kagura.Experiments.ParticleArtLab.Review
{
    /// <summary>
    /// Project KAGURA zone D REVIEW composition (optional, Editor Play Mode only; C78 closeout 2026-12-21).
    /// Lets the user open ONE formal scene and see the approved combination the C78 art was judged on:
    ///   ParticleArtLab_D_Rain_R07_C78 (R07 rain, leaves, C78 environment light, on by default, F11 since the closeout; F6 = diagnostics mask_6)
    ///   + the nine-tail v007 character of FoxTailPhase1 (loaded additively, AllNine, v007 on / v005 off), placed on the stage character
    ///   + the approved R02 character lighting: cool global 2D light (0.70, 0.78, 0.95) x0.80, three lantern point lights
    ///     (1.00, 0.74, 0.46) x0.55 at art (62,555) (1012,555) (1594,555), radius 30-330 art px, falloff 0.45, tails on the lit tail
    ///     shader, environment Sprite-Lit-Default renderers drawn with shared unlit copies (descending instance-id order), pixel contact
    ///     shadow core 0.62 / outer 0.34 (+5 px). R03 cast shadow and wet reflection are NOT part of this (deferred).
    /// This is the same composition the C78 tests use (DLightingR03 with cast / reflection off), ported to a formal runtime file so it no
    /// longer depends on any TEMP test assembly. The old HiFiIdle character of the scene is hidden (camera culling layer), not deleted.
    /// The R07 scene and the plain C78 scene are unchanged and stay the roll-back. Nothing is written to disk.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZoneDReviewR02V007 : MonoBehaviour
    {
        public const string ScenePath = ParticleArtLabPaths.Root + "/Scenes/ParticleArtLab_D_Rain_R07_C78_ReviewR02V007.unity";
        public const string FoxScenePath = "Assets/Kagura/Experiments/FoxTail/Scenes/FoxTailPhase1.unity";
        public const string TailShaderName = "Kagura/ZoneD/ReviewFoxTailSpriteLit2D_R02";
        public const int HiddenOldLayer = 29, MeasureLayer = 30, MeasureLightLayer = 28;
        public static readonly Vector2[] LanternArt = { new Vector2(62, 555), new Vector2(1012, 555), new Vector2(1594, 555) };

        [Header("Assigned by the installer")]
        public Shader tailShader;
        public bool composeOnStart = true;

        [Header("Approved R02 character lighting (do not change without a new approval)")]
        public Color coolColor = new Color(0.70f, 0.78f, 0.95f, 1f);
        public float coolIntensity = 0.80f;
        public Color lanternColor = new Color(1.00f, 0.74f, 0.46f, 1f);
        public float lanternIntensity = 0.55f;
        public float innerRadiusArt = 30f, outerRadiusArt = 330f;
        [Range(0, 1)] public float lanternFalloff = 0.45f;
        public Color shadowColor = new Color(0.035f, 0.045f, 0.075f, 1f);
        public float coreAlpha = 0.62f, outerAlpha = 0.34f;
        public int coreHalfHeight = 1, outerHalfHeight = 2, outerExtraHalfWidth = 5;
        public int shadowSortingOrder = 5;

        public bool Composed { get; private set; }
        public string Status { get; private set; } = "not composed";
        public Transform FoxRoot { get; private set; }
        public Transform OldRoot { get; private set; }
        public MonoBehaviour FoxController { get; private set; }
        public Light2D GlobalLight { get; private set; }
        public Light2D[] Lanterns { get; private set; }
        public SpriteRenderer Shadow { get; private set; }
        public readonly List<Renderer> Tails = new List<Renderer>();
        public readonly List<Renderer> EnvRenderers = new List<Renderer>();
        public readonly List<Material[]> EnvOriginal = new List<Material[]>(), EnvUnlit = new List<Material[]>();
        public float[] FootOffsetArt { get; private set; } = { -12f, 12f };
        public float[] FootHalfWidthArt { get; private set; } = { 8f, 8f };
        public int UnlitCopies { get; private set; }

        LabStage _st; ZoneDLightC78 _c78; Material _tailLit, _unlitTemplate;
        readonly List<Texture2D> _owned = new List<Texture2D>();

        IEnumerator Start() { if (composeOnStart) yield return Compose(); }

        static Object Get(object o, string field) => o?.GetType().GetField(field)?.GetValue(o) as Object;
        static object GetV(object o, string field) => o?.GetType().GetField(field)?.GetValue(o);
        static bool IsLit(Material m) => m != null && m.shader.name == "Universal Render Pipeline/2D/Sprite-Lit-Default";
        static bool IsUnder(Transform t, Transform root) { for (; t != null; t = t.parent) if (t == root) return true; return false; }
        static void SetLayerRec(Transform t, int layer) { t.gameObject.layer = layer; for (int i = 0; i < t.childCount; i++) SetLayerRec(t.GetChild(i), layer); }

        /// <summary>Loads FoxTailPhase1 additively and builds the review composition. Safe to call once.</summary>
        public IEnumerator Compose()
        {
            if (Composed) yield break;
#if UNITY_EDITOR
            _st = FindFirstObjectByType<LabStage>();
            _c78 = FindFirstObjectByType<ZoneDLightC78>();
            if (_st == null || _st.character == null || _st.cam == null) { Status = "no LabStage / character / camera"; Debug.LogWarning("[KAGURA][ZoneDReview] " + Status); yield break; }
            var own = gameObject.scene;
            var globals = new List<Light2D>();
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled && l.lightType == Light2D.LightType.Global && l.gameObject.scene == own) globals.Add(l);
            if (globals.Count != 1) { Status = "scene must have exactly one global 2D light, found " + globals.Count; Debug.LogWarning("[KAGURA][ZoneDReview] " + Status); yield break; }
            GlobalLight = globals[0];
            GlobalLight.enabled = false; // the fox scene brings its own global light: keep only one enabled while it loads
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(FoxScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            if (op == null) { GlobalLight.enabled = true; Status = "cannot load " + FoxScenePath; Debug.LogWarning("[KAGURA][ZoneDReview] " + Status); yield break; }
            yield return op;
            var fox = SceneManager.GetSceneByPath(FoxScenePath);
            foreach (var r in fox.GetRootGameObjects()) if (r.GetComponent<Camera>() != null || r.GetComponent<Light2D>() != null) r.SetActive(false);
            foreach (var l in FindObjectsByType<Light2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (l.gameObject.scene == fox && l.lightType == Light2D.LightType.Global) l.enabled = false;
            GlobalLight.enabled = true;
            yield return null; yield return null;
            foreach (var r in fox.GetRootGameObjects())
            {
                if (r.name == "Character") FoxRoot = r.transform;
                foreach (var m in r.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    var tn = m.GetType().Name;
                    if (tn == "FoxTailController") FoxController = m;
                    if (tn == "HiFiIdlePanel" || tn == "HiFiEarPanel") m.enabled = false;
                }
            }
            foreach (var cv in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (cv.gameObject.scene == fox) cv.enabled = false;
            if (FoxRoot == null || FoxController == null) { Status = "FoxTailPhase1 has no Character / FoxTailController"; Debug.LogWarning("[KAGURA][ZoneDReview] " + Status); yield break; }
            FoxController.GetType().GetField("showPanel")?.SetValue(FoxController, false);
            var g = GetV(FoxController, "global");
            string mode = GetV(FoxController, "mode")?.ToString();
            bool v007 = g != null && (bool)GetV(g, "nineV007"), v005 = g != null && (bool)GetV(g, "nineV005");
            if (mode != "AllNine" || !v007 || v005) Debug.LogWarning($"[KAGURA][ZoneDReview] FoxTailPhase1 is not AllNine / v007 on / v005 off (mode {mode}, v007 {v007}, v005 {v005})");

            OldRoot = _st.character;
            var sg = FoxRoot.gameObject.AddComponent<SortingGroup>();
            sg.sortingLayerID = _st.characterRenderer.sortingLayerID; sg.sortingOrder = _st.characterRenderer.sortingOrder;
            SetLayerRec(OldRoot, HiddenOldLayer);
            _st.cam.cullingMask &= ~(1 << HiddenOldLayer);
            Place();
            yield return null; Place();

            foreach (var r in FoxRoot.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("Tail_")) Tails.Add(r);
            MeasureFeet();
            BuildLighting();
            Composed = true;
            Status = $"composed: v007 {v007} (mode {mode}), tails {Tails.Count}, env unlit renderers {EnvRenderers.Count} ({UnlitCopies} shared copies), feet {FootOffsetArt[0]:0}/{FootOffsetArt[1]:0} half width {FootHalfWidthArt[0]:0}/{FootHalfWidthArt[1]:0}, C78 {(_c78 != null ? (_c78.Applied ? "on" : "off") : "missing")}";
            Debug.Log("[KAGURA][ZoneDReview] " + Status);
#else
            Status = "Editor Play Mode only"; yield break;
#endif
        }

        /// <summary>Puts the v007 character exactly where the stage character stands (the stage keeps walking it: A / D, Z / X / C).</summary>
        public void Place()
        {
            if (FoxRoot == null || OldRoot == null) return;
            FoxRoot.position = OldRoot.position; FoxRoot.rotation = OldRoot.rotation; FoxRoot.localScale = OldRoot.localScale;
        }

        void LateUpdate()
        {
            if (!Composed) return;
            Place();
            FollowShadow();
        }

        public float CharacterArtX => ParticleArtLabPaths.WorldToArt(FoxRoot.position).x;
        public void FollowShadow()
        {
            if (Shadow == null || FoxRoot == null) return;
            Shadow.transform.position = ParticleArtLabPaths.ArtToWorld(Mathf.Round(CharacterArtX), Mathf.Round(ParticleArtLabPaths.GroundY) + 0.5f);
        }

        // Same method as the C78 / R02 tests: render the v007 body alone (no tails) and split the lowest 4 rows into two feet.
        void MeasureFeet()
        {
            var cam = _st.cam;
            var bodyLayers = new Dictionary<Transform, int>();
            void Mark(Transform t) { bodyLayers[t] = t.gameObject.layer; if (!t.name.StartsWith("Tail_")) t.gameObject.layer = MeasureLayer; else t.gameObject.layer = HiddenOldLayer; for (int i = 0; i < t.childCount; i++) Mark(t.GetChild(i)); }
            Mark(FoxRoot);
            int keepLightLayer = GlobalLight.gameObject.layer; GlobalLight.gameObject.layer = MeasureLightLayer;
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            Color32[] Shot(int mask)
            {
                var kT = cam.targetTexture; var kM = cam.cullingMask; var kC = cam.clearFlags; var kB = cam.backgroundColor; var kR = cam.rect;
                cam.targetTexture = rt; cam.rect = new Rect(0, 0, 1, 1); cam.cullingMask = mask | (1 << MeasureLightLayer); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(false); RenderTexture.active = prev;
                cam.targetTexture = kT; cam.cullingMask = kM; cam.clearFlags = kC; cam.backgroundColor = kB; cam.rect = kR;
                return tex.GetPixels32();
            }
            var empty = Shot(0); var body = Shot(1 << MeasureLayer);
            foreach (var kv in bodyLayers) kv.Key.gameObject.layer = kv.Value;
            GlobalLight.gameObject.layer = keepLightLayer;
            rt.Release(); Destroy(rt); Destroy(tex);
            bool D(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) > 6 || Mathf.Abs(a.g - b.g) > 6 || Mathf.Abs(a.b - b.b) > 6;
            int yMax = -1; // top-left rows
            for (int y = H - 1; y >= 0 && yMax < 0; y--) for (int x = 0; x < W; x++) { int i = (H - 1 - y) * W + x; if (D(body[i], empty[i])) { yMax = y + 1; break; } }
            if (yMax < 0) { Debug.LogWarning("[KAGURA][ZoneDReview] feet not found: default contact shadow feet kept"); return; }
            var cols = new SortedSet<int>();
            for (int y = yMax - 4; y < yMax; y++) for (int x = 0; x < W; x++) { int i = (H - 1 - y) * W + x; if (D(body[i], empty[i])) cols.Add(x); }
            var c = new List<int>(cols);
            int gap = 0, split = -1; for (int i = 1; i < c.Count; i++) if (c[i] - c[i - 1] > gap) { gap = c[i] - c[i - 1]; split = i; }
            if (gap <= 2) { Debug.LogWarning("[KAGURA][ZoneDReview] two feet not separated: default contact shadow feet kept"); return; }
            float cx = CharacterArtX;
            float ArtX(int sx) => sx / (float)W * ParticleArtLabPaths.ArtW;
            float l0 = ArtX(c[0]), l1 = ArtX(c[split - 1] + 1), r0 = ArtX(c[split]), r1 = ArtX(c[c.Count - 1] + 1);
            FootOffsetArt = new[] { Mathf.Round((l0 + l1) * 0.5f - cx), Mathf.Round((r0 + r1) * 0.5f - cx) };
            FootHalfWidthArt = new[] { Mathf.Max(4f, Mathf.Round((l1 - l0) * 0.5f)), Mathf.Max(4f, Mathf.Round((r1 - r0) * 0.5f)) };
        }

        void BuildLighting()
        {
            var ts = tailShader != null ? tailShader : Shader.Find(TailShaderName);
            var unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            _tailLit = new Material(ts) { name = "M_FoxTail_Lit2D_R02_review_runtime" };
            _unlitTemplate = new Material(unlit) { name = "Sprite-Unlit-Default_R02_review_runtime" };
            // as the C78 test composition: take C78 off first so the back layer's ORIGINAL lit material gets its unlit copy too
            bool c78WasOn = _c78 != null && _c78.Applied;
            if (c78WasOn) _c78.Remove();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (IsUnder(r.transform, FoxRoot) || IsUnder(r.transform, OldRoot)) continue;
                var a = r.sharedMaterials; bool any = false; foreach (var m in a) if (IsLit(m)) any = true;
                if (any) { EnvRenderers.Add(r); EnvOriginal.Add(a); }
            }
            var distinct = new List<Material>();
            foreach (var a in EnvOriginal) foreach (var m in a) if (IsLit(m) && !distinct.Contains(m)) distinct.Add(m);
            distinct.Sort((x, y) => x.GetInstanceID().CompareTo(y.GetInstanceID())); distinct.Reverse();
            var map = new Dictionary<Material, Material>();
            foreach (var m in distinct) map[m] = new Material(m) { shader = unlit, name = m.name + "_unlitR02review" };
            UnlitCopies = map.Count;
            foreach (var a in EnvOriginal) { var b = new Material[a.Length]; for (int i = 0; i < b.Length; i++) b[i] = IsLit(a[i]) ? map[a[i]] : a[i]; EnvUnlit.Add(b); }

            Lanterns = new Light2D[LanternArt.Length];
            for (int i = 0; i < Lanterns.Length; i++)
            {
                var go = new GameObject($"ReviewLanternLight_R02_{i + 1}"); go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light2D>(); l.lightType = Light2D.LightType.Point;
                l.transform.position = ParticleArtLabPaths.ArtToWorld(LanternArt[i].x, LanternArt[i].y);
                l.color = lanternColor; l.intensity = lanternIntensity; l.falloffIntensity = lanternFalloff;
                l.pointLightInnerRadius = innerRadiusArt / ParticleArtLabPaths.ArtPerUnit; l.pointLightOuterRadius = outerRadiusArt / ParticleArtLabPaths.ArtPerUnit;
                Lanterns[i] = l;
            }
            var sgo = new GameObject("ReviewContactShadow_R02"); sgo.transform.SetParent(transform, false);
            Shadow = sgo.AddComponent<SpriteRenderer>(); Shadow.sharedMaterial = _unlitTemplate; Shadow.sortingOrder = shadowSortingOrder;
            BuildShadowSprite();

            for (int i = 0; i < EnvRenderers.Count; i++) EnvRenderers[i].sharedMaterials = EnvUnlit[i];
            foreach (var r in Tails) r.sharedMaterial = _tailLit;
            GlobalLight.color = coolColor; GlobalLight.intensity = coolIntensity;
            foreach (var l in Lanterns) { l.enabled = true; RefreshLight(l); }
            Shadow.enabled = true; FollowShadow();
            // the back layer is one of the environment renderers: C78 goes back on top of its unlit copy (F11 off = that unlit copy)
            if (_c78 != null && (c78WasOn || _c78.c78On)) { _c78.Apply(); }
        }

        void BuildShadowSprite()
        {
            int x0 = int.MaxValue, x1 = int.MinValue;
            for (int f = 0; f < 2; f++)
            {
                x0 = Mathf.Min(x0, Mathf.FloorToInt(FootOffsetArt[f] - FootHalfWidthArt[f] - outerExtraHalfWidth));
                x1 = Mathf.Max(x1, Mathf.CeilToInt(FootOffsetArt[f] + FootHalfWidthArt[f] + outerExtraHalfWidth));
            }
            int w = x1 - x0 + 1, h = 2 * outerHalfHeight + 1;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float ax = x0 + x + 0.5f; int dy = y - outerHalfHeight; float a = 0f;
                    for (int f = 0; f < 2; f++)
                    {
                        float dx = Mathf.Abs(ax - FootOffsetArt[f]);
                        float rc = FootHalfWidthArt[f], ro = FootHalfWidthArt[f] + outerExtraHalfWidth;
                        bool core = Mathf.Abs(dy) <= coreHalfHeight && (dx / rc) * (dx / rc) + (dy / (coreHalfHeight + 0.5f)) * (dy / (coreHalfHeight + 0.5f)) <= 1f;
                        bool outer = (dx / ro) * (dx / ro) + (dy / (outerHalfHeight + 0.5f)) * (dy / (outerHalfHeight + 0.5f)) <= 1f;
                        a = Mathf.Max(a, core ? coreAlpha : outer ? outerAlpha : 0f);
                    }
                    var c = shadowColor; c.a = a; px[y * w + x] = c;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "contact_shadow_R02_review_runtime" };
            tex.SetPixels32(px); tex.Apply(false, false); _owned.Add(tex);
            Shadow.sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2((-x0) / (float)w, (outerHalfHeight + 0.5f) / h), ParticleArtLabPaths.ArtPerUnit, 0, SpriteMeshType.FullRect);
        }

        static readonly System.Reflection.MethodInfo s_UpdateMesh = typeof(Light2D).GetMethod("UpdateMesh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        static readonly System.Reflection.MethodInfo s_UpdateSphere = typeof(Light2D).GetMethod("UpdateBoundingSphere", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        /// <summary>A Light2D enabled in the same frame it is rendered is otherwise culled (URP 17): rebuild its mesh and bounds now.</summary>
        public static void RefreshLight(Light2D l)
        {
            if (l == null || s_UpdateMesh == null || s_UpdateSphere == null) return;
            s_UpdateMesh.Invoke(l, new object[] { true }); s_UpdateSphere.Invoke(l, null);
        }

        void OnDestroy()
        {
            foreach (var t in _owned) if (t != null) Destroy(t);
            if (_tailLit != null) Destroy(_tailLit);
            if (_unlitTemplate != null) Destroy(_unlitTemplate);
        }

        public string Describe() =>
            $"R02 review: cool ({coolColor.r:0.00},{coolColor.g:0.00},{coolColor.b:0.00}) x{coolIntensity:0.00}; lanterns ({lanternColor.r:0.00},{lanternColor.g:0.00},{lanternColor.b:0.00}) x{lanternIntensity:0.00} radius {innerRadiusArt}-{outerRadiusArt} falloff {lanternFalloff:0.00}; " +
            $"contact shadow core a{coreAlpha:0.00} outer a{outerAlpha:0.00} +{outerExtraHalfWidth} px order {shadowSortingOrder}; {Status}";
    }
}
