using System.Runtime.InteropServices;
using System.Text;

namespace Ikd.Runtime;

/// <summary>
/// stdio.Touf —— ikd 的保留模式控件库（Windows 桌面，零第三方依赖，纯 Win32 原生控件）。
///
/// 与 std.colourfulX 的分工：colourfulX 给的是"画布"（自己画笔刷），
/// Touf 给的是"控件"（BUTTON / EDIT / LISTBOX / COMBOBOX / progress / trackbar，
/// 由系统绘制并处理输入法、焦点、键盘、主题）。二者可同时使用。
///
/// 窗口：window / pump / alive / close / setTitle / autoClose / sleep / msgBox / font
/// 控件：label / button / input / password / area / check / radio / group
///       / list / combo / progress / slider
/// 读写：text / setText / value / setValue / checked / setChecked
///       enabled / setEnabled / visible / setVisible / place / focus
/// 列表：items / addItem / clearItems / selectItem / selItem
/// 事件：onClick / onChange / onClose / every / stopTimer / click（程序化触发）
/// 其它：measure（文本度量）/ openFile / saveFile
///
/// 句柄约定：窗口与控件都是 Int 句柄（HWND）。控件句柄可以直接当参数传给读写接口。
/// </summary>
public static class Touf
{
    // ---------------- Win32 常量 ----------------

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // 委托必须长期存活，否则 GC 回收后回调崩溃
    private static readonly WndProc WndProcDelegate = WndProcImpl;

    private const uint WM_DESTROY = 0x0002;
    private const uint WM_SIZE = 0x0005;
    private const uint WM_PAINT = 0x000F;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_ERASEBKGND = 0x0014;
    private const uint WM_SETFONT = 0x0030;
    private const uint WM_COMMAND = 0x0111;
    private const uint WM_TIMER = 0x0113;
    private const uint WM_HSCROLL = 0x0114;
    private const uint WM_VSCROLL = 0x0115;
    private const uint WM_CTLCOLORBTN = 0x0135;
    private const uint WM_CTLCOLORSTATIC = 0x0138;

    private const uint WS_CHILD = 0x40000000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_CLIPCHILDREN = 0x02000000;
    private const uint WS_TABSTOP = 0x00010000;
    private const uint WS_BORDER = 0x00800000;
    private const uint WS_VSCROLL = 0x00200000;
    private const uint WS_GROUP = 0x00020000;
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;

    private const uint ES_LEFT = 0x0000;
    private const uint ES_PASSWORD = 0x0020;
    private const uint ES_AUTOHSCROLL = 0x0080;
    private const uint ES_MULTILINE = 0x0004;
    private const uint ES_WANTRETURN = 0x1000;

    private const uint BS_PUSHBUTTON = 0x0000;
    private const uint BS_AUTOCHECKBOX = 0x0003;
    private const uint BS_GROUPBOX = 0x0007;
    private const uint BS_AUTORADIOBUTTON = 0x0009;

    private const uint SS_LEFT = 0x0000;
    private const uint SS_NOPREFIX = 0x0080;

    private const uint CBS_DROPDOWNLIST = 0x0003;
    private const uint CBS_HASSTRINGS = 0x0200;

    private const uint LBS_NOTIFY = 0x0001;
    private const uint LBS_NOINTEGRALHEIGHT = 0x0100;

    private const uint TBS_AUTOTICKS = 0x0001;
    private const uint TBS_HORZ = 0x0000;

    private const uint BM_CLICK = 0x00F5;
    private const uint BM_GETCHECK = 0x00F0;
    private const uint BM_SETCHECK = 0x00F1;
    private const long BST_CHECKED = 1;

    private const uint PBM_SETPOS = 0x0402;
    private const uint PBM_GETPOS = 0x0408;

    private const uint TBM_SETPOS = 0x0405;
    private const uint TBM_GETPOS = 0x0400;
    private const uint TBM_SETRANGE = 0x0406;

    private const uint CB_ADDSTRING = 0x0143;
    private const uint CB_RESETCONTENT = 0x014B;
    private const uint CB_GETCOUNT = 0x0146;
    private const uint CB_GETCURSEL = 0x0147;
    private const uint CB_SETCURSEL = 0x014E;
    private const uint CB_GETLBTEXT = 0x0148;
    private const uint CB_GETLBTEXTLEN = 0x0149;

    private const uint LB_ADDSTRING = 0x0180;
    private const uint LB_RESETCONTENT = 0x0184;
    private const uint LB_GETCOUNT = 0x018B;
    private const uint LB_GETCURSEL = 0x0188;
    private const uint LB_SETCURSEL = 0x0186;
    private const uint LB_GETTEXT = 0x0189;
    private const uint LB_GETTEXTLEN = 0x018A;

    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const int SW_SHOWNORMAL = 1;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;

    private const int CW_USEDEFAULT = unchecked((int)0x80000000);
    private const int IDC_ARROW = 32512;
    private const int LOGPIXELSY = 90;
    private const int BKMODE_TRANSPARENT = 1;
    private const int FW_NORMAL = 400;
    private const int DEFAULT_CHARSET = 1;
    private const int CLEARTYPE_QUALITY = 5;
    private const int OUT_DEFAULT_PRECIS = 0;
    private const int CLIP_DEFAULT_PRECIS = 0;

    private const uint ICC_WIN95_CLASSES = 0x000000FF;
    private const uint ICC_BAR_CLASSES = 0x00000004;
    private const uint ICC_PROGRESS_CLASS = 0x00000020;

    private const uint OFN_OVERWRITEPROMPT = 0x00000002;
    private const uint OFN_NOCHANGEDIR = 0x00000008;
    private const uint OFN_PATHMUSTEXIST = 0x00000800;
    private const uint OFN_FILEMUSTEXIST = 0x00001000;
    private const uint OFN_EXPLORER = 0x00080000;

    private const string ClassName = "ikd.touf.v1";
    private const string FaceName = "Microsoft YaHei UI";

    // ---------------- Win32 结构 ----------------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSW
    {
        public uint Style;
        public WndProc WndProc;
        public int ClsExtra;
        public int WndExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int Cx, Cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INITCOMMONCONTROLSEX
    {
        public int Size;
        public uint Icc;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENFILENAMEW
    {
        public int StructSize;
        public IntPtr Owner;
        public IntPtr Instance;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Filter;
        [MarshalAs(UnmanagedType.LPWStr)] public string? CustomFilter;
        public int MaxCustomFilter;
        public int FilterIndex;
        public StringBuilder File;
        public int MaxFile;
        public StringBuilder FileTitle;
        public int MaxFileTitle;
        [MarshalAs(UnmanagedType.LPWStr)] public string? InitialDir;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Title;
        public uint Flags;
        public short FileOffset;
        public short FileExtensionIndex;
        [MarshalAs(UnmanagedType.LPWStr)] public string? DefaultExt;
        public IntPtr CustData;
        public IntPtr Hook;
        [MarshalAs(UnmanagedType.LPWStr)] public string? TemplateName;
        public IntPtr Reserved;
        public int Reserved2;
        public int FlagsEx;
    }

    // ---------------- Win32 导入 ----------------

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassW(ref WNDCLASSW wc);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetWindowTextW(IntPtr hwnd, string text);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr hwnd, bool enable);

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SetTimer(IntPtr hwnd, IntPtr id, uint ms, IntPtr proc);

    [DllImport("user32.dll")]
    private static extern bool KillTimer(IntPtr hwnd, IntPtr id);

    [DllImport("user32.dll")]
    private static extern bool PeekMessageW(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG msg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessageW(ref MSG msg);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, string lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadCursorW(IntPtr instance, int cursorId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool AdjustWindowRect(ref RECT rect, uint style, bool menu);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool MoveWindow(IntPtr hwnd, int x, int y, int w, int h, bool repaint);

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);

    [DllImport("user32.dll")]
    private static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr hdc, ref RECT rect, IntPtr brush);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? name);

    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int height, int width, int esc, int orient, int weight,
        uint italic, uint underline, uint strike, int charset, int outPrecision, int clipPrecision,
        int quality, int pitch, string face);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetTextExtentPoint32W(IntPtr hdc, string text, int len, out SIZE size);

    [DllImport("comctl32.dll")]
    private static extern bool InitCommonControlsEx(ref INITCOMMONCONTROLSEX icc);

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetOpenFileNameW(ref OPENFILENAMEW ofn);

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetSaveFileNameW(ref OPENFILENAMEW ofn);

    // ---------------- 状态 ----------------

    private static readonly object Gate = new();
    private static bool _classRegistered;
    private static bool _comCtlReady;

    private sealed class Widget
    {
        public IntPtr Hwnd;
        public IntPtr Win;
        public string Kind = "";
        public readonly Dictionary<string, Value> Handlers = new(StringComparer.Ordinal);
    }

    private sealed class ToufWindow
    {
        public IntPtr Hwnd;
        public Vm Vm = null!;
        public IntPtr Font;
        public IntPtr Brush;
        public int FontPt = 9;
        public int Dpi = 96;
        public int NextId = 100;
        public bool HasRadio;
        public Value? CloseHandler;
        public readonly List<IntPtr> WidgetHwnds = new();
        public readonly Dictionary<int, Value> Timers = new();
    }

    private static readonly Dictionary<IntPtr, ToufWindow> Windows = new();
    private static readonly Dictionary<IntPtr, Widget> Widgets = new();

    private static void EnsureClass()
    {
        lock (Gate)
        {
            if (_classRegistered) return;
            var wc = new WNDCLASSW
            {
                Style = 0,
                WndProc = WndProcDelegate,
                Instance = GetModuleHandleW(null),
                Cursor = LoadCursorW(IntPtr.Zero, IDC_ARROW),
                Background = IntPtr.Zero,   // 背景由 WM_ERASEBKGND 用画刷填
                MenuName = null,
                ClassName = ClassName,
            };
            if (RegisterClassW(ref wc) == 0)
                throw new IkdRuntimeException("WindowError", $"注册窗口类失败（Win32 错误 {Marshal.GetLastWin32Error()}）");
            _classRegistered = true;
        }
    }

    private static void EnsureCommonControls()
    {
        lock (Gate)
        {
            if (_comCtlReady) return;
            var icc = new INITCOMMONCONTROLSEX
            {
                Size = Marshal.SizeOf<INITCOMMONCONTROLSEX>(),
                Icc = ICC_WIN95_CLASSES | ICC_BAR_CLASSES | ICC_PROGRESS_CLASS,
            };
            InitCommonControlsEx(ref icc);
            _comCtlReady = true;
        }
    }

    private static uint ColorRef(byte r, byte g, byte b) => (uint)(r | (g << 8) | (b << 16));

    /// <summary>窗口底色（浅灰）。</summary>
    private static readonly uint WindowColor = ColorRef(0xF5, 0xF5, 0xF5);

    // ---------------- 窗口过程 ----------------

    private static IntPtr WndProcImpl(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_CLOSE:
            {
                Value fn = Value.Null;
                Vm? vm = null;
                lock (Gate)
                {
                    if (!Windows.TryGetValue(hwnd, out var w)) { DestroyWindow(hwnd); return IntPtr.Zero; }
                    if (w.CloseHandler.HasValue)
                    {
                        fn = w.CloseHandler.Value;
                        vm = w.Vm;
                    }
                }
                if (vm is not null)
                {
                    // 回调返回 false 可拦截关闭
                    try
                    {
                        var r = vm.Invoke(fn, new[] { Value.Null });
                        if (!r.Truthy) return IntPtr.Zero;
                    }
                    catch { /* 异常不能穿越 Win32 回调边界 */ }
                }
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            }
            case WM_COMMAND:
            {
                long wp = wParam.ToInt64();
                int code = (int)((wp >> 16) & 0xFFFF);
                // 子控件句柄在 lParam；用句柄查控件比用 id 更可靠
                Widget? wg;
                lock (Gate) Widgets.TryGetValue(lParam, out wg);
                if (wg is null) return IntPtr.Zero;
                string? ev = code switch
                {
                    0 => "click",           // BN_CLICKED
                    0x0300 => "change",     // EN_CHANGE
                    1 => "change",          // CBN_SELCHANGE / LBN_SELCHANGE
                    _ => null,
                };
                if (ev is not null) FireWidget(wg, ev);
                return IntPtr.Zero;
            }
            case WM_HSCROLL:
            case WM_VSCROLL:
            {
                Widget? wg;
                lock (Gate) Widgets.TryGetValue(lParam, out wg);
                if (wg is not null && wg.Kind == "slider") FireWidget(wg, "change");
                return IntPtr.Zero;
            }
            case WM_TIMER:
            {
                long id = wParam.ToInt64();
                if (id == 1)
                {
                    KillTimer(hwnd, wParam);
                    DestroyWindow(hwnd);
                    return IntPtr.Zero;
                }
                Value fn = Value.Null;
                Vm? vm = null;
                bool has;
                lock (Gate)
                {
                    has = Windows.TryGetValue(hwnd, out var w)
                          && w.Timers.TryGetValue((int)id, out fn);
                    if (has) vm = w!.Vm;
                }
                if (has && vm is not null)
                {
                    try { vm.Invoke(fn, new[] { Value.Of(id) }); } catch { /* 同上 */ }
                }
                return IntPtr.Zero;
            }
            case WM_ERASEBKGND:
            {
                IntPtr brush;
                lock (Gate)
                {
                    if (!Windows.TryGetValue(hwnd, out var w)) return DefWindowProcW(hwnd, msg, wParam, lParam);
                    brush = w.Brush;
                }
                if (brush != IntPtr.Zero && GetClientRect(hwnd, out var rc))
                {
                    FillRect(wParam, ref rc, brush);
                    return (IntPtr)1;
                }
                return DefWindowProcW(hwnd, msg, wParam, lParam);
            }
            case WM_CTLCOLORSTATIC:
            case WM_CTLCOLORBTN:
            {
                IntPtr brush;
                lock (Gate)
                {
                    if (!Windows.TryGetValue(hwnd, out var w)) return DefWindowProcW(hwnd, msg, wParam, lParam);
                    brush = w.Brush;
                }
                // 标签 / 复选框 / 分组框的背景透明，露出窗口底色
                SetBkMode(wParam, BKMODE_TRANSPARENT);
                return brush;
            }
            case WM_SIZE:
                InvalidateRect(hwnd, IntPtr.Zero, false);
                return IntPtr.Zero;
            case WM_DESTROY:
            {
                lock (Gate)
                {
                    if (Windows.Remove(hwnd, out var w))
                    {
                        foreach (var child in w.WidgetHwnds) Widgets.Remove(child);
                        foreach (var id in w.Timers.Keys) KillTimer(hwnd, (IntPtr)id);
                        if (w.Font != IntPtr.Zero) DeleteObject(w.Font);
                        if (w.Brush != IntPtr.Zero) DeleteObject(w.Brush);
                    }
                }
                return IntPtr.Zero;
            }
            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    private static void FireWidget(Widget wg, string ev)
    {
        Value fn;
        Vm vm;
        lock (Gate)
        {
            if (!wg.Handlers.TryGetValue(ev, out fn!)) return;
            if (!Windows.TryGetValue(wg.Win, out var w)) return;
            vm = w.Vm;
        }
        try
        {
            // 参数：控件句柄
            vm.Invoke(fn, new[] { Value.Of(wg.Hwnd.ToInt64()) });
        }
        catch { /* 异常不能穿越 Win32 回调边界 */ }
    }

    // ---------------- 句柄校验 ----------------

    private static ToufWindow WindowOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int 窗口句柄");
        var h = new IntPtr(v.AsLong);
        if (h == IntPtr.Zero)
            throw new IkdRuntimeException("ValueError", $"{what} 不能为 0");
        lock (Gate)
        {
            if (!Windows.TryGetValue(h, out var w) || !IsWindow(h))
                throw new IkdRuntimeException("ValueError", $"{what}：窗口已关闭");
            return w;
        }
    }

    private static Widget WidgetOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int 控件句柄");
        var h = new IntPtr(v.AsLong);
        if (h == IntPtr.Zero)
            throw new IkdRuntimeException("ValueError", $"{what} 不能为 0");
        lock (Gate)
        {
            if (!Widgets.TryGetValue(h, out var wg))
                throw new IkdRuntimeException("ValueError", $"{what}：控件句柄无效或窗口已关闭");
            if (!IsWindow(h))
            {
                Widgets.Remove(h);
                throw new IkdRuntimeException("ValueError", $"{what}：控件已销毁");
            }
            return wg;
        }
    }

    private static long Coord(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int");
        long n = v.AsLong;
        if (n < -1_000_000 || n > 1_000_000)
            throw new IkdRuntimeException("ValueError", $"{what} 超出范围（-1000000..1000000）：{n}");
        return n;
    }

    private static int DimOf(Value v, string what)
    {
        long n = Coord(v, what);
        if (n < 1 || n > 32767)
            throw new IkdRuntimeException("ValueError", $"{what} 须在 1..32767，实得 {n}");
        return (int)n;
    }

    private static int DpiOf(IntPtr hwnd)
    {
        try
        {
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi >= 48 && dpi <= 480) return (int)dpi;
        }
        catch (EntryPointNotFoundException) { /* Win10 以前 */ }
        IntPtr screen = GetDC(IntPtr.Zero);
        int dpi2 = screen == IntPtr.Zero ? 96 : GetDeviceCaps(screen, LOGPIXELSY);
        if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
        return dpi2 <= 0 ? 96 : dpi2;
    }

    /// <summary>按磅值造字体；失败回落到系统 GUI 字体。</summary>
    private static IntPtr MakeFont(int dpi, int pt)
    {
        int height = -(int)Math.Round(pt * dpi / 72.0);
        var f = CreateFontW(height, 0, 0, 0, FW_NORMAL, 0, 0, 0,
            DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, 0, FaceName);
        return f;
    }

    private static void ApplyFont(ToufWindow w, IntPtr font)
    {
        SendMessageW(w.Hwnd, WM_SETFONT, font, (IntPtr)1);
        foreach (var child in w.WidgetHwnds)
            if (IsWindow(child)) SendMessageW(child, WM_SETFONT, font, (IntPtr)1);
    }

    // ---------------- 对 ikd 暴露的成员 ----------------

    public static IEnumerable<(string Name, int Arity, NativeFn Fn)> Members
    {
        get
        {
            yield return ("window", 3, WindowImpl);
            yield return ("pump", 0, PumpImpl);
            yield return ("alive", 0, AliveImpl);
            yield return ("close", 1, CloseImpl);
            yield return ("setTitle", 2, SetTitleImpl);
            yield return ("autoClose", 2, AutoCloseImpl);
            yield return ("sleep", 1, SleepImpl);
            yield return ("msgBox", -1, MsgBoxImpl);
            yield return ("font", 2, FontImpl);
            yield return ("measure", 2, MeasureImpl);

            yield return ("label", 6, LabelImpl);
            yield return ("button", 6, ButtonImpl);
            yield return ("input", 6, InputImpl);
            yield return ("password", 6, PasswordImpl);
            yield return ("area", 6, AreaImpl);
            yield return ("check", 6, CheckImpl);
            yield return ("radio", 6, RadioImpl);
            yield return ("group", 6, GroupImpl);
            yield return ("list", 5, ListImpl);
            yield return ("combo", 6, ComboImpl);
            yield return ("progress", 5, ProgressImpl);
            yield return ("slider", 7, SliderImpl);

            yield return ("text", 1, TextImpl);
            yield return ("setText", 2, SetTextImpl);
            yield return ("value", 1, ValueImpl);
            yield return ("setValue", 2, SetValueImpl);
            yield return ("checked", 1, CheckedImpl);
            yield return ("setChecked", 2, SetCheckedImpl);
            yield return ("enabled", 1, EnabledImpl);
            yield return ("setEnabled", 2, SetEnabledImpl);
            yield return ("visible", 1, VisibleImpl);
            yield return ("setVisible", 2, SetVisibleImpl);
            yield return ("place", 5, PlaceImpl);
            yield return ("focus", 1, FocusImpl);

            yield return ("items", 1, ItemsImpl);
            yield return ("item", 2, ItemImpl);
            yield return ("addItem", 2, AddItemImpl);
            yield return ("clearItems", 1, ClearItemsImpl);
            yield return ("selectItem", 2, SelectItemImpl);
            yield return ("selItem", 1, SelItemImpl);

            yield return ("onClick", 2, OnClickImpl);
            yield return ("onChange", 2, OnChangeImpl);
            yield return ("onClose", 2, OnCloseImpl);
            yield return ("every", 3, EveryImpl);
            yield return ("stopTimer", 2, StopTimerImpl);
            yield return ("click", 1, ClickImpl);

            yield return ("openFile", -1, OpenFileImpl);
            yield return ("saveFile", -1, SaveFileImpl);
        }
    }

    // ---------------- 窗口 ----------------

    private static readonly NativeFn WindowImpl = (vm, a) =>
    {
        string title = a[0].ToStr();
        long width = a[1].Kind == ValueKind.Int ? a[1].AsLong : -1;
        long height = a[2].Kind == ValueKind.Int ? a[2].AsLong : -1;
        if (width < 1 || height < 1 || width > 32767 || height > 32767)
            throw new IkdRuntimeException("ValueError", $"window 的宽高须在 1..32767，实得 {width}x{height}");

        EnsureClass();
        var hwnd = CreateWindowExW(
            0, ClassName, title, WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN,
            CW_USEDEFAULT, CW_USEDEFAULT, (int)width, (int)height,
            IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new IkdRuntimeException("WindowError",
                $"创建窗口失败（Win32 错误 {Marshal.GetLastWin32Error()}）——当前环境可能没有可用的桌面会话");

        var w = new ToufWindow
        {
            Hwnd = hwnd,
            Vm = vm,
            Dpi = DpiOf(hwnd),
            Brush = CreateSolidBrush(WindowColor),
        };
        w.Font = MakeFont(w.Dpi, w.FontPt);
        lock (Gate) Windows[hwnd] = w;

        ShowWindow(hwnd, SW_SHOWNORMAL);
        InvalidateRect(hwnd, IntPtr.Zero, true);
        return Value.Of(hwnd.ToInt64());
    };

    private static readonly NativeFn PumpImpl = (_, _) =>
    {
        while (PeekMessageW(out var msg, IntPtr.Zero, 0, 0, 1 /* PM_REMOVE */))
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }
        lock (Gate)
        {
            var dead = new List<IntPtr>();
            foreach (var k in Windows.Keys)
                if (!IsWindow(k)) dead.Add(k);
            foreach (var k in dead) Windows.Remove(k);
            return Value.Of(Windows.Count > 0);
        }
    };

    private static readonly NativeFn AliveImpl = (_, _) =>
    {
        lock (Gate) return Value.Of(Windows.Count > 0);
    };

    // 与 colourfulX 一致：已关闭 / 陌生句柄返回 false，不抛异常
    private static readonly NativeFn CloseImpl = (_, a) =>
    {
        if (a[0].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "close 的句柄必须是 Int");
        var h = new IntPtr(a[0].AsLong);
        if (h == IntPtr.Zero)
            throw new IkdRuntimeException("ValueError", "close 的句柄不能为 0");
        lock (Gate)
        {
            if (!Windows.ContainsKey(h) || !IsWindow(h)) return Value.False;
        }
        DestroyWindow(h);
        lock (Gate) Windows.Remove(h);
        return Value.True;
    };

    private static readonly NativeFn SetTitleImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "setTitle 的句柄");
        SetWindowTextW(w.Hwnd, a[1].ToStr());
        return a[0];
    };

    private static readonly NativeFn AutoCloseImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "autoClose 的句柄");
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "autoClose 的毫秒数必须是 Int");
        long ms = a[1].AsLong;
        if (ms < 1 || ms > 3_600_000)
            throw new IkdRuntimeException("ValueError", $"autoClose 的毫秒数须在 1..3600000，实得 {ms}");
        if (SetTimer(w.Hwnd, (IntPtr)1, (uint)ms, IntPtr.Zero) == IntPtr.Zero)
            throw new IkdRuntimeException("WindowError", "autoClose：SetTimer 失败");
        return a[1];
    };

    private static readonly NativeFn SleepImpl = (_, a) =>
    {
        if (a[0].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "sleep 的毫秒数必须是 Int");
        long ms = a[0].AsLong;
        if (ms < 0 || ms > 60_000)
            throw new IkdRuntimeException("ValueError", $"sleep 的毫秒数须在 0..60000，实得 {ms}");
        if (ms > 0) Thread.Sleep((int)ms);
        return Value.Null;
    };

    private static readonly NativeFn MsgBoxImpl = (_, a) =>
    {
        string title = a.Length > 0 ? a[0].ToStr() : "";
        string text = a.Length > 1 ? a[1].ToStr() : "";
        uint icon = a.Length > 2 ? IconOf(a[2]) : 0x40u;
        long r = MessageBoxW(IntPtr.Zero, text, title, 0x0 | icon);
        return Value.Of(r);
    };

    private static uint IconOf(Value v)
    {
        if (!v.IsStr)
            throw new IkdRuntimeException("TypeError", $"图标必须是 Str，实得 {StdLib.TypeNameOf(v)}");
        return v.AsString.Value.ToLowerInvariant() switch
        {
            "info" or "information" or "" => 0x40u,
            "warning" or "warn" => 0x30u,
            "error" => 0x10u,
            "question" => 0x20u,
            _ => throw new IkdRuntimeException("ValueError",
                $"未知图标 \"{v.AsString.Value}\"（可选 info / warning / error / question）"),
        };
    }

    private static readonly NativeFn FontImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "font 的窗口句柄");
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "font 的字号（磅）必须是 Int");
        long pt = a[1].AsLong;
        if (pt < 6 || pt > 72)
            throw new IkdRuntimeException("ValueError", $"font 的字号须在 6..72，实得 {pt}");
        lock (Gate)
        {
            var old = w.Font;
            w.FontPt = (int)pt;
            w.Font = MakeFont(w.Dpi, w.FontPt);
            ApplyFont(w, w.Font);
            if (old != IntPtr.Zero) DeleteObject(old);
        }
        InvalidateRect(w.Hwnd, IntPtr.Zero, true);
        return a[0];
    };

    private static readonly NativeFn MeasureImpl = (_, a) =>
    {
        string text = a[0].ToStr();
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "measure 的字号（磅）必须是 Int");
        long pt = a[1].AsLong;
        if (pt < 6 || pt > 72)
            throw new IkdRuntimeException("ValueError", $"measure 的字号须在 6..72，实得 {pt}");

        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
            throw new IkdRuntimeException("WindowError", "measure：GetDC 失败");
        int dpi = GetDeviceCaps(screen, LOGPIXELSY);
        if (dpi <= 0) dpi = 96;
        IntPtr font = MakeFont(dpi, (int)pt);
        IntPtr old = font == IntPtr.Zero ? IntPtr.Zero : SelectObject(screen, font);
        GetTextExtentPoint32W(screen, text, text.Length, out var size);
        if (old != IntPtr.Zero) SelectObject(screen, old);
        if (font != IntPtr.Zero) DeleteObject(font);
        ReleaseDC(IntPtr.Zero, screen);

        var m = new IkdMap();
        m.Pairs["width"] = Value.Of((long)size.Cx);
        m.Pairs["height"] = Value.Of((long)size.Cy);
        return Value.OfRef(m);
    };

    // ---------------- 控件创建 ----------------

    private static IntPtr CreateChild(ToufWindow w, string kind,
        string className, string text, uint style, int x, int y, int cw, int ch)
    {
        EnsureClass();
        if (kind is "progress" or "slider") EnsureCommonControls();
        if (!IsWindow(w.Hwnd))
            throw new IkdRuntimeException("ValueError", $"{kind}：窗口已关闭");

        int id;
        lock (Gate) id = w.NextId++;

        var hwnd = CreateWindowExW(0, className, text,
            WS_CHILD | WS_VISIBLE | WS_TABSTOP | style,
            x, y, cw, ch, w.Hwnd, (IntPtr)id, GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new IkdRuntimeException("WindowError",
                $"{kind}：创建控件失败（Win32 错误 {Marshal.GetLastWin32Error()}）");

        var wg = new Widget { Hwnd = hwnd, Win = w.Hwnd, Kind = kind };
        lock (Gate)
        {
            Widgets[hwnd] = wg;
            w.WidgetHwnds.Add(hwnd);
        }
        if (w.Font != IntPtr.Zero) SendMessageW(hwnd, WM_SETFONT, w.Font, (IntPtr)1);
        return hwnd;
    }

    private static readonly NativeFn LabelImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "label 的窗口句柄");
        return Value.Of(CreateChild(w, "label", "STATIC", a[1].ToStr(),
            SS_LEFT | SS_NOPREFIX, (int)Coord(a[2], "label 的 x"), (int)Coord(a[3], "label 的 y"),
            DimOf(a[4], "label 的宽"), DimOf(a[5], "label 的高")).ToInt64());
    };

    private static readonly NativeFn ButtonImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "button 的窗口句柄");
        return Value.Of(CreateChild(w, "button", "BUTTON", a[1].ToStr(),
            BS_PUSHBUTTON, (int)Coord(a[2], "button 的 x"), (int)Coord(a[3], "button 的 y"),
            DimOf(a[4], "button 的宽"), DimOf(a[5], "button 的高")).ToInt64());
    };

    private static readonly NativeFn InputImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "input 的窗口句柄");
        return Value.Of(CreateChild(w, "input", "EDIT", a[1].ToStr(),
            ES_LEFT | ES_AUTOHSCROLL | WS_BORDER, (int)Coord(a[2], "input 的 x"), (int)Coord(a[3], "input 的 y"),
            DimOf(a[4], "input 的宽"), DimOf(a[5], "input 的高")).ToInt64());
    };

    private static readonly NativeFn PasswordImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "password 的窗口句柄");
        return Value.Of(CreateChild(w, "password", "EDIT", a[1].ToStr(),
            ES_LEFT | ES_AUTOHSCROLL | ES_PASSWORD | WS_BORDER,
            (int)Coord(a[2], "password 的 x"), (int)Coord(a[3], "password 的 y"),
            DimOf(a[4], "password 的宽"), DimOf(a[5], "password 的高")).ToInt64());
    };

    private static readonly NativeFn AreaImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "area 的窗口句柄");
        return Value.Of(CreateChild(w, "area", "EDIT", a[1].ToStr(),
            ES_LEFT | ES_MULTILINE | ES_WANTRETURN | WS_VSCROLL | WS_BORDER,
            (int)Coord(a[2], "area 的 x"), (int)Coord(a[3], "area 的 y"),
            DimOf(a[4], "area 的宽"), DimOf(a[5], "area 的高")).ToInt64());
    };

    private static readonly NativeFn CheckImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "check 的窗口句柄");
        return Value.Of(CreateChild(w, "check", "BUTTON", a[1].ToStr(),
            BS_AUTOCHECKBOX, (int)Coord(a[2], "check 的 x"), (int)Coord(a[3], "check 的 y"),
            DimOf(a[4], "check 的宽"), DimOf(a[5], "check 的高")).ToInt64());
    };

    private static readonly NativeFn RadioImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "radio 的窗口句柄");
        // 同窗口的连续单选框构成一组：只有第一个带 WS_GROUP（组首）
        uint extra = 0;
        lock (Gate)
        {
            if (!w.HasRadio) { extra = WS_GROUP; w.HasRadio = true; }
        }
        return Value.Of(CreateChild(w, "radio", "BUTTON", a[1].ToStr(),
            BS_AUTORADIOBUTTON | extra, (int)Coord(a[2], "radio 的 x"), (int)Coord(a[3], "radio 的 y"),
            DimOf(a[4], "radio 的宽"), DimOf(a[5], "radio 的高")).ToInt64());
    };

    private static readonly NativeFn GroupImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "group 的窗口句柄");
        return Value.Of(CreateChild(w, "group", "BUTTON", a[1].ToStr(),
            BS_GROUPBOX, (int)Coord(a[2], "group 的 x"), (int)Coord(a[3], "group 的 y"),
            DimOf(a[4], "group 的宽"), DimOf(a[5], "group 的高")).ToInt64());
    };

    private static readonly NativeFn ListImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "list 的窗口句柄");
        return Value.Of(CreateChild(w, "list", "LISTBOX", "",
            LBS_NOTIFY | LBS_NOINTEGRALHEIGHT | WS_VSCROLL | WS_BORDER,
            (int)Coord(a[1], "list 的 x"), (int)Coord(a[2], "list 的 y"),
            DimOf(a[3], "list 的宽"), DimOf(a[4], "list 的高")).ToInt64());
    };

    private static readonly NativeFn ComboImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "combo 的窗口句柄");
        var hwnd = CreateChild(w, "combo", "COMBOBOX", "",
            CBS_DROPDOWNLIST | CBS_HASSTRINGS | WS_VSCROLL,
            (int)Coord(a[2], "combo 的 x"), (int)Coord(a[3], "combo 的 y"),
            DimOf(a[4], "combo 的宽"), DimOf(a[5], "combo 的高"));
        AddItemsToCombo(hwnd, a[1]);
        return Value.Of(hwnd.ToInt64());
    };

    private static readonly NativeFn ProgressImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "progress 的窗口句柄");
        return Value.Of(CreateChild(w, "progress", "msctls_progress32", "",
            0, (int)Coord(a[1], "progress 的 x"), (int)Coord(a[2], "progress 的 y"),
            DimOf(a[3], "progress 的宽"), DimOf(a[4], "progress 的高")).ToInt64());
    };

    private static readonly NativeFn SliderImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "slider 的窗口句柄");
        long min = a[1].Kind == ValueKind.Int ? a[1].AsLong : 0;
        long max = a[2].Kind == ValueKind.Int ? a[2].AsLong : 100;
        if (max <= min)
            throw new IkdRuntimeException("ValueError", $"slider 的 max 必须大于 min，实得 {min}..{max}");
        if (min < 0 || max > 32767)
            throw new IkdRuntimeException("ValueError", $"slider 的范围须在 0..32767，实得 {min}..{max}");
        var hwnd = CreateChild(w, "slider", "msctls_trackbar32", "",
            TBS_AUTOTICKS | TBS_HORZ,
            (int)Coord(a[3], "slider 的 x"), (int)Coord(a[4], "slider 的 y"),
            DimOf(a[5], "slider 的宽"), DimOf(a[6], "slider 的高"));
        SendMessageW(hwnd, TBM_SETRANGE, (IntPtr)1, (IntPtr)((max << 16) | min));
        SendMessageW(hwnd, TBM_SETPOS, (IntPtr)1, (IntPtr)min);
        return Value.Of(hwnd.ToInt64());
    };

    // ---------------- 文本 / 数值 ----------------

    private static readonly NativeFn TextImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "text 的控件句柄");
        int len = GetWindowTextLengthW(wg.Hwnd);
        var sb = new StringBuilder(len + 1);
        GetWindowTextW(wg.Hwnd, sb, sb.Capacity);
        return Value.OfStr(sb.ToString());
    };

    private static readonly NativeFn SetTextImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "setText 的控件句柄");
        SetWindowTextW(wg.Hwnd, a[1].ToStr());
        return a[0];
    };

    private static readonly NativeFn ValueImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "value 的控件句柄");
        return Value.Of(wg.Kind switch
        {
            "progress" => SendMessageW(wg.Hwnd, PBM_GETPOS, IntPtr.Zero, IntPtr.Zero).ToInt64(),
            "slider" => SendMessageW(wg.Hwnd, TBM_GETPOS, IntPtr.Zero, IntPtr.Zero).ToInt64(),
            "combo" => SendMessageW(wg.Hwnd, CB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt64(),
            "list" => SendMessageW(wg.Hwnd, LB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt64(),
            _ => throw new IkdRuntimeException("TypeError",
                $"value 只适用于 progress / slider / combo / list，实得 {wg.Kind}"),
        });
    };

    private static readonly NativeFn SetValueImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "setValue 的控件句柄");
        long n = Coord(a[1], "setValue 的值");
        switch (wg.Kind)
        {
            case "progress":
                if (n < 0 || n > 100)
                    throw new IkdRuntimeException("ValueError", $"progress 的值须在 0..100，实得 {n}");
                SendMessageW(wg.Hwnd, PBM_SETPOS, (IntPtr)n, IntPtr.Zero);
                break;
            case "slider":
                SendMessageW(wg.Hwnd, TBM_SETPOS, (IntPtr)1, (IntPtr)n);
                break;
            case "combo":
                SendMessageW(wg.Hwnd, CB_SETCURSEL, (IntPtr)n, IntPtr.Zero);
                break;
            case "list":
                SendMessageW(wg.Hwnd, LB_SETCURSEL, (IntPtr)n, IntPtr.Zero);
                break;
            default:
                throw new IkdRuntimeException("TypeError",
                    $"setValue 只适用于 progress / slider / combo / list，实得 {wg.Kind}");
        }
        return a[0];
    };

    private static readonly NativeFn CheckedImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "checked 的控件句柄");
        if (wg.Kind is not ("check" or "radio"))
            throw new IkdRuntimeException("TypeError", $"checked 只适用于 check / radio，实得 {wg.Kind}");
        long state = SendMessageW(wg.Hwnd, BM_GETCHECK, IntPtr.Zero, IntPtr.Zero).ToInt64();
        return Value.Of(state == BST_CHECKED);
    };

    private static readonly NativeFn SetCheckedImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "setChecked 的控件句柄");
        if (wg.Kind is not ("check" or "radio"))
            throw new IkdRuntimeException("TypeError", $"setChecked 只适用于 check / radio，实得 {wg.Kind}");
        bool on = a[1].Truthy;
        SendMessageW(wg.Hwnd, BM_SETCHECK, (IntPtr)(on ? BST_CHECKED : 0), IntPtr.Zero);
        return a[0];
    };

    // ---------------- 状态 ----------------

    private static readonly NativeFn EnabledImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "enabled 的控件句柄");
        return Value.Of(IsWindowEnabled(wg.Hwnd));
    };

    private static readonly NativeFn SetEnabledImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "setEnabled 的控件句柄");
        EnableWindow(wg.Hwnd, a[1].Truthy);
        return a[0];
    };

    private static readonly NativeFn VisibleImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "visible 的控件句柄");
        return Value.Of(IsWindowVisible(wg.Hwnd));
    };

    private static readonly NativeFn SetVisibleImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "setVisible 的控件句柄");
        ShowWindow(wg.Hwnd, a[1].Truthy ? SW_SHOW : SW_HIDE);
        return a[0];
    };

    private static readonly NativeFn PlaceImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "place 的控件句柄");
        int x = (int)Coord(a[1], "place 的 x"), y = (int)Coord(a[2], "place 的 y");
        int cw = DimOf(a[3], "place 的宽"), ch = DimOf(a[4], "place 的高");
        MoveWindow(wg.Hwnd, x, y, cw, ch, true);
        return a[0];
    };

    private static readonly NativeFn FocusImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "focus 的控件句柄");
        SetFocus(wg.Hwnd);
        return a[0];
    };

    // ---------------- 列表项 ----------------

    private static void AddItemsToCombo(IntPtr hwnd, Value items)
    {
        if (items.AsRef is not IkdList list)
            throw new IkdRuntimeException("TypeError", "combo 的 items 必须是 List");
        foreach (var it in list.Items)
            SendMessageW(hwnd, CB_ADDSTRING, IntPtr.Zero, it.ToStr());
    }

    private static readonly NativeFn AddItemImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "addItem 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"addItem 只适用于 combo / list，实得 {wg.Kind}");
        if (wg.Kind == "combo") SendMessageW(wg.Hwnd, CB_ADDSTRING, IntPtr.Zero, a[1].ToStr());
        else SendMessageW(wg.Hwnd, LB_ADDSTRING, IntPtr.Zero, a[1].ToStr());
        return a[0];
    };

    private static readonly NativeFn ClearItemsImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "clearItems 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"clearItems 只适用于 combo / list，实得 {wg.Kind}");
        if (wg.Kind == "combo") SendMessageW(wg.Hwnd, CB_RESETCONTENT, IntPtr.Zero, IntPtr.Zero);
        else SendMessageW(wg.Hwnd, LB_RESETCONTENT, IntPtr.Zero, IntPtr.Zero);
        return a[0];
    };

    private static readonly NativeFn ItemsImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "items 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"items 只适用于 combo / list，实得 {wg.Kind}");
        long count = wg.Kind == "combo"
            ? SendMessageW(wg.Hwnd, CB_GETCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt64()
            : SendMessageW(wg.Hwnd, LB_GETCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt64();
        var result = new List<Value>();
        for (long i = 0; i < count; i++)
            result.Add(Value.OfStr(ItemText(wg, i)));
        return Value.OfRef(new IkdList(result));
    };

    private static string ItemText(Widget wg, long i)
    {
        long len = wg.Kind == "combo"
            ? SendMessageW(wg.Hwnd, CB_GETLBTEXTLEN, (IntPtr)i, IntPtr.Zero).ToInt64()
            : SendMessageW(wg.Hwnd, LB_GETTEXTLEN, (IntPtr)i, IntPtr.Zero).ToInt64();
        if (len < 0)
            throw new IkdRuntimeException("ValueError", $"item：序号 {i} 越界");
        var sb = new StringBuilder((int)len + 1);
        if (wg.Kind == "combo") SendMessageW(wg.Hwnd, CB_GETLBTEXT, (IntPtr)i, sb);
        else SendMessageW(wg.Hwnd, LB_GETTEXT, (IntPtr)i, sb);
        return sb.ToString();
    }

    private static readonly NativeFn ItemImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "item 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"item 只适用于 combo / list，实得 {wg.Kind}");
        long i = Coord(a[1], "item 的序号");
        if (i < 0)
            throw new IkdRuntimeException("ValueError", $"item 的序号不能为负，实得 {i}");
        return Value.OfStr(ItemText(wg, i));
    };

    private static readonly NativeFn SelectItemImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "selectItem 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"selectItem 只适用于 combo / list，实得 {wg.Kind}");
        long i = Coord(a[1], "selectItem 的序号");
        if (wg.Kind == "combo") SendMessageW(wg.Hwnd, CB_SETCURSEL, (IntPtr)i, IntPtr.Zero);
        else SendMessageW(wg.Hwnd, LB_SETCURSEL, (IntPtr)i, IntPtr.Zero);
        return a[0];
    };

    private static readonly NativeFn SelItemImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "selItem 的控件句柄");
        if (wg.Kind is not ("combo" or "list"))
            throw new IkdRuntimeException("TypeError", $"selItem 只适用于 combo / list，实得 {wg.Kind}");
        return Value.Of(wg.Kind == "combo"
            ? SendMessageW(wg.Hwnd, CB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt64()
            : SendMessageW(wg.Hwnd, LB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt64());
    };

    // ---------------- 事件 ----------------

    private static void RequireCallable(Value fn, string what)
    {
        if (fn.AsRef is not IkdClosure and not IkdNativeFn and not IkdBoundMethod)
            throw new IkdRuntimeException("TypeError", $"{what} 的回调必须是函数");
    }

    private static void Bind(Value handle, string ev, Value fn, string what)
    {
        var wg = WidgetOf(handle, what + " 的控件句柄");
        RequireCallable(fn, what);
        lock (Gate) wg.Handlers[ev] = fn;
    }

    private static readonly NativeFn OnClickImpl = (_, a) =>
    {
        Bind(a[0], "click", a[1], "onClick");
        return a[0];
    };

    private static readonly NativeFn OnChangeImpl = (_, a) =>
    {
        Bind(a[0], "change", a[1], "onChange");
        return a[0];
    };

    private static readonly NativeFn OnCloseImpl = (_, a) =>
    {
        var w = WindowOf(a[0], "onClose 的窗口句柄");
        RequireCallable(a[1], "onClose");
        lock (Gate) w.CloseHandler = a[1];
        return a[0];
    };

    private static readonly NativeFn EveryImpl = (vm, a) =>
    {
        var w = WindowOf(a[0], "every 的窗口句柄");
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "every 的毫秒数必须是 Int");
        long ms = a[1].AsLong;
        if (ms < 1 || ms > 3_600_000)
            throw new IkdRuntimeException("ValueError", $"every 的毫秒数须在 1..3600000，实得 {ms}");
        RequireCallable(a[2], "every");
        int id;
        lock (Gate)
        {
            id = 2;
            while (w.Timers.ContainsKey(id)) id++;
            if (SetTimer(w.Hwnd, (IntPtr)id, (uint)ms, IntPtr.Zero) == IntPtr.Zero)
                throw new IkdRuntimeException("WindowError", "every：SetTimer 失败");
            w.Timers[id] = a[2];
        }
        return Value.Of((long)id);
    };

    // 幂等：窗口已关 / 定时器已不在，都静默成功（典型用法是循环退出后再收尾）
    private static readonly NativeFn StopTimerImpl = (_, a) =>
    {
        if (a[0].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "stopTimer 的窗口句柄必须是 Int");
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "stopTimer 的定时器 id 必须是 Int");
        long id = a[1].AsLong;
        if (id == 1)
            throw new IkdRuntimeException("ValueError", "stopTimer：1 是 autoClose 专用定时器，请用 close 关窗");
        var h = new IntPtr(a[0].AsLong);
        lock (Gate)
        {
            if (Windows.TryGetValue(h, out var w) && w.Timers.Remove((int)id))
                KillTimer(h, (IntPtr)id);
        }
        return a[0];
    };

    private static readonly NativeFn ClickImpl = (_, a) =>
    {
        var wg = WidgetOf(a[0], "click 的控件句柄");
        if (wg.Kind is not ("button" or "check" or "radio"))
            throw new IkdRuntimeException("TypeError", $"click 只适用于 button / check / radio，实得 {wg.Kind}");
        SendMessageW(wg.Hwnd, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
        return a[0];
    };

    // ---------------- 文件对话框 ----------------

    private static string FilterOf(Value v)
    {
        string f = v.IsStr ? v.AsString.Value : "";
        if (string.IsNullOrWhiteSpace(f)) f = "所有文件|*.*";
        var sb = new StringBuilder();
        foreach (var part in f.Split('|'))
        {
            sb.Append(part);
            sb.Append('\0');
        }
        sb.Append('\0');
        return sb.ToString();
    }

    private static string ShowFileDialog(Value[] a, bool save, string what)
    {
        string title = a.Length > 0 ? a[0].ToStr() : (save ? "保存" : "打开");
        string filter = a.Length > 1 ? FilterOf(a[1]) : FilterOf(Value.Null);
        var buf = new StringBuilder(1024);
        var ofn = new OPENFILENAMEW
        {
            StructSize = Marshal.SizeOf<OPENFILENAMEW>(),
            Filter = filter,
            FilterIndex = 1,
            File = buf,
            MaxFile = buf.Capacity,
            Title = title,
            Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST
                    | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
        };
        bool ok = save ? GetSaveFileNameW(ref ofn) : GetOpenFileNameW(ref ofn);
        if (!ok) return "";
        return buf.ToString();
    }

    private static readonly NativeFn OpenFileImpl = (_, a) => Value.OfStr(ShowFileDialog(a, false, "openFile"));
    private static readonly NativeFn SaveFileImpl = (_, a) => Value.OfStr(ShowFileDialog(a, true, "saveFile"));

    /// <summary>测试诊断用：当前存活窗口数。</summary>
    public static int DebugWindowCount { get { lock (Gate) return Windows.Count; } }

    /// <summary>测试诊断用：当前存活控件数。</summary>
    public static int DebugWidgetCount { get { lock (Gate) return Widgets.Count; } }
}
