using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>二进制 I/O（readBytes/writeBytes/appendBytes）与 ord / chr / bytes / codePoints。</summary>
public static class BinaryTests
{
    private const string ImportIo = "import \"std.io\";\n";

    private static string NewDir()
    {
        string p = Path.Combine(Path.GetTempPath(), "ikd-bin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(p);
        return p;
    }

    private static string Lit(string s)
        => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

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

    // ---------------- 二进制 I/O ----------------

    [Test]
    public static void WriteReadBytesRoundTrip()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "all.bin");
        AssertOut("256\ntrue\ntrue\ntrue\ntrue\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let b = [];\n" +
            "    for i in range(0, 256) { b.push(i); }\n" +
            "    io.writeBytes(" + Lit(f) + ", b);\n" +
            "    let r = io.readBytes(" + Lit(f) + ");\n" +
            "    println(toStr(len(r)));\n" +
            "    println(toStr(r[0] == 0));\n" +
            "    println(toStr(r[127] == 127));\n" +
            "    println(toStr(r[128] == 128));\n" +
            "    println(toStr(r[255] == 255));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void WriteBytesCreatesParentDirs()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "x", "y", "b.bin");
        AssertOut("4\n[1, 2, 3, 4]\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeBytes(" + Lit(f) + ", [1, 2, 3, 4]);\n" +
            "    let r = io.readBytes(" + Lit(f) + ");\n" +
            "    println(toStr(len(r)));\n" +
            "    println(toStr(r));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void AppendBytesAppends()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "a.bin");
        AssertOut("[1, 2, 3, 4, 5]\n5\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    io.writeBytes(" + Lit(f) + ", [1, 2]);\n" +
            "    io.appendBytes(" + Lit(f) + ", [3]);\n" +
            "    io.appendBytes(" + Lit(f) + ", [4, 5]);\n" +
            "    println(toStr(io.readBytes(" + Lit(f) + ")));\n" +
            "    println(toStr(io.fileSize(" + Lit(f) + ")));\n" +
            "    return 0;\n}");
        // writeBytes 写 2 字节，appendBytes 追加 1 + 2 字节 → 共 5 字节
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ReadBytesMissingFileThrowsIOError()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "nope.bin");
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try { io.readBytes(" + Lit(f) + "); println(\"没抛\"); }\n" +
            "    catch e { println(toStr(e).startsWith(\"IOError\")); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("true\n", stdout);
        Directory.Delete(dir, true);
    }

    [Test]
    public static void ReadBytesEmptyFileIsEmptyList()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "empty.bin");
        File.WriteAllBytes(f, Array.Empty<byte>());
        AssertOut("0\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    println(toStr(len(io.readBytes(" + Lit(f) + "))));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void WriteBytesRejectsOutOfRangeElement()
    {
        string dir = NewDir();
        string f = Path.Combine(dir, "bad.bin");
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try { io.writeBytes(" + Lit(f) + ", [1, 256]); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
        Directory.Delete(dir, true);
    }

    [Test]
    public static void WriteBytesRejectsNegativeElement()
    {
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try { io.writeBytes(\"dist/nope.bin\", [-1]); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    [Test]
    public static void WriteBytesRejectsNonIntElement()
    {
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try { io.writeBytes(\"dist/nope.bin\", [\"a\"]); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    [Test]
    public static void WriteBytesRejectsNonList()
    {
        var (stdout, code) = Run(
            ImportIo +
            "create fn main(args) {\n" +
            "    try { io.writeBytes(\"dist/nope.bin\", 42); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    [Test]
    public static void BytesInteropWithTextIo()
    {
        // UTF-8 字节写出后，用 readText 能解回同一段文本
        string dir = NewDir();
        string f = Path.Combine(dir, "u.bin");
        AssertOut("你好\n[228, 189, 160, 229, 165, 189]\n",
            ImportIo +
            "create fn main(args) {\n" +
            "    let bytes = \"你好\".bytes();\n" +
            "    io.writeBytes(" + Lit(f) + ", bytes);\n" +
            "    println(io.readText(" + Lit(f) + "));\n" +
            "    println(toStr(io.readBytes(" + Lit(f) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void U32LittleEndianPacking()
    {
        // 自举镜像里 u32 小端打包的典型用法
        string dir = NewDir();
        string f = Path.Combine(dir, "n.bin");
        AssertOut("[4, 3, 2, 1]\n",
            ImportIo +
            "create fn u32le(n) {\n" +
            "    let b = [];\n" +
            "    b.push(n % 256);\n" +
            "    b.push((n / 256) % 256);\n" +
            "    b.push((n / 65536) % 256);\n" +
            "    b.push((n / 16777216) % 256);\n" +
            "    return b;\n" +
            "}\n" +
            "create fn main(args) {\n" +
            "    io.writeBytes(" + Lit(f) + ", u32le(0x01020304));\n" +
            "    println(toStr(io.readBytes(" + Lit(f) + ")));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    [Test]
    public static void BytesArePreludeFunctions()
    {
        // readBytes/writeBytes 无需 import 即可用
        string dir = NewDir();
        string f = Path.Combine(dir, "p.bin");
        AssertOut("7\n",
            "create fn main(args) {\n" +
            "    writeBytes(" + Lit(f) + ", [7, 8]);\n" +
            "    println(toStr(readBytes(" + Lit(f) + ")[0]));\n" +
            "    return 0;\n}");
        Directory.Delete(dir, true);
    }

    // ---------------- ord / chr ----------------

    [Test]
    public static void OrdOfAsciiAndUnicode()
    {
        AssertOut("65\n97\n48\n20013\n",
            "create fn main(args) {\n" +
            "    println(toStr(ord(\"A\")));\n" +
            "    println(toStr(ord(\"a\")));\n" +
            "    println(toStr(ord(\"0\")));\n" +
            "    println(toStr(ord(\"中\")));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void OrdHandlesNonBmpViaSurrogatePair()
    {
        // U+1D11E (𝄞) 在 UTF-16 里是两个 char，ord 应合成成一个码点
        AssertOut("119070\n2\n",
            "create fn main(args) {\n" +
            "    let s = \"𝄞\";\n" +
            "    println(toStr(ord(s)));\n" +
            "    println(toStr(len(s)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void OrdUsesFirstCharacterOnly()
    {
        AssertOut("104\n",
            "create fn main(args) { println(toStr(ord(\"hello\"))); return 0; }");
    }

    [Test]
    public static void OrdEmptyStringThrows()
    {
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    try { ord(\"\"); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    [Test]
    public static void ChrBasicAndUnicode()
    {
        AssertOut("A\n中\n",
            "create fn main(args) {\n" +
            "    println(chr(65));\n" +
            "    println(chr(20013));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ChrNonBmpProducesSurrogatePair()
    {
        AssertOut("119070\n2\n",
            "create fn main(args) {\n" +
            "    let s = chr(119070);\n" +
            "    println(toStr(ord(s)));\n" +
            "    println(toStr(len(s)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void OrdChrRoundTrip()
    {
        AssertOut("true\ntrue\ntrue\n",
            "create fn main(args) {\n" +
            "    println(toStr(chr(ord(\"A\")) == \"A\"));\n" +
            "    println(toStr(chr(ord(\"中\")) == \"中\"));\n" +
            "    println(toStr(chr(ord(\"𝄞\")) == \"𝄞\"));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void ChrRejectsInvalidCodePoints()
    {
        foreach (var (n, label) in new[]
        {
            ("-1", "负数"),
            ("1114112", "超过 0x10FFFF"),
            ("55296", "代理区起点 0xD800"),
            ("57343", "代理区终点 0xDFFF"),
        })
        {
            var (stdout, code) = Run(
                "create fn main(args) {\n" +
                "    try { chr(" + n + "); println(\"没抛\"); }\n" +
                "    catch e { println(\"抛了\"); }\n" +
                "    return 0;\n}");
            Assert.Equal(0, code, label + ": " + stdout);
            Assert.Equal("抛了\n", stdout);
        }
    }

    [Test]
    public static void ChrRejectsNonInt()
    {
        var (stdout, code) = Run(
            "create fn main(args) {\n" +
            "    try { chr(\"A\"); println(\"没抛\"); }\n" +
            "    catch e { println(\"抛了\"); }\n" +
            "    return 0;\n}");
        Assert.Equal(0, code, stdout);
        Assert.Equal("抛了\n", stdout);
    }

    // ---------------- Str.bytes / Str.codePoints ----------------

    [Test]
    public static void StrBytesAreUtf8()
    {
        AssertOut("[65]\n[228, 184, 173]\n[0, 255]\n",
            "create fn main(args) {\n" +
            "    println(toStr(\"A\".bytes()));\n" +
            "    println(toStr(\"中\".bytes()));\n" +
            "    println(toStr(chr(0).bytes().push(255)));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void StrCodePointsHandlesSurrogatePairs()
    {
        AssertOut("[104, 105]\n[65, 20013, 119070]\n",
            "create fn main(args) {\n" +
            "    println(toStr(\"hi\".codePoints()));\n" +
            "    println(toStr(\"A中𝄞\".codePoints()));\n" +
            "    return 0;\n}");
    }

    [Test]
    public static void BytesAndCodePointsDifferForNonAscii()
    {
        // "中"：UTF-8 是 3 字节，码点是 1 个
        AssertOut("3\n1\n",
            "create fn main(args) {\n" +
            "    println(toStr(len(\"中\".bytes())));\n" +
            "    println(toStr(len(\"中\".codePoints())));\n" +
            "    return 0;\n}");
    }
}