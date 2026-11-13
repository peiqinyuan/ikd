using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>std.io 文件操作 + 路径工具。</summary>
public static class IoTests
{
    private const string ImportIo = "import \"std.io\";\n";

    private static string NewDir()
    {
        string p = Path.Combine(Path.GetTempPath(), "ikd-io-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(p);
        return p;
    }

    private static string Lit(string s)
        => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>编译并运行源码；返回 (stdout+stderr 归一化, 退出码)。</summary>
    private static (string Stdout, int Code) Run(string source)
    {
        string dir = NewDir();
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

    // ---------------- 用例 ----------------

    [Test]
    public static void WriteThenReadRoundTrip()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "a.txt");
        AssertOut("你好, ikd\ntrue\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeText(" + Lit(f) + ", \"你好, ikd\");\n" +
            "    println(io.readText(" + Lit(f) + "));\n" +
            "    println(toStr(io.readText(" + Lit(f) + ") == \"你好, ikd\"));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void WriteCreatesParentDirs()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "x", "y", "b.txt");
        AssertOut("deep\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeText(" + Lit(f) + ", \"deep\");\n" +
            "    println(io.readText(" + Lit(f) + "));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ReadLinesSplitsAnyNewline()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "l.txt");
        AssertOut("3\na\nb\nc\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeText(" + Lit(f) + ", \"a\\nb\\r\\nc\");\n" +
            "    let lines = io.readLines(" + Lit(f) + ");\n" +
            "    println(toStr(len(lines)));\n" +
            "    for l in lines { println(l); }\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void AppendTextAppends()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "log.txt");
        AssertOut("one\none\n\n8\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeText(" + Lit(f) + ", \"one\\n\");\n" +
            "    io.appendText(" + Lit(f) + ", \"one\\n\");\n" +
            "    println(io.readText(" + Lit(f) + "));\n" +
            "    println(toStr(io.fileSize(" + Lit(f) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ExistsIsFileIsDir()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "c.txt");
        File.WriteAllText(f, "x", new UTF8Encoding(false));
        AssertOut("true\ntrue\nfalse\nfalse\ntrue\nfalse\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let p = " + Lit(f) + ";\n" +
            "    println(toStr(io.exists(p)));\n" +
            "    println(toStr(io.isFile(p)));\n" +
            "    println(toStr(io.isDir(p)));\n" +
            "    println(toStr(io.exists(p + \".nope\")));\n" +
            "    println(toStr(io.isDir(" + Lit(dir) + ")));\n" +
            "    println(toStr(io.isFile(" + Lit(dir) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void MakeDirReportsNewness()
    {
        string dir = NewDir();
        string sub = Path.Combine(dir, "deep", "nested");
        AssertOut("true\nfalse\ntrue\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let p = " + Lit(sub) + ";\n" +
            "    println(toStr(io.makeDir(p)));\n" +
            "    println(toStr(io.makeDir(p)));\n" +
            "    println(toStr(io.isDir(p)));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ListDirIsSorted()
    {
        string dir = NewDir();
        File.WriteAllText(Path.Combine(dir, "b.txt"), "1", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "a.txt"), "22", new UTF8Encoding(false));
        Directory.CreateDirectory(Path.Combine(dir, "zsub"));
        AssertOut("a.txt\nb.txt\nzsub\n3\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let items = io.listDir(" + Lit(dir) + ");\n" +
            "    for n in items { println(n); }\n" +
            "    println(toStr(len(items)));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void DeleteReturnsTrueOnce()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "gone.txt");
        AssertOut("true\nfalse\ntrue\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let p = " + Lit(f) + ";\n" +
            "    io.writeText(p, \"x\");\n" +
            "    println(toStr(io.delete(p)));\n" +
            "    println(toStr(io.delete(p)));\n" +
            "    println(toStr(!io.exists(p)));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void DeleteNonEmptyDirRejectedAndCatchable()
    {
        string dir = NewDir();
        string sub = Path.Combine(dir, "keep");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "f.txt"), "1", new UTF8Encoding(false));
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try {\n" +
            "        io.delete(" + Lit(sub) + ");\n" +
            "        println(\"没有报错\");\n" +
            "    } catch e {\n" +
            "        println(toStr(e));\n" +
            "    }\n" +
            "    println(toStr(io.isDir(" + Lit(sub) + ")));\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.True(stdout.Contains("IOError", StringComparison.Ordinal), stdout);
        Assert.True(stdout.Contains("非空", StringComparison.Ordinal), stdout);
        Assert.True(stdout.EndsWith("true\n", StringComparison.Ordinal), stdout);
        Directory.Delete(dir, true);
    }

    [Test]
    public static void CopyAndMove()
    {
        string dir = NewDir();
        string src = Path.Combine(dir, "src.txt");
        string dst = Path.Combine(dir, "out", "dst.txt");
        string moved = Path.Combine(dir, "moved.txt");
        AssertOut("11\nhel\nhel\nfalse\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeText(" + Lit(src) + ", \"hello world\");\n" +
            "    let n = io.copy(" + Lit(src) + ", " + Lit(dst) + ");\n" +
            "    println(toStr(n));\n" +
            "    println(io.readText(" + Lit(dst) + ").substr(0, 3));\n" +
            "    io.move(" + Lit(dst) + ", " + Lit(moved) + ");\n" +
            "    println(io.readText(" + Lit(moved) + ").substr(0, 3));\n" +
            "    println(toStr(io.exists(" + Lit(dst) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void PathHelpers()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "hello.ikd");
        AssertOut("hello.ikd\nhello\n.ikd\n" +
            "true\ntrue\ntrue\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let p = " + Lit(f) + ";\n" +
            "    println(io.fileName(p));\n" +
            "    println(io.baseName(p));\n" +
            "    println(io.extension(p));\n" +
            "    println(toStr(io.parentDir(p) == " + Lit(dir) + "));\n" +
            "    println(toStr(io.absolute(p) == p));\n" +
            "    println(toStr(len(io.joinPath(\"a\", \"b\")) == 3));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ReadMissingFileIsCatchable()
    {
        string dir = NewDir();
        string missing = Path.Combine(dir, "nope.txt");
        AssertOut("IOError: 找不到文件 " + missing + "\nfalse\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    try { println(io.readText(" + Lit(missing) + ")); }\n" +
            "    catch e { println(toStr(e)); }\n" +
            "    println(toStr(io.exists(" + Lit(missing) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ReadTextWorksAsPrelude()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "p.txt");
        AssertOut("prelude ok\n10\n",
            "create fn main(args) {\n" +
            "    writeText(" + Lit(f) + ", \"prelude ok\");\n" +
            "    println(readText(" + Lit(f) + "));\n" +
            "    println(toStr(len(readText(" + Lit(f) + "))));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void PathMustBeString()
    {
        var (stdout, code) = Run(ImportIo + "create fn main(args) { return io.readText(123); }");
        Assert.True(code != 0, "路径不是 Str 应报运行时错误: " + stdout);
        Assert.True(stdout.Contains("Str", StringComparison.Ordinal), stdout);
    }

    [Test]
    public static void EmptyPathRejected()
    {
        var (stdout, code) = Run(ImportIo + "create fn main(args) { return io.writeText(\"\", \"x\"); }");
        Assert.True(code != 0, "空路径应报运行时错误: " + stdout);
        Assert.True(stdout.Contains("不能为空", StringComparison.Ordinal), stdout);
    }

    [Test]
    public static void PreludeArityIsCheckedAtCompileTime()
    {
        var (stdout, _) = Run("create fn main(args) { return readText(); }");
        Assert.True(stdout.Contains("E3004", StringComparison.Ordinal), stdout);
    }
}
