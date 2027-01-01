using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RingToneMeNow.Editor
{
    public static class BuildApp
    {
        [MenuItem("RingToneMeNow/Prepare app scene")]
        public static void Prepare()
        {
            PlayerSettings.companyName = "RingToneMeNow";
            PlayerSettings.productName = "RingToneMeNow";
            PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.ringtonemenow.app");
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 840;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("RingToneMeNow");
            app.AddComponent<RingToneApp>();
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.035f, 0.047f, 0.075f);
            camera.gameObject.AddComponent<AudioListener>();
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };
            AssetDatabase.SaveAssets();
        }

        [MenuItem("RingToneMeNow/Build Windows app")]
        public static void BuildWindows()
        {
            Prepare();
            var output = Path.GetFullPath("Builds/Windows/RingToneMeNow.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Windows build failed: " + report.summary.result);
            Debug.Log("RINGTONE_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build separate Windows preview")]
        public static void BuildPreview()
        {
            Prepare();
            PlayerSettings.productName = "RingToneMeNow Preview";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Preview build failed: " + report.summary.result);
            Debug.Log("RINGTONE_PREVIEW_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build separate Browse fix preview")]
        public static void BuildBrowseFix()
        {
            Prepare();
            PlayerSettings.productName = "RingToneMeNow Preview";
            PlayerSettings.bundleVersion = "0.2.1";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2.1-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Browse-fix build failed: " + report.summary.result);
            Debug.Log("RINGTONE_BROWSE_FIX_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build full-recording MP3 release")]
        public static void BuildRecordingRelease()
        {
            Prepare(); PlayerSettings.productName = "RingToneMeNow Preview"; PlayerSettings.bundleVersion = "0.2.2";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2.2-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Recording release build failed: " + report.summary.result);
            Debug.Log("RINGTONE_RECORDING_RELEASE_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build AAC and M4R conversion release")]
        public static void BuildAacRelease()
        {
            Prepare(); PlayerSettings.productName = "RingToneMeNow Preview"; PlayerSettings.bundleVersion = "0.2.3";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2.3-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("AAC conversion release build failed: " + report.summary.result);
            Debug.Log("RINGTONE_AAC_RELEASE_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build waveform selection release")]
        public static void BuildWaveformRelease()
        {
            Prepare(); PlayerSettings.productName = "RingToneMeNow Preview"; PlayerSettings.bundleVersion = "0.2.4";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2.4-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Waveform selection release build failed: " + report.summary.result);
            Debug.Log("RINGTONE_WAVEFORM_RELEASE_BUILD_OK " + output);
        }

        [MenuItem("RingToneMeNow/Build waveform zoom and selected-region detection release")]
        public static void BuildZoomRelease()
        {
            Prepare(); PlayerSettings.productName = "RingToneMeNow Preview"; PlayerSettings.bundleVersion = "0.2.5";
            AssetDatabase.SaveAssets();
            string output = Path.GetFullPath("Builds/Windows-v0.2.5-preview/RingToneMeNowPreview.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Waveform zoom release build failed: " + report.summary.result);
            Debug.Log("RINGTONE_ZOOM_RELEASE_BUILD_OK " + output);
        }
    }
}
