# 隐私光圈 Privacy Aperture

一个纯本地 Windows 防窥工具：屏幕内容在 GPU 上实时模糊，只有鼠标附近的椭圆区域保持清晰；离席后可自动进入全遮蔽。

## 关于本 fork

本仓库 fork 自 [asherydbs/privacy-aperture](https://github.com/asherydbs/privacy-aperture)，主要修改：

- 1.0.4：DXGI 桌面复制失败时（如混合显卡笔记本上独显无法复制核显扫描的主屏，`DuplicateOutput` 返回 `DXGI_ERROR_UNSUPPORTED`）自动回退到 Windows.Graphics.Capture 经 DWM 合成层捕获，模糊管线不变。
- build.ps1 的 vcvars64 路径适配本机 Visual Studio 安装位置。

## 当前版本（1.0.4）

- 桌面捕获增加 Windows.Graphics.Capture 回退：混合显卡笔记本等 DXGI 桌面复制不可用（`DXGI_ERROR_UNSUPPORTED`）的环境会自动改用 WGC 经 DWM 合成层捕获主屏，渲染管线不变。

- 修复锁屏导致桌面捕获失效、重建失败后访问空对象的崩溃；保留最后一帧并每 0.5 秒重试，捕获恢复后继续实时渲染。

- 使用 DXGI Desktop Duplication 捕获桌面（不可用时回退 Windows.Graphics.Capture），使用 Direct3D 11 双通道着色器完成近似高斯模糊。
- 鼠标光圈按屏幕刷新节奏移动，不再使用旧版低帧率 GDI/CPU 捕获路径。
- 可调整清晰范围、模糊强度、背景暗度和离席等待时间；模糊强度范围为 0–30，0 表示只暗化、不模糊。
- 新配置默认模糊强度为 1、背景暗度为 0%；首次双击启动应用时会显示一次简短的新手引导。
- 离席等待以分钟显示，范围为 0.5–30 分钟，每次可精确调整 0.5 分钟。
- 日常鼠标光圈模式始终置顶、无焦点并点击穿透，不妨碍操作底层应用；手动和自动全遮蔽会拦截用于恢复的首次输入。
- Ctrl+Alt+P 开关保护；Ctrl+Alt+H 切换全遮蔽/鼠标光圈。手动全遮蔽与自动遮罩都使用当前模糊强度和背景暗度。
- 离席后无论原本是否开启保护，都会使用当前模糊强度和背景暗度进行全屏自动遮罩，包括鼠标附近。
- 手动全遮蔽或自动遮罩期间，单纯移动鼠标不会解除遮罩；点击任意鼠标键或按任意键后恢复。手动全遮蔽恢复鼠标光圈，自动遮罩恢复进入前的保护/未保护状态；用于唤醒的第一次鼠标点击和键盘按键（包括组合键）会被完整拦截，不会作用于底层应用。
- 所有设置只保存在当前用户的 `LocalAppData/PrivacyAperture/settings.xml`。
- 无网络请求、无账号、无遥测；正常运行不会保存屏幕截图。

当前 1.0.3 版只覆盖显卡枚举到的第一块显示器。多显示器完整支持仍需为每个输出创建独立复制与渲染目标。

## 运行

本机最新构建位于 `bin`。保持下面两个文件在同一个目录，双击 EXE：

- `bin/PrivacyAperture.exe`
- `bin/PrivacyAperture.Renderer.dll`

启动后程序常驻系统托盘，默认立即开启保护。

`bin` 和 `releases` 都是本地构建输出，不提交到源码仓库。从 GitHub 克隆后请先执行下面的构建命令。

## 构建与验证

本项目在 Windows x64 上构建。托盘程序使用 .NET Framework，GPU 渲染器需要 Visual Studio Build Tools 的 C++ 工具链与 Windows SDK。本机执行：

    powershell -ExecutionPolicy Bypass -File .\build.ps1 -RunTests

运行短时 GPU 性能诊断：

    .\bin\PrivacyAperture.exe --runtime-diagnostic .\artifacts\runtime-diagnostic.txt

验证普通遮罩点击穿透、自动遮罩唤醒的鼠标/键盘输入被拦截，以及键鼠唤醒：

    .\bin\PrivacyAperture.exe --interaction-diagnostic .\artifacts\interaction-diagnostic.txt

在合成桌面上生成 GPU 光圈和全遮蔽的视觉证据：

    .\bin\PrivacyAperture.exe --gpu-visual-test .\artifacts\gpu-visual-test

视觉测试只使用程序生成的假桌面；不会把真实桌面截图保存到项目中。

## 自定义全局快捷键

两组快捷键的键码集中定义在 `src/HotkeyWindow.cs` 顶部的 `ProtectionVirtualKey`（开关保护）和 `ShieldVirtualKey`（全屏遮蔽）。虚拟键码 0x41–0x5A 对应 A–Z。修改后重新构建，托盘菜单、设置窗口、新手引导的文案会自动同步。如果设置窗口提示"快捷键被其他程序占用"，说明该组合被其他软件（QQ、百度网盘、音乐播放器等）抢先注册，换一个键码重试即可。

## 必须知道的安全边界

这是一层给人眼看的视觉遮罩，不是访问控制或数据防泄漏系统。

- 适合：开放办公区、咖啡店、Agent 在本机运行时降低路人顺手看到内容的概率。
- 不适合：对抗管理员权限程序、恶意软件、远程控制、录屏、外部摄像头或有意操作电脑的人。
- 为避免实时捕获把遮罩自己再次捕获而形成递归画面，遮罩窗口使用 `WDA_EXCLUDEFROMCAPTURE`。其他捕获程序可能因此直接看到未模糊的底层桌面。
- 长时间离席、设备无人看管或内容敏感时，请使用 Win+L。锁屏才是正确的访问控制。

支持目标为 Windows 10 2004 及之后版本、Windows 11 x64。

## 项目结构

- `src`：WinForms 托盘、设置、快捷键和诊断代码。
- `native/GpuRenderer.cpp`：DXGI + Direct3D 11 GPU 渲染器。
- `assets`：应用图标原图和多尺寸 Windows ICO。
- `docs/plans`：产品设计、威胁模型和实现记录。
- `build.ps1`：本机构建脚本。
- `artifacts`：本地验证输出。
- `bin`：本地编译输出，不提交到源码仓库。
