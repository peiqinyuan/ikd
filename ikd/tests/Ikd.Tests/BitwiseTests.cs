using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>位运算：&amp; | ^ &lt;&lt; &gt;&gt; ~ 及复合赋值。</summary>
public static class BitwiseTests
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

    private static void AssertOut(string expected, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + output);
        Assert.Equal(expected, output);
    }

    private static void AssertRuntimeError(string part, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(1, code, "应运行失败，输出:\n" + output);
        Assert.Contains(part, output);
    }

    [Test]
    public static void BasicOps()
        => AssertOut("2 7 5 -8 1024 -4\n", """
            create fn main(args) {
                println(toStr(6 & 3) + " " + toStr(6 | 3) + " " + toStr(6 ^ 3) + " " +
                        toStr(~7) + " " + toStr(1 << 10) + " " + toStr(-8 >> 1));
                return 0;
            }
            """);

    [Test]
    public static void Precedence()
        => AssertOut("3 0 24 8 true\n", """
            create fn main(args) {
                println(toStr(1 | 2 & 3) + " " + toStr(1 ^ 3 & 1) + " " +
                        toStr(1 + 2 << 3) + " " + toStr(1 << 2 + 1) + " " +
                        toStr((1 | 2) == 3));
                return 0;
            }
            """);

    [Test]
    public static void CompoundAssignment()
        => AssertOut("25\n", """
            create fn main(args) {
                var x = 1;
                x |= 2;
                x <<= 3;
                x ^= 1;
                x &= 0xFF;
                println(toStr(x));
                return 0;
            }
            """);

    [Test]
    public static void ShiftEdges()
        => AssertOut("0 -1\n", """
            create fn main(args) {
                println(toStr(1 << 64) + " " + toStr(-1 >> 64));
                return 0;
            }
            """);

    [Test]
    public static void NegativeShiftRejected()
        => AssertRuntimeError("位移位数不能为负", """
            create fn main(args) {
                println(toStr(1 << -1));
                return 0;
            }
            """);

    [Test]
    public static void NonIntRejected()
        => AssertRuntimeError("需要两个 Int", """
            create fn main(args) {
                println(toStr(1 & "a"));
                return 0;
            }
            """);
}
