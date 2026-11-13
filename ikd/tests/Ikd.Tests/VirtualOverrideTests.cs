using System.Text;
using Ikd.Compiler;
using Ikd.Compiler.Diagnostics;
using Ikd.Compiler.Syntax;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>virtual / override 语义。</summary>
public static class VirtualOverrideTests
{
    private static string Normalize(string s) => s.Replace("\r\n", "\n").Replace("\r", "\n");

    private static string Compile(string source)
    {
        var result = Compilation.CompileSource(source);
        if (result.Success) return "";
        var sb = new StringBuilder();
        foreach (var d in result.Diagnostics.Items) sb.AppendLine(d.ToString());
        return Normalize(sb.ToString());
    }

    private static (string Stdout, int Code) Run(string source)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ikd-virt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "main.ikd");
        File.WriteAllText(file, source, new UTF8Encoding(false));
        try
        {
            var result = Compilation.CompileFile(file);
            if (!result.Success)
            {
                var sb = new StringBuilder();
                foreach (var d in result.Diagnostics.Items) sb.AppendLine(d.ToString());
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

    private static void AssertOut(string expected, string source)
    {
        var (stdout, code) = Run(source);
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        Assert.Equal(expected, stdout);
    }

    private static void assertError(string code, string source)
    {
        var diag = Compile(source);
        Assert.Contains(code, diag, "应报 " + code + "，实际:\n" + diag);
    }

    // ---------------- 运行时行为 ----------------

    [Test]
    public static void VirtualOverrideDispatch()
        => AssertOut("circle\ncircle area=3.14\n",
            """
            class Shape {
                virtual fn name(): Str { return "shape"; }
                virtual fn area(): Float { return 0.0; }
                fn describe(): Str { return this.name() + " area=" + toStr(this.area()); }
            }
            class Circle : Shape {
                override fn name(): Str { return "circle"; }
                override fn area(): Float { return 3.14; }
            }
            create fn main(args) {
                let s = Circle();
                println(s.name());
                println(s.describe());
                return 0;
            }
            """);

    [Test]
    public static void OverrideAbstractMethod()
        => AssertOut("woof\n",
            """
            abstract class Animal {
                abstract fn speak(): Str;
            }
            class Dog : Animal {
                override fn speak(): Str { return "woof"; }
            }
            create fn main(args) { println(Dog().speak()); return 0; }
            """);

    [Test]
    public static void DeepOverrideChain()
        => AssertOut("ABC\nC\n",
            """
            class A {
                virtual fn f(): Str { return "A"; }
            }
            class B : A {
                override fn f(): Str { return "B"; }
            }
            class C : B {
                override fn f(): Str { return "C"; }
            }
            create fn main(args) {
                let a = A();
                let b = B();
                let c = C();
                println(a.f() + b.f() + c.f());
                println(c.f());
                return 0;
            }
            """);

    [Test]
    public static void SuperCallInOverride()
        => AssertOut("sub+base\n",
            """
            class Base {
                virtual fn greet(): Str { return "base"; }
            }
            class Sub : Base {
                override fn greet(): Str { return "sub+" + super.greet(); }
            }
            create fn main(args) { println(Sub().greet()); return 0; }
            """);

    [Test]
    public static void InterfaceImplWithoutOverride()
        => AssertOut("woof\n",
            """
            interface Speak { fn speak(): Str; }
            class Dog : Speak {
                fn speak(): Str { return "woof"; }
            }
            create fn main(args) { println(Dog().speak()); return 0; }
            """);

    [Test]
    public static void OverrideInterfaceImpl()
        => AssertOut("woof\n",
            """
            interface Speak { fn speak(): Str; }
            class Dog : Speak {
                override fn speak(): Str { return "woof"; }
            }
            create fn main(args) { println(Dog().speak()); return 0; }
            """);

    [Test]
    public static void OverrideThroughBaseReference()
        => AssertOut("B\n",
            """
            class A {
                virtual fn f(): Str { return "A"; }
                fn g(): Str { return this.f(); }
            }
            class B : A {
                override fn f(): Str { return "B"; }
            }
            create fn main(args) {
                let a = B();
                println(a.g());
                return 0;
            }
            """);

    // ---------------- 错误检查 ----------------

    [Test]
    public static void OverrideWithoutBaseMethod()
        => assertError("E3038",
            """
            class A {
                fn f() { return 1; }
            }
            class B : A {
                override fn g() { return 2; }
            }
            """);

    [Test]
    public static void OverrideNonVirtualBase()
        => assertError("E3039",
            """
            class A {
                fn f() { return 1; }
            }
            class B : A {
                override fn f() { return 2; }
            }
            """);

    [Test]
    public static void RedefineFinalWithoutOverride()
        => assertError("E3039",
            """
            class A {
                fn f() { return 1; }
            }
            class B : A {
                fn f() { return 2; }
            }
            """);

    [Test]
    public static void OverrideArityMismatch()
        => assertError("E3009",
            """
            class A {
                virtual fn f() { return 1; }
            }
            class B : A {
                override fn f(x) { return x; }
            }
            """);

    [Test]
    public static void OverrideOnClassWithoutBase()
        => assertError("E3038",
            """
            class A {
                override fn f() { return 1; }
            }
            """);

    [Test]
    public static void VirtualOnStaticMethod()
        => assertError("E2011", "class A { static virtual fn f() { return 1; } }");

    [Test]
    public static void VirtualOnConstructor()
        => assertError("E2011", "class A { virtual init() { } }");

    [Test]
    public static void VirtualInInterface()
        => assertError("E2011", "interface I { virtual fn f(): Str; }");

    [Test]
    public static void VirtualPlusAbstract()
        => assertError("E2011", "abstract class A { virtual abstract fn f(): Str; }");

    [Test]
    public static void StaticOverride()
        => assertError("E2011",
            """
            class A {
                static fn f() { return 1; }
            }
            class B : A {
                static override fn f() { return 2; }
            }
            """);

    [Test]
    public static void VirtualOnTopLevelFn()
        => assertError("E2011", "virtual fn f() { return 1; }");

    [Test]
    public static void VirtualOnLocalVar()
        => assertError("E2011", "create fn main(args) { virtual let x = 1; return 0; }");

    [Test]
    public static void VirtualOnClassDecl()
        => assertError("E2011", "virtual class A { }");

    [Test]
    public static void DuplicateVirtualModifier()
    {
        var src = SourceText.From("class A { virtual virtual fn f() { return 1; } }", "test.ikd");
        var bag = new DiagnosticBag();
        Parser.Parse(src, bag);
        Assert.Contains("E2010", string.Join("\n", bag.Select(d => d.ToString())));
    }

    [Test]
    public static void VirtualKeywordIsKeyword()
    {
        var src = SourceText.From("class A { virtual fn f() { return 1; } }", "test.ikd");
        var bag = new DiagnosticBag();
        var unit = Parser.Parse(src, bag);
        Assert.False(bag.HasErrors, string.Join("\n", bag.Select(d => d.ToString())));
        var cls = Assert2.IsType<ClassDecl>(unit.Statements[0]);
        var m = Assert2.IsType<MethodDecl>(cls.Members[0]);
        Assert.True(m.Mods.IsVirtual);
        Assert.False(m.Mods.IsOverride);
    }
}
