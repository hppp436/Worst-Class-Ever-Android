# Worst Class Ever —— Android 移植工程包（自己打包用）

> 版本：游戏 1.2.0 / Unity 2022.3.62f3（Mono 后端）
> 本包内容：**1420 个游戏脚本 + 69 个插件 DLL + 工程配置 + 触屏补丁 + 自动化工具**
> 不包含：4.9 GB 的贴图/模型/音频资源（对话通道传不了，脚本会帮你在本地生成）

---

## 一、为什么工程要分两步

资源（`Assets/pack`、`Texture2D`、`StreamingAssets`、`Scenes`）合计 4.7 GB，压缩后仍然 4 GB 以上，无法通过任何聊天/网盘附件通道直接给你。

所以我把它拆成：

| 部分 | 大小 | 来源 |
|---|---|---|
| 代码 + 插件 + 配置 | 38 MB | 本包（已恢复并修正） |
| 贴图 / 模型 / 音频 / 场景资源 | 4.7 GB | 你电脑上 5 分钟自动生成 |

工具 `Tools/rebuild_project.py` 会把两者合并成一个完整可打开的 Unity 工程。**你只需要本包 + 游戏原件（942 MB 的 exe）+ AssetRipper。**

---

## 二、准备工作（一次性）

### 1. 解压游戏

用 7-Zip / Bandizip 右键 `Worst Class Ever.exe` → 解压到 `D:\Games\Worst Class Ever`。
解压后目录里必须有 `Worst Class Ever_Data` 文件夹。

### 2. 装 Unity 2022.3.62f3

Unity Hub → 安装 → 添加 **2022.3.62f3**（若列表里没有，开启 "显示所有版本"；中国版 changeset `1623fc0bbb97`，国际版 `96770f904ca7`）。

安装时勾选：

- **Android Build Support**
- ├ **Android SDK & NDK Tools**
- └ **OpenJDK**

> 许可证不用买。Unity Personal 免费，Hub 登录账号后自动获得，个人版年收入 20 万美元以下可用。

### 3. 装 AssetRipper 2.0.0

下载 <https://github.com/AssetRipper/AssetRipper/releases/tag/2.0.0> 里的 `AssetRipper_win_x64.zip`，解压到 `D:\Tools\AssetRipper\`。

### 4. 装 Python 3.8+

已经装了可跳过。命令行输入 `python --version` 能出版本即可。

---

## 三、生成完整工程（约 10 分钟）

```bat
cd /d 本包解压目录\Tools

python rebuild_project.py ^
  --game "D:\Games\Worst Class Ever" ^
  --assetripper "D:\Tools\AssetRipper\AssetRipper.GUI.Free.exe" ^
  --out "D:\WorstClassEver_Unity"
```

脚本会自动完成：载入资源 → 导出 Unity 工程 → 覆盖脚本/插件/配置 → 打触屏补丁 → 复制打包脚本。

成功的标志是最后打印出：

```
完成。接下来：
  1. Unity Hub 安装 2022.3.62f3 + Android Build Support(SDK/NDK/JDK)
  2. 用该版本打开: D:\WorstClassEver_Unity\ExportedProject
  3. 菜单『移植 → 2. 构建 APK』
```

> 不想用脚本也可以手动：打开 AssetRipper GUI，把游戏文件夹拖进去 → Export → Unity Project，导出后把本包 `ProjectCore` 里的 `Assets/Scripts`、`Assets/Plugins`、`ProjectSettings`、`Packages/manifest.json` 覆盖过去，再运行 `python apply_patch.py --project 导出目录`。

---

## 四、打开工程，处理编译

用 Unity 2022.3.62f3 打开 `D:\WorstClassEver_Unity\ExportedProject`，等它导入完（首次 10~20 分钟）。

反编译出来的代码不可能 100% 干净，**大概率会有报错**，按下面顺序处理：

| 报错类型 | 处理办法 |
|---|---|
| `找不到类型 Xxx`（编辑器类） | 通常是 `UnityEditor` 相关，把该文件 `#if UNITY_EDITOR` 包起来，或直接删掉 `Assets/Scripts/Assembly-CSharp/` 下同名编辑器工具类 |
| `MCPForUnity` / `UnityEditor` 命名空间 | 这些是开发商内部工具，删掉对应脚本（不影响游戏） |
| `Rewired_Windows` 平台不匹配 | `Assets/Plugins/Rewired_Windows.dll` 在 Inspector 里把平台勾选取消（Android 不需要） |
| `Steamworks` 的 DllNotFound | 已在 `SteamManager.Awake` 加了移动端 return；若仍报错，检查是否还有别的脚本直接调 `SteamAPI.Init` |
| `The type or namespace name 'Xxx' does not exist`（第三方库） | 对应 DLL 在 `Assets/Plugins` 里，检查该 DLL 的 Inspector → Platform 是否包含 Any Platform |
| 场景里 `Missing Script` | AssetRipper 恢复常见现象，先在场景里删掉红字组件；影响的是装饰性逻辑，不影响进游戏 |

**编译通过（Console 全绿或只剩 warning）再往下走。**

---

## 五、打包

### 一键

菜单 **移植 → 2. 构建 APK**，产物在 `Build/WorstClassEver.apk`。

### 命令行

```powershell
powershell -ExecutionPolicy Bypass -File Tools\build_apk.ps1 `
  -Unity "C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe" `
  -Project "D:\WorstClassEver_Unity\ExportedProject"
```

### 已预设的参数

| 项 | 值 |
|---|---|
| 包名 | `com.funcore.worstclassever` |
| 方向 | 横屏（左右自动旋转） |
| 架构 | ARM64（IL2CPP） |
| minSdk | 24（Android 7.0） |
| 剥离 | 引擎代码剥离开，托管剥离 Low |

装到手机：`adb install -r Build\WorstClassEver.apk`，或直接把 apk 拷进手机点安装。

---

## 六、触屏怎么用

补丁由 `Assets/Scripts/PortTouch/` 三个文件组成，移动端自动挂载，**不需要改场景**：

- `TouchInputBridge.cs` —— 输入桥，未接管的按键自动回落给键鼠/手柄
- `TouchHud.cs` —— 运行时生成摇杆和按钮（无预制体）
- `TouchBootstrap.cs` —— 移动端自动创建，桌面端不生效

默认布局：

```
┌──────────────────────────────────────────────┐
│                                        [菜单] │
│                                              │
│                          [投掷]              │
│                     [道具]                   │
│              [互动]        [蹲]              │
│         [冲刺]                               │
│               [跳]                           │
│  ╭───╮                                       │
│  │ ◉ │   ← 左摇杆移动      右半屏拖动 = 转视角│
│  ╰───╯                                       │
└──────────────────────────────────────────────┘
```

要调手感，选中 `TouchHud`（运行时对象）或改 `TouchHud.cs` 顶部字段：

| 字段 | 说明 |
|---|---|
| `lookSensitivity` | 视角灵敏度，默认 1（与鼠标 1:1），晕 3D 就调到 0.5 |
| `invertLookY` | 上下反向 |
| `stickRadiusRatio` | 摇杆半径（相对屏幕短边） |
| `sendMessages` / `pollButtons` | 派发方式；若某个键触发两次，关掉 `pollButtons` |

动作映射用的是游戏原生 `eCmdType`，和键盘完全一致（Jump=36、Sprint=70、Crawl=68、Interect1=1、UseItem=46、ThrowItem=45、UIEscape=38）。

---

## 七、局域网联机（重点）

游戏**原生带局域网模式**，不经过 Steam、不经过 Edgegap：

| 代码位置 | 行为 |
|---|---|
| `UILoginView.RebuildServerOptions()` | 服务器下拉框第三项就是「局域网」 |
| `NetManager.InitTransportPort()` | Local 分支挂 `KcpTransport`，监听 **6565/UDP** |
| `GameUtility.GetCustomJoinCode()` | 房间码 = `"LC_" + 本机 IPv4` |
| `UILoginView.OnJoinServerClick()` | 输入 `LC_192.168.x.x` 自动识别为局域网直连 |

操作：

1. 登录页「服务器」切到第三项 **局域网**
2. 房主开房 → 屏幕上出现 `LC_192.168.1.23` 这样的码
3. 其他人把这段码完整输入加入框 → 加入
4. 连不上：Windows 防火墙放行 **6565/UDP**（入站+出站），并确认同一网段、路由器没开 AP 隔离

手机端同理，只要 APK 能进到登录页，局域网这条链路是通的。

---

## 八、已知限制，先说清楚

| 项 | 状态 |
|---|---|
| Steam 成就 / 创意工坊 / 好友邀请 | **不可用**，补丁直接跳过 Steam 初始化，这些入口点了没反应 |
| 官方匹配服务器（国服/国际服） | 客户端能连，但需要 Steam 票据，移动端大概率被拒；**建议只用局域网** |
| 账号体系 | 绕过 Steam 后是无账号直连，房间内身份靠客户端自己声明 |
| 语音 | `DissonanceVoip` 依赖麦克风权限，首次进房会弹权限；不授权就是听不到 |
| 性能 | 这游戏是 PC 端 Unity 工程，中端机（骁龙 7 系 / 天玑 8000）1080p 大概 30~45 帧；可在 `QualitySettings` 里降到 Low |
| 触屏适配 | 只做了玩法层，**菜单/输入框仍是鼠标逻辑**，需要手指点准；登录页输入房间码建议用系统键盘（Unity 会自动弹） |

---

## 九、目录说明

```
WorstClassEver_AndroidPort/
├─ ProjectCore/
│  ├─ Assets/Scripts/Assembly-CSharp/   1420 个反编译脚本
│  ├─ Assets/Plugins/                   69 个 DLL（Mirror/KCP/Rewired/Steamworks/FMOD…）
│  ├─ ProjectSettings/                  工程配置（含 InputManager.asset）
│  └─ Packages/manifest.json
├─ Patches/
│  ├─ Touch/                            触屏补丁 3 个脚本
│  └─ Editor/AndroidBuilder.cs          一键打包菜单
├─ Tools/
│  ├─ rebuild_project.py                自动导出+合并工程
│  ├─ apply_patch.py                    打补丁（幂等，可重复跑）
│  └─ build_apk.ps1                     命令行打包
├─ Docs/移植技术说明.md                  代码级证据与结论
└─ README_构建指南.md                    本文件
```

---

## 十、卡住了怎么办

把 `build-android.log` 或 Console 里**前 20 条红色报错**发我，我按报错逐个给改法。反编译工程的主要工作量就在这一步，通常 1~3 轮能清干净。
