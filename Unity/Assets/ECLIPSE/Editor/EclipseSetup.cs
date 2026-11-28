using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eclipse.EditorTools
{
    /// <summary>
    /// One-time project setup (scene + player settings) and build menu / CLI entry points.
    ///   Unity -batchmode -quit -projectPath Unity -executeMethod Eclipse.EditorTools.EclipseSetup.BuildWebGL
    /// </summary>
    [InitializeOnLoad]
    public static class EclipseSetup
    {
        private const string ScenePath = "Assets/ECLIPSE/Scenes/Main.unity";
        private const string DoneKey = "Eclipse.SetupDone.v1";

        static EclipseSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (EditorBuildSettings.scenes.Length == 0 || !File.Exists(ScenePath) || !EditorPrefs.GetBool(DoneKey + Application.dataPath, false))
                    Setup();
            };
        }

        [MenuItem("ECLIPSE/プロジェクト初期設定 (Setup Project)")]
        public static void Setup()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.Refresh();
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "ECLIPSE Project";
            PlayerSettings.productName = "Project ECLIPSE";
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // Brotli files are served with the right headers by Eclipse.Server; the fallback keeps
            // the build working on static hosts that can't set Content-Encoding.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;

            EditorPrefs.SetBool(DoneKey + Application.dataPath, true);
            Debug.Log("[ECLIPSE] Project setup complete. Open " + ScenePath + " and press Play.");

            if (SceneManager.GetActiveScene().path != ScenePath && !SceneManager.GetActiveScene().isDirty)
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("ECLIPSE/ビルド/WebGL")]
        public static void BuildWebGL() => Build(BuildTarget.WebGL, "Builds/WebGL");

        [MenuItem("ECLIPSE/ビルド/Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/ProjectEclipse.exe");

        [MenuItem("ECLIPSE/ビルド/macOS")]
        public static void BuildMac() => Build(BuildTarget.StandaloneOSX, "Builds/macOS/ProjectEclipse.app");

        [MenuItem("ECLIPSE/ビルド/Android")]
        public static void BuildAndroid() => Build(BuildTarget.Android, "Builds/Android/ProjectEclipse.apk");

        [MenuItem("ECLIPSE/ビルド/iOS (Xcode project)")]
        public static void BuildIOS() => Build(BuildTarget.iOS, "Builds/iOS");

        private static void Build(BuildTarget target, string path)
        {
            Setup();
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[ECLIPSE] Build {target} failed: {report.summary.result}");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            Debug.Log($"[ECLIPSE] Build {target} OK → {path} ({report.summary.totalSize / (1024 * 1024)} MB)");
        }
    }
}
