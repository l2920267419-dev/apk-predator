# APK Predator

APK Predator 是一款面向 Windows 的安卓 APK 搜索、下载与安装工具。它整合了 apkeep、ADB、ApkStart 运行环境和多种模拟器/手机安装器，可在下载完成后直接选择目标设备或运行环境。

APK Predator is a Windows desktop tool for searching, downloading, and installing Android APK packages. It integrates apkeep, ADB, the ApkStart runtime, and multiple emulator/phone installers so you can choose a target immediately after downloading.

---

## 中文说明

### 主要功能

- 搜索应用宝、Google Play、豌豆荚、Aptoide。
- 查看可用版本并加入下载队列。
- 显示真实下载进度、速度和剩余时间。
- 支持 `.apk`、`.xapk`、`.apks` 安装包。
- 下载后自动校验安装包完整性：坏包直接删除，先向同一来源重试一次，再自动切到应用宝、豌豆荚、F-Droid 或 Aptoide 直链重下。
- 下载源国内优先：最新版先试应用宝、豌豆荚、F-Droid 清华镜像，再回退 APKPure / Aptoide；历史版本仍由 APKPure 提供。
- 内置 Android platform-tools，无需单独安装 adb。
- 自动检测已安装或已连接的安装器与安卓设备。
- 支持 ApkStart、应用宝电脑版、Android Studio、Genymotion、WSA、MuMu、雷电、BlueStacks、夜神和 USB 手机。
- 支持手机端 SAI、InstallerX、Universal Installer、MT 管理器、XAPK Installer 等安装器。
- 提供黑白界面切换、中英文界面切换和运行日志。
- 默认保存到系统的「下载」文件夹（跟着 Windows 的下载位置设置走，改到其他盘也会自动跟随），也可手动改成任意目录。
- 设置保存在注册表中，不会在程序目录生成 txt 配置文件。

### 使用方法

1. 运行 `APK Predator.exe`。
2. 输入应用名或包名，点击“搜索”。
3. 选择版本并开始下载。
4. 下载完成后点击“安装”。
5. 在安装器目录中选择已检测到的安装器或安卓设备。
6. 安装完成后，程序会尝试启动应用。

### 推荐运行方式

如果要在电脑上直接运行安卓应用，推荐使用：

- **ApkStart**：运行环境已放在 `runtimes\ApkStart`，可在安装器目录中直接选择。
- **安卓模拟器**：MuMu、雷电、BlueStacks、夜神、Android Studio 或 Genymotion。
- **安卓真机**：开启 USB 调试，通过 ADB 安装。

### 内置模拟器下载

安装器目录左下角的「下载模拟器」里有 4 款可选：MuMu、雷电 9、BlueStacks 5、夜神。

- 勾选需要的模拟器（可多选），点「下载并安装」，程序会先走国内源（蓝叠中国站、夜神中国站），失败再自动切官方地址；每个安装包都有多套源。
- 安装包缓存在 `%LOCALAPPDATA%\ApkPredatorGui\emulators`，下次不用重下。
- 装好并启动模拟器后，回到安装器目录选择对应项即可通过 ADB 安装 APK。
- 夜神是完整包（约 600 MB）；其余三款是在线安装器（几 MB，启动后再拉完整引擎）。

### 应用宝电脑版

应用宝官方安装包位于：

```text
installers\应用宝电脑版_3.0.3.11_官方安装包.exe
```

安装并启动应用宝后，如需通过 ADB 安装：

1. 打开应用宝设置。
2. 连续点击“性能”7 次，开启开发者模式。
3. 在 APK Predator 的安装器目录中选择“应用宝电脑版”。

如果没开 ADB，程序会自动改用应用宝的本地安装入口：弹出应用宝的“本地安装”页，点一下“安装”即可，不需要再连 ADB。

### 自定义下载源

点主界面「下载源」可以添加自己的直链源：

```text
名称|URL 模板
自建镜像|https://mirror.example.com/api?pkg={pkg}
```

- 模板里用 `{pkg}` 代表包名，`{ver}` 代表版本（可为空）。
- 目标地址可以直接返回 APK、302 跳转到 APK，或返回 JSON（含 `url` / `download_url` / `path` 字段）。
- 下载失败时，先按列表顺序试这些源，再回退到应用宝 → 豌豆荚 → F-Droid（清华镜像）→ Aptoide。
- 最多 10 个源；配置保存在注册表 `HKCU\Software\APK Predator` 的 `custom_sources.txt` 值里，不会在程序目录生成文件。
- 列表为空时，行为和不加自定义源完全一致。

### 内置下载源（国内优先）

- **最新版**：应用宝 → 豌豆荚 → F-Droid（清华 TUNA 镜像）→ APKPure → Aptoide。
- **指定历史版本**：仍走 APKPure，避免把旧版本换成最新版。
- **F-Droid** 是开源应用仓库，优先走清华镜像（无浏览器 UA 请求），镜像不可用时才回官方站。
- 所有直链都经过体积 + ZIP 结构校验；坏包会删除并自动换下一个来源。

### 目录结构

```text
APK掠夺者\
├─ APK Predator.exe
├─ src\                     源码与构建资源
│  ├─ Program.cs            主程序（单文件 WinForms）
│  ├─ ApkPredator.csproj    编译工程
│  ├─ IconGen.cs            生成 app.ico 的独立小工具（不参与主程序编译）
│  ├─ apkeep.exe / adb.exe  以嵌入资源方式编译进 exe
│  └─ app.ico
├─ runtimes\
│  └─ ApkStart\             ApkStart 运行环境
└─ installers\
   └─ 应用宝电脑版安装包
```

### 从源码构建

需要 .NET 8 SDK（目标机器只需 .NET 8 Desktop Runtime）。在 `src` 目录执行：

```powershell
dotnet publish ApkPredator.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

产物是单个 `dist\APK Predator.exe`，内嵌 apkeep、adb 与图标，体积约 21 MB。

打包自检：`"APK Predator.exe" --selftest` 会解包 apkeep 并输出 `apkeep <版本>` 后退出，用于确认嵌入资源完好。

### 注意事项

- Windows 不能直接运行 APK，需要 ApkStart、安卓模拟器或安卓真机。
- x86_64 模拟器无法安装只包含 ARM 原生库的 APK。此时应使用 ARM 真机/模拟器，或下载包含 x86_64 的安装包。
- WSA 已停止官方支持，建议优先使用 ApkStart 或其他模拟器。
- 手机端安装器需要事先安装在手机上；APK Predator 会通过 ADB 推送文件并尝试打开对应安装器。
- 第三方 APK 可能存在安全风险，请尽量使用官方来源，并自行核实签名与权限。

---

## English

### Main Features

- Search Tencent MyApp, Google Play, Wandoujia, and Aptoide.
- Browse available versions and queue downloads.
- Real download progress, speed, and ETA.
- Supports `.apk`, `.xapk`, and `.apks` packages.
- Verifies each download: broken files are deleted, the same source is retried once, then it falls back to Tencent MyApp, Wandoujia, F-Droid, or Aptoide direct links.
- China-first sources: latest versions try Tencent MyApp, Wandoujia, and the F-Droid TUNA mirror before APKPure / Aptoide; pinned historical versions stay on APKPure.
- Bundled Android platform-tools; no separate adb installation required.
- Automatically detects installed installers and connected Android devices.
- Supports ApkStart, Tencent MyApp PC, Android Studio, Genymotion, WSA, MuMu, LDPlayer, BlueStacks, Nox, and USB phones.
- Supports on-device installers such as SAI, InstallerX, Universal Installer, MT Manager, and XAPK Installer.
- Light/dark themes, Chinese/English UI, and detailed runtime logs.
- Saves to the system Downloads folder by default (follows Windows' download location, including when it is moved to another drive); you can still change it to any folder.
- Settings are stored in the registry; no txt configuration files are created.

### Quick Start

1. Run `APK Predator.exe`.
2. Enter an app name or package name and click Search.
3. Select a version and start the download.
4. Click Install after the download finishes.
5. Choose a detected installer or Android device.
6. The app will attempt to launch the installed application.

### Recommended Runtime

To run Android apps directly on Windows, use one of the following:

- **ApkStart**: included under `runtimes\ApkStart` and available in the installer picker.
- **Android emulator**: MuMu, LDPlayer, BlueStacks, Nox, Android Studio, or Genymotion.
- **Physical Android phone**: enable USB debugging and install through ADB.

### Built-in emulator downloads

The "Download emulators" button in the installer catalog offers MuMu, LDPlayer 9, BlueStacks 5, and Nox.

- Tick one or more, click "Download & install"; China sources (BlueStacks China, Nox China) are tried first, with official sites as fallback. Each installer has multiple sources.
- Installers are cached in `%LOCALAPPDATA%\ApkPredatorGui\emulators` for reuse.
- After the emulator is installed and running, pick it in the installer catalog to install APKs over ADB.
- Nox is a full package (~600 MB); the other three are small online installers.

### Tencent MyApp PC

The official MyApp installer is included at:

```text
installers\应用宝电脑版_3.0.3.11_官方安装包.exe
```

To use MyApp with ADB:

1. Open MyApp settings.
2. Click Performance seven times to enable developer mode.
3. Select Tencent MyApp PC in the APK Predator installer picker.

If ADB is off, the app automatically opens MyApp's local-install page instead; click Install there once—no ADB needed.

### Custom download sources

Click "Sources" on the main window to add your own direct-link sources:

```text
Name|URL template
My mirror|https://mirror.example.com/api?pkg={pkg}
```

- Use `{pkg}` for the package name and `{ver}` for the version (may be empty).
- The URL may return an APK directly, redirect to one, or return JSON with `url` / `download_url` / `path`.
- When a download fails, these sources are tried first, in list order, then Tencent MyApp → Wandoujia → F-Droid (TUNA mirror) → Aptoide.
- Up to 10 sources; stored in the registry value `custom_sources.txt` under `HKCU\Software\APK Predator`, no files in the program folder.
- With an empty list, behavior is identical to having no custom sources.

### Built-in download sources (China-first)

- **Latest version**: Tencent MyApp → Wandoujia → F-Droid (Tsinghua TUNA mirror) → APKPure → Aptoide.
- **Pinned historical version**: still uses APKPure, so an old version is never silently replaced by the latest.
- **F-Droid** is an open-source app repository; the TUNA mirror is preferred (requested without a browser UA), with the official site as fallback.
- Every direct link is checked for size and ZIP structure; bad files are deleted and the next source is tried automatically.

### Folder Structure

```text
APK掠夺者\
├─ APK Predator.exe
├─ src\                     Source code and build resources
│  ├─ Program.cs            Main program (single-file WinForms)
│  ├─ ApkPredator.csproj    Build project
│  ├─ IconGen.cs            Standalone helper that generates app.ico (not compiled into the app)
│  ├─ apkeep.exe / adb.exe  Embedded as resources into the exe
│  └─ app.ico
├─ runtimes\
│  └─ ApkStart\            ApkStart runtime
└─ installers\
   └─ Tencent MyApp installer
```

### Building from Source

Requires the .NET 8 SDK (end users only need the .NET 8 Desktop Runtime). From the `src` folder:

```powershell
dotnet publish ApkPredator.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

The output is a single `dist\APK Predator.exe` (~21 MB) with apkeep, adb, and the icon embedded.

Self-test: `"APK Predator.exe" --selftest` extracts apkeep, prints `apkeep <version>`, and exits — a quick check that the embedded resources are intact.

### Important Notes

- Windows cannot run APK files natively. ApkStart, an Android emulator, or a physical Android device is required.
- An x86_64 emulator cannot install APKs that contain ARM-only native libraries. Use an ARM device/emulator or a package that includes x86_64.
- WSA is no longer officially supported. ApkStart or another emulator is recommended.
- On-device installers must already be installed on the phone. APK Predator pushes the package through ADB and attempts to open the selected installer.
- Third-party APKs may carry security risks. Prefer official sources and verify signatures and permissions yourself.

---

## License / 开源许可

原创 APK Predator 源代码采用 **MIT License**，详见 [LICENSE](LICENSE)。

The original APK Predator source code is licensed under the **MIT License**. See [LICENSE](LICENSE).

第三方组件、运行时、工具和安装器（包括 apkeep、Android platform-tools、ApkStart、Qt、Android system images、应用宝安装器及各模拟器）不适用 MIT License，仍受各自上游许可证或服务条款约束，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

Third-party components, runtimes, tools and installers are **not** covered by the MIT License and remain subject to their respective upstream terms. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

## Third-Party Components / 第三方组件

- [apkeep](https://github.com/EFForg/apkeep) — APK download core, MIT.
- [Android platform-tools](https://developer.android.com/tools/releases/platform-tools) — ADB tools.
- [ApkStart](https://github.com/RoutineMiku/apkstart) — Windows Android runtime.
- [Tencent MyApp](https://sj.qq.com/download) — Tencent Android runtime and app store.
- [MyApp ADB instructions](https://sj.qq.com/faq/3878) — Official developer-mode guide.

APK Predator is an independent project and is not an official Tencent, Google, or Android product. / APK Predator 是独立项目，不是腾讯、Google 或 Android 官方产品。
