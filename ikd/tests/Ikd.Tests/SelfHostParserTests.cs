using System.Text;
using Ikd.Compiler;
using Ikd.Compiler.Diagnostics;
using Ikd.Compiler.Syntax;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// 自举 Stage 1：ikd 版解析器（selfhost/parser.ikd）与 C# 版 Parser 的诊断一致。
/// 约定：输入必须是词法合法的（词法错误暂不进 parser 差分）；比较 (错误码, 行, 列, 长度)。
/// </summary>
public static class SelfHostParserTests
{
    private static string SelfHostDir()
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "selfhost"));

    private static ProgramImage? _image;

    private static ProgramImage SelfHostImage()
    {
        if (_image is not null) return _image;
        var result = Compilation.CompileFile(Path.Combine(SelfHostDir(), "main.ikd"));
        Assert.True(result.Success,
            "ikd 版编译器应编译成功:\n" + string.Join("\n", result.Diagnostics.Items));
        _image = result.Image!;
        return _image;
    }

    private static List<string> CSharpDiags(string source)
    {
        var src = SourceText.From(source, "t.ikd");
        var bag = new DiagnosticBag();
        bag.SetSource(src);
        Parser.Parse(src, bag);
        return bag.Items
            .Select(d => $"{d.CodeString},{d.Line},{d.Column},{d.Span.Length}")
            .ToList();
    }

    private static List<string> IkdDiags(string sourcePath)
    {
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(SelfHostImage()).Run(new[] { "parse", sourcePath });
            Assert.Equal(0, code, "ikd 解析器运行失败:\n" + buf);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }

        var lines = buf.ToString().Replace("\r\n", "\n").TrimEnd('\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        Assert.True(lines.Count > 0, "ikd 解析器没有输出");
        string last = lines[^1];
        Assert.True(last.StartsWith("errors=", StringComparison.Ordinal),
            "最后一行应为 errors=N，实际:\n" + buf);
        int declared = int.Parse(last.Substring("errors=".Length));
        lines.RemoveAt(lines.Count - 1);
        Assert.Equal(declared, lines.Count, "errors=N 与实际诊断行数不一致:\n" + buf);
        return lines;
    }

    private static void AssertSame(string context, string source)
    {
        var expected = CSharpDiags(source);
        string dir = Path.Combine(Path.GetTempPath(), "ikd-selfparse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "s.ikd");
            File.WriteAllText(file, source, new UTF8Encoding(false));
            var actual = IkdDiags(file);
            Assert.Equal(string.Join("\n", expected), string.Join("\n", actual),
                context + " 的诊断不一致");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* 忽略 */ }
        }
    }

    [Test]
    public static void AllExamplesParseClean()
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "examples"));
        foreach (var file in Directory.GetFiles(dir, "*.ikd").OrderBy(f => f, StringComparer.Ordinal))
        {
            string source = File.ReadAllText(file, Encoding.UTF8);
            var expected = CSharpDiags(source);
            Assert.Equal(0, expected.Count,
                Path.GetFileName(file) + " 在 C# 解析器下应无诊断:\n" + string.Join("\n", expected));
            var actual = IkdDiags(file);
            Assert.Equal(0, actual.Count,
                Path.GetFileName(file) + " 在 ikd 解析器下应无诊断:\n" + string.Join("\n", actual));
        }
    }

    [Test]
    public static void SelfHostSourcesParseClean()
    {
        string dir = SelfHostDir();
        foreach (var file in Directory.GetFiles(dir, "*.ikd").OrderBy(f => f, StringComparer.Ordinal))
        {
            var (code, diags) = ParseWithCSharp(file);
            Assert.Equal(0, diags.Count,
                Path.GetFileName(file) + " 在 C# 解析器下应无诊断:\n" + string.Join("\n", diags));
            var actual = IkdDiags(file);
            Assert.Equal(0, actual.Count,
                Path.GetFileName(file) + " 在 ikd 解析器下应无诊断:\n" + string.Join("\n", actual));
        }
    }

    private static (int Code, List<string> Diags) ParseWithCSharp(string path)
    {
        var src = SourceText.FromFile(path);
        var bag = new DiagnosticBag();
        bag.SetSource(src);
        Parser.Parse(src, bag);
        return (bag.ErrorCount, bag.Items.Select(d => d.ToString()).ToList());
    }

    [Test]
    public static void EmptyProgram() => AssertSame("empty", "");

    [Test]
    public static void MissingInitializers()
        => AssertSame("create let/var", "create let x = 1\ncreate let y\ncreate var z\ncreate const k");

    [Test]
    public static void UnclosedBlocks()
        => AssertSame("blocks", "create fn f() {\n  if (x) {\n    return 1;\n");

    [Test]
    public static void MissingMethodBody()
        => AssertSame("method", "class C {\n  fn f()\n}");

    [Test]
    public static void BadParameterList()
        => AssertSame("params", "create fn f(a: , b) { return 0; }");

    [Test]
    public static void ForWithoutIn()
        => AssertSame("for", "create fn f() { for x { } }");

    [Test]
    public static void DoWithoutWhile()
        => AssertSame("do", "create fn f() { do { } (1); }");

    [Test]
    public static void TryWithoutCatch()
        => AssertSame("try", "create fn f() { try { } }");

    [Test]
    public static void ImportWithoutPath()
        => AssertSame("import", "import\nfn f() { }");

    [Test]
    public static void MacroWithoutBody()
        => AssertSame("macro", "macro M\nfn f() { }");

    [Test]
    public static void StructWithMethod()
        => AssertSame("struct-method", "struct S {\n  x: Int;\n  fn f() { }\n}");

    [Test]
    public static void StructFieldWithoutType()
        => AssertSame("struct-field", "struct S {\n  x;\n}");

    [Test]
    public static void InterfaceWithField()
        => AssertSame("interface-field", "interface I {\n  var x: Int;\n}");

    [Test]
    public static void NewWithoutCall()
        => AssertSame("new", "create fn f() { let d = new Dog; return 0; }");

    [Test]
    public static void MatchMissingArrow()
        => AssertSame("match", "create fn f(x) { return match x {\n  1 { 2 }\n}; }");

    [Test]
    public static void TernaryMissingColon()
        => AssertSame("ternary", "create fn f(c) { return c ? 1 2; }");

    [Test]
    public static void UnclosedParenCall()
        => AssertSame("call", "create fn f() { g(1, 2; }");

    [Test]
    public static void LambdaUnclosedPipe()
        => AssertSame("lambda", "create fn f() { let g = |x x + 1; return 0; }");

    [Test]
    public static void ClassInheritBadType()
        => AssertSame("inherit", "class C : 1 { }");

    [Test]
    public static void ModifierOnLocal()
        => AssertSame("modifier", "create fn f() { static let x = 1; }");

    [Test]
    public static void ExtraBrace()
        => AssertSame("extra-brace", "create fn f() { }\n}");

    [Test]
    public static void SwitchMissingBrace()
        => AssertSame("switch", "create fn f(x) { switch (x) case 1 { } }");

    [Test]
    public static void GenericListMissingClose()
        => AssertSame("generic", "create let xs: List<Int = []");

    [Test]
    public static void NestedGenericTypes()
        => AssertSame("nested-generic", "create let m: Map<Str, List<Int>> = {}");
}
