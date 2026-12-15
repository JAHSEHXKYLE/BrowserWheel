<div align="center">

<img src="./docs/logo.png" alt="BrowserWheel Logo" width="88" />

# BrowserWheel

**轻量级 Windows 全局默认浏览器环形快捷切换工具**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?style=flat-square&logo=windows)](https://github.com/JAHSEHXKYLE/BrowserWheel)
[![Framework](https://img.shields.io/badge/.NET%20Framework-4.8%20(Built--in)-512BD4?style=flat-square)](https://github.com/JAHSEHXKYLE/BrowserWheel)
[![License](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)
[![Size](https://img.shields.io/badge/Binary-~260%20KB%20Single%20EXE-38BDF8?style=flat-square)](https://github.com/JAHSEHXKYLE/BrowserWheel/releases)

**简体中文** · [English](./README.en.md)

<br />

<img src="./docs/preview.png" alt="BrowserWheel 环形菜单预览" width="380" />

</div>

---

## 目录

- [核心特性](#核心特性)
- [快速开始](#快速开始)
- [操作方式](#操作方式)
- [同时支持 HTTP 与 HTTPS 链接](#同时支持-http-与-https-链接)
- [系统托盘功能](#系统托盘功能)
- [从源码编译与运行测试](#从源码编译与运行测试)
- [项目结构与工作原理](#项目结构与工作原理)
- [卸载与恢复](#卸载与恢复)
- [开源协议](#开源协议)

---

## 核心特性

1. **跨中/英文输入法的双引擎全局快捷键（支持自定义主/备用热键）**
   - 采用**异步派发** Win32 底层键盘钩子 (`WH_KEYBOARD_LL`) 直接捕获物理扫描码（默认 `Alt + \``，`ScanCode 0x29` / `VK_OEM_3`），回调 `< 0.1 ms` 返回，杜绝 Windows `LowLevelHooksTimeout` 静默卸载钩子的问题。
   - 内置 **`RegisterHotKey` (`WM_HOTKEY`) 高权限窗口兜底**与**休眠唤醒 / 锁屏解锁自动重挂**机制，即使当前焦点位于管理员权限窗口也能稳定呼出并自动自愈钩子。
   - 支持在托盘打开 **「快捷键与按键诊断设置」** 自定义录制主快捷键、启用备用桌面全局快捷键（内置 `Alt + Q`、`Ctrl + Alt + W`、`Alt + Shift + \`` 预设）及查看实时键盘扫描码诊断。

2. **100 Hz 丝滑浅灰毛玻璃圆角环形菜单、双击直开与零抖动放大**
   - 基于 Win32 Per-Pixel Alpha 分层窗口 (`UpdateLayeredWindow`) 与 `PerMonitorV2` 多屏高分屏 DPI 适配，呼出时不抢夺当前应用焦点。
   - **独立圆角扇区 + 真背景毛玻璃**：每个浏览器选择块均采用 G1 相切连续的四圆角扇区与等宽透明间隙，呼出瞬间抓取菜单下方实时屏幕画面进行多遍高斯近似模糊，叠加浅灰色亚克力光泽与玻璃高光描边。
   - **长按划选 / 轻按固定 / 双击打开浏览器**：支持长按松开切换、短按一次进入固定点选模式，以及**双击任意浏览器扇区直接切换默认并启动打开该浏览器**。
   - **亚像素三线性零摇晃缩放**：采用自研 Mipmap 缓存 + 三线性亚像素光栅缩放 + `Stopwatch` 帧间隔阻尼插值（彻底消除 Windows GDI+ 缩放时的水平像素量化抖动，质心偏移 `< 0.01 px`），鼠标移入任意扇区角度时图标以几何中心平滑放大至 **1.48×**。

3. **全面自动识别 Windows 已安装浏览器**
   - 综合扫描 `HKCU`、`HKLM`（64 位与 32 位 `WOW6432Node`）的 `StartMenuInternet`、`RegisteredApplications` 及常见安装路径，支持 Chrome、Edge、Firefox、Brave、Opera、Opera GX、Vivaldi、Arc、Zen、Floorp、LibreWolf、Waterfox、Tor、360 浏览器、QQ 浏览器、夸克浏览器、Yandex 等。
   - 通过 `PrivateExtractIcons` 提取 **128×128** 高清原生图标。
   - 默认隐藏 Windows 11 下已废弃的 Internet Explorer（可在托盘随时切换显示），并支持手动添加便携版 / 自定义 `.exe` 浏览器。

4. **兼容 Windows 10 / Windows 11（含 24H2–26H2 `UCPD.sys` 保护）**
   - **零管理员权限**、不修改任何系统内核驱动。
   - 以标准当前用户 (`HKCU`) 浏览器路由处理器合法注册 `http`、`https`、`.htm`、`.html` 等协议。首次仅需在 Windows「默认应用」页点一次**「设为默认值」**，之后每次通过 `Alt + \`` 切换均在 **1 毫秒内**无感生效，微信、文档、终端、IDE 或任意第三方应用打开的 `http://` 与 `https://` 链接都会即时路由到所选浏览器。

5. **默认开机自启、桌面快捷方式 & 实时托盘反馈**
   - 默认写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 开机静默自启（移动程序路径后再次运行自动修正路径），可在托盘菜单一键开关。
   - 支持一键在 Windows 桌面创建 `BrowserWheel.lnk` 快捷方式图标；程序已在托盘运行时，**双击桌面图标会通过单实例 IPC 直接在鼠标处呼出环形菜单**。
   - 系统托盘图标动态切换为当前默认浏览器图标；切换或双击打开成功后屏幕底部弹出半透明确认浮窗，约 1 秒后自动淡出。

6. **极致轻量、全新多分辨率矢量 Logo、零外部依赖**
   - 纯 C# + Win32 API 开发，基于 Windows 10/11 系统预装的 `.NET Framework 4.8`，最终产物为单个约 `260 KB` 的绿色可执行文件（内嵌 ≥2× 超采样 16–256px 全新圆角轮盘指针 Logo），无需安装运行库。

---

## 快速开始

### 方式一：直接下载运行（推荐）

1. 前往 [Releases](https://github.com/JAHSEHXKYLE/BrowserWheel/releases) 页面下载最新版 `BrowserWheel.exe`，放置到你习惯长期保存工具软件的固定目录（例如 `D:\Tools\BrowserWheel\`）。
2. 双击运行 `BrowserWheel.exe`。
3. 首次运行将弹出引导窗口，点击 **「一键打开 Windows 默认应用设置」** → 在打开的系统设置页面顶部点击 **「设为默认值」**（仅需一次）。
4. 引导窗显示 `HTTP：✓ 已接管 | HTTPS：✓ 已接管` 后即可关闭窗口，程序常驻系统托盘运行。

### 方式二：从源码一键编译

Windows 10/11 无需安装 Visual Studio 或 .NET SDK，直接运行根目录脚本即可完成编译：

```powershell
git clone https://github.com/JAHSEHXKYLE/BrowserWheel.git
cd BrowserWheel
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物位于 `dist\BrowserWheel.exe`。

---

## 操作方式

| 操作 | 效果 |
| --- | --- |
| **按住 `Alt + \``**（或自定义快捷键） | 在鼠标指针周围呼出环形浏览器菜单（中/英文输入法均可） |
| **轻按一次快捷键后松开** | 进入固定点选模式，环形菜单保持显示以便点击选择 |
| **移动鼠标至某扇区角度** | 该圆角毛玻璃卡片高亮浮起，对应浏览器图标无摇晃居中放大至 `1.48×`，中心显示名称与操作提示 |
| **松开快捷键 / 左键单击某扇区** | 将该浏览器设为全局默认浏览器 |
| **左键双击某浏览器扇区** | 设为全局默认浏览器并**直接启动打开该浏览器窗口** |
| **双击桌面快捷方式图标** | 若程序已在后台运行，直接在鼠标位置呼出环形菜单 |
| **移回中心圆盘松开 / 按 `Esc` / 右键 / 点击空白处** | 取消本次操作，保持原默认浏览器不变 |

---

## 同时支持 HTTP 与 HTTPS 链接

Windows 11 默认应用对 `HTTP` 和 `HTTPS` 分别记录关联（`UserChoice` / `UserChoiceLatest`）。

- `BrowserWheel` 采用与 Chrome (`ChromeHTML`) / Edge (`MSEdgeHTM`) 一致的完整 `StartMenuInternet` + `Capabilities` + `ProgId\Application` 注册结构，在 Windows 默认应用页点击顶部 **「设为默认值」** 时会一次性绑定 `HTTP`、`HTTPS`、`.htm`、`.html`。
- 软件内的向导窗口与托盘菜单会**同时独立检测 `HTTP` 与 `HTTPS` 两个协议**的接管状态：
  - 只有当两者均指向 `BrowserWheel` 时才会显示完全接管；
  - 若此前仅手动绑定了其中一个协议（例如只绑定了 `HTTPS`），托盘菜单与引导窗会直接提醒补全未接管的 `HTTP` 协议，点击按钮即可直达设置页一键完成。

---

## 系统托盘功能

右键任务栏右下角托盘图标可进行以下操作：

- 查看当前默认浏览器与 `HTTP / HTTPS` 实时接管状态
- **立即呼出环形切换菜单**
- 直接点击列表中的任意浏览器进行切换
- **重新扫描已安装浏览器**（新安装浏览器后立即生效）
- **添加自定义/便携浏览器...**（手动选择任意 `.exe` 加入环形菜单）
- **快捷键与按键诊断设置...**（自定义录制主/备用全局快捷键、实时按键信号监测、测试呼出）
- **重置/修复全局快捷键钩子**
- **在桌面创建快捷方式 (`BrowserWheel.lnk`)**（勾选一键创建/移除）
- **开机自动启动**（默认勾选，随时开关）
- **切换后显示底部提示浮窗**（默认勾选，随时开关）
- **隐藏旧版 Internet Explorer**（默认勾选）
- **打开 Windows 默认应用设置**
- **卸载清理注册项并退出...**（同步清理开机自启、注册表关联与桌面快捷方式）

---

## 从源码编译与运行测试

```powershell
# 1. 编译正式单文件程序（生成 resources\app.ico 与 dist\BrowserWheel.exe）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. 编译并运行全部自动化单元测试（共 70 项）
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Src = Get-ChildItem .\src -Filter "*.cs" | ForEach-Object { $_.FullName }
& $Csc /nologo /target:exe /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /out:.\SelfTest.exe /main:BrowserWheel.SelfTestRunner @Src .\tests\SelfTest.cs
.\SelfTest.exe
```

测试涵盖：默认开机自启与热键配置持久化（含旧版配置兼容）、中文输入法 `VK_PROCESSKEY` 物理扫描码判定、底层钩子严格异步派发、Windows 桌面 `.lnk` 快捷方式创建与读写、2/3/4/6 浏览器扇区角度命中、四圆角环形路径几何校验、同/跨扇区单双击防抖与浏览器纯净启动模板、全新多分辨率矢量 Logo 渲染与 `.ico` 生成、21 帧图标放大亚像素质心零摇晃校验 (`< 0.05 px`)、Chrome/Edge/Firefox/Opera 的 `http://` 与 `https://` 命令行转发模板、`HTTP + HTTPS` 双向接管状态校验、本机已安装浏览器扫描与 128×128 图标提取，以及毛玻璃环形菜单渲染校验。

---

## 项目结构与工作原理

```text
BrowserWheel/
├── app.manifest                 # PerMonitorV2 高 DPI 感知与 asInvoker 权限声明
├── BrowserWheel.csproj          # .NET Framework 4.8 项目文件
├── build.ps1                    # 基于 Windows 内置 csc.exe 的零依赖一键编译脚本
├── docs/
│   ├── logo.png                 # 全新多分辨率矢量 Logo 预览图
│   └── preview.png              # 环形菜单视觉预览图
├── resources/app.ico            # 多分辨率 (16–256px) 圆角轮盘指针矢量应用图标
├── src/
│   ├── Program.cs               # 入口：超快无界面 URL 转发模式 vs 单实例常驻托盘与 IPC 呼出
│   ├── NativeMethods.cs         # Win32 P/Invoke 封装（键盘钩子、RegisterHotKey、IPC、分层窗口、DPI）
│   ├── Models.cs                # 浏览器信息、HotkeyBinding 与 JSON 配置持久化模型
│   ├── AppIconFactory.cs        # ≥2× 超采样矢量应用 Logo 与动态托盘角标生成器
│   ├── BrowserDetector.cs       # 多源已安装浏览器扫描与 128px 高清图标提取
│   ├── BrowserSwitcher.cs       # HKCU 浏览器注册、HTTP/HTTPS 接管检测、URL 转发与直接启动浏览器
│   ├── AutoStartManager.cs      # HKCU\...\Run 开机自启管理与路径自愈
│   ├── DesktopShortcutManager.cs# 基于 IShellLinkW 的 Windows 桌面快捷方式 (.lnk) 创建/同步/清理
│   ├── KeyboardHookManager.cs   # 异步 WH_KEYBOARD_LL + RegisterHotKey 兜底 + 单实例 IPC 窗口
│   ├── RadialMenuForm.cs        # 100Hz Per-Pixel Alpha 毛玻璃环形菜单、轻按固定与双击启动识别
│   ├── SwitchToastForm.cs       # 切换/启动完成后的无焦点透明底部提示浮窗
│   ├── SetupGuideForm.cs        # 首次引导与 HTTP/HTTPS 实时轮询检测弹窗
│   ├── HotkeySettingsForm.cs    # 自定义主/备用全局快捷键录制、实时按键诊断与桌面图标设置窗
│   └── TrayAppContext.cs        # 系统托盘主控制器、休眠/锁屏自恢复与右键菜单管理
└── tests/
    └── SelfTest.cs              # 70 项自动化单元测试与界面渲染快照校验
```

### 为什么采用「HKCU 浏览器路由接管」模式？

自 Windows 11 24H2 / 25H2 / 26H2 起，微软引入了内核级驱动 **`UCPD.sys`**（UserChoice Protection Driver）以及绑定硬件特征的 `UserChoiceLatest` 哈希保护机制，禁止第三方进程静默改写 `http`/`https` 的系统关联注册表。

`BrowserWheel` 严格遵循微软官方应用注册规范：
1. 在当前用户注册表 `HKCU` 注册为合法的 Windows 浏览器处理器（无需管理员权限、不破坏系统完整性）；
2. 当系统中任意应用打开 `http://`、`https://` 或 `.html` 时，Windows 启动 `BrowserWheel.exe --open "<url>"`；
3. 进程在进入任何 UI 初始化前即直接读取 `%LocalAppData%\BrowserWheel\config.json`，在 **< 20 ms** 内将完整 URL 与参数转发至你上次通过 `Alt + \`` 选定的目标浏览器并退出。

---

## 卸载与恢复

右键系统托盘图标，选择 **「卸载清理注册项并退出...」**，程序会自动：
1. 移除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\BrowserWheel` 开机自启项；
2. 清理 `HKCU` 下的浏览器注册表项与 ProgId 关联；
3. 打开 Windows「默认应用」设置页，方便你重新将 Chrome、Edge 等设为直接默认浏览器；
4. 随后直接删除 `BrowserWheel.exe` 文件即可，无任何残留。

---

## 开源协议

本项目基于 [MIT License](./LICENSE) 开源。
