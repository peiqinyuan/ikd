using System.Runtime.InteropServices;

namespace Ikd.Runtime;

/// <summary>
/// std.colourfulX —— ikd 图形库（Windows 桌面，零第三方依赖，纯 Win32 P/Invoke）。
///
/// 窗口：messageBox / create / pump / close / autoClose / setTitle / alive / sleepMs
/// 绘制（双缓冲）：beginPaint / setColor / fillRect / drawText / drawLine / endPaint / invalidate
/// 几何：getSize / setSize / move / getPosition
/// 事件：onClose / onKey / onChar / onMouse / onResize / onPaint / requestClose
/// 颜色：rgb / hex / components / red / green / blue，以及 RED..DARK 调色板常量
///
/// 约束：窗口必须在创建它的线程上 pump；ikd VM 单线程，天然满足。
/// </summary>
public static class ColourfulX
{
    // ---------------- Win32 ----------------

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // 委托必须长期存活，否则 GC 回收后回调崩溃
    private static readonly WndProc WndProcDelegate = WndProcImpl;

    private const uint WM_DESTROY = 0x0002;
    private const uint WM_SIZE = 0x0005;
    private const uint WM_PAINT = 0x000F;
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_ERASEBKGND = 0x0014;
    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_CHAR = 0x0102;
    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONDOWN = 0x0204;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_MBUTTONDOWN = 0x0207;
    private const uint WM_MBUTTONUP = 0x0208;
    private const uint WM_TIMER = 0x0113;
    private const int CW_USEDEFAULT = unchecked((int)0x80000000);
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
    private const int SW_SHOWNORMAL = 1;
    private const int IDC_ARROW = 32512;
    private const int COLOR_WINDOW = 5;

    private const string ClassName = "ikd.colourfulX.v1";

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

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassW(ref WNDCLASSW wc);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetWindowTextW(IntPtr hwnd, string text);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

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
    private static extern IntPtr LoadCursorW(IntPtr instance, int cursorId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? name);

    private static IntPtr WndProcImpl(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case WM_TIMER:
                KillTimer(hwnd, wParam);
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case WM_CLOSE:
            {
                // 回调（收一个事件参数，如 "user"）返回 false 可拦截关闭；否则销毁窗口
                var r = Fire(hwnd, "close", new[] { Value.OfStr("user") });
                if (r is Value v && !v.Truthy) return IntPtr.Zero;
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            }
            case WM_KEYDOWN:
                Fire(hwnd, "key", new[] { Value.Of(wParam.ToInt64()) });
                return IntPtr.Zero;
            case WM_CHAR:
                Fire(hwnd, "char", new[] { Value.Of(wParam.ToInt64()) });
                return IntPtr.Zero;
            case WM_MOUSEMOVE:
            case WM_LBUTTONDOWN:
            case WM_LBUTTONUP:
            case WM_RBUTTONDOWN:
            case WM_RBUTTONUP:
            case WM_MBUTTONDOWN:
            case WM_MBUTTONUP:
            {
                // lParam：低 16 位 x（有符号），高 16 位 y（有符号）
                long raw = lParam.ToInt64();
                long x = unchecked((short)(raw & 0xFFFF));
                long y = unchecked((short)((raw >> 16) & 0xFFFF));
                long button = msg switch
                {
                    WM_LBUTTONDOWN or WM_LBUTTONUP => 1,
                    WM_RBUTTONDOWN or WM_RBUTTONUP => 2,
                    WM_MBUTTONDOWN or WM_MBUTTONUP => 3,
                    _ => 0,
                };
                string action = msg switch
                {
                    WM_MOUSEMOVE => "move",
                    WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN => "down",
                    _ => "up",
                };
                var ev = new IkdMap();
                ev.Pairs["x"] = Value.Of(x);
                ev.Pairs["y"] = Value.Of(y);
                ev.Pairs["button"] = Value.Of(button);
                ev.Pairs["action"] = Value.OfStr(action);
                Fire(hwnd, "mouse", new[] { Value.OfRef(ev) });
                return IntPtr.Zero;
            }
            case WM_ERASEBKGND:
                // 双缓冲自管背景（缓冲初始为白色），禁用系统擦除以消除闪烁
                return (IntPtr)1;
            case WM_SIZE:
            {
                if (wParam.ToInt64() == 1 /* SIZE_MINIMIZED */) return IntPtr.Zero;
                long raw = lParam.ToInt64();
                long cw = unchecked((short)(raw & 0xFFFF));
                long ch = unchecked((short)((raw >> 16) & 0xFFFF));
                EnsureBuffer(hwnd, (int)cw, (int)ch);
                BlitBuffer(hwnd);
                Fire(hwnd, "resize", new[] { Value.Of(cw), Value.Of(ch) });
                return IntPtr.Zero;
            }
            case WM_PAINT:
            {
                // 验证更新区域（止住 WM_PAINT 风暴），再贴缓冲、再触发 onPaint。
                // 不用 BeginPaint/EndPaint：其 PAINTSTRUCT 含数组字段，在 native
                // 回调边界内 marshal 有风险。
                ValidateRect(hwnd, IntPtr.Zero);
                BlitBuffer(hwnd);
                Fire(hwnd, "paint", new[] { Value.Of(hwnd.ToInt64()) });
                return IntPtr.Zero;
            }
            case WM_DESTROY:
                lock (Gate) { Windows.Remove(hwnd); Handlers.Remove(hwnd); DestroyBuffer(hwnd); }
                return IntPtr.Zero;
            default:
                return DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    // ---------------- 状态 ----------------

    private static readonly object Gate = new();
    private static bool _classRegistered;
    private static readonly Dictionary<IntPtr, byte> Windows = new();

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
                Background = (IntPtr)(COLOR_WINDOW + 1),
                MenuName = null,
                ClassName = ClassName,
            };
            if (RegisterClassW(ref wc) == 0)
                throw new IkdRuntimeException("WindowError", $"注册窗口类失败（Win32 错误 {Marshal.GetLastWin32Error()}）");
            _classRegistered = true;
        }
    }

    private static IntPtr HandleOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int 窗口句柄");
        var h = new IntPtr(v.AsLong);
        if (h == IntPtr.Zero)
            throw new IkdRuntimeException("ValueError", $"{what} 不能为 0");
        return h;
    }

    // ---------------- 对 ikd 暴露的成员 ----------------

    public static IEnumerable<(string Name, int Arity, NativeFn Fn)> Members
    {
        get
        {
            yield return ("messageBox", -1, MessageBoxImpl);
            yield return ("create", 3, CreateImpl);
            yield return ("pump", 0, PumpImpl);
            yield return ("close", 1, CloseImpl);
            yield return ("autoClose", 2, AutoCloseImpl);
            yield return ("setTitle", 2, SetTitleImpl);
            yield return ("alive", 0, AliveImpl);
            yield return ("sleepMs", 1, SleepMsImpl);
            yield return ("beginPaint", 1, BeginPaintImpl);
            yield return ("setColor", 2, SetColorImpl);
            yield return ("fillRect", 5, FillRectImpl);
            yield return ("drawText", 4, DrawTextImpl);
            yield return ("drawLine", 5, DrawLineImpl);
            yield return ("endPaint", 1, EndPaintImpl);
            yield return ("invalidate", 1, InvalidateImpl);
            yield return ("getSize", 1, GetSizeImpl);
            yield return ("setSize", 3, SetSizeImpl);
            yield return ("move", 3, MoveImpl);
            yield return ("getPosition", 1, GetPositionImpl);
            yield return ("onClose", 2, OnCloseImpl);
            yield return ("onKey", 2, OnKeyImpl);
            yield return ("onChar", 2, OnCharImpl);
            yield return ("onMouse", 2, OnMouseImpl);
            yield return ("onResize", 2, OnResizeImpl);
            yield return ("onPaint", 2, OnPaintImpl);
            yield return ("requestClose", 1, RequestCloseImpl);
            yield return ("rgb", 3, RgbImpl);
            yield return ("hex", 1, HexImpl);
            yield return ("components", 1, ComponentsImpl);
            yield return ("red", 1, RedImpl);
            yield return ("green", 1, GreenImpl);
            yield return ("blue", 1, BlueImpl);
        }
    }

    /// <summary>常用调色板常量（0xRRGGBB）。</summary>
    public static IEnumerable<(string Name, Value Val)> Constants
    {
        get
        {
            yield return ("RED", Value.Of(0xE74C3CL));
            yield return ("ORANGE", Value.Of(0xE67E22L));
            yield return ("YELLOW", Value.Of(0xF1C40FL));
            yield return ("GREEN", Value.Of(0x2ECC71L));
            yield return ("TEAL", Value.Of(0x1ABCL));
            yield return ("BLUE", Value.Of(0x3498DBL));
            yield return ("PURPLE", Value.Of(0x9B59B6L));
            yield return ("PINK", Value.Of(0xFF6B9DL));
            yield return ("WHITE", Value.Of(0xFFFFFFL));
            yield return ("BLACK", Value.Of(0x000000L));
            yield return ("GRAY", Value.Of(0x95A5A6L));
            yield return ("DARK", Value.Of(0x2C3E50L));
        }
    }

    private static readonly NativeFn SleepMsImpl = (_, a) =>
    {
        if (a[0].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "sleepMs 的毫秒数必须是 Int");
        long ms = a[0].AsLong;
        if (ms < 0 || ms > 60_000)
            throw new IkdRuntimeException("ValueError", $"sleepMs 的毫秒数须在 0..60000，实得 {ms}");
        if (ms > 0) Thread.Sleep((int)ms);
        return Value.Null;
    };

    // ---------------- 绘制（GDI，立即模式） ----------------
    //
    // 用法：帧循环里 beginPaint → setColor/fillRect/drawText/drawLine → endPaint。
    // DC 是即时取的（GetDC），窗口被系统重绘（移动/遮挡/resize）后内容会丢，
    // 帧循环每帧重画即可；invalidate 可主动触发一次重绘。
    // 颜色统一用 0xRRGGBB（Int），内部转 Windows 的 COLORREF(0x00BBGGRR)。

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern uint SetDCBrushColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll")] private static extern uint SetDCPenColor(IntPtr hdc, uint color);
    [DllImport("user32.dll")] private static extern int FillRect(IntPtr hdc, ref RECT rect, IntPtr brush);
    [DllImport("user32.dll")] private static extern int FrameRect(IntPtr hdc, ref RECT rect, IntPtr brush);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr hdc, uint color);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool TextOutW(IntPtr hdc, int x, int y, string text, int len);
    [DllImport("gdi32.dll")] private static extern bool MoveToEx(IntPtr hdc, int x, int y, IntPtr prev);
    [DllImport("gdi32.dll")] private static extern bool LineTo(IntPtr hdc, int x, int y);

    // 双缓冲
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int dx, int dy, int w, int h, IntPtr src, int sx, int sy, uint rop);

    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRect(ref RECT rect, uint style, bool menu);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private const int STOCK_WHITE_BRUSH = 0;
    private const uint SRCCOPY = 0x00CC0020;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4;

    private const int STOCK_DC_BRUSH = 18;
    private const int STOCK_DC_PEN = 19;
    private const int STOCK_DEFAULT_GUI_FONT = 17;
    private const int BKMODE_TRANSPARENT = 1;
    private const long COLOR_MAX = 0xFFFFFF;

    /// <summary>每窗口的离屏缓冲（双缓冲）。</summary>
    private sealed class WinBuffer
    {
        public IntPtr MemDC;
        public IntPtr MemBmp;
        public int W, H;
    }

    private static readonly Dictionary<IntPtr, WinBuffer> Buffers = new();

    /// <summary>确保窗口缓冲与客户区一致；尺寸不同或不存在则重建（新缓冲填白）。</summary>
    private static void EnsureBuffer(IntPtr hwnd, int w, int h)
    {
        lock (Gate)
        {
            if (Buffers.TryGetValue(hwnd, out var b) && b.W == w && b.H == h) return;
            if (w <= 0 || h <= 0) return;
            DestroyBufferNoLock(hwnd);

            IntPtr screen = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(screen);
            IntPtr bmp = CreateCompatibleBitmap(screen, w, h);
            ReleaseDC(IntPtr.Zero, screen);
            if (mem == IntPtr.Zero || bmp == IntPtr.Zero)
            {
                if (mem != IntPtr.Zero) DeleteDC(mem);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                throw new IkdRuntimeException("WindowError", "创建离屏缓冲失败");
            }
            SelectObject(mem, bmp);
            SelectObject(mem, GetStockObject(STOCK_DC_BRUSH));
            SelectObject(mem, GetStockObject(STOCK_DC_PEN));
            SelectObject(mem, GetStockObject(STOCK_DEFAULT_GUI_FONT));
            SetBkMode(mem, BKMODE_TRANSPARENT);
            // 初始填白（与经典窗口背景一致）
            var rc = new RECT { Left = 0, Top = 0, Right = w, Bottom = h };
            FillRect(mem, ref rc, GetStockObject(STOCK_WHITE_BRUSH));
            Buffers[hwnd] = new WinBuffer { MemDC = mem, MemBmp = bmp, W = w, H = h };
        }
    }

    private static void DestroyBufferNoLock(IntPtr hwnd)
    {
        if (!Buffers.TryGetValue(hwnd, out var b)) return;
        Buffers.Remove(hwnd);
        DeleteDC(b.MemDC);      // DC 删除时位图自动解选
        DeleteObject(b.MemBmp);
    }

    private static void DestroyBuffer(IntPtr hwnd) => DestroyBufferNoLock(hwnd);

    /// <summary>把缓冲贴到窗口客户区。窗口已关 / 无缓冲 / 尺寸为 0 时静默跳过。</summary>
    private static void BlitBuffer(IntPtr hwnd)
    {
        IntPtr mem, w, h;
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd)) return;
            if (!Buffers.TryGetValue(hwnd, out var b)) return;
            mem = b.MemDC; w = b.W; h = b.H;
        }
        if (w <= 0 || h <= 0) return;
        IntPtr hdc = GetDC(hwnd);
        if (hdc == IntPtr.Zero) return;
        BitBlt(hdc, 0, 0, (int)w, (int)h, mem, 0, 0, SRCCOPY);
        ReleaseDC(hwnd, hdc);
    }

    /// <summary>取窗口的缓冲 DC（绘图目标）；窗口已关抛错。</summary>
    private static IntPtr BufferDCOf(Value v, string what)
    {
        var hwnd = HandleOf(v, what);
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", $"{what}：窗口已关闭");
            if (!Buffers.TryGetValue(hwnd, out var b))
                throw new IkdRuntimeException("ValueError", $"{what}：窗口缓冲不可用");
            return b.MemDC;
        }
    }

    /// <summary>每窗口的事件回调表（回调闭包 + 注册时所在的 VM）。</summary>
    private sealed class WinHandlers
    {
        public Vm Vm = null!;
        public readonly Dictionary<string, Value> Map = new(StringComparer.Ordinal);
    }

    private static readonly Dictionary<IntPtr, WinHandlers> Handlers = new();

    /// <summary>
    /// 触发窗口事件回调。异常一律吞掉——异常不能穿越 Win32 回调边界（会崩进程）。
    /// 返回回调返回值；无回调 / 回调抛错返回 null。
    /// </summary>
    private static Value? Fire(IntPtr hwnd, string ev, Value[] args)
    {
        Vm vm;
        Value fn;
        lock (Gate)
        {
            if (!Handlers.TryGetValue(hwnd, out var h)) return null;
            if (!h.Map.TryGetValue(ev, out fn)) return null;
            vm = h.Vm;
        }
        try { return vm.Invoke(fn, args); }
        catch { return null; }
    }

    private static void RegisterHandler(Vm vm, IntPtr hwnd, string ev, Value fn)
    {
        if (fn.AsRef is not IkdClosure and not IkdNativeFn and not IkdBoundMethod)
            throw new IkdRuntimeException("TypeError", $"on{char.ToUpperInvariant(ev[0])}{ev.Substring(1)} 的回调必须是函数");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", $"on{ev}：窗口已关闭");
            if (!Handlers.TryGetValue(hwnd, out var h))
            {
                h = new WinHandlers { Vm = vm };
                Handlers[hwnd] = h;
            }
            h.Map[ev] = fn;
        }
    }

    private static readonly NativeFn OnCloseImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onClose 的句柄"), "close", a[1]);
        return a[0];
    };

    private static readonly NativeFn OnKeyImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onKey 的句柄"), "key", a[1]);
        return a[0];
    };

    private static readonly NativeFn OnCharImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onChar 的句柄"), "char", a[1]);
        return a[0];
    };

    private static readonly NativeFn OnMouseImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onMouse 的句柄"), "mouse", a[1]);
        return a[0];
    };

    private static readonly NativeFn OnResizeImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onResize 的句柄"), "resize", a[1]);
        return a[0];
    };

    private static readonly NativeFn OnPaintImpl = (vm, a) =>
    {
        RegisterHandler(vm, HandleOf(a[0], "onPaint 的句柄"), "paint", a[1]);
        return a[0];
    };

    /// <summary>程序化请求关闭（等价点 X）：走 WM_CLOSE，可被 onClose 回调拦截。</summary>
    private static readonly NativeFn RequestCloseImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "requestClose 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "requestClose：窗口已关闭");
        }
        PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        return a[0];
    };

    // ---------------- 颜色工具 ----------------

    private static readonly NativeFn RgbImpl = (_, a) =>
    {
        long r = ByteOf(a[0], "rgb 的红分量"), g = ByteOf(a[1], "rgb 的绿分量"), b = ByteOf(a[2], "rgb 的蓝分量");
        return Value.Of((r << 16) | (g << 8) | b);
    };

    private static readonly NativeFn HexImpl = (_, a) =>
    {
        if (!a[0].IsStr)
            throw new IkdRuntimeException("TypeError", $"hex 的参数必须是 Str，实得 {StdLib.TypeNameOf(a[0])}");
        string s = a[0].AsString.Value.Trim();
        if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
        if (s.Length == 3)
        {
            // #F80 → #FF8800
            s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
        }
        if (s.Length != 6)
            throw new IkdRuntimeException("ValueError", $"hex 需要 6 位十六进制（如 \"#FF8800\" 或 \"F80\"），实得 \"{a[0].ToStr()}\"");
        long v = 0;
        foreach (var ch in s)
        {
            int d = ch switch
            {
                >= '0' and <= '9' => ch - '0',
                >= 'a' and <= 'f' => ch - 'a' + 10,
                >= 'A' and <= 'F' => ch - 'A' + 10,
                _ => -1,
            };
            if (d < 0)
                throw new IkdRuntimeException("ValueError", $"hex 含非十六进制字符 \"{ch}\"");
            v = (v << 4) | d;
        }
        return Value.Of(v);
    };

    private static long ColorOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int 颜色（0xRRGGBB）");
        long c = v.AsLong;
        if (c < 0 || c > COLOR_MAX)
            throw new IkdRuntimeException("ValueError", $"{what} 须在 0..0xFFFFFF，实得 0x{c:X}");
        return c;
    }

    private static long ByteOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int");
        long n = v.AsLong;
        if (n < 0 || n > 255)
            throw new IkdRuntimeException("ValueError", $"{what} 须在 0..255，实得 {n}");
        return n;
    }

    private static readonly NativeFn ComponentsImpl = (_, a) =>
    {
        long c = ColorOf(a[0], "components 的颜色");
        var list = new IkdList(new[]
        {
            Value.Of((c >> 16) & 0xFF), Value.Of((c >> 8) & 0xFF), Value.Of(c & 0xFF),
        });
        return Value.OfRef(list);
    };

    private static readonly NativeFn RedImpl = (_, a) => Value.Of((ColorOf(a[0], "red") >> 16) & 0xFF);
    private static readonly NativeFn GreenImpl = (_, a) => Value.Of((ColorOf(a[0], "green") >> 8) & 0xFF);
    private static readonly NativeFn BlueImpl = (_, a) => Value.Of(ColorOf(a[0], "blue") & 0xFF);

    /// <summary>0xRRGGBB → COLORREF(0x00BBGGRR)。</summary>
    private static uint ToColorRef(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int（0xRRGGBB）");
        long c = v.AsLong;
        if (c < 0 || c > COLOR_MAX)
            throw new IkdRuntimeException("ValueError", $"{what} 须在 0..0xFFFFFF，实得 0x{c:X}");
        long r = (c >> 16) & 0xFF, g = (c >> 8) & 0xFF, b = c & 0xFF;
        return (uint)(r | (g << 8) | (b << 16));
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

    // ---- 绘制（双缓冲）：绘制上下文就是窗口句柄，画进离屏缓冲，endPaint 一次性贴屏 ----

    private static readonly NativeFn BeginPaintImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "beginPaint 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "beginPaint：窗口已关闭");
        }
        if (!GetClientRect(hwnd, out var rc))
            throw new IkdRuntimeException("WindowError", "beginPaint：GetClientRect 失败");
        EnsureBuffer(hwnd, rc.Right - rc.Left, rc.Bottom - rc.Top);
        return a[0];   // 上下文即窗口句柄（缓冲随窗口常驻，resize 后依然有效）
    };

    private static readonly NativeFn SetColorImpl = (_, a) =>
    {
        var hdc = BufferDCOf(a[0], "setColor 的绘制上下文");
        uint cr = ToColorRef(a[1], "setColor 的颜色");
        SetDCBrushColor(hdc, cr);
        SetDCPenColor(hdc, cr);
        SetTextColor(hdc, cr);
        return a[0];
    };

    private static readonly NativeFn FillRectImpl = (_, a) =>
    {
        var hdc = BufferDCOf(a[0], "fillRect 的绘制上下文");
        long x = Coord(a[1], "fillRect 的 x"), y = Coord(a[2], "fillRect 的 y");
        long w = Coord(a[3], "fillRect 的宽"), h = Coord(a[4], "fillRect 的高");
        if (w <= 0 || h <= 0) return a[0];   // 空矩形不画
        var rect = new RECT { Left = (int)x, Top = (int)y, Right = (int)(x + w), Bottom = (int)(y + h) };
        FillRect(hdc, ref rect, GetStockObject(STOCK_DC_BRUSH));
        return a[0];
    };

    private static readonly NativeFn DrawTextImpl = (_, a) =>
    {
        var hdc = BufferDCOf(a[0], "drawText 的绘制上下文");
        long x = Coord(a[1], "drawText 的 x"), y = Coord(a[2], "drawText 的 y");
        string text = a[3].ToStr();
        TextOutW(hdc, (int)x, (int)y, text, text.Length);
        return a[0];
    };

    private static readonly NativeFn DrawLineImpl = (_, a) =>
    {
        var hdc = BufferDCOf(a[0], "drawLine 的绘制上下文");
        long x1 = Coord(a[1], "drawLine 的 x1"), y1 = Coord(a[2], "drawLine 的 y1");
        long x2 = Coord(a[3], "drawLine 的 x2"), y2 = Coord(a[4], "drawLine 的 y2");
        MoveToEx(hdc, (int)x1, (int)y1, IntPtr.Zero);
        LineTo(hdc, (int)x2, (int)y2);
        return a[0];
    };

    private static readonly NativeFn EndPaintImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "endPaint 的绘制上下文");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "endPaint：窗口已关闭");
        }
        BlitBuffer(hwnd);
        return Value.Null;
    };

    // ---- 窗口几何 ----

    private static readonly NativeFn GetSizeImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "getSize 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "getSize：窗口已关闭");
        }
        if (!GetClientRect(hwnd, out var rc))
            throw new IkdRuntimeException("WindowError", "getSize：GetClientRect 失败");
        var m = new IkdMap();
        m.Pairs["width"] = Value.Of((long)(rc.Right - rc.Left));
        m.Pairs["height"] = Value.Of((long)(rc.Bottom - rc.Top));
        return Value.OfRef(m);
    };

    private static readonly NativeFn SetSizeImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "setSize 的句柄");
        long w = DimOf(a[1], "setSize 的宽"), h = DimOf(a[2], "setSize 的高");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "setSize：窗口已关闭");
        }
        var rect = new RECT { Left = 0, Top = 0, Right = (int)w, Bottom = (int)h };
        if (!AdjustWindowRect(ref rect, WS_OVERLAPPEDWINDOW, false))
            throw new IkdRuntimeException("WindowError", "setSize：AdjustWindowRect 失败");
        if (!SetWindowPos(hwnd, IntPtr.Zero, 0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top,
                SWP_NOMOVE | SWP_NOZORDER))
            throw new IkdRuntimeException("WindowError", "setSize：SetWindowPos 失败");
        return a[0];
    };

    private static readonly NativeFn MoveImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "move 的句柄");
        long x = Coord(a[1], "move 的 x"), y = Coord(a[2], "move 的 y");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "move：窗口已关闭");
        }
        if (!SetWindowPos(hwnd, IntPtr.Zero, (int)x, (int)y, 0, 0, SWP_NOSIZE | SWP_NOZORDER))
            throw new IkdRuntimeException("WindowError", "move：SetWindowPos 失败");
        return a[0];
    };

    private static readonly NativeFn GetPositionImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "getPosition 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "getPosition：窗口已关闭");
        }
        if (!GetWindowRect(hwnd, out var rc))
            throw new IkdRuntimeException("WindowError", "getPosition：GetWindowRect 失败");
        var m = new IkdMap();
        m.Pairs["x"] = Value.Of((long)rc.Left);
        m.Pairs["y"] = Value.Of((long)rc.Top);
        return Value.OfRef(m);
    };

    private static long DimOf(Value v, string what)
    {
        if (v.Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", $"{what} 必须是 Int");
        long n = v.AsLong;
        if (n < 1 || n > 32767)
            throw new IkdRuntimeException("ValueError", $"{what} 须在 1..32767，实得 {n}");
        return n;
    }

    private static readonly NativeFn InvalidateImpl = (_, a) =>
    {
        var hwnd = HandleOf(a[0], "invalidate 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(hwnd) || !IsWindow(hwnd))
                throw new IkdRuntimeException("ValueError", "invalidate：窗口已关闭");
        }
        InvalidateRect(hwnd, IntPtr.Zero, false);
        return a[0];
    };

    private static readonly NativeFn MessageBoxImpl = (_, a) =>
    {
        string title = a.Length > 0 ? a[0].ToStr() : "";
        string text = a.Length > 1 ? a[1].ToStr() : "";
        uint icon = a.Length > 2 ? IconOf(a[2]) : 0x40u /* MB_ICONINFORMATION */;
        long r = MessageBoxW(IntPtr.Zero, text, title, 0x0 /* MB_OK */ | icon);
        return Value.Of(r);
    };

    private static readonly NativeFn CreateImpl = (_, a) =>
    {
        string title = a[0].ToStr();
        if (a[1].Kind != ValueKind.Int || a[2].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "create 的宽高必须是 Int");
        long w = a[1].AsLong, h = a[2].AsLong;
        if (w < 1 || h < 1 || w > 32767 || h > 32767)
            throw new IkdRuntimeException("ValueError", $"create 的宽高须在 1..32767，实得 {w}x{h}");

        EnsureClass();
        var hwnd = CreateWindowExW(
            0, ClassName, title, WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT, CW_USEDEFAULT, (int)w, (int)h,
            IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
            throw new IkdRuntimeException("WindowError",
                $"创建窗口失败（Win32 错误 {Marshal.GetLastWin32Error()}）——当前环境可能没有可用的桌面会话");
        lock (Gate) Windows[hwnd] = 1;
        ShowWindow(hwnd, SW_SHOWNORMAL);
        if (GetClientRect(hwnd, out var crc))
            EnsureBuffer(hwnd, crc.Right - crc.Left, crc.Bottom - crc.Top);
        return Value.Of(hwnd.ToInt64());
    };

    private static readonly NativeFn PumpImpl = (_, _) =>
    {
        // 清空当前消息队列（不阻塞）
        while (PeekMessageW(out var msg, IntPtr.Zero, 0, 0, 1 /* PM_REMOVE */))
        {
            TranslateMessage(ref msg);
            DispatchMessageW(ref msg);
        }
        lock (Gate)
        {
            // 清理已被外部销毁的句柄
            var dead = new List<IntPtr>();
            foreach (var k in Windows.Keys)
                if (!IsWindow(k)) dead.Add(k);
            foreach (var k in dead) Windows.Remove(k);
            return Value.Of(Windows.Count > 0);
        }
    };

    private static readonly NativeFn CloseImpl = (_, a) =>
    {
        var h = HandleOf(a[0], "close 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(h) || !IsWindow(h)) return Value.False;
            DestroyWindow(h);   // 同线程，WM_DESTROY 同步触发并移出表
            Windows.Remove(h);
            return Value.True;
        }
    };

    private static readonly NativeFn AutoCloseImpl = (_, a) =>
    {
        var h = HandleOf(a[0], "autoClose 的句柄");
        if (a[1].Kind != ValueKind.Int)
            throw new IkdRuntimeException("TypeError", "autoClose 的毫秒数必须是 Int");
        long ms = a[1].AsLong;
        if (ms < 1 || ms > 3_600_000)
            throw new IkdRuntimeException("ValueError", $"autoClose 的毫秒数须在 1..3600000，实得 {ms}");
        lock (Gate)
        {
            if (!Windows.ContainsKey(h) || !IsWindow(h))
                throw new IkdRuntimeException("ValueError", "autoClose：窗口已关闭");
            if (SetTimer(h, (IntPtr)1, (uint)ms, IntPtr.Zero) == IntPtr.Zero)
                throw new IkdRuntimeException("WindowError", "autoClose：SetTimer 失败");
            return a[1];
        }
    };

    private static readonly NativeFn SetTitleImpl = (_, a) =>
    {
        var h = HandleOf(a[0], "setTitle 的句柄");
        lock (Gate)
        {
            if (!Windows.ContainsKey(h) || !IsWindow(h))
                throw new IkdRuntimeException("ValueError", "setTitle：窗口已关闭");
            SetWindowTextW(h, a[1].ToStr());
            return a[0];
        }
    };

    private static readonly NativeFn AliveImpl = (_, _) =>
    {
        lock (Gate) return Value.Of(Windows.Count > 0);
    };

    /// <summary>测试诊断用：当前存活窗口数。</summary>
    public static int DebugWindowCount { get { lock (Gate) return Windows.Count; } }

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
}