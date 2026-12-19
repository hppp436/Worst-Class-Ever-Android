# 用 GitHub Actions 构建 APK

本仓库已包含：

- 修好编译错误的 Unity 2022.3.62f3 工程（`Assembly-CSharp` / `Assembly-CSharp-firstpass` / `Assembly-CSharp-Editor` 三个程序集均 0 error）
- `Assets/Editor/AndroidBuilder.cs`：无头构建入口 `AndroidBuilder.BuildApk`
- `.github/workflows/android-build.yml`：GitHub Actions 工作流

## 一、推送到 GitHub

```bash
cd ExportedProject
git remote add origin https://github.com/<你的用户名>/<仓库名>.git
git push -u origin main
```

> 仓库约 2.3 GB，首次 push 较慢（约 10–20 分钟）。如果一次 push 失败（GitHub 单次 pack 超 2 GB 会拒绝），
> 改用分批推送：先 `git push origin main --depth=1` 不适用时，可直接新建仓库后重试，或联系我拆包。

## 二、配置 Secrets（仓库 Settings → Secrets and variables → Actions）

| Secret | 说明 |
|---|---|
| `UNITY_LICENSE` | Unity 的 `.ulf` 许可证文件全文（个人版即可） |
| `UNITY_EMAIL` | Unity 账号邮箱 |
| `UNITY_PASSWORD` | Unity 账号密码 |

**怎么拿 `.ulf`：**

1. 在装过 Unity 2022.3 的 Windows 电脑上登录过 Unity Hub 后，文件在
   `C:\ProgramData\Unity\Unity_lic.ulf`，把这个文件内容整段复制进 `UNITY_LICENSE`。
2. 没有的话：本地用命令行激活一次（Unity Hub 登录即可生成）。

## 三、触发构建

- 手动：仓库 **Actions → Build Android APK → Run workflow**
- 自动：向 `main` / `master` 推送即触发

构建成功后，在本次运行页面底部 **Artifacts** 下载 `WorstClassEver-APK`。

## 四、构建配置说明

| 项 | 值 |
|---|---|
| Unity 版本 | 2022.3.62f3（GameCI 镜像 `unityci/editor:ubuntu-2022.3.62f3-android-4.0.0`） |
| 脚本后端 | **Mono**（不裁剪反射，`TouchHud` 反射读 `UIManager._instance` 才有效） |
| 架构 | ARM64 |
| 启动场景 | 仅 `Assets/Scenes/level0.unity`（其余场景由 libx 从 StreamingAssets 的 AssetBundle 加载） |
| 包名 | `com.funcore.worstclassever` |
| 最低 SDK | API 24 |
| 输出 | `Build/WorstClassEver.apk` |

## 五、预期与排错

- 首次构建 30–60 分钟（导入 2.5 GB 资源）；后续命中 `Library` 缓存会快很多。
- 如果日志里出现 `Missing Script` / `shader error`：AssetRipper 导出工程的常见残留，一般不影响 APK 产出。
- 如果报 license 错误：检查 `UNITY_LICENSE` 是否是完整 `.ulf`（含 `<?xml` 头尾）。
- 如果 APK 过大（>2 GB）：把 `Assets/Scenes/level1..level32` 这些重复场景目录从仓库删掉可再减 600 MB
  （它们是 AssetRipper 从 StreamingAssets 解出来的副本，运行时用的是 StreamingAssets 里的 bundle）。

## ARM64 (IL2CPP) 第三方 DLL 修补说明

2022.3 Android 的 Mono 后端仅支持 ARMv7；要 ARM64 必须 IL2CPP。
IL2CPP 代码生成曾因两个第三方 DLL 的元数据报错，已用 Mono.Cecil 做最小修补（不改变逻辑）：

1. `Assets/Plugins/0Harmony.dll`：删除 `IntPtr`/`UIntPtr` 类型字段的 Constant 元数据
   （`MonoMod.Core.Interop.CoreCLR/V60/RelativeFixupPointer::FIXUP_POINTER_INDIRECTION`、
   `MonoMod.Utils.DynamicReferenceManager::RefValueCell/ValueTypeCell`），
   否则 IL2CPP 报 `Cannot create a constant value for types of System.IntPtr`。
   这些 const 在 IL 里已内联，运行时行为不变。
2. `Assets/Plugins/Rewired_Core.dll`（311 处）与 `Assets/Plugins/Rewired_Windows.dll`（26 处）：
   删除所有“带点号方法名、显式覆盖基类虚方法、且 IL 只是 `callvirt 同名正常重写方法` 转发”的重复方法及对应属性条目，
   否则 IL2CPP 建 vtable 时报 “base method ... implemented both by A::X and A::Base.X”。
   正常重写方法（如 `get_excludeFromPolling`、`get_elementCapacity`、`get_deviceCount`）全部保留，转发目标即它们，逻辑等价。
   第二轮补充：属性型显式覆盖（方法名形如 `Type.get_xxx`/`Type.set_xxx`，原匹配规则漏掉）
   再清理 41 处（Core 32 + Windows 9，如 `XxHIDGAPSLXBJpGPNNTJsFiEEkJl`、`ComponentControl` 相关）。
