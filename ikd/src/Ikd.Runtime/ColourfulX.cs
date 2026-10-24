using System.Runtime.InteropServices;

namespace Ikd.Runtime;

/// <summary>
/// std.colourfulX —— ikd 图形库（Windows 桌面，零第三方依赖，纯 Win32 P/Invoke）。
///
/// 第一步（弹出窗口）提供：
///   messageBox(title, text, icon?)   模态消息框，阻塞直到用户点击；icon: "info"/"warning"/"error"/"question"
///   create(title, width, height)     创建并显示顶层窗口，返回句柄 Int
///   pump()                           处理一轮窗口消息；还有存活窗口返回 true，全部关闭返回 false
///   close(handle)                    关闭窗口
///   autoClose(handle, ms)            定时自动关闭（冒烟测试 / 提示框用）
///   setTitle(handle, title)          改标题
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
            case WM_DESTROY:
                lock (Gate) Windows.Remove(hwnd);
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