using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Ikd.Runtime;

/// <summary>
/// std.re：基于 System.Text.RegularExpressions 的正则库，零第三方依赖。
///
/// 非法模式抛 ValueError，非法标志抛 ValueError，参数类型不符抛 TypeError，
/// 匹配超时抛 RuntimeError —— 与语言其他标准库的错误风格一致。
/// </summary>
internal static class Re
{
    /// <summary>单次匹配的时间上限，防止灾难性回溯拖死整个程序。</summary>
    private const int TimeoutMs = 1000;

    private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> Cache = new();

    /// <summary>导出到 NativeModule 的成员表；-1 表示末尾可带一个可选 flags 字符串。</summary>
    public static IEnumerable<(string Name, int Arity, NativeFn Fn)> Members
    {
        get
        {
            yield return ("test", -1, Safe(a => Value.Of(Test(a))));
            yield return ("first", -1, Safe(a => First(a)));
            yield return ("find", -1, Safe(a => Find(a)));
            yield return ("replace", -1, Safe(a => Value.OfStr(Replace(a))));
            yield return ("split", -1, Safe(a => Split(a)));
            yield return ("escape", 1, Safe(a => Value.OfStr(Escape(a))));
            yield return ("isValid", -1, Safe(a => Value.Of(IsValid(a))));
        }
    }

    private static NativeFn Safe(Func<Value[], Value> f) => (_, a) =>
    {
        try { return f(a); }
        catch (RegexMatchTimeoutException)
        {
            throw new IkdRuntimeException("RuntimeError",
                $"正则匹配超时（{TimeoutMs} 毫秒），模式可能存在灾难性回溯");
        }
    };

    // ---------------- 参数 ----------------

    private static void CheckArity(Value[] a, int min, int max, string fn)
    {
        if (a.Length < min || a.Length > max)
            throw new IkdRuntimeException("TypeError",
                $"{fn} 需要 {min}..{max} 个参数，实得 {a.Length} 个");
    }

    private static string StrArg(Value v, string what, string fn)
    {
        if (!v.IsStr)
            throw new IkdRuntimeException("TypeError", $"{fn} 的 {what} 必须是 Str");
        return v.AsString.Value;
    }

    /// <summary>flags 是可选的第 3（replace 为第 4）个参数：i 忽略大小写、m 多行、s 单行、x 忽略空白。</summary>
    private static RegexOptions OptionsOf(Value[] a, int index, string fn)
    {
        if (a.Length <= index) return RegexOptions.None;

        string flags = StrArg(a[index], "flags", fn);
        var options = RegexOptions.None;
        foreach (char c in flags)
        {
            switch (c)
            {
                case 'i': options |= RegexOptions.IgnoreCase; break;
                case 'm': options |= RegexOptions.Multiline; break;
                case 's': options |= RegexOptions.Singleline; break;
                case 'x': options |= RegexOptions.IgnorePatternWhitespace; break;
                default:
                    throw new IkdRuntimeException("ValueError",
                        $"不支持的正则标志 '{c}'，可用 i / m / s / x");
            }
        }
        return options;
    }

    private static Regex Compile(string pattern, RegexOptions options, string fn)
    {
        try
        {
            return Cache.GetOrAdd(
                (pattern, options),
                k => new Regex(k.Pattern, k.Options | RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(TimeoutMs)));
        }
        catch (ArgumentException e)
        {
            throw new IkdRuntimeException("ValueError", $"无效的正则模式 '{pattern}'：{e.Message}");
        }
    }

    private static (Regex Regex, string Text) Prepare(Value[] a, int min, int max, string fn)
    {
        CheckArity(a, min, max, fn);
        string pattern = StrArg(a[0], "pattern", fn);
        string text = StrArg(a[1], "text", fn);
        return (Compile(pattern, OptionsOf(a, 2, fn), fn), text);
    }

    // ---------------- 匹配 ----------------

    private static bool Test(Value[] a)
    {
        var (regex, text) = Prepare(a, 2, 3, "test");
        return regex.IsMatch(text);
    }

    private static Value First(Value[] a)
    {
        var (regex, text) = Prepare(a, 2, 3, "first");
        var m = regex.Match(text);
        return m.Success ? MatchValue(m) : Value.Null;
    }

    private static Value Find(Value[] a)
    {
        var (regex, text) = Prepare(a, 2, 3, "find");
        var list = new List<Value>();
        foreach (Match m in regex.Matches(text))
            list.Add(MatchValue(m));
        return Value.OfRef(new IkdList(list));
    }

    /// <summary>
    /// 一次匹配的结果：text / index / length / groups（编号捕获组）/ named（命名捕获组）。
    /// 未参与匹配的编号组是 null；命名组只收录成功匹配的项。
    /// </summary>
    private static Value MatchValue(Match m)
    {
        var map = new IkdMap();
        map.Pairs["text"] = Value.OfStr(m.Value);
        map.Pairs["index"] = Value.Of(m.Index);
        map.Pairs["length"] = Value.Of(m.Length);

        var groups = new List<Value>();
        for (int i = 1; i < m.Groups.Count; i++)
            groups.Add(m.Groups[i].Success ? Value.OfStr(m.Groups[i].Value) : Value.Null);
        map.Pairs["groups"] = Value.OfRef(new IkdList(groups));

        var named = new IkdMap();
        foreach (Group g in m.Groups)
            if (g.Success && !int.TryParse(g.Name, out _))
                named.Pairs[g.Name] = Value.OfStr(g.Value);
        map.Pairs["named"] = Value.OfRef(named);

        return Value.OfRef(map);
    }

    // ---------------- 文本变换 ----------------

    private static string Replace(Value[] a)
    {
        CheckArity(a, 3, 4, "replace");
        string pattern = StrArg(a[0], "pattern", "replace");
        string text = StrArg(a[1], "text", "replace");
        string replacement = StrArg(a[2], "replacement", "replace");
        var regex = Compile(pattern, OptionsOf(a, 3, "replace"), "replace");
        return regex.Replace(text, replacement);
    }

    private static Value Split(Value[] a)
    {
        var (regex, text) = Prepare(a, 2, 3, "split");
        return Value.OfRef(new IkdList(regex.Split(text).Select(Value.OfStr)));
    }

    private static string Escape(Value[] a)
    {
        CheckArity(a, 1, 1, "escape");
        return Regex.Escape(StrArg(a[0], "text", "escape"));
    }

    private static bool IsValid(Value[] a)
    {
        CheckArity(a, 1, 2, "isValid");
        string pattern = StrArg(a[0], "pattern", "isValid");
        var options = OptionsOf(a, 1, "isValid");
        try
        {
            _ = new Regex(pattern, options, TimeSpan.FromMilliseconds(TimeoutMs));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
