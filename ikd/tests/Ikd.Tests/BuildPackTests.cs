using System.Text;
using Ikd.Compiler;
using Ikd.Runtime;

namespace Ikd.Tests;

public static class BuildPackTests
{
    /// <summary>
    /// exe 尾部载荷用 deflate。自举时不需要实现压缩：deflate 的 stored block
    /// （BFINAL=1, BTYPE=00, LEN, ~LEN, 原始字节）就足以让宿主解压。
    /// </summary>
    [Test]
    public static void StoredDeflateBlockAccepted()
    {
        byte[] raw = Encoding.UTF8.GetBytes("hello ikd");
        using var ms = new MemoryStream();
        ms.WriteByte(0x01);                       // BFINAL=1, BTYPE=00
        ms.WriteByte((byte)(raw.Length & 0xFF));
        ms.WriteByte((byte)((raw.Length >> 8) & 0xFF));
        int nlen = (~raw.Length) & 0xFFFF;
        ms.WriteByte((byte)(nlen & 0xFF));
        ms.WriteByte((byte)((nlen >> 8) & 0xFF));
        ms.Write(raw, 0, raw.Length);

        byte[] back = ImageCodec.Decompress(ms.ToArray(), raw.Length);
        Assert.Equal("hello ikd", Encoding.UTF8.GetString(back));
    }

    [Test]
    public static void ImageRoundTrip()
    {
        var src = "create fn main(args) { println(\"hi\"); return 0; }";
        string dir = Path.Combine(Path.GetTempPath(), "ikd-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "m.ikd");
            File.WriteAllText(file, src);
            var res = Compilation.CompileFile(file);
            Assert.True(res.Success, "编译失败");

            var a = ImageCodec.Serialize(res.Image!);
            var b = ImageCodec.Deserialize(a);
            Assert.Equal(res.Image!.EntryName, b.EntryName);
            Assert.Equal(res.Image.Modules.Length, b.Modules.Length);
            Assert.Equal(res.Image.Modules[0].Functions.Length, b.Modules[0].Functions.Length);
            Assert.Equal(res.Image.Modules[0].Constants.Length, b.Modules[0].Constants.Length);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Test]
    public static void ExeTrailerRoundTrip()
    {
        var src = "create fn main(args) { println(\"pack\"); return 0; }";
        string dir = Path.Combine(Path.GetTempPath(), "ikd-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string file = Path.Combine(dir, "m.ikd");
            File.WriteAllText(file, src);
            var res = Compilation.CompileFile(file);
            Assert.True(res.Success, "编译失败");

            string host = Path.Combine(dir, "host.bin");
            File.WriteAllBytes(host, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            byte[] hostBytes = File.ReadAllBytes(host);

            string exe = Path.Combine(dir, "out.bin");
            ImageCodec.AppendToExe(exe, res.Image!, hostBytes);

            Assert.True(ImageCodec.TryReadFromExe(exe, out var back), "应能读出内嵌镜像");
            Assert.Equal(res.Image!.EntryName, back.EntryName);

            // 无尾部的普通文件应返回 false
            Assert.False(ImageCodec.TryReadFromExe(host, out _), "普通文件不应被识别");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Test]
    public static void CliBuildsAndRunsIkdbImage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ikd-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string src = Path.Combine(dir, "m.ikd");
            File.WriteAllText(src, "create fn main(args) { println(\"img\"); return 0; }");
            string img = Path.Combine(dir, "m.ikdb");

            var oldOut = Console.Out;
            var oldErr = Console.Error;
            var buf = new StringWriter();
            Console.SetOut(buf);
            Console.SetError(buf);
            int code;
            try
            {
                code = Ikd.Cli.Program.Main(new[] { "build", src, "-o", img });
                Assert.Equal(0, code, "build -o .ikdb 应成功");
                Assert.True(File.Exists(img), "应生成 .ikdb 文件");

                buf.GetStringBuilder().Clear();
                code = Ikd.Cli.Program.Main(new[] { "run", img });
            }
            finally
            {
                Console.SetOut(oldOut);
                Console.SetError(oldErr);
            }
            Assert.Equal(0, code, "run .ikdb 应成功，输出:\n" + buf);
            Assert.Equal("img\n", buf.ToString().Replace("\r\n", "\n"));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}