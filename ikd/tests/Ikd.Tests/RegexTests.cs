using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>std.re：正则匹配、捕获组、标志、文本变换与错误路径。</summary>
public static class RegexTests
{
    private sealed class TempDir : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "ikd-re-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { /* 忽略 */ }
        }
    }

    /// <summary>编译并运行源码；返回 (stdout+stderr 归一化, 退出码)。</summary>
    private static (string Stdout, int Code) Run(string source)
    {
        using var dir = new TempDir();
        string file = System.IO.Path.Combine(dir.Path, "main.ikd");
        File.WriteAllText(file, source, new UTF8Encoding(false));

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
            int code = new Vm(result.Image!).Run(Array.Empty<string>());
            return (Normalize(buf.ToString() + err.ToString()), code);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
    }

    private static string Normalize(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n");

    private static void AssertOut(string expected, string source)
    {
        var (stdout, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        Assert.Equal(expected, stdout);
    }

    private static string Program(string body)
        => "import \"std.re\"\n\ncreate fn main(args) {\n" + body + "\n    return 0;\n}\n";

    // ---------------- 匹配 ----------------

    [Test]
    public static void TestBasic()
        => AssertOut("true\nfalse\n", Program(
            "    println(toStr(re.test(\"\\\\d+\", \"a123\")));\n" +
            "    println(toStr(re.test(\"^b\", \"abc\")));"));

    [Test]
    public static void TestFlags()
        => AssertOut("true\ntrue\ntrue\ntrue\n", Program(
            "    println(toStr(re.test(\"abc\", \"ABC\", \"i\")));\n" +
            "    println(toStr(re.test(\"^b\", \"a\\nb\", \"m\")));\n" +
            "    println(toStr(re.test(\"a.b\", \"a\\nb\", \"s\")));\n" +
            "    println(toStr(re.test(\"a b\", \"ab\", \"x\")));"));

    [Test]
    public static void FirstReturnsCaptureGroups()
        => AssertOut(
            "2026-11\n0\n7\n11\n2026\n", Program(
            "    let m = re.first(\"(?<year>\\\\d{4})-(\\\\d{2})\", \"2026-11\");\n" +
            "    println(toStr(m.get(\"text\")));\n" +
            "    println(toStr(m.get(\"index\")));\n" +
            "    println(toStr(m.get(\"length\")));\n" +
            "    println(toStr(m.get(\"groups\").get(0)));\n" +
            "    println(toStr(m.get(\"named\").get(\"year\")));"));

    [Test]
    public static void FirstNoMatchReturnsNull()
        => AssertOut("null\n", Program(
            "    println(toStr(re.first(\"\\\\d+\", \"abc\")));"));

    [Test]
    public static void FindAllMatches()
        => AssertOut("2\n1\n22\n", Program(
            "    let xs = re.find(\"\\\\d+\", \"a1b22\");\n" +
            "    println(toStr(len(xs)));\n" +
            "    println(toStr(xs.get(0).get(\"text\")));\n" +
            "    println(toStr(xs.get(1).get(\"text\")));"));

    // ---------------- 文本变换 ----------------

    [Test]
    public static void ReplaceSupportsBackreferences()
        => AssertOut("b@a\nb@a\n$\n", Program(
            "    println(re.replace(\"(\\\\w+)@(\\\\w+)\", \"a@b\", \"$2@$1\"));\n" +
            "    println(re.replace(\"(?<h>\\\\w+)@(?<d>\\\\w+)\", \"a@b\", \"\\${d}@\\${h}\"));\n" +
            "    println(re.replace(\"x\", \"x\", \"$$\"));"));

    [Test]
    public static void SplitAndEscape()
        => AssertOut("[a, b, c]\na\\.b\\+c\n", Program(
            "    println(toStr(re.split(\"\\\\s*,\\\\s*\", \"a, b ,c\")));\n" +
            "    println(re.escape(\"a.b+c\"));"));

    // ---------------- 错误路径 ----------------

    [Test]
    public static void InvalidPattern()
    {
        var (stdout, code) = Run(Program(
            "    println(toStr(re.isValid(\"[\")));\n" +
            "    try { re.first(\"[\", \"x\") } catch e { println(toStr(e)) }"));
        Assert.Equal(0, code, stdout);
        Assert.Contains("false\n", stdout);
        Assert.Contains("ValueError", stdout);
    }

    [Test]
    public static void BadArguments()
    {
        var (stdout, code) = Run(Program(
            "    try { re.test(\"a\", \"a\", \"q\") } catch e { println(toStr(e)) }\n" +
            "    try { re.test(1, \"a\") } catch e { println(toStr(e)) }\n" +
            "    try { re.test(\"a\") } catch e { println(toStr(e)) }"));
        Assert.Equal(0, code, stdout);
        Assert.Contains("ValueError", stdout);
        Assert.Equal(3, stdout.Split('\n').Count(l => l.StartsWith("TypeError") || l.StartsWith("ValueError")));
        Assert.Equal(2, stdout.Split('\n').Count(l => l.StartsWith("TypeError")));
    }
}
