using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

/// <summary>
/// 自举 Stage 2：ikd 版 emitter（selfhost/emitter.ikd）与 C# 编译器的产物一致。
/// 差分口径：整镜像逐字节一致（导出的 .ikdb 文件），外加运行时输出一致。
/// </summary>
public static class SelfHostEmitterTests
{
    private static string Root()
        => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static ProgramImage? _selfHostImage;

    private static ProgramImage SelfHostImage()
    {
        if (_selfHostImage is not null) return _selfHostImage;
        var result = Compilation.CompileFile(Path.Combine(Root(), "selfhost", "main.ikd"));
        Assert.True(result.Success,
            "ikd 版编译器应编译成功:\n" + string.Join("\n", result.Diagnostics.Items));
        _selfHostImage = result.Image!;
        return _selfHostImage;
    }

    /// <summary>用 ikd 版编译器把 source 编译成镜像字节。</summary>
    private static byte[] CompileWithIkd(string sourcePath, out string log)
        => CompileWithImage(SelfHostImage(), sourcePath, out log);

    /// <summary>用指定编译器镜像（运行在 C# VM 上）把 source 编译成镜像字节。</summary>
    private static byte[] CompileWithImage(ProgramImage compiler, string sourcePath, out string log)
    {
        string outPath = Path.Combine(Path.GetTempPath(),
            "ikd-emit-" + Guid.NewGuid().ToString("N") + ".ikdb");
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(compiler).Run(
                new[] { "compile", sourcePath, outPath });
            Assert.Equal(0, code, "ikd 编译器运行失败:\n" + buf);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
        log = buf.ToString();
        Assert.True(File.Exists(outPath), "ikd 编译器没有写出镜像:\n" + log);
        try { return File.ReadAllBytes(outPath); }
        finally { try { File.Delete(outPath); } catch { } }
    }

    private static byte[] CompileWithCSharp(string sourcePath)
    {
        var result = Compilation.CompileFile(sourcePath);
        Assert.True(result.Success,
            "C# 编译器应编译成功:\n" + string.Join("\n", result.Diagnostics.Items));
        return ImageCodec.Serialize(result.Image!);
    }

    private static string RunImage(byte[] bytes, string[] args)
    {
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var buf = new StringWriter();
        Console.SetOut(buf);
        Console.SetError(buf);
        try
        {
            int code = new Vm(ImageCodec.Deserialize(bytes)).Run(args);
            if (code != 0) buf.Write("\n[exit " + code + "]");
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }
        return buf.ToString().Replace("\r\n", "\n");
    }

    private static IEnumerable<string> Examples()
    {
        string dir = Path.Combine(Root(), "examples");
        foreach (var f in Directory.GetFiles(dir, "*.ikd").OrderBy(x => x, StringComparer.Ordinal))
            yield return f;
    }

    [Test]
    public static void ImagesAreByteIdentical()
    {
        foreach (var file in Examples())
        {
            string name = Path.GetFileName(file);
            var expected = CompileWithCSharp(file);
            var actual = CompileWithIkd(file, out string log);
            Assert.Equal(expected.Length, actual.Length,
                name + " 镜像长度不一致:\n" + log);
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[i])
                    Assert.True(false,
                        $"{name} 镜像第 {i} 字节不一致（cs={expected[i]} sh={actual[i]}）\n" + log);
        }
    }

    [Test]
    public static void RuntimesMatch()
    {
        foreach (var file in Examples())
        {
            string name = Path.GetFileName(file);
            if (name == "http.ikd") continue; // 需要外网，跳过
            var csBytes = CompileWithCSharp(file);
            var shBytes = CompileWithIkd(file, out _);
            string a = RunImage(csBytes, new[] { file });
            string b = RunImage(shBytes, new[] { file });
            Assert.Equal(a, b, name + " 运行时输出不一致");
        }
    }

    [Test]
    public static void SelfHostLexerModuleCompilesIdentically()
    {
        // 让 ikd 编译器编译自举源码里的一个小模块：验证「自举源」本身也能被逐字节复现。
        var file = Path.Combine(Root(), "selfhost", "lexer.ikd");
        var cs = CompileWithCSharp(file);
        var sh = CompileWithIkd(file, out string log);
        Assert.Equal(cs.Length, sh.Length, "lexer.ikd 镜像长度不一致:\n" + log);
        for (int i = 0; i < cs.Length; i++)
            if (cs[i] != sh[i])
                Assert.True(false, $"lexer.ikd 镜像第 {i} 字节不一致\n" + log);
    }

    [Test]
    public static void MultiModuleAppCompiles()
    {
        var file = Path.Combine(Root(), "examples", "app.ikd");
        var cs = CompileWithCSharp(file);
        var sh = CompileWithIkd(file, out string log);
        Assert.Equal(cs.Length, sh.Length, "app.ikd 镜像长度不一致:\n" + log);
        for (int i = 0; i < cs.Length; i++)
            if (cs[i] != sh[i])
                Assert.True(false, $"app.ikd 镜像第 {i} 字节不一致\n" + log);
    }

    [Test]
    public static void SelfCompilesFixedPoint()
    {
#if DEBUG
        // Debug VM 上 ikd 编译器自编译要 20+ 分钟，日常开发不跑；
        // Release（build.ps1 流水线）执行 stage1==stage2。
        Console.WriteLine("SKIP（Debug）：自举不动点仅在 Release 执行；完整三段验证用 selfhost\\verify.ps1");
#else
        // Stage 3：ikd 编译器编译自己的源码，产物与 C# 编译器逐字节一致。
        // gen2 与 gen1 逐字节一致 → 行为完全一致 → gen2 再编自己必然得到
        // 同一镜像（stage2==stage3，由 selfhost/verify.ps1 完整验证）。
        string main = Path.Combine(Root(), "selfhost", "main.ikd");

        byte[] gen1 = CompileWithCSharp(main);
        byte[] gen2 = CompileWithImage(SelfHostImage(), main, out string log2);
        AssertBytesEqual(gen1, gen2, "stage1 vs stage2（C# 编译器 vs ikd 编译器）", log2);
#endif
    }

    private static void AssertBytesEqual(byte[] a, byte[] b, string what, string log)
    {
        if (a.Length != b.Length)
            Assert.True(false, $"{what}: 长度不一致 {a.Length} != {b.Length}\n" + log);
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i])
                Assert.True(false, $"{what}: 第 {i} 字节不一致（a={a[i]} b={b[i]}）\n" + log);
    }
}
