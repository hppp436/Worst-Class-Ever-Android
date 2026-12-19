#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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

        // 固定 OpenGL ES 3，禁用 Vulkan：移植工程的 URP 自定义 RendererFeature / 后处理在部分机型
        // 的 Vulkan 驱动下会导致相机输出黑屏（3D 不显示、UI 仍可见），GLES3 兼容性最好。
        try
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            Debug.Log("[Port] Android Graphics API 固定为 OpenGLES3");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Port] 设置 Graphics API 失败: " + e.Message);
        }

        // 运行时通过 Shader.Find 取用的 URP/内置着色器补进 Always Included Shaders，
        // 避免 AssetBundle 之外的运行时材质拿不到 shader。
        try { EnsureAlwaysIncludedShaders(); }
        catch (Exception e) { Debug.LogWarning("[Port] 补充 Always Included Shaders 失败: " + e.Message); }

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

        try
        {
            RebuildAndroidBundles();
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("[Port] 重建 Android 资源包失败: " + e);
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

    /// <summary>
    /// 原工程 StreamingAssets 里的 *.unity3d 是 Windows 目标平台构建的（Bundle 内部 target_platform=StandaloneWindows64），
    /// Android 无法加载，且 Android 的 StreamingAssets 位于 APK 内无法直接 AssetBundle.LoadFromFile。
    /// 这里在打包前按 Android 目标重新生成全部资源包（资产归属以 Assets/Manifest.asset 为准，未列出的按 .meta 的 assetBundleName 补齐，
    /// 缺失资源的空包用占位资产生成空包，避免运行时依赖链加载失败）。
    /// 运行时由 PortBundleBootstrap 首次启动从 APK 解压到 persistentDataPath 后加载。
    /// </summary>
    private static void RebuildAndroidBundles()
    {
        string manifestPath = "Assets/Manifest.asset";
        if (!File.Exists(manifestPath)) throw new Exception("找不到 " + manifestPath);

        var dirs = new List<string>();
        var mAssets = new List<string[]>();
        var mBundles = new List<string>();
        int section = 0;
        string curName = null; int curBundle = -1; int curDir = -1;
        foreach (string raw in File.ReadAllLines(manifestPath))
        {
            string t = raw.TrimEnd();
            string trim = t.Trim();
            if (trim == "dirs:" || trim == "assets:" || trim == "bundles:")
            {
                if (curName != null)
                {
                    mAssets.Add(new[] { curName, curBundle.ToString(), curDir.ToString() });
                    curName = null; curBundle = -1; curDir = -1;
                }
                section = trim == "dirs:" ? 1 : (trim == "assets:" ? 2 : 3);
                continue;
            }
            if (section == 1)
            {
                if (t.StartsWith("  - "))
                {
                    string d = t.Substring(4).Trim().Trim('"', '\'');
                    dirs.Add(d);
                }
            }
            else if (section == 2)
            {
                if (t.StartsWith("  - name: "))
                {
                    if (curName != null)
                    {
                        mAssets.Add(new[] { curName, curBundle.ToString(), curDir.ToString() });
                        curBundle = -1; curDir = -1;
                    }
                    curName = t.Substring(10);
                }
                else if (t.StartsWith("    bundle: ")) int.TryParse(t.Substring(12).Trim(), out curBundle);
                else if (t.StartsWith("    dir: ")) int.TryParse(t.Substring(9).Trim(), out curDir);
            }
            else if (section == 3)
            {
                if (t.StartsWith("  - name: ")) mBundles.Add(t.Substring(10).Trim());
            }
        }
        if (curName != null)
        {
            mAssets.Add(new[] { curName, curBundle.ToString(), curDir.ToString() });
        }
        UnityEngine.Debug.Log("[Port] 读取 Manifest：dirs=" + dirs.Count + " assets=" + mAssets.Count + " bundles=" + mBundles.Count);

        var actualByLower = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string ap in AssetDatabase.GetAllAssetPaths())
        {
            if (!ap.StartsWith("Assets/")) continue;
            if (AssetDatabase.IsValidFolder(ap)) continue;
            actualByLower[ap.Replace('\\', '/').ToLowerInvariant()] = ap.Replace('\\', '/');
        }

        var bundleAssets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string b in mBundles) if (!bundleAssets.ContainsKey(b)) bundleAssets[b] = new HashSet<string>();
        var assetOwner = new Dictionary<string, string>(StringComparer.Ordinal);

        int unresolved = 0;
        var resolvedRows = new List<KeyValuePair<string, string>>();
        foreach (var row in mAssets)
        {
            int bi, di;
            if (!int.TryParse(row[1], out bi) || !int.TryParse(row[2], out di)) continue;
            if (bi < 0 || bi >= mBundles.Count || di < 0 || di >= dirs.Count) continue;
            string logical = dirs[di] + "/" + row[0];
            string ap = ResolveAssetPath(logical, actualByLower);
            if (ap == null) { unresolved++; continue; }
            resolvedRows.Add(new KeyValuePair<string, string>(ap, mBundles[bi]));
        }

        // Unity 不允许场景与普通资产放进同一个 AssetBundle，因此先标出含场景的包。
        var bundleHasScene = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kv in resolvedRows)
        {
            if (IsEditorOnlyAsset(kv.Key)) continue;
            if (IsSceneAsset(kv.Key)) bundleHasScene.Add(kv.Value);
        }

        int editorSkipped = 0;
        int mixedDeferred = 0;
        var deferredMixed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kv in resolvedRows)
        {
            string ap = kv.Key;
            string bundle = kv.Value;
            if (IsEditorOnlyAsset(ap)) { editorSkipped++; continue; }
            if (assetOwner.ContainsKey(ap)) continue;
            if (!IsSceneAsset(ap) && bundleHasScene.Contains(bundle))
            {
                // 旧 Manifest 把部分普通资产挂在场景包里；改交给 .meta 的 assetBundleName 决定归属。
                mixedDeferred++;
                deferredMixed.Add(ap);
                continue;
            }
            if (!bundleAssets.ContainsKey(bundle)) bundleAssets[bundle] = new HashSet<string>();
            bundleAssets[bundle].Add(ap);
            assetOwner[ap] = bundle;
        }

        int metaAdded = 0;
        int metaConflictSkipped = 0;
        foreach (string ap in actualByLower.Values)
        {
            if (ap.StartsWith("Assets/StreamingAssets/")) continue;
            if (assetOwner.ContainsKey(ap)) continue;
            if (IsEditorOnlyAsset(ap)) continue;
            string label = AssetDatabase.GetImplicitAssetBundleName(ap);
            if (string.IsNullOrEmpty(label)) continue;
            if (!IsSceneAsset(ap) && bundleHasScene.Contains(label)) { metaConflictSkipped++; continue; }
            if (!bundleAssets.ContainsKey(label)) bundleAssets[label] = new HashSet<string>();
            bundleAssets[label].Add(ap);
            assetOwner[ap] = label;
            metaAdded++;
        }
        int droppedMixed = 0;
        foreach (string ap in deferredMixed)
        {
            if (!assetOwner.ContainsKey(ap)) droppedMixed++;
        }

        string stubDir = "Assets/PortBundleStub";
        if (AssetDatabase.IsValidFolder(stubDir)) AssetDatabase.DeleteAsset(stubDir);
        var emptyBundles = bundleAssets.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (emptyBundles.Count > 0)
        {
            Directory.CreateDirectory(stubDir);
            for (int i = 0; i < emptyBundles.Count; i++)
            {
                string p = stubDir + "/stub_" + i.ToString("D3") + ".txt";
                File.WriteAllText(p, "stub for " + emptyBundles[i]);
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
                bundleAssets[emptyBundles[i]].Add(p);
            }
            AssetDatabase.Refresh();
        }

        var builds = bundleAssets.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new AssetBundleBuild
            {
                assetBundleName = kv.Key,
                assetNames = kv.Value.OrderBy(x => x, StringComparer.Ordinal).ToArray()
            }).ToArray();

        string outDir = Path.Combine(OutputDir, "AndroidBundles");
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        Directory.CreateDirectory(outDir);
        UnityEngine.Debug.Log("[Port] 开始重建 Android AssetBundle：bundles=" + builds.Length + " assets=" + builds.Sum(b => b.assetNames.Length)
            + "（Manifest 未解析=" + unresolved + "，meta 补充资产=" + metaAdded + "，空包占位=" + emptyBundles.Count
            + "，跳过编辑器资产=" + editorSkipped + "，场景包冲突转出=" + mixedDeferred + "，转出未归属=" + droppedMixed + "，meta 冲突跳过=" + metaConflictSkipped + "）");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        AssetBundleManifest abm = BuildPipeline.BuildAssetBundles(outDir, builds, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.Android);
        if (abm == null) throw new Exception("BuildPipeline.BuildAssetBundles 返回 null");
        UnityEngine.Debug.Log("[Port] Android AssetBundle 构建完成，用时 " + sw.Elapsed.TotalSeconds.ToString("F1") + "s");

        string sa = "Assets/StreamingAssets";
        Directory.CreateDirectory(sa);
        foreach (string f in Directory.GetFiles(sa))
        {
            string n = Path.GetFileName(f);
            if (n.EndsWith(".unity3d", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".unity3d.manifest", StringComparison.OrdinalIgnoreCase)
                || n == "Windows" || n == "Windows.manifest")
            {
                File.Delete(f);
            }
        }
        var wanted = new HashSet<string>(bundleAssets.Keys, StringComparer.Ordinal);
        int copied = 0; long bytes = 0;
        foreach (string f in Directory.GetFiles(outDir))
        {
            string n = Path.GetFileName(f);
            if (!wanted.Contains(n)) continue;
            string dst = Path.Combine(sa, n);
            File.Copy(f, dst, true);
            copied++;
            bytes += new FileInfo(dst).Length;
        }
        UnityEngine.Debug.Log("[Port] Android AssetBundle 已替换到 StreamingAssets：文件=" + copied + "，总大小=" + (bytes / 1048576.0).ToString("F1") + " MB");

        if (AssetDatabase.IsValidFolder(stubDir)) AssetDatabase.DeleteAsset(stubDir);
        AssetDatabase.Refresh();
    }

    private static void EnsureAlwaysIncludedShaders()
    {
        string[] names =
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Simple Lit",
            "Universal Render Pipeline/Particles/Lit",
            "Universal Render Pipeline/Particles/Unlit",
            "Sprites/Default",
            "Unlit/Texture",
            "Unlit/Color",
            "UI/Default"
        };

        var objs = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (objs == null || objs.Length == 0) { Debug.LogWarning("[Port] 找不到 GraphicsSettings.asset"); return; }
        var so = new SerializedObject(objs[0]);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        if (arr == null || !arr.isArray) { Debug.LogWarning("[Port] 找不到 m_AlwaysIncludedShaders"); return; }

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < arr.arraySize; i++)
        {
            var o = arr.GetArrayElementAtIndex(i).objectReferenceValue;
            if (o == null) continue;
            string gp = AssetDatabase.GetAssetPath(o);
            if (!string.IsNullOrEmpty(gp)) existing.Add(gp);
        }

        int added = 0;
        for (int i = 0; i < names.Length; i++)
        {
            Shader sh = Shader.Find(names[i]);
            if (sh == null) { Debug.LogWarning("[Port] 找不到着色器: " + names[i]); continue; }
            string path = AssetDatabase.GetAssetPath(sh);
            if (string.IsNullOrEmpty(path) || existing.Contains(path)) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            existing.Add(path);
            added++;
        }
        if (added > 0)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
        Debug.Log("[Port] Always Included Shaders 补充 " + added + " 个");
    }

    private static bool IsSceneAsset(string ap)
    {
        return ap.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsEditorOnlyAsset(string ap)
    {
        string n = Path.GetFileName(ap);
        return string.Equals(n, "LightingData.asset", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith(".lighting", StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveAssetPath(string logical, Dictionary<string, string> actualByLower)
    {
        string k = logical.Replace('\\', '/').ToLowerInvariant();
        string ap;
        if (actualByLower.TryGetValue(k, out ap)) return ap;
        int slash = k.LastIndexOf('/');
        int dot = k.LastIndexOf('.');
        string stem = dot > slash ? k.Substring(0, dot) : k;
        string[] exts = { ".asset", ".prefab", ".mat", ".png", ".mesh", ".shader" };
        foreach (string ext in exts)
        {
            if (actualByLower.TryGetValue(stem + ext, out ap)) return ap;
        }
        return null;
    }
}

#endif
