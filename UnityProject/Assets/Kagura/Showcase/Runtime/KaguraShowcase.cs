using System.Collections.Generic;
using Kagura.Experiments.FoxTail;
using Kagura.Experiments.HiFiIdle;
using Kagura.Experiments.ParticleArtLab;
using Kagura.Experiments.ParticleArtLab.Fog;
using Kagura.Experiments.ParticleArtLab.Review;
using Kagura.Experiments.R74Player;
using Kagura.Experiments.ToriiPass;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Kagura.Showcase
{
    /// <summary>
    /// KAGURA VFX Showcase: one mouse-driven tool bench (IMGUI, right side, collapsible, H hides it) for the final
    /// presentation. Lives in KaguraFinalDemo.unity (DontDestroyOnLoad) and re-binds to the existing experiment
    /// components after every scene switch. Every toggle drives the real component (no UI-only state).
    /// While active it sets <see cref="ShowcaseInputGate.Active"/> so the experiment panels' hotkeys and IMGUI are off;
    /// only H (tool bench) and the stage's walk keys (A/D, arrows, Z/X/C) stay live.
    /// </summary>
    public sealed class KaguraShowcase : MonoBehaviour
    {
        public enum Stage { Character, ZoneC, ZoneD, ZoneE }
        public static readonly string[] StageScenes = { "KaguraFinalDemo", "KaguraFinalDemo_C", "KaguraFinalDemo", "KaguraFinalDemo_E" };
        public static readonly string[] StageLabels = { "Character", "C  Sakura shrine", "D  Rain forest", "E  Torii (beta)" };
        public const string SceneFolder = "Assets/Kagura/Scenes/";

        public Volume volume;
        public Stage stage = Stage.ZoneD;
        public bool panelVisible = true, panelCollapsed;

        public static KaguraShowcase Instance { get; private set; }

        // bound components (re-found after each load)
        public Camera Cam { get; private set; }
        public HiFiIdleController Idle { get; private set; }
        public HiFiIdleExpressionController Expr { get; private set; }
        public FoxTailController Fox { get; private set; }
        public RainFieldR04 Rain { get; private set; }
        public RainR04Panel RainPanel { get; private set; }
        public LeafField Leaves { get; private set; }
        public SakuraPetalField Sakura { get; private set; }
        public ZoneDLightC78 C78 { get; private set; }
        public ZoneDReviewR02V007 Review { get; private set; }
        public LabStage LabStage { get; private set; }
        public ToriiPassController Torii { get; private set; }
        public ZoneDFogStack Fog { get; private set; }
        public R74Player R74 { get; private set; }

        /// <summary>R74 umbrella character (keyboard) replaces the HiFi character in zone D; off = the original showcase.</summary>
        public bool r74On;
        /// <summary>Zone D enters with R74 (user, 2026-12-22); the Scene toggle still switches back to the original Idle.</summary>
        public bool r74Default = true;
        // explicit character roots (cached once per switch, never searched per frame): the stage's own HiFi root
        // (LabStage.character, culled on layer 29 by the review) and the visible v007 root of the additive FoxTailPhase1 scene
        // (ZoneDReviewR02V007.FoxRoot: Body_Clean_v001, Tail_01..09, ears). forceRenderingOff + the original value per renderer.
        readonly List<Renderer> _r74Hidden = new List<Renderer>();
        readonly List<bool> _r74HiddenPrev = new List<bool>();
        bool _r74SavedKeys; float _r74SavedX;
        public int R74HiddenCount => _r74Hidden.Count;
        /// <summary>R74 x rain (character rain, umbrella impacts and drips); bound while R74 is on in a zone with rain.</summary>
        public R74RainInteraction RainInter { get; private set; }

        // showcase state (applied to the components)
        public bool postOn = true, bloomOn = true, colorOn = true, vignetteOn = true;
        public float postWeight = 1f;
        public bool paused;
        public bool leavesOn = true, sakuraOn = true;
        public int windPreset = 1;      // 0 none, 1 breeze, 2 gust, 3 reverse
        public bool streaksOn = true, walkSplashOn = true, impactsOn = true, waterOn = true;
        public bool c78On = true, forestOn = true, lanternOn = true, wetOn = true, charLightOn = true, contactShadowOn = true;
        public int rainRate = 1;
        public bool idleOn = true, blinkOn = true;
        public bool fogOn = true, f01On = true, f02On = true, f03On = true, f04On = true, f05On = true;
        public float fogDensity = 1f;
        public float breathAmp = -1f, breathBpm = -1f;
        public string LastAction { get; private set; } = "ready";

        IdleSettings _idleDefaults; bool _haveIdleDefaults;
        bool _pendingStageDefaults = true;

        public static readonly string[] WindLabels = { "None", "Breeze", "Gust", "Reverse" };
        // leaf / rain wind (D) and sakura wind (C/E): the presets of the existing lab panels (keys 0..3)
        static readonly Vector2[] LeafWind = { new Vector2(0f, 0f), new Vector2(-65f, 0.35f), new Vector2(-110f, 0.9f), new Vector2(65f, 0.35f) };
        static readonly Vector2[] SakuraWind = { new Vector2(0f, 0f), new Vector2(-65f, 0.35f), new Vector2(-150f, 0.6f), new Vector2(65f, 0.35f) };

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            ShowcaseInputGate.Active = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            RainInter = gameObject.AddComponent<R74RainInteraction>();
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            ShowcaseInputGate.Active = false;
            Time.timeScale = 1f;
            Instance = null;
        }

        void Start() { Bind(); }

        void OnSceneLoaded(Scene s, LoadSceneMode m) { _pendingStageDefaults = true; Bind(); }

        static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>();

        /// <summary>Find the experiment components of the loaded zone and hand their input to the showcase.</summary>
        public void Bind()
        {
            Cam = Camera.main != null ? Camera.main : Find<Camera>();
            Fox = Find<FoxTailController>();
            Idle = Fox != null && Fox.controller != null ? Fox.controller : Find<HiFiIdleController>();
            Expr = Fox != null && Fox.expression != null ? Fox.expression : Find<HiFiIdleExpressionController>();
            Rain = Find<RainFieldR04>(); RainPanel = Find<RainR04Panel>();
            Leaves = Find<LeafField>(); Sakura = Find<SakuraPetalField>();
            C78 = Find<ZoneDLightC78>(); Review = Find<ZoneDReviewR02V007>();
            LabStage = Find<LabStage>(); Torii = Find<ToriiPassController>(); Fog = Find<ZoneDFogStack>(); R74 = Find<R74Player>();
            // hand input to the showcase: the remaining per-component key flags
            if (C78 != null) C78.keyToggle = false;
            foreach (var f in Object.FindObjectsByType<ToriiFieldIdle>(FindObjectsSortMode.None)) f.toggleKey = false;
            if (RainPanel != null) { RainPanel.keys = false; RainPanel.showPanel = false; }
            ApplyPost();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) panelVisible = !panelVisible;
            if (_pendingStageDefaults && StageReady)
            {
                _pendingStageDefaults = false; Bind(); CaptureIdleDefaults(); ApplyStage();
                if ((stage == Stage.ZoneD && r74Default) || _resumeR74) SetR74(true);
                _resumeR74 = false;
                if (_tp == TPhase.Loading) ArriveAfterTransition();
            }
            TickTransition();
            ApplyContinuous();
        }

        void LateUpdate()
        {
            if (!r74On) return;
            if (R74 == null || !R74.Active || StageCharacter == null) { SetR74(false); return; }
            R74.showHint = panelVisible;
            // keep the character left of the tool bench while it is shown (the zone has no art beyond 1632 px)
            R74.maxArtX = panelVisible && !panelCollapsed ? 1200f : 1480f;
        }

        /// <summary>The composed scene parts exist (D composes the fox one or two frames after load).</summary>
        public bool StageReady => (Review == null || Review.Composed) && Cam != null;

        void CaptureIdleDefaults()
        {
            if (Idle == null) return;
            _idleDefaults = Idle.settings; _haveIdleDefaults = true;
            breathAmp = Idle.settings.breathAmplitude; breathBpm = Idle.settings.breathBpm;
        }

        // ------------------------------------------------------------------ actions

        public void LoadStage(Stage s)
        {
            _resumeR74 = r74On && (s == Stage.ZoneC || s == Stage.ZoneD || s == Stage.ZoneE); // R74 mode survives a scene switch
            SetR74(false);
            stage = s;
            LastAction = "load " + StageLabels[(int)s];
            SetPaused(false);
            string scene = StageScenes[(int)s];
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(SceneFolder + scene + ".unity", new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene);
#endif
        }

        /// <summary>Stage defaults: the approved look of the zone (full effects). Character = zone D with environment effects off.</summary>
        void ApplyStage()
        {
            SetFull(stage != Stage.Character);
            if (stage == Stage.Character) { idleOn = blinkOn = true; postOn = true; fogOn = false; ApplyIdle(); ApplyPost(); ApplyFog(); LastAction = "character stage (zone D, environment effects off)"; }
        }

        /// <summary>Full effects (approved defaults) or the original picture (no showcase effects, no post, no idle motion).</summary>
        public void SetFull(bool full)
        {
            rainRate = full ? 1 : -1;
            leavesOn = sakuraOn = full;
            windPreset = full ? 1 : 0;
            streaksOn = walkSplashOn = impactsOn = waterOn = true;
            c78On = forestOn = lanternOn = wetOn = full;
            charLightOn = contactShadowOn = true;
            postOn = full; bloomOn = colorOn = vignetteOn = true; postWeight = 1f;
            idleOn = full; blinkOn = full;
            fogOn = full; f01On = f02On = f03On = f04On = f05On = true; fogDensity = 1f;
            if (_haveIdleDefaults) { breathAmp = _idleDefaults.breathAmplitude; breathBpm = _idleDefaults.breathBpm; }
            ApplyAll();
            LastAction = full ? "FULL effects (approved defaults)" : "ORIGINAL picture";
        }

        public void ResetDefaults() { LastAction = "reset defaults"; LoadStage(stage); }

        // ------------------------------------------------------------------ R74 umbrella character (zone D)

        bool _resumeR74;
        bool UsesTorii => stage == Stage.ZoneE && Torii != null;
        Transform StageCharacter => UsesTorii ? Torii.character : LabStage != null ? LabStage.character : null;
        /// <summary>Feet line in art px (C / D LabStage.groundY 747; E ToriiPass ground 249 canvas px x 3 = 747).</summary>
        float StageGroundArt => UsesTorii ? ToriiPassPaths.GroundY * 3f : LabStage != null ? LabStage.groundY : ParticleArtLabPaths.GroundY;
        bool StageKeys
        {
            get => UsesTorii ? Torii.keys : LabStage != null && LabStage.keys;
            set { if (UsesTorii) Torii.keys = value; else if (LabStage != null) LabStage.keys = value; }
        }
        float StageX
        {
            get => UsesTorii ? Torii.characterX : LabStage != null ? LabStage.characterX : 0f;
            set { if (UsesTorii) { Torii.characterX = value; Torii.ApplyPosition(); } else if (LabStage != null) { LabStage.characterX = value; LabStage.ApplyPosition(); } }
        }

        public bool R74Available => (stage == Stage.ZoneD || stage == Stage.ZoneC || stage == Stage.ZoneE) && StageCharacter != null && StageReady && EnsureR74();

        /// <summary>KaguraFinalDemo has a saved R74_UmbrellaPlayer; the C / E copies get one at run time (frames load from Resources).</summary>
        bool EnsureR74()
        {
            if (R74 != null) return true;
            R74 = Find<R74Player>();
            if (R74 == null) R74 = new GameObject("R74_UmbrellaPlayer (runtime)").AddComponent<R74Player>();
            return R74 != null;
        }

        /// <summary>On: hide the HiFi character (stage root + review v007 root: body, nine tails, ears), give A/D to R74 and start
        /// it at its start point. Off, or when the R74 data fails: restore exactly the hidden renderers, the walk keys and the
        /// character position.</summary>
        public void SetR74(bool on)
        {
            if (on == r74On) return;
            if (on)
            {
                if (!R74Available) return;
                _r74SavedKeys = StageKeys; _r74SavedX = StageX;
                R74.groundArtY = StageGroundArt;
                if (!R74.Activate()) { LastAction = "R74 data missing: original character kept"; Debug.LogWarning("[KAGURA][Showcase] R74 activate failed: " + R74.LastError); return; }
                StageKeys = false;
                HideHiFi();
                R74.Placed -= OnR74Placed; R74.Placed += OnR74Placed;
                R74.EdgeIntent -= OnR74Edge; R74.EdgeIntent += OnR74Edge;
                r74On = true;
                OnR74Placed(R74.CurrentArtX);
                if (RainInter != null && Rain != null) RainInter.Bind(R74, Rain);
                LastAction = "R74 umbrella play (keyboard)";
            }
            else
            {
                r74On = false;
                if (RainInter != null) RainInter.Unbind();
                if (R74 != null) { R74.Placed -= OnR74Placed; R74.EdgeIntent -= OnR74Edge; R74.Deactivate(); }
                RestoreHiFi();
                if (StageCharacter != null)
                {
                    StageKeys = _r74SavedKeys; StageX = _r74SavedX;
                    if (Review != null && Review.Composed) { Review.Place(); Review.FollowShadow(); }
                }
                LastAction = "R74 off (original character)";
            }
        }

        // ------------------------------------------------------------------ automatic scene transition (C <-> D <-> E)
        /// <summary>Walking R74 off a real scene edge changes the zone: C sakura shrine | D rain forest | E torii.
        /// Fade out, load, spawn at the opposite side, fade in; then a cooldown and the character must walk away from the
        /// entry before another exit counts. Never during replay, tour, pause or a running transition. Off = buttons only.</summary>
        public bool autoTransition = true;
        public const float FadeSeconds = 0.35f, TransitionCooldown = 1.5f, ReArmDistanceArt = 120f;
        enum TPhase { None, FadeOut, Loading, FadeIn }
        TPhase _tp; float _fade, _cooldownUntil, _armX; bool _armed = true; int _tDir; Stage _tTarget;
        R74Mode _tMode;
        public bool Transitioning => _tp != TPhase.None;
        public int TransitionCount { get; private set; }
        public string LastTransition { get; private set; } = "";

        public static bool NextStage(Stage from, int dir, out Stage to)
        {
            to = from;
            if (from == Stage.ZoneD) { to = dir > 0 ? Stage.ZoneE : Stage.ZoneC; return true; }
            if (from == Stage.ZoneC && dir > 0) { to = Stage.ZoneD; return true; }
            if (from == Stage.ZoneE && dir < 0) { to = Stage.ZoneD; return true; }
            return false;
        }

        public string TransitionBlockReason(int dir)
        {
            if (!autoTransition) return "auto transition off";
            if (_tp != TPhase.None) return "transition running";
            if (!r74On || R74 == null) return "R74 off";
            if (R74.Replaying) return "replay";
            if (paused || R74.Machine == null || R74.Machine.paused) return "paused";
            var tour = GetComponent<KaguraShowcaseTour>(); if (tour != null && tour.Running) return "tour";
            if (Time.unscaledTime < _cooldownUntil) return "cooldown";
            if (!_armed) return "not left the entry yet";
            if (!NextStage(stage, dir, out _)) return "no exit on this side";
            return null;
        }

        void OnR74Edge(int dir)
        {
            if (TransitionBlockReason(dir) != null) return;
            NextStage(stage, dir, out _tTarget);
            _tDir = dir; _tMode = R74.Machine.s.mode; _tp = TPhase.FadeOut; _fade = 0f;
            R74.keyboard = false; R74.Machine.Motion(0);
            LastTransition = $"{StageLabels[(int)stage]} -> {StageLabels[(int)_tTarget]}";
        }

        void TickTransition()
        {
            float dt = Time.unscaledDeltaTime;
            // re-arm only after the fade-in, once the character has walked away from where it entered
            if (!_armed && _tp == TPhase.None && r74On && R74 != null && R74.Active && Mathf.Abs(R74.CurrentArtX - _armX) > ReArmDistanceArt) _armed = true;
            switch (_tp)
            {
                case TPhase.FadeOut:
                    _fade = Mathf.Min(1f, _fade + dt / FadeSeconds);
                    if (_fade >= 1f) { _tp = TPhase.Loading; LoadStage(_tTarget); _resumeR74 = true; }
                    break;
                case TPhase.FadeIn:
                    _fade = Mathf.Max(0f, _fade - dt / FadeSeconds);
                    if (_fade <= 0f) { _tp = TPhase.None; if (R74 != null) R74.keyboard = true; }
                    break;
            }
        }

        void ArriveAfterTransition()
        {
            if (r74On && R74 != null)
            {
                float x = _tDir > 0 ? R74.exitMinArtX + 50f : R74.exitMaxArtX - 50f;
                R74.startArtX = x;
                R74.Machine.s = R74Machine.Fresh(_tMode == R74Mode.Open ? R74Mode.Open : _tMode);
                R74.keyboard = false;
                _armX = x; _armed = false;
            }
            _cooldownUntil = Time.unscaledTime + TransitionCooldown;
            _tp = TPhase.FadeIn; TransitionCount++;
            LastAction = "auto transition " + LastTransition;
        }

        static Texture2D _black;
        void DrawFade()
        {
            if (_fade <= 0f) return;
            if (_black == null) { _black = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; _black.SetPixel(0, 0, Color.black); _black.Apply(); }
            var m = GUI.matrix; GUI.matrix = Matrix4x4.identity;
            var c = GUI.color; GUI.color = new Color(1f, 1f, 1f, _fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _black);
            GUI.color = c; GUI.matrix = m;
        }

        void HideHiFi()
        {
            _r74Hidden.Clear(); _r74HiddenPrev.Clear();
            void Add(Transform root)
            {
                if (root == null) return;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SpriteMask || _r74Hidden.Contains(r)) continue;
                    _r74Hidden.Add(r); _r74HiddenPrev.Add(r.forceRenderingOff);
                }
            }
            Add(StageCharacter);
            if (Review != null) Add(Review.FoxRoot);
            foreach (var r in _r74Hidden) if (r != null) r.forceRenderingOff = true;
        }

        void RestoreHiFi()
        {
            for (int i = 0; i < _r74Hidden.Count; i++) if (_r74Hidden[i] != null) _r74Hidden[i].forceRenderingOff = _r74HiddenPrev[i];
            _r74Hidden.Clear(); _r74HiddenPrev.Clear();
        }

        /// <summary>Called by R74Player right after it places its sprite (same frame, after LabStage's Update): the hidden stage
        /// character, the review v007 root and the R02 contact shadow follow R74's feet without a frame of lag.</summary>
        void OnR74Placed(float artX)
        {
            if (!r74On) return;
            if (!UsesTorii && LabStage != null) { LabStage.characterX = artX; LabStage.ApplyPosition(); }
            if (Review != null && Review.Composed) { Review.Place(); Review.FollowShadow(); }
            for (int i = 0; i < _r74Hidden.Count; i++) if (_r74Hidden[i] != null && !_r74Hidden[i].forceRenderingOff) _r74Hidden[i].forceRenderingOff = true;
        }

        public void SetPaused(bool p) { paused = p; Time.timeScale = p ? 0f : 1f; LastAction = p ? "paused" : "running"; }

        public void ApplyAll()
        {
            ApplyRain(); ApplyWind(); ApplyParticles(); ApplyLight(); ApplyIdle(); ApplyPost(); ApplyFog();
        }

        public void ApplyRain()
        {
            if (Rain == null) return;
            if (Rain.rate != rainRate) Rain.ApplyRate(rainRate);
            for (int l = 0; l < Rain.settings.layerVisible.Length; l++) Rain.settings.layerVisible[l] = streaksOn;
            Rain.settings.splashVisible = walkSplashOn;
            Rain.impacts = impactsOn;
            Rain.r05Visible = waterOn;
            Rain.ApplyVisibility();
        }

        public void ApplyWind()
        {
            var lw = LeafWind[windPreset]; var sw = SakuraWind[windPreset];
            if (Leaves != null) { var w = Leaves.Wind; w.speed = lw.x; w.gust = lw.y; }
            if (Sakura != null) { Sakura.settings.wind.speed = sw.x; Sakura.settings.wind.gust = sw.y; }
            // the idle's own wind stays at the approved no-wind Idle (v007): showcase wind drives particles, rain and C78 canopy only
        }

        public void TriggerGust() { if (Leaves != null) { Leaves.TriggerGust(); LastAction = "manual gust"; } }

        public void ApplyParticles()
        {
            if (Leaves != null) { if (RainPanel != null) RainPanel.SetLeaves(leavesOn); else Leaves.SetRenderersEnabled(leavesOn); }
            if (Sakura != null) Sakura.SetRenderersEnabled(sakuraOn);
        }

        public void ApplyLight()
        {
            if (C78 != null)
            {
                C78.forestOn = forestOn; C78.lanternGlowOn = lanternOn; C78.wetOn = wetOn;
                if (C78.c78On != c78On || C78.Applied != c78On) C78.SetC78(c78On);
            }
            if (Review != null && Review.Composed)
            {
                if (Review.Lanterns != null) foreach (var l in Review.Lanterns) if (l != null) l.enabled = charLightOn;
                if (Review.Shadow != null) Review.Shadow.enabled = contactShadowOn;
            }
        }

        public void ApplyIdle()
        {
            if (Idle != null)
            {
                Idle.EffectEnabled = idleOn;
                if (breathAmp >= 0f) Idle.settings.breathAmplitude = breathAmp;
                if (breathBpm > 0f) Idle.BreathBpm = breathBpm;
                Idle.NotifyChanged();
            }
            if (Expr != null && Expr.Ready && Expr.settings.naturalBlink != blinkOn) Expr.SetNaturalBlink(blinkOn);
        }

        public void ApplyPost()
        {
            if (Cam != null)
            {
                var data = Cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = postOn;
                data.volumeLayerMask = ~0;
                Cam.allowHDR = true;
            }
            if (volume == null) return;
            volume.enabled = postOn;
            volume.weight = postWeight;
            var p = volume.profile; // runtime instance: the asset VP_KaguraShowcase is never modified
            if (p == null) return;
            if (p.TryGet<Bloom>(out var b)) b.active = bloomOn;
            if (p.TryGet<ColorAdjustments>(out var c)) c.active = colorOn;
            if (p.TryGet<Vignette>(out var v)) v.active = vignetteOn;
        }

        void ApplyContinuous()
        {
            // keep components on the showcase state (some reset themselves on their own resets)
            if (Review != null && Review.Composed && Review.Shadow != null && Review.Shadow.enabled != contactShadowOn) Review.Shadow.enabled = contactShadowOn;
        }

        // character position
        public void Walk(float artDx)
        {
            if (LabStage != null) { LabStage.characterX += artDx; LabStage.characterX = Mathf.Clamp(LabStage.characterX, 60f, 1572f); }
            else if (Torii != null) Torii.Move(artDx);
        }
        public void Station(int i)
        {
            if (LabStage != null && LabStage.stations != null && i < LabStage.stations.Length) LabStage.characterX = LabStage.stations[i];
            else if (Torii != null) Torii.SetX(Mathf.Lerp(ToriiPassPaths.MinX, ToriiPassPaths.MaxX, i / 2f));
        }

        // ------------------------------------------------------------------ IMGUI tool bench
        static Texture2D _bg, _accent, _gold, _btn, _btnOn, _btnHover;
        GUIStyle _h, _label, _small, _button, _on, _box;
        Vector2 _scroll;
        readonly Dictionary<string, bool> _open = new Dictionary<string, bool>();

        public static readonly Color Bg = new Color(0.05f, 0.05f, 0.07f, 0.82f);
        public static readonly Color Gold = new Color(0.93f, 0.74f, 0.36f, 1f);
        public static readonly Color Vermilion = new Color(0.86f, 0.24f, 0.16f, 1f);

        static Texture2D Tex(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }

        void Styles()
        {
            if (_h != null && _bg != null) return;
            _bg = Tex(Bg); _accent = Tex(Vermilion); _gold = Tex(Gold);
            _btn = Tex(new Color(1f, 1f, 1f, 0.10f)); _btnHover = Tex(new Color(1f, 1f, 1f, 0.20f)); _btnOn = Tex(new Color(0.86f, 0.24f, 0.16f, 0.90f));
            _h = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Gold } };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 13, normal = { textColor = Color.white }, wordWrap = true };
            _small = new GUIStyle(_label) { fontSize = 11, normal = { textColor = new Color(1f, 1f, 1f, 0.70f) } };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 13, clipping = TextClipping.Clip, normal = { background = _btn, textColor = Color.white }, hover = { background = _btnHover, textColor = Color.white }, active = { background = _btnOn, textColor = Color.white }, border = new RectOffset(0, 0, 0, 0), padding = new RectOffset(6, 6, 4, 4), margin = new RectOffset(2, 2, 2, 2) };
            _on = new GUIStyle(_button) { normal = { background = _btnOn, textColor = Color.white }, hover = { background = _btnOn, textColor = Color.white }, fontStyle = FontStyle.Bold };
            _box = new GUIStyle(GUI.skin.box) { normal = { background = _bg }, padding = new RectOffset(10, 10, 8, 8) };
        }

        public const float PanelW = 330f, Inner = 288f;
        public float UiScale => Mathf.Clamp(Screen.height / 1080f, 0.70f, 1.25f);

        void OnGUI()
        {
            DrawFade();
            if (!panelVisible) return;
            Styles();
            float s = UiScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            if (panelCollapsed)
            {
                var r = new Rect(sw - 46, 12, 36, 120);
                GUI.Box(r, GUIContent.none, _box);
                if (GUI.Button(new Rect(r.x + 3, r.y + 4, 30, 112), "<\nK\nA\nG\nU\nR\nA", _button)) panelCollapsed = false;
                return;
            }
            var area = new Rect(sw - PanelW - 10, 10, PanelW, sh - 20);
            GUI.Box(area, GUIContent.none, _box);
            GUI.DrawTexture(new Rect(area.x, area.y, area.width, 3), _accent);
            GUILayout.BeginArea(new Rect(area.x + 10, area.y + 8, area.width - 20, area.height - 14));
            GUILayout.BeginHorizontal();
            GUILayout.Label("KAGURA VFX Showcase", _h);
            if (GUILayout.Button(">", _button, GUILayout.Width(28))) panelCollapsed = true;
            if (GUILayout.Button("H", _button, GUILayout.Width(28))) panelVisible = false;
            GUILayout.EndHorizontal();
            GUILayout.Label($"{StageLabels[(int)stage]}  |  {LastAction}", _small);

            // global
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Original", _button)) SetFull(false);
            if (GUILayout.Button("Full FX", _button)) SetFull(true);
            if (GUILayout.Button(paused ? "Resume" : "Pause", paused ? _on : _button)) SetPaused(!paused);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset defaults", _button)) ResetDefaults();
            if (GUILayout.Button("Hide bench (H)", _button)) panelVisible = false;
            GUILayout.EndHorizontal();

            _scroll = GUILayout.BeginScrollView(_scroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
            if (Section("Scene", true))
            {
                for (int i = 0; i < StageLabels.Length; i++)
                    if (GUILayout.Button(StageLabels[i], stage == (Stage)i ? _on : _button)) LoadStage((Stage)i);
                if (R74Available || r74On)
                {
                    bool n = Toggle("R74 umbrella play (keyboard)", r74On);
                    if (n != r74On) SetR74(n);
                    if (r74On)
                    {
                        GUILayout.Label("A/D or Left/Right walk, Space open/close, 1 free hands, 2 umbrella, Shift half speed, P pause, R reset", _small);
                        if (GUILayout.Button(R74.Replaying ? $"Replay running  {R74.ReplayTick}/990" : "Replay approved sequence (991 f)", R74.Replaying ? _on : _button, GUILayout.Width(Inner - 4)))
                        { if (R74.Replaying) R74.StopReplay(); else R74.StartReplay(); }
                        autoTransition = Toggle("Auto Transition (C | D | E)", autoTransition);
                    }
                }
                if ((LabStage != null || Torii != null) && !r74On)
                {
                    GUILayout.Label("Character position (keys A/D, Z/X/C)", _small);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.RepeatButton("<", _button, GUILayout.Width(Inner / 5 - 4))) Walk(-240f * Time.unscaledDeltaTime);
                    for (int i = 0; i < 3; i++) if (GUILayout.Button(new[] { "Left", "Center", "Right" }[i], _button, GUILayout.Width(Inner / 5 - 4))) Station(i);
                    if (GUILayout.RepeatButton(">", _button, GUILayout.Width(Inner / 5 - 4))) Walk(240f * Time.unscaledDeltaTime);
                    GUILayout.EndHorizontal();
                }
            }
            if (!r74On && Section("Character  (SG + DOTween)", true)) CharacterSection();
            if ((Leaves != null || Sakura != null) && Section("Particles + wind", true)) ParticleSection();
            if (Rain != null && Section("Rain  (R07)", true)) RainSection();
            if ((C78 != null || Review != null) && Section("Dynamic light  (C78 / R02)", true)) LightSection();
            if (Fog != null && Section("Fog / Atmosphere  (F01-F05)", true)) FogSection();
            if (Section("Post Processing  (URP)", true)) PostSection();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }

        /// <summary>Open / close a tool bench section by its title (tour / demo helper).</summary>
        public void SetSectionOpen(string title, bool open) => _open[title] = open;

        bool Section(string title, bool defOpen)
        {
            if (!_open.TryGetValue(title, out bool open)) open = defOpen;
            GUILayout.Space(6);
            GUI.DrawTexture(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), _gold);
            if (GUILayout.Button((open ? "v  " : ">  ") + title, _h)) open = !open;
            _open[title] = open;
            return open;
        }

        bool Toggle(string label, bool v)
        {
            bool n = GUILayout.Button((v ? "ON   " : "OFF  ") + label, v ? _on : _button, GUILayout.Width(Inner - 4)) ? !v : v;
            if (n != v) LastAction = label + (n ? " on" : " off");
            return n;
        }

        float Slider(string label, float v, float min, float max, string fmt)
        {
            GUILayout.Label($"{label}  {v.ToString(fmt)}", _small);
            return GUILayout.HorizontalSlider(v, min, max);
        }

        int Choice(int cur, string[] labels)
        {
            GUILayout.BeginHorizontal();
            float bw = Inner / labels.Length - 4f;
            for (int i = 0; i < labels.Length; i++) if (GUILayout.Button(labels[i], cur == i ? _on : _button, GUILayout.Width(bw))) cur = i;
            GUILayout.EndHorizontal();
            return cur;
        }

        void CharacterSection()
        {
            if (Idle == null) { GUILayout.Label("No HiFi idle character in this scene.", _small); return; }
            bool i0 = idleOn; idleOn = Toggle("Shader Idle (vertex)", idleOn);
            float a = breathAmp, b = breathBpm;
            breathAmp = Slider("Breath strength", breathAmp, 0f, 3f, "0.00");
            breathBpm = Slider("Breath speed (bpm)", breathBpm, 6f, 30f, "0.0");
            if (i0 != idleOn || !Mathf.Approximately(a, breathAmp) || !Mathf.Approximately(b, breathBpm)) ApplyIdle();
            if (Expr != null && Expr.Ready)
            {
                bool bl = blinkOn; blinkOn = Toggle("Natural blink", blinkOn);
                if (bl != blinkOn) ApplyIdle();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Blink", _button, GUILayout.Width(Inner / 3 - 4))) { Expr.BlinkNow(); LastAction = "blink"; }
                if (GUILayout.Button("Special", _button, GUILayout.Width(Inner / 3 - 4))) { Expr.PlaySpirit(); LastAction = "special expression (v005)"; }
                if (GUILayout.Button("Stop", _button, GUILayout.Width(Inner / 3 - 4))) { Expr.StopSpirit(); LastAction = "expression stopped"; }
                GUILayout.EndHorizontal();
            }
            if (Fox != null)
            {
                GUILayout.Label("Nine tails v007", _small);
                int cur = Fox.mode == FoxViewMode.AllNine ? 0 : Fox.mode == FoxViewMode.MainTail ? 1 : Fox.mode == FoxViewMode.NoTail ? 2 : -1;
                int n = Choice(cur, new[] { "All 9", "Main", "None" });
                if (n != cur && n >= 0) { Fox.SetMode(n == 0 ? FoxViewMode.AllNine : n == 1 ? FoxViewMode.MainTail : FoxViewMode.NoTail); LastAction = "tails " + Fox.mode; }
            }
        }

        void ParticleSection()
        {
            if (Sakura != null) { bool o = sakuraOn; sakuraOn = Toggle("Sakura petals", sakuraOn); if (o != sakuraOn) ApplyParticles(); }
            if (Leaves != null) { bool o = leavesOn; leavesOn = Toggle("Falling leaves (ENV-02)", leavesOn); if (o != leavesOn) ApplyParticles(); }
            GUILayout.Label("Wind", _small);
            int w = Choice(windPreset, WindLabels);
            if (w != windPreset) { windPreset = w; ApplyWind(); LastAction = "wind " + WindLabels[w]; }
            if (Leaves != null && GUILayout.Button("Trigger gust now", _button)) TriggerGust();
        }

        void RainSection()
        {
            int r = Choice(rainRate + 1, new[] { "None", "Light", "Med", "Heavy" }) - 1;
            if (r != rainRate) { rainRate = r; ApplyRain(); LastAction = "rain " + (r < 0 ? "off" : RainFieldR04.RateNames[r]); }
            bool a = streaksOn, b = walkSplashOn, c = impactsOn, d = waterOn;
            streaksOn = Toggle("Rain streaks", streaksOn);
            walkSplashOn = Toggle("Stone path splashes", walkSplashOn);
            impactsOn = Toggle("Roof / lantern / step splashes", impactsOn);
            waterOn = Toggle("Eave + canopy drips, basin ripple", waterOn);
            if (a != streaksOn || b != walkSplashOn || c != impactsOn || d != waterOn) ApplyRain();
            GUILayout.Label("Stone path ring ripples: not implemented.", _small);
            if (r74On && RainInter != null && RainInter.Bound)
            {
                GUILayout.Label("R74 x rain (walk-depth drops on screen)", _small);
                RainInter.characterRain = Toggle("Character Rain", RainInter.characterRain);
                RainInter.umbrellaImpact = Toggle("Umbrella Impact", RainInter.umbrellaImpact);
                RainInter.umbrellaDrip = Toggle("Umbrella Drip", RainInter.umbrellaDrip);
                RainInter.debugOutline = Toggle("Collision outline (debug)", RainInter.debugOutline);
                GUILayout.Label($"hits umbrella {Rain.CharacterHitsUmbrella}  body {Rain.CharacterHitsBody}  sheltered {Rain.CharacterSheltered}  drips {RainInter.DripsSpawned}/{Rain.DripsLanded} landed  double {Rain.DoubleHitViolations}", _small);
            }
        }

        void LightSection()
        {
            bool[] o = { c78On, forestOn, lanternOn, wetOn, charLightOn, contactShadowOn };
            if (C78 != null)
            {
                c78On = Toggle("C78 env light (master)", c78On);
                forestOn = Toggle("Forest canopy shade", forestOn);
                lanternOn = Toggle("Lantern warm breathing", lanternOn);
                wetOn = Toggle("Wet stone reflection", wetOn);
            }
            if (Review != null)
            {
                charLightOn = Toggle("Character + tails light (R02)", charLightOn);
                contactShadowOn = Toggle("Foot contact shadow", contactShadowOn);
            }
            if (o[0] != c78On || o[1] != forestOn || o[2] != lanternOn || o[3] != wetOn || o[4] != charLightOn || o[5] != contactShadowOn) ApplyLight();
        }

        /// <summary>Push the showcase fog switches to the zone D fog component (zone D only; C / E have no fog masks).</summary>
        public void ApplyFog()
        {
            if (Fog == null) return;
            Fog.fogOn = fogOn; Fog.f01On = f01On; Fog.f02On = f02On; Fog.f03On = f03On; Fog.f04On = f04On; Fog.f05On = f05On;
            Fog.density = fogDensity;
            Fog.Apply();
        }

        public void ResetFog() { fogOn = f01On = f02On = f03On = f04On = f05On = true; fogDensity = 1f; ApplyFog(); LastAction = "fog reset (approved F01 C / F02 / F03 C / F04 C / F05 B)"; }

        void FogSection()
        {
            bool[] o = { fogOn, f01On, f02On, f03On, f04On, f05On };
            float d = fogDensity;
            fogOn = Toggle("Fog Master", fogOn);
            f01On = Toggle("F01 Forest Depth", f01On);
            f02On = Toggle("F02 Ground Mist", f02On);
            f03On = Toggle("F03 Light Scattering", f03On);
            f04On = Toggle("F04 Foreground Fog", f04On);
            f05On = Toggle("F05 Camera Mist", f05On);
            fogDensity = Slider("Fog Density", fogDensity, 0f, 2f, "0%");
            if (GUILayout.Button("Reset Fog", _button, GUILayout.Width(Inner - 4))) ResetFog();
            if (o[0] != fogOn || o[1] != f01On || o[2] != f02On || o[3] != f03On || o[4] != f04On || o[5] != f05On || !Mathf.Approximately(d, fogDensity)) ApplyFog();
            if (!c78On && (f01On || f02On || f03On)) GUILayout.Label("F01-F03 are drawn by the C78 back layer: with C78 off only F04 / F05 show.", _small);
            else if (f03On && !f01On && !f02On) GUILayout.Label("F03 scatters light in the F01 / F02 fog: alone it has nothing to light.", _small);
        }

        void PostSection()
        {
            bool[] o = { postOn, bloomOn, colorOn, vignetteOn };
            float w = postWeight;
            postOn = Toggle("Post Processing (master)", postOn);
            postWeight = Slider("Volume weight", postWeight, 0f, 1f, "0.00");
            bloomOn = Toggle("Bloom", bloomOn);
            colorOn = Toggle("Color Adjustments", colorOn);
            vignetteOn = Toggle("Vignette", vignetteOn);
            if (o[0] != postOn || o[1] != bloomOn || o[2] != colorOn || o[3] != vignetteOn || !Mathf.Approximately(w, postWeight)) ApplyPost();
            GUILayout.Label("Volume: KaguraShowcase_GlobalVolume, profile VP_KaguraShowcase (Bloom, Color Adjustments, Vignette).", _small);
        }
    }
}
