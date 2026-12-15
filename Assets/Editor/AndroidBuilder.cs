#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Android 打包入口。菜单栏「移植」下两项，或无头命令行调用：
///   Unity -batchmode -nographics -quit -projectPath . -executeMethod AndroidBuilder.BuildApk
/// </summary>
public static class AndroidBuilder
{
    private const string PackageName = "com.funcore.worstclassever";
    private const string OutputDir = "Build";
    private const string ApkName = "WorstClassEver.apk";
    private const string EntryScene = "Assets/Scenes/level0.unity";   // 启动场景（GameRoot / SteamManager）

    [MenuItem("移植/1. 应用 Android 配置", false, 1)]
    public static void ApplySettings()
    {
        PlayerSettings.productName = "Worst Class Ever";
        PlayerSettings.companyName = "Funcore Games";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, PackageName);
        PlayerSettings.bundleVersion = "1.2.0";

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.use32BitDisplayBuffer = true;
        PlayerSettings.resizableWindow = true;

        // 反编译工程用 Mono：构建快、不裁剪反射（TouchHud 反射读 UIManager._instance）
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.Mono2x);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.Android.forceSDCardPermission = true;
        PlayerSettings.Android.blitType = AndroidBlitType.Always;

        AssetDatabase.SaveAssets();
        Debug.Log("[Port] Android 配置已应用：横屏 / ARM64 / Mono / " + PackageName);
    }

    [MenuItem("移植/2. 构建 APK", false, 2)]
    public static void BuildApk()
    {
        ApplySettings();
        EnsureScenes();

        if (!Directory.Exists(OutputDir)) Directory.CreateDirectory(OutputDir);
        string path = Path.Combine(OutputDir, ApkName);

        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = path,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log(string.Format("[Port] 构建成功: {0} ({1:F1} MB, {2:F0}s)",
                path, summary.totalSize / 1048576f, summary.totalTime.TotalSeconds));
            return;
        }

        Debug.LogError("[Port] 构建失败: " + summary.result + "，错误数 " + summary.totalErrors);
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(1);   // 让 CI 拿到失败状态，而不是 -quit 返回 0
        }
    }

    /// <summary>
    /// Build Settings 只放启动场景 level0。
    /// 其余场景（GameLogin / 101_ClassroomScene / GameLevel ...）由 libx 从
    /// StreamingAssets 的 AssetBundle 按 tbscene.json 加载，不需要进 Build Settings；
    /// 把 84 个场景都塞进来只会让 APK 多出几 GB 且毫无用处。
    /// </summary>
    private static void EnsureScenes()
    {
        if (File.Exists(EntryScene))
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(EntryScene, true) };
            Debug.Log("[Port] Build Settings 场景：仅 " + EntryScene);
            return;
        }

        // 兜底：入口场景缺失时，取 Assets/Scenes 下的场景
        string[] guids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" });
        var scenes = guids
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".unity"))
            .OrderBy(p => p)
            .Select(p => new EditorBuildSettingsScene(p, true))
            .ToArray();
        EditorBuildSettings.scenes = scenes;
        Debug.LogWarning("[Port] 未找到 " + EntryScene + "，已退回到 Assets/Scenes 全部场景（" + scenes.Length + " 个）");
    }
}
#endif
