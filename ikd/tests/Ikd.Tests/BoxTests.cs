using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>Box 三维限容容器：字节预算、put/get/下标/遍历、Hash_ENCRYPTION、溢出报错。</summary>
public static class BoxTests
{
    private static string NewDir()
    {
        string p = Path.Combine(Path.GetTempPath(), "ikd-box-" + Guid.NewGuid().ToString("N"));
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
        Assert.Equal(0, code, "退出码非 0，输出:\n" + stdout);
        Assert.Equal(expected, stdout);
    }

    // ---------------- 构造 / 容量 ----------------

    [Test]
    public static void ConstructAndCapacity()
    {
        AssertOut("Box\n24\n[2, 4, 3]\n",
            "create fn main(args) {\n" +
            "    let b = Box(2, 4, 3);\n" +
            "    println(typeOf(b));\n" +
            "    println(toStr(b.capacity()));\n" +
            "    println(toStr(b.dims()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ConstructRejectsBadDims()
    {
        // 参数个数：编译期报错
        foreach (var src in new[]
        {
            "create let b = Box(1, 2);",
            "create let b = Box(1, 2, 3, 4);",
        })
        {
            var (stdout, code) = Run(
                "create fn main(args) {\n    " + src + "\n    return 0;\n}");
            Assert.Equal(-1, code, "应当编译失败: " + src + "\n" + stdout);
        }

        // 非 Int / 负数：运行期报错（内置函数不做实参类型检查）
        foreach (var src in new[]
        {
            "Box(\"a\", 2, 3);",
            "Box(1, -2, 3);",
        })
        {
            var (stdout, code) = Run(
                "create fn main(args) {\n" +
                "    try { " + src + " println(\"没抛\"); }\n" +
                "    catch e { println(\"抛了\"); }\n" +
                "    return 0;\n}");
            Assert.Equal(0, code, src + "\n" + stdout);
            Assert.Equal("抛了\n", stdout);
        }
    }

    [Test]
    public static void ConstructRejectsNegativeAtRuntime()
    {
        var (stdout, code) = Run(
            "create fn mk(w) { return Box(1, w, 3); }\n" +
            "create fn main(args) {\n" +
            "    try { mk(-2); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    // ---------------- put 与字节预算 ----------------

    [Test]
    public static void PutAccountsBytesBySizeof()
    {
        // Int=8, Bool=1, "AB"=16+2*2=20；容量 1000 → free = 971
        AssertOut("8\n9\n29\n971\n",
            "create fn main(args) {\n" +
            "    let b = Box(10, 10, 10);\n" +
            "    b.put(42); println(toStr(b.used()));\n" +
            "    b.put(true); println(toStr(b.used()));\n" +
            "    b.put(\"AB\"); println(toStr(b.used()));\n" +
            "    println(toStr(b.free()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void PutIntoFullBoxThrows()
    {
        // 容量 8：一个 Int 就满
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    let b = Box(2, 2, 2);\n" +
            "    b.put(1);\n" +
            "    try { b.put(2); println(\"没抛\"); }\n" +
            "    catch e { println(toStr(e).startsWith(\"OverflowError\")); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("true\n", stdout);
    }

    [Test]
    public static void PutValueLargerThanWholeBoxThrows()
    {
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    let b = Box(1, 1, 1);   // 1 字节\n" +
            "    try { b.put(\"你好\"); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    println(toStr(b.isEmpty()));\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\ntrue\n", stdout);
    }

    [Test]
    public static void CanFitAndIsFull()
    {
        AssertOut("true\nfalse\ntrue\nfalse\n",
            "create fn main(args) {\n" +
            "    let b = Box(2, 2, 2);   // 8 字节\n" +
            "    println(toStr(b.canFit(7)));\n" +
            "    println(toStr(b.canFit(\"hello\")));   // 16+10=26 字节 > 8\n" +
            "    b.put(1);\n" +
            "    println(toStr(b.isFull()));\n" +
            "    println(toStr(b.isEmpty()));\n" +
            "    return 0;\n}");
    }

    // ---------------- get / set / 下标 ----------------

    [Test]
    public static void GetSetAndIndexers()
    {
        AssertOut("42\n42\n100\n100\n",
            "create fn main(args) {\n" +
            "    let b = Box(3, 3, 3);\n" +
            "    b.put(42);\n" +
            "    println(toStr(b.get(0)));\n" +
            "    println(toStr(b[0]));\n" +
            "    b[0] = 100;\n" +
            "    println(toStr(b[0]));\n" +
            "    println(toStr(b.get(0)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void NegativeIndexWraps()
    {
        AssertOut("30\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(10); b.put(20); b.put(30);\n" +
            "    println(toStr(b[-1]));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void IndexOutOfRangeThrows()
    {
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    let b = Box(3, 3, 3);\n" +
            "    b.put(1);\n" +
            "    try { b.get(5); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    try { b[9]; println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n抛了\n", stdout);
    }

    [Test]
    public static void SetBiggerValueChecksCapacity()
    {
        // 容量 1 字节，装着 Bool；替换成 Int(8B) → OverflowError，且原值不变
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    let b = Box(1, 1, 1);\n" +
            "    b.put(true);\n" +
            "    try { b[0] = 123; println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    println(toStr(b[0]));\n" +
            "    println(toStr(b.used()));\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\ntrue\n1\n", stdout);
    }

    // ---------------- 遍历 / 长度 ----------------

    [Test]
    public static void IterateWithFor()
    {
        AssertOut("3\n6\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(1); b.put(2); b.put(3);\n" +
            "    var sum = 0;\n" +
            "    for x in b { sum += x; }\n" +
            "    println(toStr(len(b)));\n" +
            "    println(toStr(sum));\n" +
            "    return 0;\n}");
    }

    // ---------------- remove / clear ----------------

    [Test]
    public static void RemoveAtFreesSpace()
    {
        AssertOut("11\n8\ntrue\n",
            "create fn main(args) {\n" +
            "    let b = Box(3, 3, 3);   // 27 字节\n" +
            "    b.put(1); b.put(2); b.put(3);   // 24 字节\n" +
            "    let v = b.removeAt(2);\n" +
            "    println(toStr(b.free()));\n" +
            "    println(toStr(b.used() - 8));\n" +
            "    println(toStr(v == 3));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void RemoveAndClear()
    {
        AssertOut("true\n1\nfalse\n0\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(7); b.put(8);\n" +
            "    println(toStr(b.remove(7)));\n" +
            "    println(toStr(b.count()));\n" +
            "    println(toStr(b.contains(7)));\n" +
            "    b.clear();\n" +
            "    println(toStr(b.used()));\n" +
            "    return 0;\n}");
    }

    // ---------------- 查找 / 高阶方法 ----------------

    [Test]
    public static void ContainsAndIndexOf()
    {
        AssertOut("true 1\nfalse -1\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(10); b.put(20); b.put(30);\n" +
            "    println(toStr(b.contains(20)) + \" \" + toStr(b.indexOf(20)));\n" +
            "    println(toStr(b.contains(99)) + \" \" + toStr(b.indexOf(99)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HigherOrderMethods()
    {
        AssertOut("[2, 4, 6]\n[3]\n6\n3\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(1); b.put(2); b.put(3);\n" +
            "    println(toStr(b.map(|x| x * 2)));\n" +
            "    println(toStr(b.filter(|x| x > 2)));\n" +
            "    println(toStr(b.fold(0, |acc, x| acc + x)));\n" +
            "    println(toStr(b.find(|x| x >= 3)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ToListCopies()
    {
        AssertOut("[1, 2]\n[1, 2]\ntrue\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(1); b.put(2);\n" +
            "    let l = b.toList();\n" +
            "    println(toStr(l));\n" +
            "    println(toStr(b.toList()));\n" +
            "    println(toStr(l is List));\n" +
            "    return 0;\n}");
    }

    // ---------------- Hash_ENCRYPTION ----------------

    [Test]
    public static void HashDeterministicAndAlgoLengths()
    {
        AssertOut("64\n32\n40\n128\ntrue\ntrue\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(1); b.put(\"ab\");\n" +
            "    let h1 = b.Hash_ENCRYPTION();\n" +
            "    println(toStr(len(h1)));\n" +
            "    println(toStr(len(b.Hash_ENCRYPTION(\"MD5\"))));\n" +
            "    println(toStr(len(b.Hash_ENCRYPTION(\"SHA1\"))));\n" +
            "    println(toStr(len(b.Hash_ENCRYPTION(\"SHA512\"))));\n" +
            "    println(toStr(h1 == b.Hash_ENCRYPTION()));\n" +
            "    println(toStr(h1 != b.Hash_ENCRYPTION(\"MD5\")));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HashChangesWhenContentChanges()
    {
        AssertOut("true\n",
            "create fn main(args) {\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(1);\n" +
            "    let before = b.Hash_ENCRYPTION();\n" +
            "    b.put(2);\n" +
            "    println(toStr(before != b.Hash_ENCRYPTION()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HashIgnoresInsertionOrderForMaps()
    {
        // 同一批键值放进 Map，插入顺序不同 → 哈希一致
        AssertOut("true\n",
            "create fn main(args) {\n" +
            "    let m1 = Map(\"a\", 1, \"b\", 2);\n" +
            "    let m2 = Map();\n" +
            "    m2[\"b\"] = 2; m2[\"a\"] = 1;\n" +
            "    let b = Box(9, 9, 9);\n" +
            "    b.put(m1);\n" +
            "    let h1 = b.Hash_ENCRYPTION();\n" +
            "    b.clear(); b.put(m2);\n" +
            "    println(toStr(h1 == b.Hash_ENCRYPTION()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void HashRejectsUnknownAlgo()
    {
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    let b = Box(1, 1, 1);\n" +
            "    try { b.Hash_ENCRYPTION(\"CRC32\"); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    // ---------------- 类型身份 / 限制 ----------------

    [Test]
    public static void IsBoxAndTypeAnnotation()
    {
        AssertOut("true\nfalse\n8\n",
            "create fn cap(b: Box): Int { return b.capacity(); }\n" +
            "create fn main(args) {\n" +
            "    let b = Box(2, 2, 2);\n" +
            "    println(toStr(b is Box));\n" +
            "    println(toStr(b is List));\n" +
            "    println(toStr(cap(b)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void UserClassBoxShadowsBuiltin()
    {
        // 用户自定义 class Box 时，Box(...) 构造与 is Box 都走用户类
        AssertOut("user\ntrue\n",
            "class Box {\n" +
            "    fn hi(): Str { return \"user\"; }\n" +
            "}\n" +
            "create fn main(args) {\n" +
            "    let b = Box();\n" +
            "    println(b.hi());\n" +
            "    println(toStr(b is Box));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void MaxBoxLimit()
    {
        // 最多创建 20 个 Box，第 21 个报 RuntimeError
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    var made = 0;\n" +
            "    for i in range(0, 20) { let b = Box(1, 1, 1); made += 1; }\n" +
            "    try { let extra = Box(1, 1, 1); println(\"没抛\"); }\n" +
            "    catch e { println(toStr(made) + \" \" + toStr(e).startsWith(\"RuntimeError\")); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("20 true\n", stdout);
    }

    [Test]
    public static void BoxInBoxAccountsWrapper()
    {
        // 内层 Box 自身按 sizeof = 24 + 16*项数 计入外层预算
        AssertOut("40\ntrue\n",
            "create fn main(args) {\n" +
            "    let inner = Box(1, 1, 1);\n" +
            "    inner.put(true);\n" +
            "    let outer = Box(9, 9, 9);\n" +
            "    outer.put(inner);\n" +
            "    println(toStr(outer.used()));\n" +
            "    println(toStr(outer.used() == sizeof(inner)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void TypedBoxChecksElementType()
    {
        // Box<Int>：显示带类型参数；Str 被拒（TypeError）；Bool 允许（底层同为 Int）
        AssertOut(
            "Box<Int>(4x2x2, 9/16 字节, [1, true])\n" +
            "TypeError: Box<Int> 不能放入 Str：需要 Int\n",
            "create fn main(args) {\n" +
            "    let b: Box<Int> = Box<Int>(4, 2, 2);\n" +
            "    b.push(1);\n" +
            "    b.push(true);\n" +
            "    println(toStr(b));\n" +
            "    try { b.put(\"s\") } catch e { println(toStr(e)) }\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void UntypedAndAnyBoxSkipCheck()
    {
        // 未标注与 Box<Any> 等价：不校验类型，toStr 不带尖括号
        AssertOut(
            "Box(9x9x9, 20/729 字节, [随便])\n" +
            "Box(9x9x9, 28/729 字节, [ok, 1])\n",
            "create fn main(args) {\n" +
            "    let a = Box(9, 9, 9);\n" +
            "    a.put(\"随便\");\n" +
            "    println(toStr(a));\n" +
            "    let any = Box<Any>(9, 9, 9);\n" +
            "    any.put(\"ok\");\n" +
            "    any.put(1);\n" +
            "    println(toStr(any));\n" +
            "    return 0;\n}");
    }
}