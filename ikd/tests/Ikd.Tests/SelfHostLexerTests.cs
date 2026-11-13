using System.Text;
using Ikd.Compiler;
using Ikd.Compiler.Diagnostics;
using Ikd.Compiler.Syntax;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// 自举 Stage 0：ikd 版词法器（selfhost/lexer.ikd）与 C# 版 Lexer 的 token 流一致。
/// </summary>
public static class SelfHostLexerTests
{
    private static string SelfHostDir()
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "selfhost"));

    private static (string Kinds, int Errors) LexCSharp(string source)
    {
        var src = SourceText.From(source, "t.ikd");
        var bag = new DiagnosticBag();
        bag.SetSource(src);
        var tokens = new Lexer(src, bag).LexAll();
        return (string.Join(",", tokens.Select(t => t.Kind)), bag.ErrorCount);
    }

    private static (string Kinds, int Errors) LexIkd(string sourcePath)
    {
        string main = Path.Combine(SelfHostDir(), "main.ikd");
        var result = Compilation.CompileFile(main);
        Assert.True(result.Success,
            "ikd 词法器应编译成功:\n" + string.Join("\n", result.Diagnostics.Items));

        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(result.Image!).Run(new[] { sourcePath });
            Assert.Equal(0, code, "ikd 词法器运行失败:\n" + buf);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }

        var lines = buf.ToString().Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        Assert.Equal(2, lines.Length, "输出应为两行，实际:\n" + buf);
        Assert.True(lines[1].StartsWith("errors=", StringComparison.Ordinal),
            "第二行应为 errors=N，实际:\n" + buf);
        return (lines[0], int.Parse(lines[1].Substring("errors=".Length)));
    }

    private static void AssertSame(string context, string source)
    {
        var expected = LexCSharp(source);
        var actual = LexIkdFileSource(context, source);
        Assert.Equal(expected.Kinds, actual.Kinds, context + " 的 token 流不一致");
        Assert.Equal(expected.Errors, actual.Errors, context + " 的错误数不一致");
    }

    private static (string Kinds, int Errors) LexIkdFileSource(string context, string source)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ikd-selftok-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "s.ikd");
            File.WriteAllText(file, source, new UTF8Encoding(false));
            return LexIkd(file);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* 忽略 */ }
        }
    }

    [Test]
    public static void AllExamplesTokenizeLikeCSharp()
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "..", "..", "examples"));
        foreach (var file in Directory.GetFiles(dir, "*.ikd").OrderBy(f => f, StringComparer.Ordinal))
        {
            string source = File.ReadAllText(file, Encoding.UTF8);
            var expected = LexCSharp(source);
            var actual = LexIkd(file);
            Assert.Equal(expected.Kinds, actual.Kinds,
                Path.GetFileName(file) + " 的 token 流不一致");
            Assert.Equal(expected.Errors, actual.Errors,
                Path.GetFileName(file) + " 的错误数不一致");
        }
    }

    [Test]
    public static void OperatorsAndPunctuation()
        => AssertSame("operators",
            "+-*/%( ){ }[],.:;?<> == != <= >= && || | ?? ?. => = ! "
            + "+= -= *= /= %= &= |= ^= <<= >>= << >> & ^ ~");

    [Test]
    public static void KeywordsAll()
        => AssertSame("keywords",
            "class struct interface enum fn let var const if else while do for in "
            + "loop break continue return match when switch case default throw try "
            + "catch finally this super new import as pub static override abstract "
            + "virtual true false null and or not is macro");

    [Test]
    public static void IdentifiersAndUnicode()
        => AssertSame("identifiers", "hello _x 变量名 x1 名字_2");

    [Test]
    public static void NumberLiterals()
        => AssertSame("numbers",
            "42 0xFF 0X1F 0b1011 0B11 1_000_000 18446744073709551615 "
            + "3.14 1e3 2.5e-2 1.5.abs 0.5 1E+9");

    [Test]
    public static void StringsAndInterpolation()
        => AssertSame("strings",
            "\"hello\" \"a\\nb\\t\\\\ \\\" \\u{4F60}\" "
            + "\"hi ${name}, ${a + 1}!\" \"x ${f(\"in\")} y\" "
            + "\"nested ${m[{\"k\": 1}]}\"");

    [Test]
    public static void Comments()
        => AssertSame("comments",
            "a // line\n b /* block\n comment */ c /* one /* two */ still */ d");

    [Test]
    public static void UnterminatedInputs()
        => AssertSame("unterminated", "\"abc /* oops 0x 0b 1e 12abc");

    [Test]
    public static void BadCharacters()
        => AssertSame("badchars", "create let x = # @ 1 ` a");

    [Test]
    public static void EmptySource()
        => AssertSame("empty", "");

    [Test]
    public static void MultiLineAndCrLf()
        => AssertSame("crlf", "a\r\nbb\r\nccc\ncreate let x = 1");
}
