using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>do/while、switch、标签 break/continue。</summary>
public static class ControlFlowTests
{
    private static (string Output, int Code) Run(string source)
    {
        var result = Compilation.CompileSource(source);
        if (!result.Success)
            throw new AssertFailedException("应编译成功:\n" +
                string.Join("\n", result.Diagnostics.Items));

        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(result.Image!).Run(Array.Empty<string>());
            return (buf.ToString().Replace("\r\n", "\n"), code);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
    }

    private static string Diagnostics(string source)
        => string.Join("\n", Compilation.CompileSource(source).Diagnostics.Items);

    private static void AssertOut(string expected, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + output);
        Assert.Equal(expected, output);
    }

    private static void AssertCompileError(string code, string source)
        => Assert.Contains(code, Diagnostics(source));

    [Test]
    public static void DoWhileRunsAtLeastOnce()
        => AssertOut("1\n", """
            create fn main(args) {
                var i = 0;
                do { i = i + 1; } while (false);
                println(toStr(i));
                return 0;
            }
            """);

    [Test]
    public static void DoWhileLoops()
        => AssertOut("3\n", """
            create fn main(args) {
                var i = 0;
                do { i = i + 1; } while (i < 3);
                println(toStr(i));
                return 0;
            }
            """);

    [Test]
    public static void SwitchMatchesOneCase()
        => AssertOut("two\n", """
            create fn main(args) {
                switch (2) {
                    case 1 { println("one"); }
                    case 2 { println("two"); }
                    default { println("other"); }
                }
                return 0;
            }
            """);

    [Test]
    public static void SwitchDefaultAndExpressionCase()
        => AssertOut("other\nhit\n", """
            create fn main(args) {
                let x = 9;
                switch (x) {
                    case 1 + 1 { println("two"); }
                    default { println("other"); }
                }
                switch (x) {
                    case 8 + 1 { println("hit"); }
                    default { println("miss"); }
                }
                return 0;
            }
            """);

    [Test]
    public static void SwitchBreakAndContinue()
        => AssertOut("32\n", """
            create fn main(args) {
                var t = 0;
                for y in range(0, 4) {
                    switch (y) {
                        case 1 { continue; }
                        case 2 { break; }
                        default { t = t + 1; }
                    }
                    t = t + 10;
                }
                println(toStr(t));
                return 0;
            }
            """);

    [Test]
    public static void LabeledBreakContinue()
        => AssertOut("2\n", """
            create fn main(args) {
                var u = 0;
                outer: for a in range(0, 3) {
                    for b in range(0, 3) {
                        if (b == 1) { continue outer; }
                        if (a == 2) { break outer; }
                        u = u + 1;
                    }
                }
                println(toStr(u));
                return 0;
            }
            """);

    [Test]
    public static void UnknownLabelReported()
        => AssertCompileError("E3016", """
            create fn main(args) {
                for x in range(0, 1) { break nope; }
                return 0;
            }
            """);

    [Test]
    public static void ContinueSwitchLabelReported()
        => AssertCompileError("E3017", """
            create fn main(args) {
                sw: switch (1) {
                    case 1 { continue sw; }
                }
                return 0;
            }
            """);

    [Test]
    public static void BreakOutsideReported()
        => AssertCompileError("E3016", """
            create fn main(args) {
                break;
                return 0;
            }
            """);
}
