// DshPin v2.0.1 - DeepSeek Harness 桌面窗口右上角「置顶」按钮（只做置顶，不动原生最小化/最大化/关闭）
// 说明：DeepSeek Harness 桌面窗口没有控制置顶的公开 API，本程序是运行在本机的 Win32 小工具：
//       在 DeepSeek Harness 窗口原生三个标题栏按钮的左侧嵌一个同色同风格的「置顶」按钮，
//       点击用 SetWindowPos(HWND_TOPMOST) 切换窗口置顶。
// v1.1：
//   - 修复小窗/窄窗口启动时按钮不出现：去掉过高的 600x400 尺寸门槛，缩短目标窗口重扫间隔；
//   - 修复切换外观时按钮底色不同步：按钮改为逐像素分层窗口（WS_EX_LAYERED + UpdateLayeredWindow），
//     背景完全透明，实时透出 DSH 自己的标题栏；切换主题时底色由系统合成即时变化，无需等待取色/重绘；
//   - 图标与悬停着色改为最小范围取色（原生最小化按钮 + 标题栏小色块），前台 16ms 刷新并同步重绘。
// v1.1.1：
//   - 修复完全退出 DSH 后冷启动时按钮偶发不出现、直到最大化/悬停/过一会儿才出现：
//     分层窗口每 500ms 心跳重绘并在 UpdateLayeredWindow 失败后自动重试；DSH 回到前台、按钮被系统
//     重新显示时立即重排到属主正上方并重绘；窗口刚启动尚未设置标题时也按 Electron 主进程 PID 附着；
//     单实例互斥量按目标 PID 隔离，避免旧实例延迟新实例。
// v2.0.0：
//   - 图钉改为 Lucide `pin` 矢量图标（ISC 许可，见 THIRD_PARTY_NOTICES.md），不再依赖 Fluent/MDL2 字体；
//   - 悬停/离开改为 120ms/100ms 的缓出渐变动画，深色与浅色主题分别使用对应蒙层；
//   - 移除 WinForms 即时白色 ToolTip，改为自定义分层提示框：悬停约 750ms 后出现在鼠标右下方，
//     深色主题为深灰底+浅灰字，浅色主题为白底+深色字，点击后直到鼠标离开不再弹出；
//   - 非置顶时不再周期性对按钮调用 SetWindowPos 重排，避免无谓地把按钮/属主拉回 Chrome 之上；
// v2.0.1：
//   - 修正图钉路径的 GDI+ 矩阵顺序（先缩放再平移），并按标题栏垂直中心定位，图标不再偏离按钮中心；
//   - 置顶切换沿用 SetWindowPos 的显式置顶/取消接口，并在取消时清理按钮自身状态。
// 设计要点：
//   - 仅由 DSH 插件宿主启动/托管，不常驻托盘、不写开机自启注册表；
//   - 目标窗口按 --pid（Electron 主进程 PID）定位，并以窗口标题 "DeepSeek Harness" 识别主窗口；
//   - 标题栏高 40dip（DSH 的 titleBarOverlay 高度），按钮 46dip 宽，贴在最小化按钮左侧；
//   - --watch-stdin 时，宿主关闭管道（插件卸载 / 宿主退出）即主动取消置顶并退出；
//   - 接入主机时读取窗口当前 WS_EX_TOPMOST 状态，避免插件重载后按钮与真实置顶状态不一致。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DshPin
{
    /// <summary>诊断日志：仅当环境变量 DSHPIN_TRACE=1 时写入 %TEMP%\dshpin_trace.log（插件默认开启，可在启动 DSH 前设置 DSHPIN_TRACE=0 关闭）。</summary>
    internal static class Diag
    {
        private static readonly bool enabled = Environment.GetEnvironmentVariable("DSHPIN_TRACE") == "1";
        private static readonly object gate = new object();
        private static readonly string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dshpin_trace.log");

        public static void Log(string msg)
        {
            if (!enabled) return;
            lock (gate)
            {
                try { System.IO.File.AppendAllText(file, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\r\n"); }
                catch { }
            }
        }
    }

    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        // ---- v1.1：逐像素分层窗口（背景透明，可点击区域全程可命中）----
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        public const byte AC_SRC_OVER = 0;
        public const byte AC_SRC_ALPHA = 1;
        public const int ULW_ALPHA = 2;

        // ---- 实时跟随：目标窗口位置/尺寸变化时立刻回调（拖动、缩放、最大化动画均触发）----
        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        public static extern int DwmGetWindowAttributeRect(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
        public static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        // 单调递增的 64 位毫秒时钟：不要用 Environment.TickCount（32 位，开机满 24.8 天会变成负数，
        // 导致「now - lastSample >= 40」「now < suppressUntil」等判断全部失效 —— 见 v3.2 修复）
        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        public static long NowTick() { return (long)GetTickCount64(); }

        // ---- 快速屏幕抓取：一次 BitBlt 把标题栏右段抓进常驻内存 DIB（约 6ms，与区域大小基本无关）----
        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        public const uint SRCCOPY = 0x00CC0020;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_HIDE = 0;
        public const int SW_RESTORE = 9;

        public const int WM_SHOWWINDOW = 0x0018;
        public const uint WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;

        public const int GWLP_HWNDPARENT = -8;
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOPMOST = 0x00000008L;
        public const long WS_EX_LAYERED = 0x00080000L;
        public const uint GW_OWNER = 4;
        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_CLOAKED = 14;

        public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }

    /// <summary>贴在 DeepSeek Harness 窗口右上角、原生最小化按钮左侧的单个「置顶」按钮。</summary>
    internal sealed class PinBar : Form
    {
        // ---- 尺寸（逻辑像素，96dpi 基准；DSH 的 titleBarOverlay 高 40dip、原生标题栏按钮宽 46dip）----
        private const double BtnWidthDip = 46.0;
        private const double BarHeightDip = 40.0;

        // ---- 颜色（深色主题默认值；浅色/深色实际值由标题栏屏幕取色动态得到）----
        private static readonly Color BgColor = Color.FromArgb(0x21, 0x21, 0x21);
        private static readonly Color BorderColor = Color.FromArgb(0x37, 0x37, 0x37);
        private static readonly Color IconColor = Color.FromArgb(0xFF, 0xFF, 0xFF);
        private static readonly Color HoverBg = Color.FromArgb(0x2E, 0x2E, 0x2E);
        private static readonly Color PressedBg = Color.FromArgb(0x3A, 0x3A, 0x3A);
        private static readonly Color PinActiveColor = Color.FromArgb(0x4C, 0xC2, 0xFF);
        private static readonly Color PinActiveLightColor = Color.FromArgb(0x00, 0x67, 0xC0);

        // ---- 图标：Lucide pin（24x24 viewBox，线性描边）----
        private const double IconSizeDip = 18.0;
        // ---- 悬停动画与提示框时序----
        private const int HoverFadeInMs = 120;
        private const int HoverFadeOutMs = 100;
        private const int TooltipDelayMs = 750;

        // 最小化/恢复/最大化/还原 过渡动画期间隐藏按钮的时长（实测动画约 60~120ms）
        private const int TransitionSuppressMs = 190;
        // 心跳重绘间隔：即使没有收到任何事件，也定期把分层内容重新提交一次，自愈冷启动时的空白分层窗口/被遮挡
        private const int RenderHeartbeatMs = 500;

        private readonly PinTooltip tooltip = new PinTooltip();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly Native.WinEventDelegate winEventProc;
        private readonly Native.WinEventDelegate sysEventProc;

        private IntPtr winEventHook = IntPtr.Zero;  // 目标进程的位置变化事件
        private IntPtr sysEventHook = IntPtr.Zero;  // 系统最小化事件（用于瞬间隐藏）
        private uint hookPid = 0;

        private readonly uint preferredPid;   // Electron 主进程 PID；0 表示按进程名查找
        private IntPtr target = IntPtr.Zero;
        private uint targetPid = 0;
        private uint foundPid = 0;
        private IntPtr attachedOwner = IntPtr.Zero;
        private IntPtr trackedHandle = IntPtr.Zero;

        private bool pinned = false;
        private bool barShown = false;
        private int hoverIndex = -1;
        private int pressedIndex = -1;
        private double hoverProgress = 0.0;
        private double hoverAnimFrom = 0.0;
        private double hoverAnimTo = 0.0;
        private long hoverAnimStart = 0;
        private int hoverAnimDuration = 1;
        private bool hoverAnimating = false;
        private long hoverEnterTick = 0;
        private bool tooltipSuppressedUntilLeave = false;
        private bool tooltipVisible = false;

        private double scale = 1.5;
        private int btnW = 69;
        private int btnH = 56;
        private int borderPx = 2;
        private Rectangle lastRect = Rectangle.Empty;
        private bool justShown = false;
        private int waitTicks = 0;

        private bool lastIconic = false;
        private bool lastZoom = false;
        private long suppressUntil = 0;      // 用 64 位毫秒时钟（Native.NowTick）
        private int topInset = 0;            // 窗口化（圆角/边框）时置顶块需要下移的像素数（0 或 1~3）

        // 当前外观（由标题栏取色得出）
        private bool themeSampled = false;
        private bool renderDirty = true;      // 需要把当前图标/悬停状态同步到分层窗口
        private bool ulwFailLogged = false;
        private bool firstRenderLogged = false;
        private long lastRenderTick = 0;      // 上一次成功提交分层窗口内容的时间
        private long lastRenderErrorLogTick = 0;
        private bool wasForeground = false;
        private bool lightTheme = false;
        private Color themeBg = BgColor;
        private Color themeBorder = BorderColor;
        private Color themeIcon = IconColor;
        private Color themeHover = HoverBg;
        private Color themePressed = PressedBg;
        private Color themeAccent = PinActiveColor;
        private long lastThemeSampleTick = 0; // 用 64 位毫秒时钟（Native.NowTick）

        // 生命周期：owner（DeepSeek Harness窗口）被销毁时本窗口会被系统连带销毁，此时退役并交给 PinHostContext 的守护定时器重建
        private bool shuttingDown = false;
        public bool Retired { get; private set; }

        // 屏幕抓取缓冲（常驻复用，避免每次采样都新建 GDI+ 位图对象）
        private IntPtr capScreenDc = IntPtr.Zero;
        private IntPtr capMemDc = IntPtr.Zero;
        private IntPtr capDib = IntPtr.Zero;
        private IntPtr capOldObj = IntPtr.Zero;
        private IntPtr capBits = IntPtr.Zero;
        private int capW = 0;
        private int capH = 0;
        private byte[] capBuf = null;

        public event Action PinStateChanged;

        public PinBar(uint targetProcessId)
        {
            preferredPid = targetProcessId;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "DshPin";
            Location = new Point(-6000, -6000);
            Size = new Size(btnW, btnH);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            winEventProc = new Native.WinEventDelegate(OnWinEvent);
            sysEventProc = new Native.WinEventDelegate(OnSystemEvent);

            borderPx = Math.Max(1, (int)Math.Round(1.33 * scale));

            IntPtr unused = Handle; // 立即创建窗口句柄（不显示）

            // 全局监听最小化开始/结束：一进入最小化动画就隐藏按钮；最小化结束（恢复）时立刻同步状态
            sysEventHook = Native.SetWinEventHook(
                Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero, sysEventProc, 0, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);

            timer.Interval = 16;
            timer.Tick += delegate { UpdateState(); };
            timer.Start();

            UpdateState();
        }

        public bool Pinned
        {
            get { return pinned; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE：点击不抢焦点
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW：不出现在任务栏 / Alt+Tab
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED：逐像素透明，背景实时透出 DSH 标题栏
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)Native.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(Native.MA_NOACTIVATE);
                return;
            }
            if (m.Msg == 0x0014) // WM_ERASEBKGND：分层窗口内容完全由 UpdateLayeredWindow 负责
            {
                m.Result = new IntPtr(1);
                return;
            }
            // v3.3：任何人（例如 Windows 在还原属主窗口时自动恢复其 owned window 的显示）把我们重新显示出来时，
            // 若DeepSeek Harness此刻正处于最小化 / 隐藏状态，立即再隐藏——防止“点了最小化，置顶块还留在屏幕上”。
            if (m.Msg == Native.WM_SHOWWINDOW && m.WParam != IntPtr.Zero && target != IntPtr.Zero)
            {
                try
                {
                    if (Native.IsIconic(target) || !Native.IsWindowVisible(target))
                    {
                        Native.ShowWindow(Handle, Native.SW_HIDE);
                        barShown = false;
                        hoverIndex = -1;
                        pressedIndex = -1;
                        hoverProgress = 0;
                        hoverAnimating = false;
                        hoverEnterTick = 0;
                        tooltipSuppressedUntilLeave = false;
                        HideTooltip();
                        wasForeground = false;
                        lastRenderTick = 0;
                        renderDirty = true;
                    }
                    else
                    {
                        // 启动 / 属主还原时系统会重新显示 owned window：下一拍按当前尺寸与主题重绘，
                        // 避免窗口已经可见但分层内容仍是空白（v1.1.1 冷启动修复）。
                        justShown = true;
                        renderDirty = true;
                        lastRenderTick = 0;
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------------- 对外操作

        public void TogglePin()
        {
            SetPinned(!pinned);
        }

        public void SetPinned(bool value)
        {
            if (pinned == value) return;
            if (value && (target == IntPtr.Zero || !Native.IsWindow(target))) return;
            pinned = value;
            Diag.Log("SetPinned -> " + value);
            ApplyTopmost();
            HideTooltip();
            RenderCurrent();
            if (PinStateChanged != null) PinStateChanged();
        }

        public void Shutdown()
        {
            shuttingDown = true;
            if (pinned) SetPinned(false);
            timer.Stop();
            timer.Dispose();
            if (winEventHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(winEventHook);
                winEventHook = IntPtr.Zero;
                hookPid = 0;
            }
            if (sysEventHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(sysEventHook);
                sysEventHook = IntPtr.Zero;
            }
            HideBarNow();
            ReleaseCapture();
            try { tooltip.Dispose(); } catch { }
            Close();
            Dispose();
        }

        // DeepSeek Harness窗口关闭时，系统会连带销毁属于它的 owned window（本按钮）：
        // 这时不试图复活同一个 Form，而是标记“退役”，由 PinHostContext 的守护定时器新建一个 PinBar 重新等DeepSeek Harness出现。
        protected override void OnHandleDestroyed(EventArgs e)
        {
            base.OnHandleDestroyed(e);
            if (shuttingDown || Retired) return;
            Retired = true;
            Diag.Log("PinBar handle destroyed (owner closed) -> retired");
            try { timer.Stop(); timer.Dispose(); } catch { }
            if (winEventHook != IntPtr.Zero) { Native.UnhookWinEvent(winEventHook); winEventHook = IntPtr.Zero; hookPid = 0; }
            if (sysEventHook != IntPtr.Zero) { Native.UnhookWinEvent(sysEventHook); sysEventHook = IntPtr.Zero; }
            HideTooltip();
            ReleaseCapture();
        }

        // ---------------------------------------------------------------- 窗口跟踪

        private void ApplyTopmost()
        {
            // 目标窗口置顶状态
            if (target != IntPtr.Zero && Native.IsWindow(target))
            {
                Native.SetWindowPos(target,
                    pinned ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            // 按钮自身与目标窗口同进退：置顶时也置顶，取消时回到普通层（靠 owner 关系贴在目标窗口上方）
            Native.SetWindowPos(Handle,
                pinned ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST,
                0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void EnsureHook(uint pid)
        {
            if (pid == 0 || pid == hookPid) return;
            if (winEventHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(winEventHook);
                winEventHook = IntPtr.Zero;
            }
            hookPid = pid;
            winEventHook = Native.SetWinEventHook(
                Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero, winEventProc, pid, 0,
                Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        }

        private void AttachOwner()
        {
            if (target == IntPtr.Zero) return;
            Native.SetWindowLongPtr(Handle, Native.GWLP_HWNDPARENT, target);
            attachedOwner = target;
        }

        // 目标窗口每移动/缩放一帧就回调一次（拖动、缩放、最大化等），直接走完整状态同步
        private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (hwnd != target || idObject != 0) return; // OBJID_WINDOW
            try { UpdateState(); }
            catch { }
        }

        // 最小化一开始立即隐藏（不等 40ms 定时器）；最小化结束（被恢复）时立刻同步
        private void OnSystemEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (hwnd != target) return;
            if (eventType == Native.EVENT_SYSTEM_MINIMIZESTART)
            {
                lastIconic = true;
                HideBarNow();
                Native.ShowWindow(Handle, Native.SW_HIDE); // 强制（无视内部状态标记）
            }
            else if (eventType == Native.EVENT_SYSTEM_MINIMIZEEND)
            {
                try { UpdateState(); }
                catch { }
            }
        }

        private void UpdateState()
        {
            try
            {
                // 若DeepSeek Harness被关闭，owner 销毁会连带销毁本按钮窗口；这里访问 Handle 让 WinForms 重新创建
                IntPtr h = Handle;
                if (h != trackedHandle)
                {
                    trackedHandle = h;
                    attachedOwner = IntPtr.Zero;
                    barShown = false;
                    lastRect = Rectangle.Empty;
                    justShown = false;
                    renderDirty = true;
                    lastRenderTick = 0;
                    wasForeground = false;
                }

                if (target != IntPtr.Zero && !Native.IsWindow(target))
                {
                    target = IntPtr.Zero;
                    targetPid = 0;
                    waitTicks = 0;
                    attachedOwner = IntPtr.Zero;
                }

                if (target == IntPtr.Zero)
                {
                    HideBarNow();
                    SetTimerRate(false);
                    if (waitTicks <= 0)
                    {
                        waitTicks = 6; // 更快重扫：小窗启动/窗口稍晚显示时尽快附着
                        IntPtr found = FindDshWindow();
                        Diag.Log("rescan -> found=" + found + " pickedPid=" + foundPid);
                        if (found != IntPtr.Zero)
                        {
                            Diag.Log("target attached: " + found + " pid=" + foundPid);
                            target = found;
                            targetPid = foundPid;
                            EnsureHook(targetPid);
                            AttachOwner();
                            lastIconic = Native.IsIconic(target);
                            lastZoom = Native.IsZoomed(target);
                            suppressUntil = 0;
                            lastRect = Rectangle.Empty;
                            justShown = false;
                            lastThemeSampleTick = 0;
                            lastRenderTick = 0;
                            wasForeground = false;
                            firstRenderLogged = false;
                            // 接管时以窗口真实的置顶状态为准（插件重载/宿主重启时不与用户状态脱节）
                            pinned = IsTargetTopmost(target);
                            if (pinned) ApplyTopmost();
                            renderDirty = true;
                        }
                    }
                    else
                    {
                        waitTicks--;
                    }
                    return;
                }

                if (Native.IsIconic(target))
                {
                    lastIconic = true;
                    HideBarNow();
                    SetTimerRate(false);
                    // v3.3：无条件再强制隐藏一次——不信任内部状态标记（barShown / IsWindowVisible），
                    // 防止「点了最小化，置顶块却还留在屏幕上」这类状态不同步导致的残留。
                    Native.ShowWindow(Handle, Native.SW_HIDE);
                    return;
                }

                // v3.3：目标窗口被隐藏（启动初期还没真正显示 / 缩到托盘等）时不显示按钮
                if (!Native.IsWindowVisible(target))
                {
                    HideBarNow();
                    SetTimerRate(false);
                    return;
                }

                if (attachedOwner != target) AttachOwner();

                long now = Native.NowTick();
                bool zoom = Native.IsZoomed(target);
                // 恢复（最小化→窗口）：等窗口飞行动画结束再出现，避免半空"闪现"
                if (lastIconic)
                {
                    lastIconic = false;
                    suppressUntil = now + TransitionSuppressMs;
                    HideBarNow();
                }
                // 最大化 / 还原：同样是过渡动画，动画结束后再贴回右上角
                if (zoom != lastZoom)
                {
                    lastZoom = zoom;
                    suppressUntil = now + TransitionSuppressMs;
                    HideBarNow();
                }

                Native.RECT r;
                int hr = Native.DwmGetWindowAttributeRect(target, Native.DWMWA_EXTENDED_FRAME_BOUNDS,
                    out r, Marshal.SizeOf(typeof(Native.RECT)));
                if (hr != 0) Native.GetWindowRect(target, out r);

                uint d = Native.GetDpiForWindow(target);
                if (d == 0) d = 96;
                double newScale = d / 96.0;
                int newBtnW = (int)Math.Round(BtnWidthDip * newScale);
                int newBtnH = (int)Math.Round(BarHeightDip * newScale);
                bool metricsChanged = (newBtnW != btnW || newBtnH != btnH || Math.Abs(newScale - scale) > 0.0001);
                if (metricsChanged)
                {
                    scale = newScale;
                    btnW = newBtnW;
                    btnH = newBtnH;
                    borderPx = Math.Max(1, (int)Math.Round(1.33 * scale));
                }

                // 外观跟随：背景由透明分层窗口实时透出 DSH 标题栏，不再轮询“涂底色”；
                // 这里只取图标颜色/深浅主题，前台 16ms 一次并同步重绘，切换外观时图标与悬停反馈即时跟上；
                // 不在前台时降到 250ms 一次、48ms 定时器，避免空耗。
                bool foreground = Native.GetForegroundWindow() == target;
                bool becameForeground = foreground && !wasForeground;
                wasForeground = foreground;
                AdvanceHoverAnimation(now);
                SetTimerRate(foreground || hoverIndex == 0 || hoverAnimating);
                if (becameForeground)
                {
                    // 回到前台：强制重新取色 + 重绘，避免后台期间标题栏颜色已变却仍显示旧图钉
                    renderDirty = true;
                    lastThemeSampleTick = 0;
                }
                int sampleInterval = foreground ? 16 : 250;
                if (becameForeground || now - lastThemeSampleTick >= sampleInterval)
                {
                    lastThemeSampleTick = now;
                    SampleTheme(r);
                }

                if (hoverIndex == 0)
                {
                    if (!tooltipSuppressedUntilLeave && !tooltipVisible && hoverEnterTick > 0 &&
                        now - hoverEnterTick >= TooltipDelayMs)
                    {
                        ShowTooltip();
                    }
                }
                else if (tooltipVisible)
                {
                    HideTooltip();
                }

                // 贴在原生「最小化」按钮左侧：原生三按钮占右侧 3 个按钮宽，这里再往左让出一个按钮宽。
                // 窗口化（圆角/边框）时 DWM 边界最上面 1~2px 是透明边，置顶块要从 topInset 处开始，避免“冒出”窗口边缘。
                Rectangle nb = new Rectangle(r.Right - 4 * btnW, r.Top + topInset, btnW, btnH - topInset);

                bool suppressed = now < suppressUntil;
                if (suppressed)
                {
                    lastRect = nb;
                    HideBarNow();
                    return;
                }

                bool reallyVisible = Native.IsWindowVisible(Handle) && !Native.IsIconic(Handle);
                bool needShow = !barShown || !reallyVisible;
                if (needShow) ShowBarNow();

                bool boundsChanged = nb != lastRect;
                bool wasJustShown = justShown;
                lastRect = nb;
                justShown = false;
                if (needShow || wasJustShown || boundsChanged || metricsChanged)
                {
                    if (pinned)
                    {
                        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, nb.X, nb.Y, nb.Width, nb.Height, Native.SWP_NOACTIVATE);
                    }
                    else
                    {
                        Native.SetWindowPos(Handle, IntPtr.Zero, nb.X, nb.Y, nb.Width, nb.Height,
                            Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
                    }
                }
                else if (pinned)
                {
                    // 置顶状态下持续压住目标窗口，避免点击DeepSeek Harness后被它盖住
                    Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                }

                bool heartbeatDue = (now - lastRenderTick) >= RenderHeartbeatMs;
                if (needShow || wasJustShown || boundsChanged || metricsChanged || renderDirty || becameForeground || heartbeatDue || hoverAnimating)
                {
                    // RenderLayered 成功后才清除 renderDirty；失败会保留标记并在下一拍重试（v1.1.1）
                    RenderLayered(nb);
                }
            }
            catch (Exception ex)
            {
                // 忽略瞬时窗口变化导致的异常（诊断模式下记录）
                Diag.Log("UpdateState ex: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void SetTimerRate(bool foreground)
        {
            int want = foreground ? 16 : 48;
            if (timer.Interval != want) timer.Interval = want;
        }

        private void ShowBarNow()
        {
            bool reallyShown = barShown && Native.IsWindowVisible(Handle) && !Native.IsIconic(Handle);
            if (reallyShown) return;
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            if (!Native.IsWindowVisible(Handle) || Native.IsIconic(Handle))
            {
                // v3.3：第一次 ShowWindow 偶尔未生效（窗口刚创建 / 正被系统隐藏的瞬间）→ 再补一次并核对结果
                if (Native.IsIconic(Handle)) Native.ShowWindow(Handle, Native.SW_RESTORE);
                else Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            }
            bool ok = Native.IsWindowVisible(Handle) && !Native.IsIconic(Handle);
            if (ok)
            {
                // v1.1.1：真正显示成功后安排一次完整重排与分层重绘
                justShown = true;
                renderDirty = true;
                lastRenderTick = 0;
            }
            if (ok != barShown || !ok) Diag.Log("ShowBarNow -> visible=" + ok + " (barShown was " + barShown + ")");
            barShown = ok; // 以真实结果为准；没成功就保持 false，下一帧继续重试（自愈）
        }

        private void HideBarNow()
        {
            if (barShown || Native.IsWindowVisible(Handle))
            {
                Native.ShowWindow(Handle, Native.SW_HIDE);
            }
            barShown = false;
            justShown = false;
            wasForeground = false;
            lastRenderTick = 0;
            hoverProgress = 0.0;
            hoverAnimating = false;
            hoverEnterTick = 0;
            tooltipSuppressedUntilLeave = false;
            HideTooltip();
            if (hoverIndex != -1 || pressedIndex != -1)
            {
                hoverIndex = -1;
                pressedIndex = -1;
            }
        }

        private static bool IsTopmostWindow(IntPtr h)
        {
            try
            {
                long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                return (ex & Native.WS_EX_TOPMOST) != 0;
            }
            catch { return false; }
        }

        private static bool IsTargetTopmost(IntPtr h)
        {
            return h != IntPtr.Zero && Native.IsWindow(h) && IsTopmostWindow(h);
        }

        private IntPtr FindDshWindow()
        {
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            uint bestPid = 0;
            bool bestTitleMatch = false;
            Rectangle vs = SystemInformation.VirtualScreen;

            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true;

                int cloaked = 0;
                try
                {
                    if (Native.DwmGetWindowAttributeInt(h, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) != 0)
                        cloaked = 0;
                }
                catch { cloaked = 0; }
                if (cloaked != 0) return true;

                // 只要顶层主窗口，不要 owned 窗口（提示框、工具面板等）
                if (Native.GetWindowLongPtr(h, Native.GWLP_HWNDPARENT) != IntPtr.Zero) return true;
                if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return true;

                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (preferredPid != 0 && pid != preferredPid) return true;

                string title = null;
                try
                {
                    StringBuilder sb = new StringBuilder(512);
                    int len = Native.GetWindowText(h, sb, sb.Capacity);
                    if (len > 0) title = sb.ToString();
                }
                catch { title = null; }

                string pname = null;
                try { pname = Process.GetProcessById((int)pid).ProcessName; } catch { return true; }

                // DSH 主窗口标题形如 "<会话标题> — DeepSeek Harness"；DevTools 等辅助窗口会被排除。
                bool titleMatch = title != null && title.IndexOf("DeepSeek Harness", StringComparison.OrdinalIgnoreCase) >= 0;
                bool processMatch = pname != null && pname.IndexOf("DeepSeek Harness", StringComparison.OrdinalIgnoreCase) >= 0;
                if (preferredPid == 0 && !processMatch && !titleMatch) return true;

                Native.RECT r;
                if (!Native.GetWindowRect(h, out r)) return true;
                int w = r.Right - r.Left;
                int hh = r.Bottom - r.Top;
                // v1.1：DSH 桌面端最小窗口为 520x600 DIP（100% 缩放下只有 520px 宽）。
                // 这里只排除启动过程中的极小/瞬态窗口，不能再把 520~599px 宽的小窗挡在门外。
                if (w < 300 || hh < 200) return true;
                // 排除屏幕外的隐藏窗口
                if (r.Right <= vs.Left || r.Bottom <= vs.Top || r.Left >= vs.Right || r.Top >= vs.Bottom) return true;

                long area = (long)w * hh;
                // v1.1.1：指定了 Electron 主进程 PID 时，接受该进程中任何合格的顶层窗口（启动早期窗口标题
                // 可能尚未设置成 "… — DeepSeek Harness"）；标题匹配者优先，其次取面积最大者。
                bool titlePreferred = preferredPid != 0 && titleMatch;
                if (best == IntPtr.Zero || (titlePreferred && !bestTitleMatch) ||
                    (titlePreferred == bestTitleMatch && area > bestArea))
                {
                    bestArea = area;
                    best = h;
                    bestPid = pid;
                    bestTitleMatch = titlePreferred;
                }
                return true;
            }, IntPtr.Zero);

            foundPid = bestPid;
            return best;
        }

        // Lucide `pin` (https://lucide.dev/icons/pin, ISC License)。
        // 原始 SVG（24x24）：
        //   <path d="M12 17v5"/>
        //   <path d="M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1z"/>
        // GDI+ 不解析 SVG，这里按原路径的直线/圆弧段采样成折线（每段圆弧 12 段，缩放后足够平滑）。
        private static GraphicsPath BuildPinBodyPath()
        {
            List<PointF> pts = new List<PointF>();
            pts.Add(new PointF(9f, 10.76f));
            AppendArc(pts, 9.0, 10.76, 2.0, 2.0, 0.0, false, true, 7.89, 12.55);
            pts.Add(new PointF(6.11f, 13.45f));
            AppendArc(pts, 6.11, 13.45, 2.0, 2.0, 0.0, false, false, 5.0, 15.24);
            pts.Add(new PointF(5f, 16f));
            AppendArc(pts, 5.0, 16.0, 1.0, 1.0, 0.0, false, false, 6.0, 17.0);
            pts.Add(new PointF(18f, 17f));
            AppendArc(pts, 18.0, 17.0, 1.0, 1.0, 0.0, false, false, 19.0, 16.0);
            pts.Add(new PointF(19f, 15.24f));
            AppendArc(pts, 19.0, 15.24, 2.0, 2.0, 0.0, false, false, 17.89, 13.45);
            pts.Add(new PointF(16.11f, 12.55f));
            AppendArc(pts, 16.11, 12.55, 2.0, 2.0, 0.0, false, true, 15.0, 10.76);
            pts.Add(new PointF(15f, 7f));
            AppendArc(pts, 15.0, 7.0, 1.0, 1.0, 0.0, false, true, 16.0, 6.0);
            AppendArc(pts, 16.0, 6.0, 2.0, 2.0, 0.0, false, false, 16.0, 2.0);
            pts.Add(new PointF(8f, 2f));
            AppendArc(pts, 8.0, 2.0, 2.0, 2.0, 0.0, false, false, 8.0, 6.0);
            AppendArc(pts, 8.0, 6.0, 1.0, 1.0, 0.0, false, true, 9.0, 7.0);
            GraphicsPath path = new GraphicsPath();
            path.StartFigure();
            path.AddLines(pts.ToArray());
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath BuildPinNeedlePath()
        {
            GraphicsPath path = new GraphicsPath();
            path.StartFigure();
            path.AddLine(12f, 17f, 12f, 22f);
            return path;
        }

        // SVG 椭圆弧端点参数 -> 中心参数，按 sweep 方向采样成点列（y 向下，sweep=1 为顺时针）。
        private static void AppendArc(List<PointF> pts, double x1, double y1,
            double rx, double ry, double phiDeg, bool largeArc, bool sweep, double x2, double y2)
        {
            if (rx <= 0 || ry <= 0)
            {
                pts.Add(new PointF((float)x2, (float)y2));
                return;
            }
            double phi = phiDeg * Math.PI / 180.0;
            double cosp = Math.Cos(phi), sinp = Math.Sin(phi);
            double dx2 = (x1 - x2) / 2.0, dy2 = (y1 - y2) / 2.0;
            double x1p = cosp * dx2 + sinp * dy2;
            double y1p = -sinp * dx2 + cosp * dy2;
            double rx2 = rx * rx, ry2 = ry * ry;
            double x1p2 = x1p * x1p, y1p2 = y1p * y1p;
            double lambda = x1p2 / rx2 + y1p2 / ry2;
            if (lambda > 1.0)
            {
                double sq = Math.Sqrt(lambda);
                rx *= sq; ry *= sq;
                rx2 = rx * rx; ry2 = ry * ry;
            }
            double num = rx2 * ry2 - rx2 * y1p2 - ry2 * x1p2;
            double den = rx2 * y1p2 + ry2 * x1p2;
            double coef = den == 0 ? 0 : Math.Sqrt(Math.Max(0.0, num / den));
            if (largeArc == sweep) coef = -coef;
            double cxp = coef * rx * y1p / ry;
            double cyp = -coef * ry * x1p / rx;
            double cx = cosp * cxp - sinp * cyp + (x1 + x2) / 2.0;
            double cy = sinp * cxp + cosp * cyp + (y1 + y2) / 2.0;
            double vx1 = (x1p - cxp) / rx, vy1 = (y1p - cyp) / ry;
            double vx2 = (-x1p - cxp) / rx, vy2 = (-y1p - cyp) / ry;
            double theta1 = Math.Atan2(vy1, vx1);
            double dtheta = Math.Atan2(vx1 * vy2 - vy1 * vx2, vx1 * vx2 + vy1 * vy2);
            if (!sweep && dtheta > 0) dtheta -= 2.0 * Math.PI;
            else if (sweep && dtheta < 0) dtheta += 2.0 * Math.PI;
            int n = Math.Max(4, (int)Math.Ceiling(Math.Abs(dtheta) / (Math.PI / 12.0)));
            for (int i = 1; i <= n; i++)
            {
                double t = theta1 + dtheta * i / n;
                double ux = Math.Cos(t) * rx, uy = Math.Sin(t) * ry;
                double px = cosp * ux - sinp * uy + cx;
                double py = sinp * ux + cosp * uy + cy;
                pts.Add(new PointF((float)px, (float)py));
            }
        }

        // ---------------------------------------------------------------- 绘制

        // v1.1：内容不再走 WM_PAINT。按钮是逐像素分层窗口（WS_EX_LAYERED），
        // 每一帧用 UpdateLayeredWindow 提交：背景 alpha=0（视觉完全透明，实时透出 DSH 标题栏），
        // 只有图钉字形和悬停/按下蒙层带颜色；为了让整块按钮都可点击，提交前把 alpha=0 的像素改成 alpha=1。
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        private void RenderCurrent()
        {
            if (lastRect.Width > 0 && lastRect.Height > 0) RenderLayered(lastRect);
        }

        private void RenderLayered(Rectangle b)
        {
            try
            {
                IntPtr hwnd = Handle;
                if (hwnd == IntPtr.Zero || b.Width <= 0 || b.Height <= 0) return;
                int w = b.Width;
                int h = b.Height;
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingMode = CompositingMode.SourceOver;

                        bool press = (pressedIndex == 0);
                        // v2.0：平滑淡入/淡出由 hoverProgress 控制；深色主题叠白，浅色主题叠黑，合成在实时透出的标题栏上。
                        double hoverAlpha = lightTheme ? 0.06 : 0.13;
                        double pressAlpha = lightTheme ? 0.12 : 0.20;
                        double alpha = Math.Max(0.0, Math.Min(1.0, hoverProgress)) * hoverAlpha;
                        if (press) alpha = Math.Max(alpha, pressAlpha);
                        if (alpha > 0.0005)
                        {
                            Color tint = lightTheme ? Color.Black : Color.White;
                            using (SolidBrush bb = new SolidBrush(Color.FromArgb((int)Math.Round(alpha * 255), tint)))
                                g.FillRectangle(bb, 0, 0, w, h);
                        }

                        Color c = pinned ? themeAccent : themeIcon;
                        float iconPx = (float)Math.Round(IconSizeDip * scale);
                        float ox = (w - iconPx) / 2f;
                        // 按钮从标题栏顶部下方 topInset 像素处开始；按整个标题栏的垂直中心对齐，
                        // 让图钉和原生最小化/最大化/关闭图标处在同一条水平中线上。
                        float centerY = h * 0.5f - topInset * 0.5f;
                        float oy = centerY - iconPx / 2f;
                        using (GraphicsPath body = BuildPinBodyPath())
                        using (GraphicsPath needle = BuildPinNeedlePath())
                        using (Matrix m = new Matrix())
                        {
                            // GDI+ 行向量约定下，先 Append 缩放再 Append 平移，才能得到 p * scale + offset。
                            // 顺序反过来会把偏移量也缩放，图钉看起来会偏右下。
                            m.Scale(iconPx / 24f, iconPx / 24f, MatrixOrder.Append);
                            m.Translate(ox, oy, MatrixOrder.Append);
                            body.Transform(m);
                            needle.Transform(m);
                            float stroke = iconPx * (2f / 24f);
                            using (Pen pen = new Pen(c, stroke))
                            {
                                pen.StartCap = LineCap.Round;
                                pen.EndCap = LineCap.Round;
                                pen.LineJoin = LineJoin.Round;
                                if (pinned)
                                {
                                    using (SolidBrush fill = new SolidBrush(c)) g.FillPath(fill, body);
                                    g.DrawPath(pen, needle);
                                }
                                else
                                {
                                    g.DrawPath(pen, body);
                                    g.DrawPath(pen, needle);
                                }
                            }
                        }
                    }

                    byte[] pixels = new byte[w * h * 4];
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    try
                    {
                        for (int y = 0; y < h; y++)
                        {
                            Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), pixels, y * w * 4, w * 4);
                        }
                    }
                    finally { bmp.UnlockBits(bd); }

                    // alpha=1 的透明像素：肉眼不可见，但能让整块按钮区域通过分层窗口命中测试（alpha=0 会穿透到下面窗口）
                    for (int i = 0; i < pixels.Length; i += 4)
                    {
                        if (pixels[i + 3] == 0)
                        {
                            pixels[i] = 0;
                            pixels[i + 1] = 0;
                            pixels[i + 2] = 0;
                            pixels[i + 3] = 1;
                        }
                    }

                    IntPtr screen = Native.GetDC(IntPtr.Zero);
                    if (screen == IntPtr.Zero) { renderDirty = true; return; }
                    IntPtr mem = Native.CreateCompatibleDC(screen);
                    if (mem == IntPtr.Zero)
                    {
                        Native.ReleaseDC(IntPtr.Zero, screen);
                        renderDirty = true;
                        return;
                    }
                    try
                    {
                        Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
                        bi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
                        bi.biWidth = w;
                        bi.biHeight = -h; // top-down
                        bi.biPlanes = 1;
                        bi.biBitCount = 32;
                        bi.biCompression = 0;
                        IntPtr bits;
                        IntPtr dib = Native.CreateDIBSection(mem, ref bi, 0, out bits, IntPtr.Zero, 0);
                        if (dib == IntPtr.Zero) { renderDirty = true; return; }
                        IntPtr old = Native.SelectObject(mem, dib);
                        try
                        {
                            // Format32bppPArgb 的内存布局就是预乘 alpha 的 BGRA，可直接作为 UpdateLayeredWindow 的源
                            Marshal.Copy(pixels, 0, bits, pixels.Length);
                            Native.POINT dst = new Native.POINT();
                            dst.X = b.X;
                            dst.Y = b.Y;
                            Native.SIZE sz = new Native.SIZE();
                            sz.cx = w;
                            sz.cy = h;
                            Native.POINT src = new Native.POINT();
                            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                            blend.BlendOp = Native.AC_SRC_OVER;
                            blend.BlendFlags = 0;
                            blend.SourceConstantAlpha = 255;
                            blend.AlphaFormat = Native.AC_SRC_ALPHA;
                            if (!Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref sz, mem, ref src, 0, ref blend, Native.ULW_ALPHA))
                            {
                                renderDirty = true; // 下一拍继续重试（v1.1.1：冷启动时瞬态失败不再永久空白）
                                if (!ulwFailLogged)
                                {
                                    ulwFailLogged = true;
                                    Diag.Log("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error());
                                }
                            }
                            else
                            {
                                renderDirty = false;
                                lastRenderTick = Native.NowTick();
                                if (!firstRenderLogged)
                                {
                                    firstRenderLogged = true;
                                    Diag.Log("first render ok at " + b.X + "," + b.Y + " " + w + "x" + h);
                                }
                                if (ulwFailLogged)
                                {
                                    ulwFailLogged = false;
                                    Diag.Log("UpdateLayeredWindow recovered");
                                }
                            }
                        }
                        finally
                        {
                            if (old != IntPtr.Zero) Native.SelectObject(mem, old);
                            Native.DeleteObject(dib);
                        }
                    }
                    finally
                    {
                        Native.DeleteDC(mem);
                        Native.ReleaseDC(IntPtr.Zero, screen);
                    }
                }
            }
            catch (Exception ex)
            {
                renderDirty = true;
                long nowTick = Native.NowTick();
                if (nowTick - lastRenderErrorLogTick >= 1000)
                {
                    lastRenderErrorLogTick = nowTick;
                    Diag.Log("RenderLayered ex: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        // ---------------------------------------------------------------- 外观跟随（深色/浅色）

        private static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // 屏幕抓取缓冲：首次使用时创建（屏幕 DC + 内存 DC + 32bpp DIB），之后复用；
        // 尺寸（DPI 缩放）变化时重建。BitBlt 一次约 5~6ms（与区域大小基本无关）。
        private bool EnsureCapture(int w, int h)
        {
            if (capMemDc != IntPtr.Zero && capW == w && capH == h) return true;
            ReleaseCapture();

            IntPtr screen = Native.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) return false;

            IntPtr mem = Native.CreateCompatibleDC(screen);
            if (mem == IntPtr.Zero)
            {
                Native.ReleaseDC(IntPtr.Zero, screen);
                return false;
            }

            Native.BITMAPINFOHEADER bi = new Native.BITMAPINFOHEADER();
            bi.biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bi.biWidth = w;
            bi.biHeight = -h; // 负数 = top-down，第一行就是最上面的像素
            bi.biPlanes = 1;
            bi.biBitCount = 32;
            bi.biCompression = 0; // BI_RGB
            IntPtr bits;
            IntPtr dib = Native.CreateDIBSection(mem, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero)
            {
                Native.DeleteDC(mem);
                Native.ReleaseDC(IntPtr.Zero, screen);
                return false;
            }
            capOldObj = Native.SelectObject(mem, dib);

            capScreenDc = screen;
            capMemDc = mem;
            capDib = dib;
            capBits = bits;
            capW = w;
            capH = h;
            capBuf = new byte[w * h * 4];
            return true;
        }

        private void ReleaseCapture()
        {
            if (capMemDc != IntPtr.Zero)
            {
                if (capOldObj != IntPtr.Zero) Native.SelectObject(capMemDc, capOldObj);
                if (capDib != IntPtr.Zero) Native.DeleteObject(capDib);
                Native.DeleteDC(capMemDc);
            }
            if (capScreenDc != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, capScreenDc);
            capScreenDc = capMemDc = capDib = capOldObj = capBits = IntPtr.Zero;
            capW = capH = 0;
            capBuf = null;
        }

        // 从抓图缓冲取一个像素（DIB 32bpp BI_RGB 内存顺序：B,G,R,X）
        private Color CapPixel(int lx, int ly)
        {
            int i = (ly * capW + lx) * 4;
            return Color.FromArgb(capBuf[i + 2], capBuf[i + 1], capBuf[i]);
        }

        // v1.1：底色不再“取色涂底”，按钮背景透明实时透出；这里只采两小块：
        //   1) 原生最小化按钮（取前景图标色、原生按钮底色用于一致校验）；
        //   2) 按钮左侧 6px 宽的标题栏竖条（网页标题栏背景色、深浅）。
        // 两次 BitBlt 只抓约 81×60 像素，开销很小；深浅判断同时要求网页标题栏与原生按钮底色一致，
        // 外观切换动画的中间态会被跳过，不会把图标闪成错误颜色。
        private void SampleTheme(Native.RECT r)
        {
            try
            {
                int top = r.Top;
                int gw = btnW;
                int gh = btnH;
                int left = r.Right - 4 * gw; // 本按钮左边缘（屏幕 x）
                int patchX = left - (int)Math.Round(12 * scale);
                if (patchX < r.Left + 1) patchX = r.Left + 1;
                int totalW = gw + 4 + 6;
                if (gh < 8) { LogSampleAbort("bad size gh=" + gh); return; }
                if (!EnsureCapture(totalW, gh)) { LogSampleAbort("EnsureCapture failed"); return; }
                if (!Native.BitBlt(capMemDc, 0, 0, gw, gh, capScreenDc, r.Right - 3 * gw, top, Native.SRCCOPY))
                { LogSampleAbort("BitBlt(min) failed"); return; }
                if (!Native.BitBlt(capMemDc, gw + 4, 0, 6, gh, capScreenDc, patchX, top, Native.SRCCOPY))
                { LogSampleAbort("BitBlt(bar) failed"); return; }
                Marshal.Copy(capBits, capBuf, 0, capBuf.Length);

                // 网页标题栏背景色：按钮左侧 6px × 数行的平均值
                int patchLx = gw + 4;
                int patchTop = Math.Max(0, Math.Min(gh - 1, (int)Math.Round(0.35 * gh)));
                int patchBottom = Math.Min(gh, patchTop + Math.Max(2, (int)Math.Round(4 * scale)));
                int n = 0;
                long sr = 0, sg = 0, sb = 0;
                for (int y = patchTop; y < patchBottom; y++)
                {
                    for (int x = 0; x < 6; x++)
                    {
                        Color c = CapPixel(patchLx + x, y);
                        sr += c.R; sg += c.G; sb += c.B; n++;
                    }
                }
                if (n == 0) { LogSampleAbort("empty patch"); return; }
                Color webBg = Color.FromArgb((int)(sr / n), (int)(sg / n), (int)(sb / n));
                int webLum = (webBg.R * 299 + webBg.G * 587 + webBg.B * 114) / 1000;
                bool lightWeb = webLum > 128;

                // 顶部内缩检测：窗口化（圆角/边框）时 DWM 扩展边框最上面几行是透明边（露出桌面壁纸），
                // 真正的标题栏从下面一行开始。在标题栏竖条里自上而下找第一个≈背景色的行。
                int maxProbe = Math.Min(gh - 1, (int)Math.Round(4 * scale));
                int inset = 0;
                for (int i = 0; i <= maxProbe; i++)
                {
                    long rr = 0, gg = 0, bb = 0;
                    for (int x = 0; x < 6; x++) { Color pc = CapPixel(patchLx + x, i); rr += pc.R; gg += pc.G; bb += pc.B; }
                    if (Math.Abs(rr / 6 - webBg.R) <= 10 && Math.Abs(gg / 6 - webBg.G) <= 10 && Math.Abs(bb / 6 - webBg.B) <= 10) { inset = i; break; }
                }

                // 原生最小化按钮底色（取四角，避开顶部透明边和底部分界线）
                int ny1 = (int)Math.Round(8 * scale);
                int ny2 = gh - (int)Math.Round(8 * scale);
                if (ny1 < 0) ny1 = 0;
                if (ny1 >= gh) ny1 = gh - 1;
                if (ny2 >= gh) ny2 = gh - 1;
                if (ny2 < 0) ny2 = 0;
                Color[] corners = new Color[] { CapPixel(3, ny1), CapPixel(gw - 4, ny1), CapPixel(3, ny2), CapPixel(gw - 4, ny2) };
                int nr = 0, ng = 0, nb = 0;
                for (int i = 0; i < corners.Length; i++) { nr += corners[i].R; ng += corners[i].G; nb += corners[i].B; }
                Color nativeBg = Color.FromArgb(nr / corners.Length, ng / corners.Length, nb / corners.Length);
                int nativeLum = (nativeBg.R * 299 + nativeBg.G * 587 + nativeBg.B * 114) / 1000;
                bool lightNative = nativeLum > 128;

                // 原生最小化按钮的图标颜色：按钮中心小块区域里离原生底色最远的像素
                Color glyph = lightWeb ? Color.FromArgb(0x0F, 0x11, 0x15) : Color.FromArgb(0xF9, 0xFA, 0xFB);
                int best = 0;
                Color bestColor = glyph;
                int radX = Math.Max(4, (int)Math.Round(13 * scale / 1.5));
                int radY = Math.Max(3, (int)Math.Round(8 * scale / 1.5));
                int visibleH = Math.Max(1, gh - inset);
                int mcx = gw / 2;
                int mcy = inset + visibleH / 2;
                for (int yy = mcy - radY; yy <= mcy + radY; yy++)
                {
                    if (yy < 0 || yy >= gh) continue;
                    for (int xx = mcx - radX; xx <= mcx + radX; xx++)
                    {
                        if (xx < 0 || xx >= gw) continue;
                        Color gcol = CapPixel(xx, yy);
                        int dv = Math.Abs(gcol.R - nativeBg.R) + Math.Abs(gcol.G - nativeBg.G) + Math.Abs(gcol.B - nativeBg.B);
                        if (dv > best) { best = dv; bestColor = gcol; }
                    }
                }
                if (best >= 150) glyph = bestColor;

                // 网页标题栏和原生按钮底色必须同为深色或同为浅色；不一致说明正处于切换中间态，跳过本次采样
                if (lightWeb != lightNative)
                {
                    LogSampleAbort("theme transition (web/native mismatch)");
                    return;
                }

                Color border = lightWeb ? Blend(webBg, Color.Black, 0.10) : Blend(webBg, Color.White, 0.12);
                Color hover = lightWeb ? Blend(webBg, Color.Black, 0.06) : Blend(webBg, Color.White, 0.13);
                Color pressed = lightWeb ? Blend(webBg, Color.Black, 0.12) : Blend(webBg, Color.White, 0.20);
                Color accent = lightWeb ? PinActiveLightColor : PinActiveColor;

                // 只有“图标颜色/深浅”变化才需要重绘：底色已透明透出，不再因为底色变化而重涂。
                bool changed = !themeSampled || lightWeb != lightTheme ||
                               Math.Abs(glyph.R - themeIcon.R) + Math.Abs(glyph.G - themeIcon.G) + Math.Abs(glyph.B - themeIcon.B) > 12;

                // 防遮挡：DSH 不在前台时，若采到的图标颜色和当前主题不一样，很可能是标题栏右端被别的窗口盖住了；
                // 放弃本次采样，等 DeepSeek Harness 回到前台再更新（底色由透明透出，永远真实）。
                if (changed && themeSampled && Native.GetForegroundWindow() != target)
                {
                    LogSampleAbort("occluded (sample != current theme while not foreground)");
                    return;
                }

                topInset = inset;
                lightTheme = lightWeb;
                themeBg = webBg;
                themeBorder = border;
                themeIcon = glyph;
                themeHover = hover;
                themePressed = pressed;
                themeAccent = accent;
                themeSampled = true;
                if (changed)
                {
                    renderDirty = true;
                    Diag.Log("theme changed: bg=#" + webBg.R.ToString("X2") + webBg.G.ToString("X2") + webBg.B.ToString("X2") +
                             " native=#" + nativeBg.R.ToString("X2") + nativeBg.G.ToString("X2") + nativeBg.B.ToString("X2") +
                             " inset=" + inset +
                             " glyph=#" + glyph.R.ToString("X2") + glyph.G.ToString("X2") + glyph.B.ToString("X2") +
                             " light=" + lightWeb);
                }
            }
            catch (Exception ex)
            {
                Diag.Log("SampleTheme ex: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private long lastSampleAbortLogTick = 0;

        private void LogSampleAbort(string why)
        {
            long now = Native.NowTick();
            if (now - lastSampleAbortLogTick < 1000) return;
            lastSampleAbortLogTick = now;
            Diag.Log("SampleTheme abort: " + why);
        }

        // ---------------------------------------------------------------- 鼠标

        private int HitTest(int x)
        {
            if (x < 0 || x >= btnW) return -1;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitTest(e.X);
            if (idx != hoverIndex)
            {
                hoverIndex = idx;
                if (idx == 0)
                {
                    tooltipSuppressedUntilLeave = false;
                    hoverEnterTick = Native.NowTick();
                    StartHoverAnimation(true);
                }
                else
                {
                    hoverEnterTick = 0;
                    HideTooltip();
                    StartHoverAnimation(false);
                }
                Diag.Log("hover -> " + idx);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hoverIndex == 0 || hoverProgress > 0.0 || hoverAnimating || tooltipVisible)
            {
                hoverIndex = -1;
                hoverEnterTick = 0;
                HideTooltip();
                StartHoverAnimation(false);
                Diag.Log("hover leave");
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressedIndex = HitTest(e.X);
                if (pressedIndex >= 0)
                {
                    tooltipSuppressedUntilLeave = true;
                    HideTooltip();
                    RenderCurrent();
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int idx = HitTest(e.X);
            int pressed = pressedIndex;
            pressedIndex = -1;
            if (idx >= 0) RenderCurrent();
            if (e.Button == MouseButtons.Left && pressed == idx && idx >= 0)
            {
                DoAction(idx);
            }
            base.OnMouseUp(e);
        }

        private void StartHoverAnimation(bool show)
        {
            hoverAnimFrom = hoverProgress;
            hoverAnimTo = show ? 1.0 : 0.0;
            hoverAnimDuration = show ? HoverFadeInMs : HoverFadeOutMs;
            hoverAnimStart = Native.NowTick();
            hoverAnimating = Math.Abs(hoverAnimTo - hoverAnimFrom) > 0.001;
            if (!hoverAnimating) hoverProgress = hoverAnimTo;
            renderDirty = true;
        }

        // 原生标题栏按钮的悬停淡入/淡出：v1 录屏实测约 120ms 进入、100ms 离开（30fps 下约 3~4 帧），
        // 曲线按 ease-out（先快后慢）还原。
        private void AdvanceHoverAnimation(long now)
        {
            if (!hoverAnimating) return;
            long elapsed = now - hoverAnimStart;
            double t = hoverAnimDuration <= 0 ? 1.0 : Math.Max(0.0, Math.Min(1.0, (double)elapsed / hoverAnimDuration));
            double eased = 1.0 - Math.Pow(1.0 - t, 3.0);
            double next = hoverAnimFrom + (hoverAnimTo - hoverAnimFrom) * eased;
            if (t >= 1.0)
            {
                next = hoverAnimTo;
                hoverAnimating = false;
            }
            if (Math.Abs(next - hoverProgress) > 0.0001 || t >= 1.0)
            {
                hoverProgress = next;
                renderDirty = true;
            }
        }

        private void ShowTooltip()
        {
            if (hoverIndex != 0 || tooltipVisible) return;
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            string text = pinned ? "取消置顶" : "置顶窗口（始终在最前）";
            tooltip.ShowText(text, p.X, p.Y, lightTheme, (float)scale, target);
            tooltipVisible = true;
            Diag.Log("tooltip shown");
        }

        private void HideTooltip()
        {
            if (tooltipVisible) Diag.Log("tooltip hidden");
            tooltipVisible = false;
            try { tooltip.HideTip(); } catch { }
        }

        private void DoAction(int idx)
        {
            if (idx == 0)
            {
                if (target == IntPtr.Zero || !Native.IsWindow(target)) return;
                TogglePin();
            }
        }
    }

    /// <summary>
    /// v2.0.0 自定义提示框：不抢焦点、不进入任务栏；悬停约 750ms 后显示在鼠标右下方。
    /// 深色主题为深灰底 + 浅灰字，浅色主题为白底 + 深色字，与 Windows 原生标题栏提示框一致。
    /// </summary>
    internal sealed class PinTooltip : Form
    {
        private string tipText = "";
        private bool lightTheme = false;
        private float tipScale = 1f;
        private Font tipFont = null;

        public PinTooltip()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(31, 31, 31);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT：不抢焦点、不占任务栏、鼠标穿透
                cp.ExStyle |= 0x00000080 | 0x08000000 | 0x00000020;
                return cp;
            }
        }

        public void ShowText(string text, int cursorX, int cursorY, bool light, float scale, IntPtr target)
        {
            if (tipFont != null) { tipFont.Dispose(); tipFont = null; }
            tipText = text ?? "";
            lightTheme = light;
            tipScale = scale;
            tipFont = new Font("Microsoft YaHei UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            int padX = (int)Math.Round(8.0 * scale);
            int padY = (int)Math.Round(5.0 * scale);
            int border = Math.Max(1, (int)Math.Round(1.33 * scale));
            Size ts = TextRenderer.MeasureText(tipText, tipFont, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            int w = ts.Width + padX * 2 + border * 2;
            int h = ts.Height + padY * 2 + border * 2;
            Rectangle wa;
            try { wa = Screen.FromHandle(target).WorkingArea; }
            catch { wa = Screen.PrimaryScreen.WorkingArea; }
            int x = cursorX + (int)Math.Round(10.0 * scale);
            int y = cursorY + (int)Math.Round(13.0 * scale);
            if (x + w > wa.Right) x = cursorX - w - (int)Math.Round(8.0 * scale);
            if (y + h > wa.Bottom) y = cursorY - h - (int)Math.Round(8.0 * scale);
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            Bounds = new Rectangle(x, y, w, h);
            if (!IsHandleCreated) CreateHandle();
            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_NOACTIVATE);
            Invalidate();
        }

        public void HideTip()
        {
            if (IsHandleCreated && Visible) Hide();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color bg = lightTheme ? Color.White : Color.FromArgb(31, 31, 31);
            Color fg = lightTheme ? Color.FromArgb(26, 26, 26) : Color.FromArgb(202, 202, 202);
            Color bd = lightTheme ? Color.FromArgb(184, 184, 184) : Color.FromArgb(202, 202, 202);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);
            int border = Math.Max(1, (int)Math.Round(1.33 * tipScale));
            using (Pen p = new Pen(bd, border))
            {
                Rectangle r = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
                g.DrawRectangle(p, r);
            }
            if (tipFont != null)
            {
                int padX = (int)Math.Round(8.0 * tipScale);
                int padY = (int)Math.Round(5.0 * tipScale);
                Rectangle tr = new Rectangle(padX + border, padY + border,
                    ClientSize.Width - (padX + border) * 2, ClientSize.Height - (padY + border) * 2);
                TextRenderer.DrawText(g, tipText, tipFont, tr, fg,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tipFont != null)
            {
                try { tipFont.Dispose(); } catch { }
                tipFont = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>无托盘托管：守护 PinBar（owner 关闭被销毁时重建），并响应宿主退出请求。</summary>
    internal sealed class PinHostContext : ApplicationContext
    {
        private PinBar bar;
        private readonly uint targetPid;
        private readonly System.Windows.Forms.Timer supervisor = new System.Windows.Forms.Timer();
        private static volatile bool exitRequested = false;
        private bool exiting = false;

        public PinHostContext(uint targetPid)
        {
            this.targetPid = targetPid;
            bar = new PinBar(targetPid);
            supervisor.Interval = 500;
            supervisor.Tick += delegate { Supervise(); };
            supervisor.Start();
        }

        public static void RequestExit()
        {
            exitRequested = true;
        }

        private void Supervise()
        {
            if (exiting) return;
            if (exitRequested)
            {
                ExitApp();
                return;
            }
            try
            {
                if (bar == null || bar.IsDisposed || bar.Retired)
                {
                    PinBar old = bar;
                    bar = null;
                    if (old != null)
                    {
                        try { old.Dispose(); } catch { }
                    }
                    bar = new PinBar(targetPid);
                    Diag.Log("supervisor: new PinBar created (old retired)");
                }
            }
            catch (Exception ex)
            {
                Diag.Log("supervisor ex: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void ExitApp()
        {
            if (exiting) return;
            exiting = true;
            try { supervisor.Stop(); supervisor.Dispose(); } catch { }
            if (bar != null)
            {
                try { bar.Shutdown(); } catch { }
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { supervisor.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
            catch { }

            uint pid = 0;
            bool watchStdin = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--pid" && i + 1 < args.Length)
                {
                    uint parsed;
                    if (uint.TryParse(args[i + 1], out parsed)) pid = parsed;
                    i++;
                }
                else if (args[i] == "--watch-stdin")
                {
                    watchStdin = true;
                }
            }

            // 单实例：按目标 Electron 主进程 PID 隔离。这样旧的 DSH 进程若还残留 helper，不会让新启动的
            // DSH 里等待长达 4 秒甚至误退出；同一目标上插件重载时，新实例最多等待 4 秒接管。
            string mutexName = "Local\\DshPin_Helper_" + (pid > 0 ? pid.ToString() : "any");
            Diag.Log("helper start pid=" + Process.GetCurrentProcess().Id + " targetPid=" + pid + " watchStdin=" + watchStdin);
            bool createdNew;
            using (Mutex mutex = new Mutex(true, mutexName, out createdNew))
            {
                bool owned = createdNew;
                if (!createdNew)
                {
                    Diag.Log("existing helper holds mutex for target " + pid + "; waiting up to 4s");
                    try { owned = mutex.WaitOne(4000); }
                    catch (AbandonedMutexException) { owned = true; }
                    if (!owned)
                    {
                        Diag.Log("mutex busy for target " + pid + "; new helper exits");
                        return;
                    }
                }
                Diag.Log("mutex acquired for target " + pid);
                try
                {
                    if (watchStdin)
                    {
                        Thread stdinThread = new Thread(delegate()
                        {
                            try
                            {
                                string line;
                                while ((line = Console.In.ReadLine()) != null)
                                {
                                    if (line.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Diag.Log("stdin exit requested");
                                        break;
                                    }
                                }
                            }
                            catch { }
                            Diag.Log("stdin closed / exit; requesting exit");
                            // 宿主关闭管道（插件卸载/宿主退出）时主动退出，Shutdown 会取消置顶。
                            PinHostContext.RequestExit();
                        });
                        stdinThread.IsBackground = true;
                        stdinThread.Start();
                    }

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate { };

                    PinHostContext ctx = new PinHostContext(pid);
                    Application.Run(ctx);
                }
                finally
                {
                    if (owned)
                    {
                        try { mutex.ReleaseMutex(); } catch { }
                    }
                }
            }
        }
    }
}
