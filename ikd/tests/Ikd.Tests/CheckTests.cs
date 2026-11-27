using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// 编译期检查：let / const 不可变、函数返回值、不可达代码、模块 pub 导出。
/// </summary>
public static class CheckTests
{
    private sealed class TempDir : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "ikd-check-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { /* 忽略 */ }
        }
    }

    private static void AssertCompileError(string code, string source)
        => Assert.Contains(code, Diagnostics(source));

    private static string Diagnostics(string source)
    {
        var result = Compilation.CompileSource(source);
        var sb = new StringBuilder();
        foreach (var d in result.Diagnostics.Items)
            sb.AppendLine(d.ToString());
        return sb.ToString().Replace("\r\n", "\n");
    }

    private static (string Output, int Code) Run(string source)
    {
        var result = Compilation.CompileSource(source);
        if (!result.Success)
            throw new AssertFailedException("应编译成功:\n" + Diagnostics(source));
        return RunImage(result.Image!);
    }

    private static (string Output, int Code) RunFile(string path)
    {
        var result = Compilation.CompileFile(path);
        if (!result.Success)
            throw new AssertFailedException("应编译成功:\n" +
                string.Join("\n", result.Diagnostics.Items));
        return RunImage(result.Image!);
    }

    private static (string Output, int Code) RunImage(ProgramImage image)
    {
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(image).Run(Array.Empty<string>());
            return (buf.ToString().Replace("\r\n", "\n"), code);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
    }

    private static void AssertOut(string expected, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + output);
        Assert.Equal(expected, output);
    }

    // ---------------- let / const ----------------

    [Test]
    public static void LetRebindRejected()
        => AssertCompileError("E3030", "create fn main(args) { let x = 1; x = 2; return 0; }");

    [Test]
    public static void ConstRebindRejected()
        => AssertCompileError("E3030", "create fn main(args) { const x = 1; x = 2; return 0; }");

    [Test]
    public static void GlobalLetRebindRejected()
        => AssertCompileError("E3030", "create let x = 1;\ncreate fn main(args) { x = 2; return 0; }");

    [Test]
    public static void CapturedLetRebindRejected()
        => AssertCompileError("E3030",
            "create fn main(args) { let x = 1; let f = fn (v) { x = v }; return 0; }");

    [Test]
    public static void VarRebindAllowed()
        => AssertOut("2\n",
            "create fn main(args) { var x = 1; x = x + 1; println(toStr(x)); return 0; }");

    [Test]
    public static void GlobalVarRebindAllowed()
        => AssertOut("2\n",
            "create var g = 1;\ncreate fn main(args) { g = g + 1; println(toStr(g)); return 0; }");

    [Test]
    public static void LetFieldStillAssignableInInit()
        => AssertOut("7\n", """
            class P {
                let v: Int;
                init() { this.v = 7; }
            }
            create fn main(args) { println(toStr(P().v)); return 0; }
            """);

    // ---------------- 返回值 / return 位置 ----------------

    [Test]
    public static void MissingReturnReported()
        => AssertCompileError("E3026", "create fn f(): Int { if (true) { return 1; } }");

    [Test]
    public static void MissingReturnInEmptyElseReported()
        => AssertCompileError("E3026", "create fn f(): Int { if (true) { return 1; } else { } }");

    [Test]
    public static void IfElseBothReturnOk()
        => AssertOut("1\n", """
            create fn pick(n: Int): Int {
                if (n > 0) { return 1; } else { return 2; }
            }
            create fn main(args) { println(toStr(pick(1))); return 0; }
            """);

    [Test]
    public static void ThrowInsteadOfReturnOk()
        => AssertOut("caught\n", """
            create fn stop(): Int { throw "boom"; }
            create fn main(args) {
                try { stop(); } catch e { println("caught"); }
                return 0;
            }
            """);

    [Test]
    public static void TopLevelReturnReported()
        => AssertCompileError("E3015", "println(\"x\");\nreturn 0;");

    // ---------------- 不可达代码 ----------------

    [Test]
    public static void UnreachableAfterReturnWarned()
    {
        var result = Compilation.CompileSource("create fn f() { return 1; println(\"no\"); }");
        string text = string.Join("\n", result.Diagnostics.Items.Select(d => d.ToString()));
        Assert.Contains("E3027", text);
        Assert.Contains("警告", text);
        Assert.True(result.Success, "警告不应导致编译失败:\n" + text);
    }

    // ---------------- 泛型实参个数 ----------------

    [Test]
    public static void GenericClassArityMismatchReported()
        => AssertCompileError("E3022", """
            class Box<T> { }
            create fn main(args) {
                let b: Box = null;
                return 0;
            }
            """);

    [Test]
    public static void GenericClassArityOk()
    {
        var result = Compilation.CompileSource("""
            class Box<T> { }
            create fn main(args) {
                let b: Box<Int> = null;
                return 0;
            }
            """);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Items));
    }

    [Test]
    public static void PlainClassArityMismatchReported()
        => AssertCompileError("E3022", """
            class Plain { }
            create fn main(args) {
                let p: Plain<Int> = null;
                return 0;
            }
            """);

    [Test]
    public static void ListArityMismatchReported()
        => AssertCompileError("E3022", """
            create fn main(args) {
                let xs: List<Int, Str> = [];
                return 0;
            }
            """);

    [Test]
    public static void MapArityMismatchReported()
        => AssertCompileError("E3022", """
            create fn main(args) {
                let m: Map<Int> = {};
                return 0;
            }
            """);

    [Test]
    public static void BuiltinBoxArityMismatchReported()
        => AssertCompileError("E3022", """
            create fn main(args) {
                let b: Box<Int, Str> = null;
                return 0;
            }
            """);

    [Test]
    public static void BuiltinBoxSingleTypeArgAccepted()
        => AssertOut("", """
            create fn main(args) {
                let b: Box<Int> = Box<Int>(2, 2, 2);
                return 0;
            }
            """);

    [Test]
    public static void InvalidSourceEncodingReported()
    {
        using var dir = new TempDir();
        string file = System.IO.Path.Combine(dir.Path, "bad.ikd");
        File.WriteAllBytes(file, new byte[] { 0x66, 0x6E, 0x20, 0xFF, 0xFE });
        var result = Compilation.CompileFile(file);
        string text = string.Join("\n", result.Diagnostics.Items);
        Assert.False(result.Success, "非法 UTF-8 应编译失败");
        Assert.Contains("E4003", text);
    }

    [Test]
    public static void Utf8BomAccepted()
    {
        using var dir = new TempDir();
        string file = System.IO.Path.Combine(dir.Path, "bom.ikd");
        byte[] body = new UTF8Encoding(false).GetBytes("create fn main(args) { return 0; }");
        File.WriteAllBytes(file, new byte[] { 0xEF, 0xBB, 0xBF }.Concat(body).ToArray());
        var result = Compilation.CompileFile(file);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Items));
    }

    // ---------------- 模块 pub 导出 ----------------

    [Test]
    public static void NonPubModuleMemberRejected()
    {
        using var dir = new TempDir();
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "lib.ikd"),
            "create fn hidden() { return 1; }\n", new UTF8Encoding(false));
        string main = System.IO.Path.Combine(dir.Path, "main.ikd");
        File.WriteAllText(main,
            "import \"lib\";\ncreate fn main(args) { println(toStr(lib.hidden())); return 0; }\n",
            new UTF8Encoding(false));

        var (output, code) = RunFile(main);
        Assert.Equal(1, code, "访问非 pub 成员应运行失败，输出:\n" + output);
        Assert.Contains("不是 pub", output);
    }

    [Test]
    public static void PubModuleMemberWorks()
    {
        using var dir = new TempDir();
        File.WriteAllText(System.IO.Path.Combine(dir.Path, "lib.ikd"),
            "create pub fn shown(): Int { return 42; }\n", new UTF8Encoding(false));
        string main = System.IO.Path.Combine(dir.Path, "main.ikd");
        File.WriteAllText(main,
            "import \"lib\";\ncreate fn main(args) { println(toStr(lib.shown())); return 0; }\n",
            new UTF8Encoding(false));

        var (output, code) = RunFile(main);
        Assert.Equal(0, code, "应运行成功，输出:\n" + output);
        Assert.Equal("42\n", output);
    }
}
