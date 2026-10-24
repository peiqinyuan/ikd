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
        var (stdout, code) = Run(Import + "fn main(args) {\n" + CreateGuarded + body + "    return 0;\n}");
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
            "    while (cx.pump()) { n += 1; cx.sleepMs(10); }\n" +
            "    println(\"closed \" + toStr(n > 0));\n" +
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
            "fn main(args) {\n" +
            "    println(toStr(cx.pump()));\n" +
            "    println(toStr(cx.alive()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void SetTitleWhileOpen()
    {
        AssertWindowCase("ok true\n",
            "    cx.setTitle(w, \"新标题\");\n" +
            "    cx.close(w);\n" +
            "    println(\"ok \" + toStr(cx.alive() == false));\n");
    }

    // ---------------- 参数校验（不依赖桌面） ----------------

    [Test]
    public static void CreateValidation()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "fn main(args) {\n" +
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
            "fn main(args) {\n" +
            "    try { cx.close(\"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { cx.close(0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void AutoCloseValidation()
    {
        AssertOut("抛了\n抛了\n",
            Import +
            "fn main(args) {\n" +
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
            "fn main(args) {\n" +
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
            "fn main(args) {\n" +
            "    try { cx.messageBox(\"t\", \"x\", \"bogus\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }
}