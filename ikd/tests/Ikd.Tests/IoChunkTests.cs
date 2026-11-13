using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>std.io 的块读写：readBytesAt / appendFile。</summary>
public static class IoChunkTests
{
    private static string Lit(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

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

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "ikd-ioc-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { /* 忽略 */ }
        }
    }

    [Test]
    public static void ReadBytesAtChunks()
    {
        using var dir = new TempDir();
        string f = System.IO.Path.Combine(dir.Path, "a.bin");
        File.WriteAllBytes(f, new byte[] { 1, 2, 3, 4, 5 });

        AssertOut("[2, 3, 4]\n[4, 5]\n[]\n",
            "import \"std.io\";\n" +
            "create fn main(args) {\n" +
            $"    println(toStr(io.readBytesAt({Lit(f)}, 1, 3)));\n" +
            $"    println(toStr(io.readBytesAt({Lit(f)}, 3, 99)));\n" +
            $"    println(toStr(io.readBytesAt({Lit(f)}, 99, 3)));\n" +
            "    return 0;\n}\n");
    }

    [Test]
    public static void AppendFileCopiesBytes()
    {
        using var dir = new TempDir();
        string dst = System.IO.Path.Combine(dir.Path, "dst.bin");
        string src = System.IO.Path.Combine(dir.Path, "src.bin");
        File.WriteAllBytes(dst, new byte[] { 9 });
        File.WriteAllBytes(src, new byte[] { 1, 2, 3 });

        AssertOut("3 [9, 1, 2, 3]\n",
            "import \"std.io\";\n" +
            "create fn main(args) {\n" +
            $"    let n = io.appendFile({Lit(dst)}, {Lit(src)});\n" +
            $"    println(toStr(n) + \" \" + toStr(io.readBytes({Lit(dst)})));\n" +
            "    return 0;\n}\n");
    }

    [Test]
    public static void NegativeOffsetRejected()
    {
        using var dir = new TempDir();
        string f = System.IO.Path.Combine(dir.Path, "a.bin");
        File.WriteAllBytes(f, new byte[] { 1 });

        AssertRuntimeError("offset 不能为负",
            "import \"std.io\";\n" +
            "create fn main(args) {\n" +
            $"    io.readBytesAt({Lit(f)}, -1, 1);\n" +
            "    return 0;\n}\n");
    }
}
