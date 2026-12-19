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
        PlayerSettings.Android.bundleVersionCode = 120;   // 必须为正整数，工程里原为 0 导致 Gradle 配置失败

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.use32BitDisplayBuffer = true;
        PlayerSettings.resizableWindow = true;

        // ARM64 只能走 IL2CPP（2022.3 的 Android Mono 只支持 ARMv7）。
        // 第三方 DLL 已修补掉两处 IL2CPP 元数据硬伤（见 README_GITHUB_ACTIONS.md）：
        //   0Harmony.dll   移除 IntPtr/UIntPtr 类型字段的 Constant 元数据
        //   Rewired_Core.dll 移除 Axis 中重复覆盖 Element.excludeFromPolling 的显式实现
        // 裁剪保持 Disabled，保住 TouchHud 的反射读取和 mod 加载。
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Disabled);
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.Android.forceSDCardPermission = true;
        PlayerSettings.Android.blitType = AndroidBlitType.Always;

        AssetDatabase.SaveAssets();
        Debug.Log("[Port] Android 配置已应用：横屏 / 架构=" + PlayerSettings.Android.targetArchitectures
            + " / 后端=" + PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android)
            + " / minSdk=" + PlayerSettings.Android.minSdkVersion + " / " + PackageName);
    }

    [MenuItem("移植/2. 构建 APK", false, 2)]
    public static void BuildApk()
    {
        // 关键：PlayerSettings.Android.* 写入的是「当前激活平台」对应的配置。
        // CI 里工程刚检出时激活平台是 Standalone，直接设置会导致切到 Android 后
        // AndroidTargetArchitectures 仍为 0（报 Target architecture not specified）。
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            Debug.Log("[Port] 切换激活平台到 Android: " + switched + "，当前=" + EditorUserBuildSettings.activeBuildTarget);
        }

        ApplySettings();

        // 二次兜底：若仍为空则强制写入并立即校验
        if ((int)PlayerSettings.Android.targetArchitectures == 0)
        {
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            AssetDatabase.SaveAssets();
        }
        AndroidArchitecture arch = PlayerSettings.Android.targetArchitectures;
        Debug.Log("[Port] 构建前校验：target=" + EditorUserBuildSettings.activeBuildTarget
            + " arch=" + arch + " backend=" + PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android));
        if ((int)arch == 0)
        {
            Debug.LogError("[Port] Android 架构仍为空，终止构建");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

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
