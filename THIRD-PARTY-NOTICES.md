# Third-Party Notices / 第三方组件声明

APK Predator 的**原创源代码**采用 MIT License（见 `LICENSE`）。下列第三方组件、运行时、工具和安装器不适用 MIT License，仍受各自上游许可证或服务条款约束。再分发或商用前请自行核对上游条款。

The **original APK Predator source code** is licensed under the MIT License (see `LICENSE`). The third-party components, runtimes, tools and installers below are **not** covered by the MIT License and remain subject to their respective upstream licenses or terms. Verify the upstream terms before redistribution or commercial use.

## Components / 组件

| Component | Purpose / 用途 | Upstream / 上游 |
|---|---|---|
| apkeep | APK download core / APK 下载核心 | https://github.com/EFForg/apkeep (MIT) |
| Android platform-tools (adb) | Device install and debugging / 设备安装与调试 | https://developer.android.com/tools/releases/platform-tools (Android SDK terms) |
| ApkStart | Windows Android runtime / Windows 安卓运行环境 | https://github.com/RoutineMiku/apkstart (upstream license) |
| Qt libraries in ApkStart | Runtime UI and dependencies / 运行时界面与依赖 | https://www.qt.io/ (upstream terms) |
| Android system images in ApkStart | Emulator system image / 模拟器系统镜像 | Google / Android upstream terms |
| Tencent MyApp installer | Optional installer bundle / 可选安装器 | https://sj.qq.com/ (Tencent terms; not open source) |
| Emulator installers | Optional third-party emulators / 可选第三方模拟器 | MuMu, LDPlayer, BlueStacks, Nox (their own terms) |

## Notes / 说明

- `runtimes\ApkStart` and `installers\` contain third-party binaries. They are included in the portable release for convenience only.
- The MIT License applies only to the original APK Predator code in this repository, not to third-party binaries, trademarks, or content.
- APK Predator is an independent project and is not affiliated with or endorsed by Tencent, Google, Android, EFF, ApkStart, or any emulator vendor.
- 第三方 APK 的版权与安全性由对应权利方和下载来源负责；本项目不提供 APK 本身的授权。
