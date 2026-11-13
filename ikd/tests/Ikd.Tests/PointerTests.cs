using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>指针原语 ptr.*：列表元素 / 对象字段 / 算术 / 空指针 / 越界 / 类型标签。</summary>
public static class PointerTests
{
    private static string NewDir()
    {
        string p = Path.Combine(Path.GetTempPath(), "ikd-ptr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(p);
        return p;
    }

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
        Assert.Equal(0, code, source + "\n" + stdout);
        Assert.Equal(expected, stdout, source);
    }

    [Test]
    public static void WritesThroughListElement()
    {
        AssertOut("10\n99\n",
            "create fn main(args) {\n" +
            "    let xs = [10, 20, 30];\n" +
            "    let p = ptr.of(\"Int\", xs, 0);\n" +
            "    println(toStr(ptr.get(p)));\n" +
            "    ptr.set(p, 99);\n" +
            "    println(toStr(xs.get(0)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void WritesThroughObjectField()
    {
        AssertOut("7,9\nInt\n",
            "class Point { var x: Int; var y: Int; }\n" +
            "create fn main(args) {\n" +
            "    let pt = Point();\n" +
            "    let px = ptr.field(pt, \"x\");\n" +
            "    let py = ptr.field(pt, \"y\");\n" +
            "    ptr.set(px, 7);\n" +
            "    ptr.set(py, 9);\n" +
            "    println(toStr(pt.x) + \",\" + toStr(pt.y));\n" +
            "    println(typeOf(ptr.get(px)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ArithmeticMovesByElement()
    {
        AssertOut("20\n30\n1\n10\n",
            "create fn main(args) {\n" +
            "    let xs = [10, 20, 30];\n" +
            "    let p = ptr.of(\"Int\", xs, 0);\n" +
            "    let q = ptr.add(p, 1);\n" +
            "    println(toStr(ptr.get(q)));\n" +
            "    let r = ptr.add(q, 1);\n" +
            "    println(toStr(ptr.get(r)));\n" +
            "    println(toStr(ptr.diff(r, q)));\n" +
            "    println(toStr(ptr.get(ptr.sub(q, 1))));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void NullDerefThrows()
    {
        AssertOut("null\ntrue\n",
            "create fn main(args) {\n" +
            "    let np = ptr.of(\"Int\", null, 0);\n" +
            "    println(toStr(np));\n" +
            "    try { ptr.get(np); } catch e { println(toStr(e).startsWith(\"NullReferenceError\")); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void OutOfRangeThrows()
    {
        AssertOut("IndexError: 下标 9 超出范围 (长度 3)\n",
            "create fn main(args) {\n" +
            "    let xs = [1, 2, 3];\n" +
            "    try { ptr.get(ptr.of(\"Int\", xs, 9)); }\n" +
            "    catch e { println(toStr(e)); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void DiffAcrossStoresThrows()
    {
        AssertOut("true\n",
            "create fn main(args) {\n" +
            "    let a = [1, 2];\n" +
            "    let b = [1, 2];\n" +
            "    let pa = ptr.of(\"Int\", a, 0);\n" +
            "    let pb = ptr.of(\"Int\", b, 0);\n" +
            "    try { ptr.diff(pa, pb); }\n" +
            "    catch e { println(toStr(e).startsWith(\"TypeError\")); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void StructFieldWriteThrows()
    {
        AssertOut("true\n",
            "struct P { x: Int; y: Int; }\n" +
            "create fn main(args) {\n" +
            "    let p = P(1, 2);\n" +
            "    let px = ptr.field(p, \"x\");\n" +
            "    try { ptr.set(px, 9); }\n" +
            "    catch e { println(toStr(e).startsWith(\"TypeError\")); }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ElementTypeTagComesFromValue()
    {
        AssertOut("Ptr<Float>\nFloat\nPtr<Str>\n",
            "create fn main(args) {\n" +
            "    let xs = [1.5];\n" +
            "    let p = ptr.of(null, xs, 0);\n" +
            "    println(toStr(p));\n" +
            "    println(typeOf(ptr.get(p)));\n" +
            "    let s = [\"hi\"];\n" +
            "    println(toStr(ptr.of(null, s, 0)));\n" +
            "    return 0;\n}");
    }
}
