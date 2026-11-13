using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>struct：不可变记录（按位置构造、字段只读、结构化判等）。</summary>
public static class StructTests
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
    {
        var result = Compilation.CompileSource(source);
        return string.Join("\n", result.Diagnostics.Items);
    }

    private static void AssertOut(string expected, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + output);
        Assert.Equal(expected, output);
    }

    private static void AssertOutContains(string part, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + output);
        Assert.Contains(part, output);
    }

    private static void AssertCompileError(string code, string source)
        => Assert.Contains(code, Diagnostics(source));

    private static void AssertRuntimeError(string part, string source)
    {
        var (output, code) = Run(source);
        Assert.Equal(1, code, "应运行失败，输出:\n" + output);
        Assert.Contains(part, output);
    }

    [Test]
    public static void ConstructAndInspect()
        => AssertOut("1,2\nPoint\ntrue false\n48\n", """
            struct Point { x: Int; y: Int; }
            create fn main(args) {
                let p = Point(1, 2);
                println(toStr(p.x) + "," + toStr(p.y));
                println(typeOf(p));
                println(toStr(p is Point) + " " + toStr(p is Int));
                println(toStr(sizeof(p)));
                return 0;
            }
            """);

    [Test]
    public static void FieldsAreReadOnly()
        => AssertOutContains("只读", """
            struct P { x: Int; }
            create fn main(args) {
                let p = P(1);
                try {
                    p.x = 2;
                    println("不该到这");
                } catch e {
                    println(toStr(e));
                }
                return 0;
            }
            """);

    [Test]
    public static void StructuralEquality()
        => AssertOut("true false true\ntrue\n", """
            struct P { x: Int; y: Str; }
            create fn main(args) {
                let a = P(1, "s");
                let b = P(1, "s");
                let c = P(2, "s");
                println(toStr(a == b) + " " + toStr(a == c) + " " + toStr(a != c));
                println(toStr([a].contains(b)));
                return 0;
            }
            """);

    [Test]
    public static void NestedStructuralEquality()
        => AssertOut("true\nfalse\n", """
            struct P { x: Int; }
            struct Q { p: P; name: Str; }
            create fn main(args) {
                println(toStr(Q(P(1), "a") == Q(P(1), "a")));
                println(toStr(Q(P(1), "a") == Q(P(2), "a")));
                return 0;
            }
            """);

    [Test]
    public static void NotIterable()
        => AssertRuntimeError("不可迭代", """
            struct P { x: Int; }
            create fn main(args) {
                for v in P(1) { println(toStr(v)); }
                return 0;
            }
            """);

    [Test]
    public static void WrongArityReported()
        => AssertCompileError("E3004", """
            struct P { x: Int; y: Int; }
            create fn main(args) {
                let p = P(1);
                return 0;
            }
            """);

    [Test]
    public static void InheritStructRejected()
        => AssertCompileError("E3010", """
            struct P { x: Int; }
            class C : P { }
            create fn main(args) { return 0; }
            """);

    [Test]
    public static void MethodRejected()
        => AssertCompileError("E2011", """
            struct P {
                x: Int;
                fn f() { return 1; }
            }
            create fn main(args) { return 0; }
            """);

    [Test]
    public static void DefaultValueRejected()
        => AssertCompileError("E2011", """
            struct P { x: Int = 1; }
            create fn main(args) { return 0; }
            """);

    [Test]
    public static void DuplicateFieldReported()
        => AssertCompileError("E3008", """
            struct P { x: Int; x: Str; }
            create fn main(args) { return 0; }
            """);
}
