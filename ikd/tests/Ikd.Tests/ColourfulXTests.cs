using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// std.colourfulX 第一步（弹出窗口）的测试：跑完整 ikd 程序驱动 create/pump/close。
/// 真窗口用例依赖可用桌面会话；无桌面时 create 抛 WindowError，用例内自动走 SKIP 分支。
/// messageBox 会阻塞等用户点击，只测非法图标名的校验路径，不真弹窗。
/// </summary>
public static class ColourfulXTests
{
    private const string Import = "import \"std.colourfulX\" as cx;\n";

    private static (string Stdout, int Code) Run(string source)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ikd-cx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "main.ikd");
        File.WriteAllText(file, source, new UTF8Encoding(false));
        try
        {
            var result = Compilation.CompileFile(file);
            if (!result.Success)
            {
                var sb = new StringBuilder();
                foreach (var d in result.Diagnostics.Items)
                    sb.AppendLine(d.ToString());
                return (Normalize(sb.ToString()), -1);
            }

            var oldOut = Console.Out;
            var oldErr = Console.Error;
            var buf = new StringWriter();
            var err = new StringWriter();
            Console.SetOut(buf);
            Console.SetError(err);
            try
            {
                var vm = new Vm(result.Image!);
                int code = vm.Run(Array.Empty<string>());
                return (Normalize(buf.ToString() + err.ToString()), code);
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldErr);
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* 忽略 */ }
        }
    }

    private static string Normalize(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n");

    private static void AssertOut(string expected, string source)
    {
        var (stdout, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        Assert.Equal(expected, stdout);
    }

    /// <summary>窗口用例的骨架：无桌面时 create 抛错 → 输出 SKIP 并正常退出。</summary>
    private const string CreateGuarded =
        "    var w = 0;\n" +
        "    try { w = cx.create(\"t\", 320, 240); }\n" +
        "    catch e { println(\"SKIP\"); return 0; }\n";

    private static void AssertWindowCase(string expected, string body)
    {
        var (stdout, code) = Run(Import + "create fn main(args) {\n" + CreateGuarded + body + "    return 0;\n}");
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        if (stdout == "SKIP\n") return;   // 无桌面环境
        Assert.Equal(expected, stdout);
    }

    // ---------------- 生命周期 ----------------

    [Test]
    public static void WindowAutoCloseLifecycle()
    {
        AssertWindowCase("closed true\nfalse\n",
            "    cx.autoClose(w, 200);\n" +
            "    var n = 0;\n" +
            "    while (cx.pump()) { n += 1; cx.sleepMs(10); if (n > 60) { break; } }\n" +
            "    println(\"closed \" + toStr(cx.alive() == false));\n" +
            "    println(toStr(cx.pump()));\n");
    }

    [Test]
    public static void CloseExplicit()
    {
        AssertWindowCase("true\nfalse\nfalse\n",
            "    println(toStr(cx.close(w)));\n" +
            "    println(toStr(cx.close(w)));\n" +
            "    println(toStr(cx.pump()));\n");
    }

    [Test]
    public static void PumpWithoutWindows()
    {
        // 无窗口时 pump 直接 false（无桌面也成立）
        AssertOut("false\nfalse\n",
            Import +
            "create fn main(args) {\n" +
            "    println(toStr(cx.pump()));\n" +
            "    println(toStr(cx.alive()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void SetTitleWhileOpen()
    {
        AssertWindowCase("ok true\n",
            "    cx.setTitle(w, \"新标题\");\n" +
            "    println(\"ok \" + toStr(cx.close(w)));\n");
    }

    // ---------------- 参数校验（不依赖桌面） ----------------

    [Test]
    public static void CreateValidation()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.create(\"t\", 0, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.create(\"t\", -5, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.create(\"t\", 99999, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void CloseRejectsBadHandle()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.close(\"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.close(0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void AutoCloseValidation()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.autoClose(12345, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.autoClose(12345, 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void AutoCloseOnClosedWindowThrows()
    {
        AssertWindowCase("抛了\n",
            "    cx.close(w);\n" +
            "    try { cx.autoClose(w, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n");
    }

    [Test]
    public static void SleepMsValidation()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.sleepMs(-1); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.sleepMs(99999); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void MessageBoxIconValidation()
    {
        // 非法图标名在校验阶段抛错，不会真弹窗；合法图标会阻塞等点击，不测
        AssertOut("抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.messageBox(\"t\", \"x\", \"bogus\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    // ---------------- 绘制（GDI） ----------------

    [Test]
    public static void DrawAndClose()
    {
        AssertWindowCase("ok done\n",
            "    let p = cx.beginPaint(w);\n" +
            "    cx.setColor(p, 0xE74C3C);\n" +
            "    cx.fillRect(p, 10, 10, 100, 50);\n" +
            "    cx.drawText(p, 10, 80, \"hello colourfulX\");\n" +
            "    cx.drawLine(p, 10, 120, 300, 120);\n" +
            "    cx.endPaint(p);\n" +
            "    cx.close(w);\n" +
            "    println(\"ok done\");\n");
    }

    [Test]
    public static void EndPaintTwiceIsFlush()
    {
        // 双缓冲语义：endPaint 是"贴屏"不是"释放"，幂等不抛
        AssertWindowCase("ok\n",
            "    let p = cx.beginPaint(w);\n" +
            "    cx.endPaint(p);\n" +
            "    cx.endPaint(p);\n" +
            "    println(\"ok\");\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void DrawOnBogusContextThrows()
    {
        // 陌生句柄抛错；对真实上下文在 endPaint 之后继续画（缓冲常驻）不抛
        AssertWindowCase("抛了\nok\n",
            "    let p = cx.beginPaint(w);\n" +
            "    try { cx.fillRect(99999, 0, 0, 10, 10); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    cx.endPaint(p);\n" +
            "    cx.setColor(p, 0xFF0000);   // endPaint 后缓冲仍在，可继续画\n" +
            "    cx.fillRect(p, 0, 0, 10, 10);\n" +
            "    println(\"ok\");\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void PaintContextIsHandle()
    {
        // 绘制上下文即窗口句柄：beginPaint 幂等，resize 后依然有效
        AssertWindowCase("true\ntrue\nok\n",
            "    let p1 = cx.beginPaint(w);\n" +
            "    let p2 = cx.beginPaint(w);\n" +
            "    println(toStr(p1 == p2));\n" +
            "    println(toStr(p1 == w));\n" +
            "    cx.setSize(w, 500, 400);\n" +
            "    cx.setColor(p1, cx.GREEN);   // 旧上下文在 resize 后仍可用\n" +
            "    cx.fillRect(p1, 0, 0, 50, 50);\n" +
            "    cx.endPaint(p1);\n" +
            "    println(\"ok\");\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void ColorAndCoordValidation()
    {
        AssertWindowCase("抛了\n抛了\n抛了\n抛了\n",
            "    let p = cx.beginPaint(w);\n" +
            "    try { cx.setColor(p, 0x1000000); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.setColor(p, -1); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.fillRect(p, 1000001, 0, 10, 10); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.setColor(p, \"red\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    cx.endPaint(p);\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void FillRectEmptyDoesNotThrow()
    {
        AssertWindowCase("ok\n",
            "    let p = cx.beginPaint(w);\n" +
            "    cx.fillRect(p, 0, 0, 0, 10);   // 空矩形：跳过不报错\n" +
            "    cx.endPaint(p);\n" +
            "    cx.close(w);\n" +
            "    println(\"ok\");\n");
    }

    [Test]
    public static void BeginPaintBadHandle()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.beginPaint(\"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.beginPaint(12345); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void InvalidateOnClosedThrows()
    {
        AssertOut("抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.invalidate(12345); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    // ---------------- 事件回调 ----------------

    [Test]
    public static void OnCloseVeto()
    {
        // 回调返回 false → requestClose（点 X）被拦截，窗口仍可手动 close
        AssertWindowCase("true\n",
            "    cx.onClose(w, |ev| false);\n" +
            "    cx.requestClose(w);\n" +
            "    cx.pump();\n" +
            "    cx.pump();\n" +
            "    println(toStr(cx.close(w)));\n");
    }

    [Test]
    public static void OnCloseAllows()
    {
        // 回调返回 true → requestClose 直接关闭；close 返回 false（已关）
        AssertWindowCase("false\n",
            "    cx.onClose(w, |ev| true);\n" +
            "    cx.requestClose(w);\n" +
            "    cx.pump();\n" +
            "    cx.pump();\n" +
            "    println(toStr(cx.close(w)));\n");
    }

    [Test]
    public static void OnCloseClosesFromCallback()
    {
        // 回调里主动 close：经典"确认退出"模式
        AssertWindowCase("false\n",
            "    cx.onClose(w, |ev| cx.close(w) != 0);\n" +
            "    cx.requestClose(w);\n" +
            "    while (cx.pump()) { cx.sleepMs(10); }\n" +
            "    println(toStr(cx.alive()));\n");
    }

    [Test]
    public static void OnKeyOnMouseRegister()
    {
        // 注册不触发也不报错（分发路径与 onClose 共用）；注销前先解绑再关
        AssertWindowCase("ok\n",
            "    cx.onKey(w, |vk| 0);\n" +
            "    cx.onChar(w, |c| 0);\n" +
            "    cx.onMouse(w, |ev| 0);\n" +
            "    cx.close(w);\n" +
            "    println(\"ok\");\n");
    }

    [Test]
    public static void HandlerValidation()
    {
        AssertWindowCase("抛了\n抛了\n抛了\n",
            "    try { cx.onClose(w, 42); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.onKey(w, \"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    cx.close(w);\n" +
            "    try { cx.onMouse(w, |ev| 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n");
    }

    // ---------------- 窗口几何 / onResize / onPaint ----------------

    [Test]
    public static void SizeRoundTrip()
    {
        // setSize 按 AdjustWindowRect 折算，客户区精确等于设定值
        AssertWindowCase("400 300\n",
            "    cx.setSize(w, 400, 300);\n" +
            "    let s = cx.getSize(w);\n" +
            "    println(toStr(s.get(\"width\")) + \" \" + toStr(s.get(\"height\")));\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void MoveAndPosition()
    {
        AssertWindowCase("true\n",
            "    cx.move(w, 100, 80);\n" +
            "    let p = cx.getPosition(w);\n" +
            "    println(toStr(p.get(\"x\") == 100 && p.get(\"y\") == 80));\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void GeometryValidation()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.setSize(12345, 100, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.getSize(\"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.move(12345, 0, 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void OnResizeCallback()
    {
        // SetWindowPos 同步发 WM_SIZE：setSize 返回前回调已执行
        AssertWindowCase("500 400\n",
            "    var got = \"\";\n" +
            "    cx.onResize(w, fn(cw, ch) { got = toStr(cw) + \" \" + toStr(ch); return 0; });\n" +
            "    cx.setSize(w, 500, 400);\n" +
            "    println(got);\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void OnPaintCallback()
    {
        // invalidate → WM_PAINT 入队 → pump 分发 → 回调执行
        AssertWindowCase("1\n",
            "    var painted = 0;\n" +
            "    cx.onPaint(w, fn(ev) {\n" +
            "        painted = 1;\n" +
            "        let p = cx.beginPaint(w);\n" +
            "        cx.endPaint(p);\n" +
            "        return 0;\n" +
            "    });\n" +
            "    cx.invalidate(w);\n" +
            "    cx.pump();\n" +
            "    println(toStr(painted));\n" +
            "    cx.close(w);\n");
    }

    [Test]
    public static void OnResizeCallbackParams()
    {
        // 回调必须是函数；对已关窗口注册抛错
        AssertWindowCase("抛了\n抛了\n",
            "    try { cx.onResize(w, 42); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    cx.close(w);\n" +
            "    try { cx.onPaint(w, |ev| 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n");
    }

    // ---------------- 颜色工具（无窗口依赖） ----------------

    [Test]
    public static void RgbAndComponents()
    {
        AssertOut("16746496\n[255, 136, 0]\n255\n136\n0\n",
            Import +
            "create fn main(args) {\n" +
            "    let c = cx.rgb(255, 136, 0);\n" +
            "    println(toStr(c));\n" +
            "    println(toStr(cx.components(c)));\n" +
            "    println(toStr(cx.red(c)));\n" +
            "    println(toStr(cx.green(c)));\n" +
            "    println(toStr(cx.blue(c)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HexParses()
    {
        AssertOut("16746496\n16746496\n16746496\n0\n",
            Import +
            "create fn main(args) {\n" +
            "    println(toStr(cx.hex(\"#FF8800\")));\n" +
            "    println(toStr(cx.hex(\"FF8800\")));\n" +
            "    println(toStr(cx.hex(\"#f80\")));\n" +
            "    println(toStr(cx.hex(\"#000000\")));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HexRejectsBad()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.hex(\"#12345\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.hex(\"#GGHHHH\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.hex(42); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void RgbValidation()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.rgb(256, 0, 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.rgb(0, -1, 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.rgb(\"a\", 0, 0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void PaletteConstants()
    {
        AssertOut("16777215\n0\ntrue\n",
            Import +
            "create fn main(args) {\n" +
            "    println(toStr(cx.WHITE));\n" +
            "    println(toStr(cx.BLACK));\n" +
            "    println(toStr(cx.red(cx.RED) == 0xE7));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ComponentsRejectsBadColor()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { cx.components(0x1000000); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.red(\"red\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }
}