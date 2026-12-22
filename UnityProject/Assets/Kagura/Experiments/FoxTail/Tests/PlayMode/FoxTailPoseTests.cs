using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Kagura.Experiments.FoxTail.Tests
{
    /// <summary>
    /// Pose changes Idle / A / B (2026-12-17) on the user's Idle arrangement: the end poses reproduce Codex's
    /// tail_poses_v003 art (read from ArtSource only for the comparison, nothing imported), the change starts at the root
    /// and runs out to the tip, the fan keeps its order, no folds, no jumps (also when re-targeted mid-change).
    /// Offline prototype: Evidence/ClaudeCode/HiFiIdle/tail_transition_v001.
    /// </summary>
    public class FoxTailPoseTests : FoxTailTestBase
    {
        static readonly StringBuilder Report = new StringBuilder();
        [OneTimeTearDown] public void WriteReport() => AppendReport("fox_tail_pose_report.md", "Fox tail pose change report", Report);

        const string PosesDir = "../ArtSource/Animation/Experiment_HiFiIdle/tail_poses_v003";

        static Sprite SpriteFromArtSource(string rel, Sprite like)
        {
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", rel));
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            ImageConversion.LoadImage(tex, File.ReadAllBytes(path));
            tex.filterMode = like.texture.filterMode; tex.wrapMode = TextureWrapMode.Clamp;
            var pv = like.pivot;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(pv.x / like.rect.width, pv.y / like.rect.height), like.pixelsPerUnit);
        }

        [UnityTest]
        public IEnumerator EndPoses_A_B_ReproduceCodexArt()
        {
            if (!_fox.HasPoses) Assert.Ignore("rig has no poses");
            if (!HasGpu) Assert.Ignore("No GPU");
            var skip = new HashSet<int> { 7 };   // 07 targets differ from Codex on purpose (PoseRotOverride)
            _fox.ApplyFanLayout(); _fox.SetMode(FoxViewMode.Custom);
            // the Codex art has no user layout: take it out of Idle and of the poses alike
            foreach (var p in new[] { FoxTailPose.A, FoxTailPose.B })
                foreach (var e in _fox.Poses.Get(p)) { e.offset -= _fox.tails[e.n - 1].offset; e.angle -= _fox.tails[e.n - 1].angle; }
            for (int i = 0; i < 9; i++) { _fox.tails[i].visible = !skip.Contains(i + 1); _fox.tails[i].offset = Vector2.zero; _fox.tails[i].angle = 0f; }
            _fox.SnapToTargets();
            _ctrl.EffectEnabled = false; _ctrl.CompleteFade();
            var like = LoadSprite(FoxTailPaths.TailPng(1));
            foreach (var pose in new[] { FoxTailPose.A, FoxTailPose.B })
            {
                _fox.SetPose(pose, true);
                var img = Render();
                var layers = new List<(Sprite, int)> { (LoadSprite(FoxTailPaths.BodyEdgePng), FoxTailPaths.BodyOrder) };
                foreach (var t in _fox.Rig.tails) if (!skip.Contains(t.n)) layers.Add((SpriteFromArtSource($"{PosesDir}/{pose}/tail_{t.n:00}.png", like), t.order));
                var refImg = RenderReference(layers.ToArray());
                foreach (var (s, _) in layers.Skip(1)) { UnityEngine.Object.Destroy(s.texture); UnityEngine.Object.Destroy(s); }
                // differing pixels (any channel > 32) over the pixels that differ from the empty background in either image
                var bg = img[0];
                int cover = 0, diff = 0;
                for (int k = 0; k < img.Length; k++)
                {
                    bool a = !Near(img[k], bg, 6), b = !Near(refImg[k], bg, 6);
                    if (!a && !b) continue;
                    cover++; if (!Near(img[k], refImg[k], 32)) diff++;
                }
                float frac = diff / (float)Mathf.Max(1, cover);
                SavePng($"pose_{pose}_mesh.png", img, N, N); SavePng($"pose_{pose}_codex.png", refImg, N, N);
                Report.AppendLine($"- End pose {pose} (layout offsets off, 07 left out), meshes vs Codex tail_poses_v003/{pose} PNGs as plain sprites: {diff} of {cover} px differ by more than 32/255 ({frac * 100f:0.0} %).");
                Assert.Less(frac, 0.06f, $"pose {pose} does not reproduce the Codex art");
            }
            _fox.ResetPoses(); _fox.SetPose(FoxTailPose.Idle, true);
            _ctrl.EffectEnabled = true; _ctrl.CompleteFade();
            yield return null;
        }

        static bool Near(Color32 a, Color32 b, int tol) => Mathf.Abs(a.r - b.r) <= tol && Mathf.Abs(a.g - b.g) <= tol && Mathf.Abs(a.b - b.b) <= tol;

        sealed class Seg
        {
            public string name; public float maxStep, settle, maxStretch; public int folds, orderChanges; public float rootFirst;
            public readonly float[] stretch = new float[9]; public readonly int[] fold = new int[9];
            public string PerTail() => string.Join(" ", Enumerable.Range(0, 9).Where(i => stretch[i] > 1.3f || fold[i] > 0).Select(i => $"{i + 1:00}:s{stretch[i]:0.00}/f{fold[i]}"));
        }

        /// <summary>Plays from -> to at 60 fps with the ensemble on; tip steps, folds, fan order, settle time.</summary>
        Seg Play(FoxTailPose to, float retargetAt = -1f, FoxTailPose retargetTo = FoxTailPose.Idle)
        {
            var seg = new Seg { name = $"{_fox.Pose}->{to}" + (retargetAt > 0 ? $" (->{retargetTo} at {retargetAt:0.0} s)" : "") };
            var vis = Enumerable.Range(0, 9).Where(i => _fox.VisibleDeformer(i) != null && _fox.Alpha(i) > 0f).ToArray();
            var prev = vis.ToDictionary(i => i, i => _fox.VisibleDeformer(i).TipPx);
            int[] OrderNow()
            {
                var hub = vis.Aggregate(Vector2.zero, (a, i) => a + _fox.VisibleDeformer(i).RootPx) / vis.Length;
                var ang = vis.ToDictionary(i => i, i => { var r = _fox.VisibleDeformer(i).TipPx - hub; return Mathf.Atan2(r.y, r.x) * Mathf.Rad2Deg; });
                float mean = Mathf.Atan2(vis.Sum(i => Mathf.Sin(ang[i] * Mathf.Deg2Rad)), vis.Sum(i => Mathf.Cos(ang[i] * Mathf.Deg2Rad))) * Mathf.Rad2Deg;
                return vis.OrderBy(i => Mathf.DeltaAngle(mean, ang[i])).ToArray();
            }
            var order = OrderNow();
            _fox.SetPose(to);
            float t = 0f; bool retargeted = false; seg.settle = -1f; seg.rootFirst = float.NaN;
            int N7 = FoxTailDeformer.GuideSamples;
            float[] from7 = (float[])_fox.PoseNow(6)?.Clone() ?? new float[N7 + 1];
            for (int k = 0; k < 60 * 4; k++)
            {
                Step(1f / 60f); t += 1f / 60f;
                if (!retargeted && retargetAt > 0f && t >= retargetAt) { _fox.SetPose(retargetTo); retargeted = true; }
                foreach (int i in vis)
                {
                    var d = _fox.VisibleDeformer(i);
                    seg.maxStep = Mathf.Max(seg.maxStep, (d.TipPx - prev[i]).magnitude); prev[i] = d.TipPx;
                    int fo = d.CountFlippedTriangles(); float st = d.MaxEdgeStretch(_fox.Current(i).scale);
                    seg.folds = Mathf.Max(seg.folds, fo); seg.maxStretch = Mathf.Max(seg.maxStretch, st);
                    seg.fold[i] = Mathf.Max(seg.fold[i], fo); seg.stretch[i] = Mathf.Max(seg.stretch[i], st);
                }
                var o = OrderNow(); if (!o.SequenceEqual(order)) { seg.orderChanges++; order = o; }
                // root first: a third into 07's change, how much further the root has gone than the tip (fractions)
                if (float.IsNaN(seg.rootFirst) && retargetAt < 0f && t >= 0.35f && from7 != null)
                {
                    var now = _fox.PoseNow(6) ?? new float[N7 + 1]; var target = new float[N7 + 1]; _fox.PoseBend(6, to, target);
                    float Frac(int s) => Mathf.Abs(target[s] - from7[s]) > 1e-3f ? (now[s] - from7[s]) / (target[s] - from7[s]) : 1f;
                    seg.rootFirst = Frac(0) - Frac(N7);
                }
                if (seg.settle < 0f && !_fox.PoseMoving) seg.settle = t;
                if (seg.settle > 0f && t > seg.settle + 0.25f) break;
            }
            return seg;
        }

        [UnityTest]
        public IEnumerator PoseChanges_UnfurlRootFirst_NoJumpsFoldsOrCrossing()
        {
            if (!_fox.HasPoses) Assert.Ignore("rig has no poses");
            _fox.global.ensemble = true; _fox.SetMode(FoxViewMode.AllNine); _fox.ApplyFanLayout(); _fox.SnapToTargets();
            _fox.RestartMotion(); _ctrl.RestartMotion(); Step(0f);
            // what each tail's own approved art already holds (no motion): the snapped A / B on the mesh that shows them,
            // and for the straight-art tails that art laid into the Idle curl (Codex made the Idle PNG the same way)
            var baseStretch = new float[9];
            foreach (var p in new[] { FoxTailPose.A, FoxTailPose.B })
            {
                _fox.SetPose(p, true); _fox.Refresh(0f);
                for (int i = 0; i < 9; i++) baseStretch[i] = Mathf.Max(baseStretch[i], _fox.VisibleDeformer(i).MaxEdgeStretch(1f));
            }
            _fox.SetPose(FoxTailPose.Idle, true); _fox.Refresh(0f);
            int NS = FoxTailDeformer.GuideSamples;
            for (int i = 0; i < 9; i++)
            {
                var sd = _fox.SourceDeformers[i]; if (sd == null) continue;
                var def = _fox.Rig.Get(i + 1); var phi = new float[NS + 1];
                for (int q = 0; q <= NS; q++) { float sp = sd.GuideLength * sd.GuideU[q]; phi[q] = -(def.poseRot[0] + def.poseBend[0] * Mathf.Min(sp, def.poseSpan) / def.poseSpan) * Mathf.Deg2Rad; }
                sd.Deform(phi, def.defaultHang, Vector2.zero, 0f, 1f, Vector2.zero, 0f);
                baseStretch[i] = Mathf.Max(baseStretch[i], sd.MaxEdgeStretch(1f));
            }
            _fox.Refresh(0f);
            Report.AppendLine("- Stretch already in the approved art (end poses A / B; straight art in the Idle curl): " +
                              string.Join(" ", Enumerable.Range(0, 9).Select(i => $"{i + 1:00}:{baseStretch[i]:0.00}")));
            var segs = new List<Seg>
            {
                Play(FoxTailPose.A), Play(FoxTailPose.B), Play(FoxTailPose.A), Play(FoxTailPose.Idle),
                Play(FoxTailPose.B), Play(FoxTailPose.Idle),
                Play(FoxTailPose.A, 0.35f, FoxTailPose.Idle),        // change of mind mid-way
            };
            foreach (var s in segs)
                Report.AppendLine($"- {s.name}: settles {s.settle:0.00} s, largest tip step {s.maxStep:0.0} px per 60 fps frame, folds {s.folds}, " +
                                  $"stretch {s.maxStretch:0.00} [{s.PerTail()}], fan order changes {s.orderChanges}" + (float.IsNaN(s.rootFirst) ? "" : $", 07 root ahead of tip by {s.rootFirst:0.00} at 0.35 s"));
            foreach (var s in segs)
            {
                Assert.Greater(s.settle, 0f, s.name + " never settles");
                Assert.Less(s.settle, 2.2f, s.name + " settle time");
                Assert.Less(s.maxStep, 16f, s.name + " tip jump");
                for (int i = 0; i < 9; i++)
                {
                    // no tail stretches beyond 1.6 or 10 % past what its own art already holds
                    Assert.LessOrEqual(s.stretch[i], Mathf.Max(1.6f, baseStretch[i] * 1.1f), $"{s.name} tail {i + 1:00} stretch");
                    // 09 has only its curled Idle art: a couple of inner-curl cells may turn over while it opens (reported)
                    bool curledArtOnly = _fox.SourceDeformers[i] == null && Mathf.Abs(_fox.Rig.Get(i + 1).poseBend[0]) > 1e-3f;
                    Assert.LessOrEqual(s.fold[i], curledArtOnly ? 4 : 0, $"{s.name} tail {i + 1:00} folds");
                }
                Assert.AreEqual(0, s.orderChanges, s.name + " tails cross");
            }
            var idleToA = segs[0];
            if (!float.IsNaN(idleToA.rootFirst)) Assert.Greater(idleToA.rootFirst, 0.15f, "07 unfurls from the root out");
            var srcTails = Enumerable.Range(0, 9).Where(i => _fox.SourceDeformers[i] != null).Select(i => $"{i + 1:00}").ToArray();
            Report.AppendLine($"- Tails drawn with their straight approved art out of Idle (cross-fade {FoxTailController.SourceSwapSeconds} s): {string.Join(", ", srcTails)}.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Pose_Snap_EqualsSettledChange_AndIdleIsRest()
        {
            if (!_fox.HasPoses) Assert.Ignore("rig has no poses");
            _fox.global.ensemble = true; _fox.global.masterAmplitude = 0f; _fox.global.rootFollow = 0f;   // no idle motion: compare the poses only
            _fox.SetMode(FoxViewMode.AllNine); _fox.ApplyFanLayout(); _fox.SnapToTargets(); Step(0f);
            var rest = Enumerable.Range(0, 9).Select(i => _fox.VisibleDeformer(i).TipPx).ToArray();
            _fox.SetPose(FoxTailPose.B);
            for (int k = 0; k < 180; k++) Step(1f / 60f);
            Assert.IsFalse(_fox.PoseMoving);
            var played = Enumerable.Range(0, 9).Select(i => _fox.VisibleDeformer(i).TipPx).ToArray();
            _fox.SetPose(FoxTailPose.Idle, true); Step(0f);
            float idleErr = Enumerable.Range(0, 9).Max(i => (_fox.VisibleDeformer(i).TipPx - rest[i]).magnitude);
            _fox.SetPose(FoxTailPose.B, true); Step(0f);
            float snapErr = Enumerable.Range(0, 9).Max(i => (_fox.VisibleDeformer(i).TipPx - played[i]).magnitude);
            var sb = new StringBuilder("- Tip positions (user layout): ");
            foreach (var p in new[] { FoxTailPose.Idle, FoxTailPose.A, FoxTailPose.B })
            {
                _fox.SetPose(p, true); Step(0f);
                sb.Append($"{p}: " + string.Join(" ", Enumerable.Range(0, 9).Select(i => $"{i + 1:00}({_fox.VisibleDeformer(i).TipPx.x:0},{_fox.VisibleDeformer(i).TipPx.y:0}) f{_fox.VisibleDeformer(i).CountFlippedTriangles()} s{_fox.VisibleDeformer(i).MaxEdgeStretch(1f):0.0}")) + "; ");
            }
            Report.AppendLine(sb.ToString());
            Report.AppendLine($"- Played change to B ends where the snapped B is: largest tip difference {snapErr:0.00} px; back to Idle = rest: {idleErr:0.00} px.");
            Assert.Less(snapErr, 0.5f); Assert.Less(idleErr, 0.01f);
            _fox.SetPose(FoxTailPose.Idle, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PoseFile_EditSaveReload_AndDefaultsKeepTheCheckedPoses()
        {
            if (!_fox.HasPoses) Assert.Ignore("rig has no poses");
            _fox.global.ensemble = true; _fox.global.masterAmplitude = 0f; _fox.global.rootFollow = 0f;
            _fox.SetMode(FoxViewMode.AllNine); _fox.ApplyFanLayout(); _fox.SnapToTargets(); Step(0f);
            Vector2 Tip7() => _fox.VisibleDeformer(6).TipPx;
            // the default file = the poses checked against the Codex art on 2026-12-17 (07 A tip (339,113), B (280,178))
            _fox.SetPose(FoxTailPose.A, true); Step(0f); var a7 = Tip7();
            _fox.SetPose(FoxTailPose.B, true); Step(0f); var b7 = Tip7();
            Assert.Less((a7 - new Vector2(339f, 113f)).magnitude, 2f, "default A of 07"); Assert.Less((b7 - new Vector2(280f, 178f)).magnitude, 2f, "default B of 07");
            // edit pose B of 07 in place (what the panel does): shows at once
            var e = _fox.Poses.Get(FoxTailPose.B, 7); e.angle += 20f; e.curl = 0.3f; e.bend = 15f;
            _fox.PoseEdited(6); Step(0f); var edited = Tip7();
            Assert.Greater((edited - b7).magnitude, 20f, "edit shows");
            // save -> defaults -> reload = the edit again
            _fox.SavePoses();
            _fox.ResetPoses(); Step(0f); Assert.Less((Tip7() - b7).magnitude, 0.5f, "Default A/B");
            _fox.LoadPoses(); Step(0f); Assert.Less((Tip7() - edited).magnitude, 0.5f, "reloaded the saved edit");
            var json = File.ReadAllText(FoxTailController.PosesPath);
            Report.AppendLine($"- Pose file: default 07 tip A ({a7.x:0},{a7.y:0}) B ({b7.x:0},{b7.y:0}); edit (angle +20, curl 0.3, bend 15) moves it to ({edited.x:0},{edited.y:0}); " +
                              $"save / default / reload round trip ok ({json.Length} bytes, 9 tails x 2 poses).");
            File.Delete(FoxTailController.PosesPath);
            _fox.ResetPoses(); _fox.SetPose(FoxTailPose.Idle, true);
            yield return null;
        }

        /// <summary>Frames for review (only when KAGURA_FOX_POSE_FRAMES is set): Idle > A > B > A > Idle at 30 fps, holds between.</summary>
        [UnityTest, Timeout(3600000)]
        public IEnumerator Frames_PoseSequence()
        {
            var dir = Environment.GetEnvironmentVariable("KAGURA_FOX_POSE_FRAMES");
            if (string.IsNullOrEmpty(dir) || !HasGpu || !_fox.HasPoses) { Assert.Ignore("KAGURA_FOX_POSE_FRAMES not set"); yield break; }
            Directory.CreateDirectory(dir);
            _fox.global.ensemble = true; _fox.SetMode(FoxViewMode.AllNine); _fox.ApplyFanLayout(); _fox.SnapToTargets();
            _fox.RestartMotion(); _ctrl.RestartMotion(); Step(0f);
            int f = 0;
            var seq = new[] { FoxTailPose.A, FoxTailPose.B, FoxTailPose.A, FoxTailPose.Idle };
            for (int k = 0; k < 24; k++) { Step(1f / 30f); Save(dir, f++); }
            foreach (var p in seq)
            {
                _fox.SetPose(p);
                for (int k = 0; k < 66; k++) { Step(1f / 30f); Save(dir, f++); if (k % 20 == 0) yield return null; }
            }
        }

        void Save(string dir, int f)
        {
            var px = Render();
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false); t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(Path.Combine(dir, $"f{f:000}.png"), t.EncodeToPNG()); UnityEngine.Object.Destroy(t);
            File.AppendAllText(Path.Combine(dir, "poses.txt"), $"{f} {_fox.Pose} {(_fox.PoseMoving ? "moving" : "held")}\n");
        }
    }
}
