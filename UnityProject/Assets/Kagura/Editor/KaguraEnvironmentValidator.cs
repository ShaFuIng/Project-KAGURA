using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Kagura.EditorTools
{
    /// <summary>
    /// T01 environment validation. Menu: Tools/Project KAGURA/Validate.
    /// Batch: Unity.exe -batchmode -projectPath ... -executeMethod Kagura.EditorTools.KaguraEnvironmentValidator.RunBatch
    /// Writes Evidence/Unity/latest_environment_report.md and a camera capture PNG next to the repo root.
    /// </summary>
    public static class KaguraEnvironmentValidator
    {
        private static readonly string[] RequiredPackages =
        {
            "com.unity.render-pipelines.universal",
            "com.unity.shadergraph",
            "com.unity.2d.sprite",
            "com.unity.2d.animation",
            "com.unity.inputsystem",
            "com.unity.ugui",
            "com.unity.test-framework",
            "com.coplaydev.unity-mcp",
        };

        public static string RepoRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        public static string EvidenceDir => Path.Combine(RepoRoot, "Evidence", "Unity");

        [MenuItem("Tools/Project KAGURA/Validate")]
        public static void ValidateMenu()
        {
            bool ok = Validate(buildScene: true, capture: true);
            EditorUtility.DisplayDialog("Project KAGURA", ok ? "Validation passed. See Evidence/Unity/latest_environment_report.md" : "Validation FAILED. See the report and Console.", "OK");
        }

        public static void RunBatch()
        {
            bool ok = false;
            try { ok = Validate(buildScene: true, capture: true); }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool Validate(bool buildScene, bool capture)
        {
            var checks = new List<(string name, bool pass, string detail)>();
            void Check(string n, bool p, string d) { checks.Add((n, p, d)); }

            Check("Unity version 6000.3.x (6.3 LTS)", Application.unityVersion.StartsWith("6000.3."), Application.unityVersion);

            var rp = GraphicsSettings.currentRenderPipeline;
            Check("Active render pipeline is URP", rp is UniversalRenderPipelineAsset, rp != null ? $"{rp.GetType().Name} ({AssetDatabase.GetAssetPath(rp)})" : "none (Built-in)");

            string rendererInfo = "n/a";
            bool is2D = false;
            if (rp is UniversalRenderPipelineAsset urp)
            {
                var so = new SerializedObject(urp);
                var list = so.FindProperty("m_RendererDataList");
                int idx = so.FindProperty("m_DefaultRendererIndex").intValue;
                var data = list != null && list.arraySize > idx ? list.GetArrayElementAtIndex(idx).objectReferenceValue : null;
                is2D = data is Renderer2DData;
                rendererInfo = data != null ? $"{data.GetType().Name} ({AssetDatabase.GetAssetPath(data)})" : "missing";
            }
            Check("Default renderer is Renderer2D (Universal 2D)", is2D, rendererInfo);
            Check("Color space Linear", PlayerSettings.colorSpace == ColorSpace.Linear, PlayerSettings.colorSpace.ToString());

            var packages = PackageInfo.GetAllRegisteredPackages().ToDictionary(p => p.name, p => p);
            foreach (var id in RequiredPackages)
            {
                bool has = packages.TryGetValue(id, out var info);
                Check($"Package {id}", has, has ? $"{info.version} [{info.source}]" : "NOT INSTALLED");
            }

            Check("No compile errors", !EditorUtility.scriptCompilationFailed, EditorUtility.scriptCompilationFailed ? "compilation failed" : "ok");

            string capturePath = null;
            if (buildScene)
            {
                KaguraSceneBootstrap.BuildScene();
                Check("Scene saved", File.Exists(Path.Combine(RepoRoot, "UnityProject", KaguraSceneBootstrap.ScenePath)), KaguraSceneBootstrap.ScenePath);
                if (capture)
                {
                    capturePath = Path.Combine(EvidenceDir, "latest_editmode_camera_capture.png");
                    var cam = Camera.main;
                    bool captured = !Application.isBatchMode || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                        ? KaguraCameraCapture.Capture(cam, capturePath)
                        : false;
                    Check("Camera capture (Editor-script fallback)", captured && File.Exists(capturePath), captured ? Rel(capturePath) : $"skipped/failed (graphics {SystemInfo.graphicsDeviceType})");
                }
            }

            WriteReport(checks, packages);
            bool all = checks.All(c => c.pass);
            Debug.Log($"[KAGURA] T01 validation {(all ? "PASS" : "FAIL")} ({checks.Count(c => c.pass)}/{checks.Count})");
            return all;
        }

        private static string Rel(string path) => path.Replace(RepoRoot + Path.DirectorySeparatorChar, "").Replace('\\', '/');

        private static void WriteReport(List<(string name, bool pass, string detail)> checks, Dictionary<string, PackageInfo> packages)
        {
            Directory.CreateDirectory(EvidenceDir);
            var sb = new StringBuilder();
            sb.AppendLine("# T01 Unity environment report (generated)");
            sb.AppendLine();
            sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz} by Kagura.EditorTools.KaguraEnvironmentValidator");
            sb.AppendLine($"Mode: {(Application.isBatchMode ? "batchmode" : "interactive editor")}, graphics: {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
            sb.AppendLine($"OS: {SystemInfo.operatingSystem}");
            sb.AppendLine();
            sb.AppendLine("| Check | Result | Detail |");
            sb.AppendLine("|---|---|---|");
            foreach (var c in checks) sb.AppendLine($"| {c.name} | {(c.pass ? "PASS" : "FAIL")} | {c.detail} |");
            sb.AppendLine();
            sb.AppendLine("## All registered packages");
            sb.AppendLine();
            foreach (var p in packages.Values.OrderBy(p => p.name)) sb.AppendLine($"- {p.name} {p.version} ({p.source})");
            File.WriteAllText(Path.Combine(EvidenceDir, "latest_environment_report.md"), sb.ToString(), new UTF8Encoding(false));
        }
    }
}
