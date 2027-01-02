# 窗口置顶按钮 · dsh-window-pin

为 DeepSeek Harness（DSH）桌面端标题栏添加一个原生图钉按钮：位于**最小化按钮左侧**，点击即可让 DSH 窗口始终置顶，再次点击取消。

> **Windows 10 / 11 x64** · 已在 **DSH 0.4.0-rc.2** 桌面端验证 · 当前版本 **v2.0.0**

![窗口置顶按钮状态预览](docs/assets/preview.png)

## 功能亮点

- **原生观感**：按钮嵌在标题栏右侧、最小化按钮左侧；鼠标移入 / 移出时底色以约 120ms / 100ms 平滑淡入淡出，节奏和配色模仿 Windows 11 原生最小化按钮，深色与浅色主题各自适配。
- **自定义提示框**：光标在按钮上停留约 0.75 秒后，在鼠标右下方显示与系统风格一致的提示框（深色为深灰底浅灰字，浅色为白底深字），替代原先即时弹出的白色系统提示。
- **矢量图钉**：采用 Lucide 开源 `pin` 图标矢量绘制，不依赖系统图标字体；未置顶时为细描边空心图钉，点击后变为蓝色实心图钉，再点取消。
- **主题自适应**：自动跟随 DSH 的深色 / 浅色外观。按钮使用透明分层窗口，背景直接透出 DSH 标题栏，切换外观时底色不再有轮询延迟。
- **窗口状态全跟随**：窗口化、最大化、还原、拖动、缩放、贴靠和最小化时，按钮都会自动跟随、隐藏或恢复，不会留在屏幕上。
- **小窗也能用**：支持 DSH 的窄窗口 / 小窗状态（最窄 520dip 也能正常附着显示）。
- **冷启动自动出现**：完全退出 DSH 后重新启动，按钮会自动附着，不需要先最大化或悬停来“唤醒”。
- **插件化管理**：随 DSH 启动，禁用插件即退出并取消置顶；helper 意外退出时自动重启（最多 10 次）。
- **本地运行**：运行时不发起网络请求、不写开机启动项，也不驻留系统托盘；只需要一个随插件附带的本地 helper 可执行文件。

## 安装

### 环境要求

| 检查项 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 / 11 x64 |
| 应用 | 带「插件」管理器的 DeepSeek Harness 桌面版（已在 `0.4.0-rc.2` 验证；更旧的版本尚未验证） |
| 运行时 | .NET Framework 4.x（Windows 10 / 11 自带） |
| 方式一 | 需要本机已安装 Git，并能访问 GitHub |
| 方式二 | 不需要 Git（ZIP 包或本地目录均可） |

> 仅 **Windows 桌面端** 生效。浏览器中打开的 DSH 界面、macOS 和 Linux 都不会出现这个按钮。

### 方式一：在 DSH 内从 GitHub 安装（推荐）

1. 打开 DeepSeek Harness 桌面端，点击左侧栏的「插件」。
2. 点击右上角「添加插件」→「安装第三方插件」。
3. 在输入框中粘贴本仓库地址：

   ```text
   https://github.com/zonergetic/dsh-window-pin.git
   ```

4. 点击「安装」，等待安装完成。首次安装需要联网访问 GitHub；如果无法连接，可按界面提示改用国内镜像，或使用方式二。
5. 在插件列表确认「窗口置顶按钮」已经启用；如果没有启用，手动打开开关。按钮会出现在窗口右上角最小化按钮左侧。

### 方式二：本地目录安装

如果 GitHub 直链安装受网络影响，可以先克隆仓库或下载 ZIP：

```powershell
git clone https://github.com/zonergetic/dsh-window-pin.git
```

然后在 DSH 中打开「插件」→「添加插件」→「安装第三方插件」，在输入框中填入插件文件夹的**完整路径**（包含 `package.json` 的那一层，例如 `D:\tools\dsh-window-pin`），点击「安装」并启用「窗口置顶按钮」。

> **注意**：必须保留 `helper/DshPin.exe`，它是按钮和置顶功能的实际实现。如果使用浏览器下载 ZIP，Windows 可能会给可执行文件加上“来自其他电脑”的阻止标记；如果安装后按钮没有出现，可右键 `helper/DshPin.exe` →「属性」→ 勾选「解除锁定」并重新启用插件，或改用 `git clone`（通常不会带该标记）。

### 更新与卸载

- **更新**：在「插件」页面先卸载旧版，再按上述步骤安装新版。
- **卸载**：在「插件」页面关闭或移除「窗口置顶按钮」即可；helper 会退出并取消置顶。

## 使用

| 状态 | 按钮外观 | 说明 |
| --- | --- | --- |
| 未置顶 | 空心矢量图钉（细描边） | 按钮背景透明地透出标题栏，图钉颜色随深色 / 浅色主题自动取色 |
| 鼠标悬停 | 底色约 120ms 淡入，移出约 100ms 淡出 | 停留约 0.75 秒后在鼠标右下方显示提示「置顶窗口（始终在最前）」 |
| 已置顶 | 蓝色实心图钉 | 窗口始终显示在其他窗口之前；悬停提示变为「取消置顶」 |
| 鼠标按下 | 在悬停底色上再加一层蒙层（更深） | 松开后切换置顶状态，并结束本次悬停提示 |

使用提示：

- 按钮只负责切换置顶，不改变原生最小化 / 最大化 / 关闭按钮的位置和行为。
- 按钮会跟随窗口在最大化、还原、移动、缩放之间自动调整位置；最小化时随窗口隐藏，恢复后自动重新出现。
- 窗口贴靠或缩到较窄时按钮仍会保留；冷启动后也会自动附着。
- 置顶状态不会被持久化：DSH 重启或插件重新启用后恢复为未置顶，需要再次点击按钮。
- 按钮是独立的原生窗口，在桌面上的外观与点击体验都和普通系统按钮一致。

## 常见问题

### 安装后没有看到按钮

1. 确认运行的是 **DeepSeek Harness 桌面端**，而不是浏览器里打开的 DSH 页面。
2. 在 DSH 左侧「插件」页面确认「窗口置顶按钮」已经安装并启用；开关一次或重启 DSH 后再看。
3. 确认使用的是 `v2.0.0` 或更新版本（旧版在冷启动、小窗、切换主题和窗口层级上存在问题）。
4. 如果用 ZIP 方式安装，按上文检查 `helper/DshPin.exe` 是否被 Windows 阻止，并尝试「解除锁定」。
5. 查看诊断日志 `%TEMP%\dshpin_trace.log` 的最后几行，确认是否有 `target attached`、`ShowBarNow`、`first render ok` 等记录。

### 显示“未知发布者”或被杀毒软件拦截

`helper/DshPin.exe` 是一个未签名的本地原生 helper，Windows SmartScreen 或部分安全软件可能给出“未知发布者”提示。源码 `helper/DshPin.cs` 随仓库提供，可以自行审计；也可以用 `helper/build.ps1` 在自己的电脑上从源码重新编译。请不要在没有确认来源的情况下关闭安全防护。

### 为什么用 GitHub 地址安装时提示 Git 相关错误

DSH 的第三方插件安装器通过 Git 拉取 GitHub 仓库。请确认本机已经安装 Git 并能访问 GitHub；若仍然失败，改用方式二（下载 ZIP 后填本地目录路径），本地目录方式不需要 Git。

### 为什么置顶后关闭插件或重启 DSH，窗口就不置顶了

这是插件的预期行为：置顶由插件启动的 helper 施加，插件被禁用、DSH 退出或 helper 退出时会主动取消置顶，避免关闭插件后窗口还“粘”在最前面。重新启用插件并点击图钉即可再次置顶。

### 为什么切换外观时按钮底色还会有一点点差异

按钮背景是透明分层窗口，直接合成出 DSH 自己的标题栏；只有图钉字形和悬停 / 按下蒙层由 helper 按主题着色。DSH 切换外观时，原生标题栏按钮和网页标题栏本身也有很短的重绘先后，按钮的底色会跟随网页标题栏实时变化，图钉颜色在前台约 16ms 内跟上。如果看到明显错色或旧底色，请确认使用的是 `v1.1.0` 以上版本。

### 日志保存在哪里，会上传吗

诊断日志只写入本机 `%TEMP%\dshpin_trace.log`，记录附着、显示、主题变化、分层重绘失败 / 恢复等小事件，不记录屏幕内容，也不会上传。插件默认开启诊断日志；在启动 DSH 前设置环境变量 `DSHPIN_TRACE=0` 可以关闭。

## 工作原理

DeepSeek Harness 的桌面端没有向插件暴露“设置窗口置顶”的 Electron API，因此本插件采用原生 Win32 方案：

```mermaid
flowchart LR
    A["DSH 桌面端主进程"] --> B["Host 插件 index.js"]
    B -->|"spawn + stdin 管道"| C["helper/DshPin.exe"]
    C -->|"按主进程 PID / 标题枚举窗口"| D["DSH 主窗口"]
    C -->|"WS_EX_LAYERED 透明 owned window"| E["标题栏图钉按钮"]
    C -->|"SetWindowPos"| F["HWND_TOPMOST / HWND_NOTOPMOST"]
```

- 插件本身是一个仅 Host 侧的 DSH bundle（`index.js`），在 Windows 桌面宿主中启动并托管 `helper/DshPin.exe`；浏览器 / 非 Windows 宿主会直接跳过。
- `DshPin.exe` 是一个 Win32 原生小工具（.NET Framework 4.x + WinForms）：用 `SetWindowPos(HWND_TOPMOST / HWND_NOTOPMOST)` 切换目标窗口的置顶层级，并创建一个不抢焦点的 owned window 作为图钉按钮。
- 按钮是一个逐像素分层窗口（`WS_EX_LAYERED` + `UpdateLayeredWindow`）：背景像素完全透明（以 alpha=1 参与命中测试），直接透出 DSH 自己的标题栏；只需要为矢量图钉和悬停 / 按下蒙层着色。图钉由 Lucide `pin` 路径以抗锯齿方式绘制，不依赖系统图标字体。
- 悬停底色用 `hoverProgress` 缓出渐变（ease-out）：移入 120ms 从 0 缓出到 1，移出 100ms 从当前值缓出回落到 0；深色主题叠加 13% 白色（按下 20%），浅色主题叠加 6% 黑色（按下 12%）。动画由 16ms 定时器驱动，结束后恢复低频节能节拍。
- 悬停提示框是一个独立的无边框置顶 `WS_EX_TRANSPARENT` 小窗口（不抢焦点、鼠标穿透）：悬停满 750ms 后才显示在光标右下方（超出屏幕时自动翻到另一侧），移出、按下、切换置顶或隐藏按钮时立即消失。
- 使用 WinEvent 钩子 + 定时器（前台 16ms / 后台 48ms）跟随窗口移动、缩放、最大化和最小化；通过 DWM 扩展边框与 `GetDpiForWindow` 适配不同 DPI 和窗口圆角。
- 前景时以 16ms 节拍采样标题栏颜色，并通过“原生最小化按钮 / 网页标题栏”的深浅一致性校验跳过切换过渡帧；后台降到 250ms 节拍，减少空闲唤醒。
- 分层窗口每 500ms 心跳重绘一次；`UpdateLayeredWindow` 失败会保留脏标记并在下一拍重试。DSH 回到前台、按钮被系统重新显示时，会立即取色并重绘。
- 取消置顶使用 `SetWindowPos(HWND_NOTOPMOST)`；非置顶状态下不再周期性调用 `SetWindowPos` 重排 z 序，避免干扰浏览器等其它程序切换到前台时 Windows 的正常窗口层级。
- 查找 DSH 主窗口时会枚举可见、未被 cloaked、没有 owner 的窗口，并限制最小尺寸为 300×200；指定 Electron 主进程 PID 后，即使窗口刚创建、标题尚未设置成「… — DeepSeek Harness」也能直接附着（标题匹配的窗口仍然优先）。未附着时约每 0.3 秒重试一次。
- 单实例互斥量按目标 Electron 主进程 PID 隔离，旧 DSH 进程残留的 helper 不会阻塞新启动的 DSH。
- 插件卸载、宿主退出时通过 stdin 管道通知 helper 取消置顶并退出；若超时未退出会强制结束。helper 意外退出会自动重启，重启次数上限为 10 次。

## 目录结构

```text
dsh-window-pin/
├─ index.js                 # Host 插件入口：校验桌面宿主、启动并托管 helper
├─ cordis.patch.yml         # DSH bundle 挂载声明
├─ package.json             # 插件元数据、导出与打包文件列表
├─ icon.svg                 # 插件图标
├─ THIRD_PARTY_NOTICES.md   # Lucide（ISC）与 Feather（MIT）图标许可声明
├─ locale/
│  ├─ zh.json               # 中文名称与描述
│  └─ en.json               # 英文名称与描述
├─ helper/
│  ├─ DshPin.cs             # 按钮窗口 / 置顶 / 主题采样实现（C#）
│  ├─ DshPin.exe            # 预编译的 x64 helper（由 build.ps1 生成）
│  ├─ app.manifest          # PerMonitorV2 DPI 感知与 Windows 兼容性声明
│  └─ build.ps1             # 使用 .NET Framework csc.exe 重新编译 helper
├─ docs/
│  └─ assets/
│     └─ preview.png        # README 状态预览图（真实运行截图）
└─ README.md
```

## 开发与构建

### 重新编译 helper

需要 Windows x64 与 .NET Framework 4.x（系统自带 `csc.exe`）：

```powershell
cd D:\tools\dsh-window-pin
powershell -ExecutionPolicy Bypass -File .\helper\build.ps1
```

脚本会调用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，把 `helper/DshPin.cs` 编译为 `helper/DshPin.exe`（x64、WinExe、嵌入 `app.manifest`）。编译前如果插件正在运行，`DshPin.exe` 可能被 helper 进程占用而无法覆盖：请先在 DSH 插件页禁用「窗口置顶按钮」，或退出 DSH / 结束旧的 `DshPin.exe`，编译完成后再启用插件。

### 本地调试

- 语法与 JSON 校验：

  ```powershell
  node --check index.js
  node -e "for (const f of ['package.json','locale/zh.json','locale/en.json']) JSON.parse(require('fs').readFileSync(f,'utf8')); console.log('json ok')"
  ```

- 修改代码后，在 DSH「插件」页面禁用再启用「窗口置顶按钮」，或卸载后重新从本地目录安装，即可加载最新文件和 helper。
- helper 默认以 `DSHPIN_TRACE=1` 启动，诊断日志位于 `%TEMP%\dshpin_trace.log`；设置环境变量 `DSHPIN_TRACE=0` 可关闭。
- `helper/DshPin.exe` 也可以独立运行用于调试：`helper\DshPin.exe --pid <DSH 主进程 PID> --watch-stdin`（关闭 stdin 后 helper 会退出）。正常使用时由插件自动启动，不需要手动运行。

### 发布新版本

1. 更新代码、`package.json` 的 `version` 与 README 更新日志。
2. 如有需要，重新运行 `helper/build.ps1` 生成新的 `helper/DshPin.exe`。
3. 本地安装并完成回归：窗口化 / 最大化 / 还原、深色 / 浅色切换、置顶切换、禁用 / 启用插件。
4. 提交并推送到仓库；其他用户按「更新与卸载」重新安装新版。

## 兼容性与限制

- 仅支持 **Windows 桌面端**（深色 / 浅色主题均可用）；浏览器中的 DSH 界面不会出现此按钮。
- helper 编译为 **Amd64**，仅支持 64 位 Windows；需要 .NET Framework 4.x。
- 采用独立原生窗口覆盖在标题栏上，不是网页 DOM 元素；因此它不会出现在 DSH 的网页截图 / 浏览器界面里，而是像原生标题栏按钮一样出现在桌面窗口中。
- 已在 Windows 11、DSH `0.4.0-rc.2`、150% 缩放下验证：窗口化 / 最大化 / 还原、窄窗口（520dip）、深色 / 浅色切换、置顶切换、冷启动附着（helper 先于窗口显示启动的场景）。其他 DSH 版本、其他缩放比例和其他 Windows 版本尚未逐一验证；如果 DSH 后续更改宿主接口，可能需要更新插件。
- 插件只作用于当前 DSH 实例的主窗口；置顶状态不跨重启持久化。
- `helper/DshPin.exe` 是未签名的本地原生 helper，SmartScreen 或部分安全软件可能提示“未知发布者”；源码随仓库提供，可自行审计或重新编译。

## 更新日志

### v2.0.0

1. **矢量图钉图标**：改用 Lucide 开源 `pin` 矢量路径绘制，不再依赖 Windows 自带的 Segoe 图标字体；未置顶为细描边空心图钉，置顶后为蓝色实心图钉（浅色 `#0067C0` / 深色 `#4CC2FF`），在不同系统版本上外观一致。
2. **悬停 / 按下动画**：鼠标移入、移出按钮时底色平滑淡入淡出（约 120ms / 100ms），节奏和灰白渐变感模仿 Windows 原生最小化按钮；深色、浅色主题分别使用对应的蒙层颜色。
3. **延迟自定义提示框**：替换原先即时弹出的白色系统提示框；悬停约 0.75 秒后在鼠标右下方显示，深色主题为深灰底浅灰字，浅色主题为白底深字，并自动避开屏幕边缘。
4. **修复未置顶时窗口层级异常**：移除了非置顶状态下周期性对按钮调用 `SetWindowPos` 的重排逻辑，修复未开启置顶时 DSH 窗口仍可能压在其他前台窗口（如 Chrome）之上的问题。

### v1.1.1

1. 修复完全退出 DSH 后冷启动、小窗默认状态下按钮不出现，直到最大化、悬停或输入一段时间才出现的问题：分层窗口加入 500ms 心跳重绘与 `UpdateLayeredWindow` 失败自动重试；DSH 取得前台或被系统重新显示按钮时立即重排、取色、重绘；目标窗口标题尚未就绪时仍按主进程 PID 附着；helper 互斥量按目标 PID 隔离，避免旧实例造成延迟。
2. 增加启动诊断：插件默认以 `DSHPIN_TRACE=1` 启动 helper，附着、显示、主题变化、重绘失败 / 恢复等事件会写入 `%TEMP%\dshpin_trace.log`；设置 `DSHPIN_TRACE=0` 可关闭。

### v1.1.0

1. **小窗启动不显示**：移除了 600×400 的窗口尺寸过滤，改为 300×200；缩短目标窗口重扫间隔，小窗启动或缩到最窄时也能自动出现。
2. **切换外观时底色不同步**：按钮改为透明分层窗口，背景直接透出标题栏，不再自己采样后填色；图标 / 悬停颜色以前台 16ms 节拍跟随，并加入网页标题栏与原生标题栏的一致性校验，避免过渡帧出现错误底色或图标色。
3. **其他改进**：后台时降低采样与定时器频率（48ms 定时器 / 250ms 采样），减少空闲唤醒；增加可选诊断日志。

### v1.0.0

- 首个可用版本：在最小化按钮左侧绘制原生图钉按钮，支持点击切换置顶、深浅色主题、窗口化 / 最大化跟随，以及插件禁用时退出并取消置顶。

## 反馈与贡献

- 问题与建议：请在本仓库的 [Issues](https://github.com/zonergetic/dsh-window-pin/issues) 中反馈；提交问题时请附上 Windows 版本、DSH 版本、现象描述，以及 `%TEMP%\dshpin_trace.log` 中相关片段（请先检查并删除任何不想公开的本地路径信息）。
- 欢迎提交 Pull Request。改动 helper 时请同时说明测试环境与回归结果。

## 许可证

本项目采用 [MIT License](LICENSE) 开源，Copyright © 2026 Zonergetic。

你可以在遵守 MIT 许可证的前提下自由使用、修改、分发本项目，包括用于商业用途；分发时请保留版权声明和许可证文本。

图钉图标基于 Lucide（ISC License）及 Feather（MIT License）项目，详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
