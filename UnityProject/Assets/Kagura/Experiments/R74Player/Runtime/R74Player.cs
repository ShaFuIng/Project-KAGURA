using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kagura.Experiments.R74Player
{
    /// <summary>
    /// R74 umbrella character (kagura_r74_v001, user approved Play.mp4 actions) as a real Unity sprite in the scene.
    /// Frames: Resources/R74/r74_pack_XX.bytes (PNG, one uniform scale + fixed crop), decoded on demand into a small
    /// LRU cache with look-ahead (never all 1885 at once). Keyboard: A/D or arrows, Space, 1/2, Shift, P, R
    /// (player.js rules through <see cref="R74Machine"/>). Replay: replay.json ticks (id + absolute x) one per 1/30 s.
    /// Units: art px of the 1632x918 zone (300 px per unit, top-left origin) like ParticleArtLabPaths.
    /// Inactive (renderer and input off) until <see cref="Activate"/>; the showcase hides the HiFi character meanwhile.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class R74Player : MonoBehaviour
    {
        public const string ResourceFolder = "R74/";
        const float ArtPxPerUnit = 300f;

        [Header("Placement (art px, top-left origin)")]
        public float startArtX = 430f;
        public float groundArtY = 747f;
        [Tooltip("Walking toward an edge past these is treated as a key release (the character brakes and stops); the zone has no art beyond its 1632 px.")]
        public float minArtX = 150f, maxArtX = 1480f;
        [Tooltip("Real scene exits (the tool bench limit is not an exit). Holding a direction key at or beyond them raises EdgeIntent.")]
        public float exitMinArtX = 150f, exitMaxArtX = 1480f;
        [Header("Rendering")]
        public int sortingOrder = 10;
        public Material material;
        [Tooltip("Decoded frames kept (312x410 RGBA each, about 0.5 MB).")]
        public int cacheSize = 180;
        public int prefetch = 12, decodesPerFrame = 6;
        [Header("Input / audio")]
        public bool keyboard = true;
        public bool sound = true;
        public bool showHint = true;

        public bool Active { get; private set; }
        public bool Replaying { get; private set; }
        public int ReplayTick { get; private set; }
        public R74Data Data { get; private set; }
        public R74Machine Machine { get; private set; }
        public int ShownId { get; private set; } = -1;
        public float CurrentArtX { get; private set; }
        public int Decodes { get; private set; }
        public int CachedFrames => _cache.Count;
        public string LastError { get; private set; } = "";
        /// <summary>Raised after the sprite is placed each frame (art x of the feet).</summary>
        public event Action<float> Placed;
        /// <summary>Raised every frame a direction key is held toward a real scene exit (-1 left, 1 right), before the edge stop.</summary>
        public event Action<int> EdgeIntent;
        /// <summary>State transitions (frame, time, input, mode, phase, dir, x) for test evidence; capped.</summary>
        public readonly List<string> Trace = new List<string>();
        string _lastTrace = "";

        SpriteRenderer _sr;
        AudioSource _audio;
        readonly TextAsset[] _packAssets = new TextAsset[32];
        readonly Dictionary<int, LinkedListNode<Entry>> _cache = new Dictionary<int, LinkedListNode<Entry>>();
        readonly LinkedList<Entry> _lru = new LinkedList<Entry>();
        readonly List<Key> _dirKeys = new List<Key>();
        int _sentDir;
        double _replayAcc;
        bool _replayFixedFrames;

        sealed class Entry { public int id; public Texture2D tex; public Sprite sprite; public short[] top; }

        static readonly Key[] DirKeyList = { Key.A, Key.LeftArrow, Key.D, Key.RightArrow };

        // ------------------------------------------------------------------ lifecycle

        public bool EnsureLoaded()
        {
            if (Data != null) return true;
            var json = Resources.Load<TextAsset>(ResourceFolder + "r74_data");
            if (json == null) { LastError = "Resources/R74/r74_data.json missing"; Debug.LogWarning("[R74] " + LastError); return false; }
            Data = JsonUtility.FromJson<R74Data>(json.text);
            Resources.UnloadAsset(json);
            Machine = new R74Machine(Data);
            return true;
        }

        void EnsureParts()
        {
            if (_sr == null)
            {
                var go = new GameObject("R74_Sprite");
                go.transform.SetParent(transform, false);
                _sr = go.AddComponent<SpriteRenderer>();
                _sr.sortingOrder = sortingOrder;
                var mat = material != null ? material : DefaultMaterial();
                if (mat != null) _sr.sharedMaterial = mat;
                _sr.enabled = false;
            }
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false; _audio.loop = false; _audio.spatialBlend = 0f;
                _audio.clip = Resources.Load<AudioClip>(ResourceFolder + "Mechanism");
            }
        }

        static Material DefaultMaterial()
        {
            var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            return sh != null ? new Material(sh) { name = "R74_SpriteLit_runtime" } : null;
        }

        /// <summary>Show the R74 character at the start point in the umbrella idle and hand it the keyboard.</summary>
        public bool Activate()
        {
            if (!EnsureLoaded()) return false;
            EnsureParts();
            Active = true; Replaying = false;
            Machine.Select(R74Mode.Closed, true);
            _dirKeys.Clear(); _sentDir = 0;
            _sr.enabled = true;
            Show();
            return true;
        }

        public void Deactivate()
        {
            Active = false; Replaying = false;
            if (_sr != null) _sr.enabled = false;
            if (_audio != null) _audio.Stop();
            ClearCache();
        }

        void OnDisable() { if (_audio != null) _audio.Stop(); }
        void OnDestroy() => ClearCache();

        /// <summary>Plays replay.json (991 ticks: walk, stop and open, walk on the shoulder, close and tap) from the start
        /// point. With Time.captureFramerate set it advances exactly one tick per rendered frame.</summary>
        public void StartReplay()
        {
            if (!Active && !Activate()) return;
            Replaying = true; ReplayTick = 0; _replayAcc = 0; _replayFixedFrames = Time.captureFramerate > 0;
            Show();
        }

        public void StopReplay()
        {
            if (!Replaying) return;
            Replaying = false;
            // continue live from the final replay pose (umbrella idle at the end point)
            var last = Data.replay[Data.replay.Length - 1];
            Machine.Select(R74Mode.Closed, true);
            Machine.s.world = last.x;
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            if (!Active || Data == null) return;
            if (Machine == null || _sr == null) { Active = false; return; } // script reload during Play Mode: stay quiet
            if (Replaying) { Show(); AdvanceReplay(); SyncSound(); Prefetch(); return; }
            if (keyboard) ReadKeys();
            ApplyEdgeBlock();
            Machine.Step(Time.deltaTime);
            Record();
            Show();
            SyncSound();
            Prefetch();
        }

        void AdvanceReplay()
        {
            if (_replayFixedFrames || Time.captureFramerate > 0) ReplayTick++;
            else
            {
                _replayAcc += Time.deltaTime;
                while (_replayAcc >= 1.0 / 30) { _replayAcc -= 1.0 / 30; ReplayTick++; }
            }
            if (ReplayTick >= Data.replay.Length) { ReplayTick = Data.replay.Length - 1; StopReplay(); }
        }

        void ReadKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.ctrlKey.isPressed || kb.altKey.isPressed) return;
            foreach (var k in DirKeyList)
            {
                var c = kb[k];
                if (c.wasPressedThisFrame) { _dirKeys.Remove(k); _dirKeys.Add(k); }
                if (c.wasReleasedThisFrame || !c.isPressed) _dirKeys.Remove(k);
            }
            Machine.keySlow = kb.shiftKey.isPressed;
            if (kb.rKey.wasPressedThisFrame) { _dirKeys.Clear(); _sentDir = 0; Machine.Command("reset"); }
            if (kb.pKey.wasPressedThisFrame) { Machine.Command("pause"); _sentDir = 0; }
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) Machine.Command("free");
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) Machine.Command("armed");
            if (kb.spaceKey.wasPressedThisFrame) Machine.Command("action");
        }

        /// <summary>Last pressed held direction key wins (player.js keys Map order).</summary>
        /// <summary>Test / tour input: a held direction (-1, 0, 1) that goes through exactly the same path as the keys
        /// (edge stop, exits). 0 = keyboard only.</summary>
        [NonSerialized] public int scriptDirection;

        public int KeyDirection
        {
            get
            {
                if (!keyboard) return 0; // input handed off (scene transition): stale keys must not keep walking
                if (scriptDirection != 0) return scriptDirection;
                if (_dirKeys.Count == 0) return 0;
                var k = _dirKeys[_dirKeys.Count - 1];
                return k == Key.A || k == Key.LeftArrow ? -1 : 1;
            }
        }

        /// <summary>Programmatic key input for tests and tools (same path as the keyboard).</summary>
        public void PressDirection(int dir) { _dirKeys.Clear(); if (dir != 0) _dirKeys.Add(dir < 0 ? Key.A : Key.D); }

        void ApplyEdgeBlock()
        {
            int want = KeyDirection;
            float x = ArtX(Machine.s.world);
            if (want > 0 && x >= exitMaxArtX) EdgeIntent?.Invoke(1);
            else if (want < 0 && x <= exitMinArtX) EdgeIntent?.Invoke(-1);
            if (!Active) return;
            if (want > 0 && x >= maxArtX) want = 0;
            if (want < 0 && x <= minArtX) want = 0;
            if (want != _sentDir) { Machine.Motion(want); _sentDir = Machine.paused ? 0 : want; }
        }

        void Record()
        {
            var a = Machine.s;
            string key = $"{a.mode} {a.phase} d{a.dir} combo={a.combo} paused={Machine.paused} slow={Machine.Slow}";
            if (key == _lastTrace) return;
            _lastTrace = key;
            if (Trace.Count < 2000) Trace.Add($"f{Time.frameCount} t{Time.time:F2} keyDir={KeyDirection} {key} x={ArtX(a.world):F1}art");
        }

        float ArtX(double world) => startArtX + (float)(world * Data.artPxPerSourcePx);

        void Show()
        {
            R74State st; int id; double world;
            if (Replaying)
            {
                var smp = Data.replay[Mathf.Clamp(ReplayTick, 0, Data.replay.Length - 1)];
                id = smp.id; world = smp.x; st = default;
            }
            else { st = Machine.s; id = Machine.Pose(st); world = st.world; }
            CurrentArtX = ArtX(world);
            var e = Get(id);
            if (e != null) { _sr.sprite = e.sprite; ShownId = id; }
            // snap to the texel grid (1 texel = 1 screen px at 1920x1080)
            float ppu = Data.pixelsPerUnit;
            var p = new Vector3(CurrentArtX / ArtPxPerUnit, -groundArtY / ArtPxPerUnit, 0f);
            p.x = Mathf.Round(p.x * ppu) / ppu; p.y = Mathf.Round(p.y * ppu) / ppu;
            _sr.transform.position = p;
            _sr.sortingOrder = sortingOrder;
            Placed?.Invoke(CurrentArtX);
        }

        void SyncSound()
        {
            if (_audio == null || _audio.clip == null) return;
            double t;
            float pitch = 1f;
            if (Replaying)
            {
                var smp = Data.replay[Mathf.Clamp(ReplayTick, 0, Data.replay.Length - 1)];
                t = smp.soundFrame >= 0 ? smp.soundFrame / 30.0 : -1;
            }
            else { t = R74Machine.SoundTime(Machine.s); if (Machine.Slow) pitch = 0.5f; }
            bool stop = t < 0 || !sound || Machine.paused || Time.timeScale == 0f || t >= _audio.clip.length;
            if (stop) { if (_audio.isPlaying) _audio.Pause(); return; }
            _audio.pitch = pitch;
            if (!_audio.isPlaying || Math.Abs(_audio.time - t) > 0.075) _audio.time = (float)t;
            if (!_audio.isPlaying) _audio.Play();
        }

        void Prefetch()
        {
            int budget = decodesPerFrame;
            if (Replaying)
            {
                for (int k = 1; k <= prefetch && budget > 0; k++)
                {
                    int t = ReplayTick + k; if (t >= Data.replay.Length) break;
                    if (!_cache.ContainsKey(Data.replay[t].id)) { Get(Data.replay[t].id); budget--; }
                }
                return;
            }
            var future = Machine.s;
            for (int k = 0; k < prefetch && budget > 0; k++)
            {
                Machine.Advance(ref future, true);
                int id = Machine.Pose(future);
                if (!_cache.ContainsKey(id)) { Get(id); budget--; }
            }
        }

        /// <summary>Rain-facing contour of the frame on screen: texel row from the top of the first opaque pixel per texel column
        /// (-1 empty), with the sprite geometry needed to turn it into art px. False before the first frame.</summary>
        public bool CurrentContour(out short[] top)
        {
            top = null;
            if (!Active || ShownId < 0 || !_cache.TryGetValue(ShownId, out var n)) return false;
            top = n.Value.top; return top != null;
        }
        /// <summary>Texels per art px (1080 / 918).</summary>
        public float TexelsPerArt => Data != null ? Data.pixelsPerUnit / ArtPxPerUnit : 1f;

        // ------------------------------------------------------------------ frames

        Entry Get(int id)
        {
            if (_cache.TryGetValue(id, out var node)) { _lru.Remove(node); _lru.AddFirst(node); return node.Value; }
            var e = Decode(id);
            if (e == null) return null;
            _cache[id] = _lru.AddFirst(e);
            while (_cache.Count > Mathf.Max(16, cacheSize))
            {
                var last = _lru.Last; _lru.RemoveLast(); _cache.Remove(last.Value.id);
                Destroy(last.Value.sprite); Destroy(last.Value.tex);
            }
            return e;
        }

        Entry Decode(int id)
        {
            if (id < 0 || id >= Data.frameCount) { LastError = "frame id out of range " + id; return null; }
            int p = -1;
            for (int k = 0; k < Data.packs.Length; k++)
                if (id >= Data.packs[k].first && id < Data.packs[k].first + Data.packs[k].count) { p = k; break; }
            if (p < 0) { LastError = "no pack for " + id; return null; }
            var asset = _packAssets[p];
            if (asset == null)
            {
                string name = Data.packs[p].file.Replace(".bytes", "");
                asset = _packAssets[p] = Resources.Load<TextAsset>(ResourceFolder + name);
                if (asset == null) { LastError = "pack missing " + name; Debug.LogWarning("[R74] " + LastError); return null; }
            }
            NativeArray<byte> all = asset.GetData<byte>();
            int local = id - Data.packs[p].first;
            int off = BitConverter.ToInt32(Slice(all, 12 + 8 * local, 8), 0);
            int len = BitConverter.ToInt32(Slice(all, 16 + 8 * local, 4), 0);
            var png = Slice(all, off, len);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "R74_" + id };
            if (!tex.LoadImage(png, false)) { Destroy(tex); LastError = "decode failed " + id; return null; }
            // rain-facing contour: first opaque row (alpha > 128) from the top in every texel column, -1 = empty column
            var px = tex.GetPixels32();
            int tw = tex.width, th = tex.height;
            var top = new short[tw];
            for (int c = 0; c < tw; c++) top[c] = -1;
            for (int r = 0; r < th; r++)
            {
                int row = (th - 1 - r) * tw;
                for (int c = 0; c < tw; c++) if (top[c] < 0 && px[row + c].a > 128) top[c] = (short)r;
            }
            tex.Apply(false, true); // frees the CPU copy
            Decodes++;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(Data.pivotX / Data.texW, Data.pivotY / Data.texH), Data.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = tex.name;
            return new Entry { id = id, tex = tex, sprite = sprite, top = top };
        }

        static byte[] Slice(NativeArray<byte> a, int off, int len)
        {
            var b = new byte[len];
            NativeArray<byte>.Copy(a, off, b, 0, len);
            return b;
        }

        void ClearCache()
        {
            foreach (var e in _lru) { if (e.sprite != null) Destroy(e.sprite); if (e.tex != null) Destroy(e.tex); }
            _lru.Clear(); _cache.Clear();
            for (int k = 0; k < _packAssets.Length; k++)
                if (_packAssets[k] != null) { Resources.UnloadAsset(_packAssets[k]); _packAssets[k] = null; }
        }

        // ------------------------------------------------------------------ hint

        GUIStyle _style;
        void OnGUI()
        {
            if (!Active || !showHint || Machine == null) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, wordWrap = true };
            float s = Mathf.Max(0.75f, Screen.height / 900f);
            var m = GUI.matrix; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            string state = Replaying ? $"REPLAY  tick {ReplayTick} / {Data.replay.Length - 1}  ({Data.replay[ReplayTick].mode} {Data.replay[ReplayTick].state})"
                : Machine.Title() + (Machine.paused ? "   [PAUSED]" : "") + (Machine.Slow ? "   [half speed]" : "");
            GUI.Box(new Rect(10, Screen.height / s - 78, 560, 68),
                "R74  " + state + "\nA/D or Left/Right: walk (left = back-step)   Space: open / close umbrella\n1 free hands   2 umbrella   Shift: half speed   P: pause   R: reset", _style);
            GUI.matrix = m;
        }
    }
}
