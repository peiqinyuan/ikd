using System.Globalization;
using System.Text;

namespace Ikd.Runtime;

/// <summary>手写 JSON 编解码，零第三方依赖。Value → JSON 与 JSON → Value。</summary>
internal static class Json
{
    private const int MaxDepth = 64;

    // ---------------------------------------------------------------
    //  编码
    // ---------------------------------------------------------------

    /// <summary>把 ikd 值序列化成 JSON 文本。</summary>
    public static string Encode(Value v) => Write(v, 0);

    private static string Write(Value v, int depth)
    {
        if (depth > MaxDepth)
            throw new IkdRuntimeException("ValueError", "JSON 嵌套层级过深");
        switch (v.Kind)
        {
            case ValueKind.Null: return "null";
            case ValueKind.Bool: return v.AsLong != 0 ? "true" : "false";
            case ValueKind.Int: return v.AsLong.ToString(CultureInfo.InvariantCulture);
            case ValueKind.Float: return Float(v.AsDouble);
            case ValueKind.Ref:
                return v.AsRef switch
                {
                    IkdString s => Quote(s.Value),
                    IkdList l => "[" + string.Join(",", l.Items.Select(x => Write(x, depth + 1))) + "]",
                    IkdMap m => "{" + string.Join(",", m.Pairs.Select(kv =>
                        Quote(kv.Key.ToString() ?? "") + ":" + Write(kv.Value, depth + 1))) + "}",
                    _ => throw new IkdRuntimeException("ValueError",
                        $"无法序列化为 JSON 的类型: {v.AsRef?.GetType().Name}"),
                };
            default:
                throw new IkdRuntimeException("ValueError", "无法序列化为 JSON 的值");
        }
    }

    /// <summary>浮点用最短往返表示，并保证 JSON 合法（NaN/Infinity 转 null）。</summary>
    private static string Float(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) return "null";
        string s = d.ToString("R", CultureInfo.InvariantCulture);
        return s;
    }

    private static string Quote(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
default:
                    if (c < 0x20 || c == '\u2028' || c == '\u2029')
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    // ---------------------------------------------------------------
    //  解码
    // ---------------------------------------------------------------

    /// <summary>解析 JSON 文本；非法输入抛 ValueError。</summary>
    public static Value Decode(string text)
    {
        int i = 0;
        SkipWs(text, ref i);
        Value v = ParseValue(text, ref i, 0);
        SkipWs(text, ref i);
        if (i != text.Length)
            throw new IkdRuntimeException("ValueError", $"JSON 结尾有多余内容（位置 {i}）");
        return v;
    }

    private static void SkipWs(string s, ref int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
    }

    private static IkdRuntimeException Err(string msg, int i)
        => new("ValueError", $"JSON 解析失败（位置 {i}）: {msg}");

    private static Value ParseValue(string s, ref int i, int depth)
    {
        if (depth > MaxDepth) throw Err("嵌套层级过深", i);
        if (i >= s.Length) throw Err("内容意外结束", i);
        char c = s[i];
        switch (c)
        {
            case '{': return ParseObject(s, ref i, depth);
            case '[': return ParseArray(s, ref i, depth);
            case '"': return Value.OfStr(ParseString(s, ref i));
            case 't': Expect(s, ref i, "true"); return Value.Of(true);
            case 'f': Expect(s, ref i, "false"); return Value.Of(false);
            case 'n': Expect(s, ref i, "null"); return Value.Null;
            default: return ParseNumber(s, ref i);
        }
    }

    private static void Expect(string s, ref int i, string lit)
    {
        if (i + lit.Length > s.Length || string.CompareOrdinal(s, i, lit, 0, lit.Length) != 0)
            throw Err($"应为 {lit}", i);
        i += lit.Length;
    }

    private static Value ParseObject(string s, ref int i, int depth)
    {
        i++; // '{'
        var map = new IkdMap();
        SkipWs(s, ref i);
        if (i < s.Length && s[i] == '}') { i++; return Value.OfRef(map); }
        while (true)
        {
            SkipWs(s, ref i);
            if (i >= s.Length || s[i] != '"') throw Err("对象的键必须是字符串", i);
            string key = ParseString(s, ref i);
            SkipWs(s, ref i);
            if (i >= s.Length || s[i] != ':') throw Err("缺少 ':'", i);
            i++;
            SkipWs(s, ref i);
            map.Pairs[key] = ParseValue(s, ref i, depth + 1);
            SkipWs(s, ref i);
            if (i >= s.Length) throw Err("对象没有闭合", i);
            if (s[i] == ',') { i++; continue; }
            if (s[i] == '}') { i++; return Value.OfRef(map); }
            throw Err("对象中应为 ',' 或 '}'", i);
        }
    }

    private static Value ParseArray(string s, ref int i, int depth)
    {
        i++; // '['
        var list = new IkdList();
        SkipWs(s, ref i);
        if (i < s.Length && s[i] == ']') { i++; return Value.OfRef(list); }
        while (true)
        {
            SkipWs(s, ref i);
            list.Items.Add(ParseValue(s, ref i, depth + 1));
            SkipWs(s, ref i);
            if (i >= s.Length) throw Err("数组没有闭合", i);
            if (s[i] == ',') { i++; continue; }
            if (s[i] == ']') { i++; return Value.OfRef(list); }
            throw Err("数组中应为 ',' 或 ']'", i);
        }
    }

    private static string ParseString(string s, ref int i)
    {
        i++; // 开头的 '"'
        var sb = new StringBuilder();
        while (true)
        {
            if (i >= s.Length) throw Err("字符串没有闭合", i);
            char c = s[i++];
            if (c == '"') return sb.ToString();
            if (c != '\\')
            {
                if (c < 0x20) throw Err("字符串里有裸控制字符", i);
                sb.Append(c);
                continue;
            }
            if (i >= s.Length) throw Err("转义不完整", i);
            char e = s[i++];
            switch (e)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                {
                    if (i + 4 > s.Length) throw Err("\\u 转义不完整", i);
                    if (!ushort.TryParse(s.AsSpan(i, 4), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture, out ushort cp))
                        throw Err("非法的 \\u 转义", i);
                    i += 4;
                    // 高低代理对拼成一个码点
                    if (cp >= 0xD800 && cp <= 0xDBFF && i + 6 <= s.Length
                        && s[i] == '\\' && s[i + 1] == 'u'
                        && ushort.TryParse(s.AsSpan(i + 2, 4), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture, out ushort lo) && lo >= 0xDC00 && lo <= 0xDFFF)
                    {
                        i += 6;
                        sb.Append((char)cp);
                        sb.Append((char)lo);
                    }
                    else sb.Append((char)cp);
                    break;
                }
                default: throw Err($"未知转义 \\{e}", i);
            }
        }
    }

    private static Value ParseNumber(string s, ref int i)
    {
        int start = i;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        bool isFloat = false;
        while (i < s.Length)
        {
            char c = s[i];
            if (c >= '0' && c <= '9') { i++; continue; }
            if (c is '.' or 'e' or 'E') { isFloat = true; i++; continue; }
            if ((c is '-' or '+') && (s[i - 1] == 'e' || s[i - 1] == 'E')) { i++; continue; }
            break;
        }
        string raw = s[start..i];
        if (raw.Length == 0) throw Err("期望一个数字", start);
        if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
            return Value.Of(l);
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            return Value.Of(d);
        throw Err($"非法的数字 \"{raw}\"", start);
    }
}