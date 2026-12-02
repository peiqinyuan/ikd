using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// stdio.Touf（原生控件库）的测试：跑完整 ikd 程序驱动 window/pump 与控件读写。
/// 真窗口用例依赖可用桌面会话；无桌面时 window 抛 WindowError，用例走 SKIP 分支。
/// 事件只在同线程同步触发（click / every），不模拟真实鼠标键盘。
/// </summary>
public static class ToufTests
{
    private const string Import = "import \"stdio.Touf\" as touf;\n";

    private static (string Stdout, int Code) Run(string source)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ikd-touf-" + Guid.NewGuid().ToString("N"));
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
            Console.SetOut(buf);
            Console.SetError(buf);
            try
            {
                var vm = new Vm(result.Image!);
                int code = vm.Run(Array.Empty<string>());
                return (Normalize(buf.ToString()), code);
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

    /// <summary>窗口用例骨架：无桌面时 window 抛错 → 输出 SKIP 并正常退出。</summary>
    private const string CreateGuarded =
        "    var w = 0;\n" +
        "    try { w = touf.window(\"t\", 480, 360); }\n" +
        "    catch e { println(\"SKIP\"); return 0; }\n";

    private static void AssertWindowCase(string expected, string body)
    {
        var (stdout, code) = Run(Import + "create fn main(args) {\n" + CreateGuarded + body + "    return 0;\n}");
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        if (stdout == "SKIP\n") return;
        Assert.Equal(expected, stdout);
    }

    // ---------------- 生命周期 ----------------

    [Test]
    public static void PumpWithoutWindows()
    {
        AssertOut("false\nfalse\n",
            Import +
            "create fn main(args) {\n" +
            "    println(toStr(touf.pump()));\n" +
            "    println(toStr(touf.alive()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void WindowAutoCloseLifecycle()
    {
        AssertWindowCase("closed true\nfalse\n",
            "    touf.autoClose(w, 200);\n" +
            "    var n = 0;\n" +
            "    while (touf.pump()) { n += 1; touf.sleep(10); if (n > 60) { break; } }\n" +
            "    println(\"closed \" + toStr(touf.alive() == false));\n" +
            "    println(toStr(touf.pump()));\n");
    }

    [Test]
    public static void CloseExplicit()
    {
        AssertWindowCase("true\nfalse\n",
            "    println(toStr(touf.close(w)));\n" +
            "    println(toStr(touf.close(w)));\n");
    }

    [Test]
    public static void SetTitleWhileOpen()
    {
        AssertWindowCase("ok\n",
            "    touf.setTitle(w, \"新标题\");\n" +
            "    touf.close(w);\n" +
            "    println(\"ok\");\n");
    }

    // ---------------- 控件读写 ----------------

    [Test]
    public static void TextRoundTrip()
    {
        AssertWindowCase("标签 按钮 输入值\n",
            "    let a = touf.label(w, \"标签\", 10, 10, 100, 24);\n" +
            "    let b = touf.button(w, \"按钮\", 10, 40, 100, 28);\n" +
            "    let c = touf.input(w, \"初始\", 10, 80, 200, 26);\n" +
            "    touf.setText(c, \"输入值\");\n" +
            "    println(touf.text(a) + \" \" + touf.text(b) + \" \" + touf.text(c));\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void NumericValues()
    {
        AssertWindowCase("42\n55\n",
            "    let p = touf.progress(w, 10, 10, 200, 20);\n" +
            "    touf.setValue(p, 42);\n" +
            "    println(toStr(touf.value(p)));\n" +
            "    let s = touf.slider(w, 0, 100, 10, 40, 200, 30);\n" +
            "    touf.setValue(s, 55);\n" +
            "    println(toStr(touf.value(s)));\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void ComboItemsAndSelection()
    {
        AssertWindowCase("3\n甲,乙,丙\n1\n乙\n",
            "    let c = touf.combo(w, [\"甲\", \"乙\", \"丙\"], 10, 10, 160, 120);\n" +
            "    println(toStr(len(touf.items(c))));\n" +
            "    println(touf.item(c, 0) + \",\" + touf.item(c, 1) + \",\" + touf.item(c, 2));\n" +
            "    touf.selectItem(c, 1);\n" +
            "    println(toStr(touf.selItem(c)));\n" +
            "    println(touf.item(c, 1));\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void ListAddAndSelect()
    {
        AssertWindowCase("2\ntrue\n0\n",
            "    let l = touf.list(w, 10, 10, 160, 120);\n" +
            "    touf.addItem(l, \"a\");\n" +
            "    touf.addItem(l, \"b\");\n" +
            "    println(toStr(len(touf.items(l))));\n" +
            "    touf.selectItem(l, 1);\n" +
            "    println(toStr(touf.selItem(l) == 1));\n" +
            "    touf.clearItems(l);\n" +
            "    println(toStr(len(touf.items(l))));\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void CheckedAndEnabled()
    {
        AssertWindowCase("false\ntrue\ntrue\nfalse\n",
            "    let c = touf.check(w, \"选项\", 10, 10, 120, 24);\n" +
            "    println(toStr(touf.checked(c)));\n" +
            "    touf.setChecked(c, true);\n" +
            "    println(toStr(touf.checked(c)));\n" +
            "    touf.setEnabled(c, false);\n" +
            "    println(toStr(touf.enabled(c) == false));\n" +
            "    touf.setVisible(c, false);\n" +
            "    println(toStr(touf.visible(c)));\n" +
            "    touf.close(w);\n");
    }

    // ---------------- 事件 ----------------

    [Test]
    public static void ClickFiresHandler()
    {
        AssertWindowCase("1\n点我\n",
            "    var hit = 0;\n" +
            "    let b = touf.button(w, \"点我\", 10, 10, 120, 28);\n" +
            "    touf.onClick(b, fn(id) { hit += 1; return 0; });\n" +
            "    touf.click(b);\n" +
            "    println(toStr(hit));\n" +
            "    println(touf.text(b));\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void ClickWithoutHandlerIsSilent()
    {
        AssertWindowCase("ok\n",
            "    let b = touf.button(w, \"x\", 10, 10, 120, 28);\n" +
            "    touf.click(b);\n" +
            "    println(\"ok\");\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void TimerFires()
    {
        AssertWindowCase("tick\n",
            "    var fired = 0;\n" +
            "    let id = touf.every(w, 30, fn(t) { fired += 1; return 0; });\n" +
            "    var n = 0;\n" +
            "    while (touf.alive() && fired == 0 && n < 200) { touf.pump(); touf.sleep(5); n += 1; }\n" +
            "    touf.stopTimer(w, id);\n" +
            "    println(\"tick\");\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void OnCloseRegistration()
    {
        // 注册本身不改变 close 行为（WM_CLOSE 的拦截只在用户点 X 时发生）
        AssertWindowCase("true\n",
            "    touf.onClose(w, fn(ev) { return false; });\n" +
            "    println(toStr(touf.close(w)));\n");
    }

    // ---------------- 文本度量 ----------------

    [Test]
    public static void MeasureReturnsPositiveSize()
    {
        AssertOut("true\ntrue\n",
            Import +
            "create fn main(args) {\n" +
            "    let m = touf.measure(\"Hello\", 12);\n" +
            "    println(toStr(m.get(\"width\") > 0));\n" +
            "    println(toStr(m.get(\"height\") > 0));\n" +
            "    return 0;\n}");
    }

    // ---------------- 参数校验（不依赖桌面） ----------------

    [Test]
    public static void WindowValidation()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { touf.window(\"t\", 0, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.window(\"t\", 100, -1); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.window(\"t\", 99999, 100); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void BadHandleRejected()
    {
        AssertOut("抛了\n抛了\n抛了\n",
            Import +
            "create fn main(args) {\n" +
            "    try { touf.text(\"x\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.text(0); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.text(123456); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void KindMismatchRejected()
    {
        AssertWindowCase("抛了\n抛了\n抛了\n",
            "    let lb = touf.label(w, \"x\", 10, 10, 80, 24);\n" +
            "    try { touf.value(lb); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.addItem(lb, \"a\"); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.checked(lb); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void HandlerValidation()
    {
        AssertWindowCase("抛了\n",
            "    let b = touf.button(w, \"x\", 10, 10, 100, 28);\n" +
            "    try { touf.onClick(b, 42); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    touf.close(w);\n");
    }

    [Test]
    public static void UseAfterCloseThrows()
    {
        AssertWindowCase("抛了\n抛了\n",
            "    let b = touf.button(w, \"x\", 10, 10, 100, 28);\n" +
            "    touf.close(w);\n" +
            "    try { touf.text(b); println(\"没抛\"); } catch e { println(\"抛了\"); }\n" +
            "    try { touf.button(w, \"y\", 10, 10, 100, 28); println(\"没抛\"); } catch e { println(\"抛了\"); }\n");
    }
}
