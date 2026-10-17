using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Ikd.Runtime;

/// <summary>
/// std.http：纯托管实现（System.Net.Http），不依赖任何第三方库。
/// 网络/协议层面的问题不抛异常，而是写进返回值的 error / errorType 字段。
/// </summary>
internal static class Http
{
    private const int DefaultTimeoutSeconds = 30;
    private const int MaxTimeoutSeconds = 600;

    /// <summary>响应体上限（字节），防止把超大响应读进内存。</summary>
    private const int MaxBodyBytes = 32 * 1024 * 1024;

    private const string JsonMime = "application/json";

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static readonly string[] Verbs = { "GET", "POST", "PUT", "DELETE", "PATCH", "HEAD", "OPTIONS" };

    /// <summary>导出到 NativeModule 的成员表：名字 → (元数, 实现)，-1 表示可变参数。</summary>
    public static IEnumerable<(string Name, int Arity, NativeFn Fn)> Members
    {
        get
        {
            yield return ("request", -1, (_, a) => Request(a));
            foreach (var m in Verbs)
                yield return (m.ToLowerInvariant(), -1, (_, a) => Verb(m, a));
            yield return ("getJson", -1, (_, a) => GetJson(a));
            yield return ("postJson", -1, (_, a) => PostJson(a));
            yield return ("header", 2, (_, a) => Header(a));
            yield return ("query", 2, (_, a) => Query(a));
            yield return ("encodeForm", 1, (_, a) => Value.OfStr(EncodeForm(Arg(a, 0, "encodeForm 的 params"))));
            yield return ("decodeForm", 1, (_, a) => DecodeForm(StrArg(a, 0, "decodeForm 的 text")));
            yield return ("jsonEncode", 1, (_, a) => Value.OfStr(Json.Encode(Arg(a, 0, "jsonEncode 的 value"))));
            yield return ("jsonDecode", 1, (_, a) => Json.Decode(StrArg(a, 0, "jsonDecode 的 text")));
        }
    }

    private static readonly Lazy<HttpClient> Client = new(() =>
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(10),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            UseCookies = true,
        };
        // 每次调用自己带超时，这里不设全局超时
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    });

    // ---------------------------------------------------------------
    //  入口
    // ---------------------------------------------------------------

    /// <summary>http.request(method, url, body?, headers?, timeoutSeconds?) → Map。</summary>
    private static Value Request(Value[] args)
    {
        if (args.Length < 2 || args.Length > 5)
            throw new IkdRuntimeException("TypeError",
                "http.request 需要 2~5 个参数: request(method, url, body?, headers?, timeoutSeconds?)");
        if (!args[0].IsStr)
            throw new IkdRuntimeException("TypeError", "request 的 method 必须是 Str");
        if (!args[1].IsStr)
            throw new IkdRuntimeException("TypeError", "request 的 url 必须是 Str");

        return Send(args[0].AsString.Value.Trim(), args[1].AsString.Value,
            args.Length >= 3 ? args[2] : Value.Null,
            args.Length >= 4 ? args[3] : Value.Null,
            args.Length >= 5 ? args[4] : Value.Null);
    }

    private static Value Verb(string method, Value[] args)
    {
        string lower = method.ToLowerInvariant();
        bool bodyless = method is "GET" or "HEAD";
        string sig = bodyless ? $"{lower}(url, headers?, timeoutSeconds?)"
                              : $"{lower}(url, body?, headers?, timeoutSeconds?)";
        if (args.Length < 1 || args.Length > (bodyless ? 3 : 4))
            throw new IkdRuntimeException("TypeError",
                $"http.{lower} 需要 1~{(bodyless ? 3 : 4)} 个参数: {sig}");
        if (!args[0].IsStr)
            throw new IkdRuntimeException("TypeError", $"{lower} 的 url 必须是 Str");

        string url = args[0].AsString.Value;
        Value body = bodyless || args.Length < 2 ? Value.Null : args[1];
        Value headers = bodyless
            ? (args.Length >= 2 ? args[1] : Value.Null)
            : (args.Length >= 3 ? args[2] : Value.Null);
        Value timeout = bodyless
            ? (args.Length >= 3 ? args[2] : Value.Null)
            : (args.Length >= 4 ? args[3] : Value.Null);

        return Send(method, url, body, headers, timeout);
    }

    /// <summary>http.getJson(url, headers?, timeoutSeconds?)：带 Accept 头，成功时多一个 json 字段。</summary>
    private static Value GetJson(Value[] args)
    {
        if (args.Length < 1 || args.Length > 3)
            throw new IkdRuntimeException("TypeError",
                "http.getJson 需要 1~3 个参数: getJson(url, headers?, timeoutSeconds?)");
        if (!args[0].IsStr)
            throw new IkdRuntimeException("TypeError", "getJson 的 url 必须是 Str");

        var headers = WithDefaultHeader(args.Length >= 2 ? args[1] : Value.Null, "Accept", JsonMime);
        var res = Send("GET", args[0].AsString.Value, Value.Null, headers,
            args.Length >= 3 ? args[2] : Value.Null);
        AttachJson(res);
        return res;
    }

    /// <summary>http.postJson(url, data, headers?, timeoutSeconds?)：data 自动序列化，成功时多一个 json 字段。</summary>
    private static Value PostJson(Value[] args)
    {
        if (args.Length < 2 || args.Length > 4)
            throw new IkdRuntimeException("TypeError",
                "http.postJson 需要 2~4 个参数: postJson(url, data, headers?, timeoutSeconds?)");
        if (!args[0].IsStr)
            throw new IkdRuntimeException("TypeError", "postJson 的 url 必须是 Str");

        string payload;
        try
        {
            payload = Json.Encode(args[1]);
        }
        catch (IkdRuntimeException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new IkdRuntimeException("ValueError", "postJson 的 data 无法序列化为 JSON: " + ex.Message);
        }

        var headers = WithDefaultHeader(args.Length >= 3 ? args[2] : Value.Null, "Content-Type", JsonMime);
        headers = WithDefaultHeader(headers, "Accept", JsonMime);
        var res = Send("POST", args[0].AsString.Value, Value.OfStr(payload), headers,
            args.Length >= 4 ? args[3] : Value.Null);
        AttachJson(res);
        return res;
    }

    /// <summary>http.header(resp, name) → Str；取响应头（大小写不敏感），没有返回 ""。</summary>
    private static Value Header(Value[] args)
    {
        if (args.Length != 2)
            throw new IkdRuntimeException("TypeError", "http.header 需要 2 个参数: header(resp, name)");
        if (args[0].AsRef is not IkdMap resp)
            throw new IkdRuntimeException("TypeError", "header 的第一个参数必须是 http 返回的 Map");
        if (!args[1].IsStr)
            throw new IkdRuntimeException("TypeError", "header 的 name 必须是 Str");
        string name = args[1].AsString.Value.Trim().ToLowerInvariant();
        if (resp.Pairs.TryGetValue("headers", out var hv) && hv.AsRef is IkdMap hs
            && hs.Pairs.TryGetValue(name, out var v))
            return Value.OfStr(v.ToStr());
        return Value.OfStr("");
    }

    /// <summary>http.query(url, params) → Str：把 Map 按 URL 编码追加成查询串。</summary>
    private static Value Query(Value[] args)
    {
        if (args.Length != 2)
            throw new IkdRuntimeException("TypeError", "http.query 需要 2 个参数: query(url, params)");
        if (!args[0].IsStr)
            throw new IkdRuntimeException("TypeError", "query 的 url 必须是 Str");
        string url = args[0].AsString.Value;
        string qs = EncodeForm(args[1]);
        if (qs.Length == 0) return Value.OfStr(url);
        return Value.OfStr(url + (url.Contains('?') ? "&" : "?") + qs);
    }

    // ---------------------------------------------------------------
    //  核心发送
    // ---------------------------------------------------------------

    private static Value Send(string method, string url, Value body,
        Value headers, Value timeoutArg)
    {
        if (!body.IsNull && !body.IsStr)
            throw new IkdRuntimeException("TypeError", "body 必须是 Str 或 null");
        if (!headers.IsNull && headers.AsRef is not IkdMap)
            throw new IkdRuntimeException("TypeError", "headers 必须是 Map");
        if (!timeoutArg.IsNull && !timeoutArg.IsInt)
            throw new IkdRuntimeException("TypeError", "timeoutSeconds 必须是 Int");

        var res = NewResult(method.ToUpperInvariant(), url);
        var sw = Stopwatch.StartNew();

        if (method.Length == 0 || method.Any(c => char.IsWhiteSpace(c) || c < 0x21 || c > 0x7E))
            return Fail(res, sw, "ValueError", $"非法的 HTTP 方法: \"{method}\"");
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return Fail(res, sw, "ValueError", $"URL 必须以 http:// 或 https:// 开头: \"{url}\"");

        bool hasBody = !body.IsNull;
        int timeout = !timeoutArg.IsNull
            ? (int)Math.Clamp(timeoutArg.AsLong, 1L, MaxTimeoutSeconds)
            : DefaultTimeoutSeconds;

        try
        {
            using var req = new HttpRequestMessage(new HttpMethod(method), url);
            if (hasBody) req.Content = new StringContent(body.AsString.Value, Utf8NoBom);

            if (headers.AsRef is IkdMap hm)
                foreach (var kv in hm.Pairs)
                    ApplyRequestHeader(req, hasBody, kv.Key.ToString() ?? "", kv.Value.ToStr());

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));
            using var resp = Client.Value
                .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .GetAwaiter().GetResult();

            string? finalUrl = resp.RequestMessage?.RequestUri?.ToString();
            res.Pairs["status"] = Value.Of((long)(int)resp.StatusCode);
            res.Pairs["ok"] = Value.Of(resp.IsSuccessStatusCode);
            res.Pairs["finalUrl"] = Value.OfStr(finalUrl ?? url);
            res.Pairs["redirected"] = Value.Of(finalUrl is not null && finalUrl != url);

            var rh = new IkdMap();
            foreach (var h in resp.Headers)
                rh.Pairs[h.Key.ToLowerInvariant()] = Value.OfStr(string.Join(", ", h.Value));
            if (resp.Content is not null)
            {
                foreach (var h in resp.Content.Headers)
                    rh.Pairs[h.Key.ToLowerInvariant()] = Value.OfStr(string.Join(", ", h.Value));
                res.Pairs["body"] = ReadBody(resp, cts.Token);
            }
            res.Pairs["headers"] = Value.OfRef(rh);
            return Fail(res, sw, "", "");
        }
        catch (Exception ex)
        {
            Exception e = ex;
            while (e is AggregateException { InnerExceptions.Count: 1 } ag)
                e = ag.InnerExceptions[0];
            if (e is OperationCanceledException)
                return Fail(res, sw, "TimeoutError", $"请求超时（{timeout} 秒）: {url}");
            if (e is FormatException)
                return Fail(res, sw, "ValueError", $"URL 无法解析: {url}");
            if (e is HttpRequestException hre
                && hre.InnerException is System.Net.Sockets.SocketException)
                return Fail(res, sw, "NetworkError", hre.Message);
            return Fail(res, sw, e.GetType().Name, e.Message);
        }
    }

    /// <summary>流式读响应体，超过上限就截断。</summary>
    private static Value ReadBody(HttpResponseMessage resp, CancellationToken token)
    {
        using var stream = resp.Content!.ReadAsStream(token);
        using var ms = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int n;
        while ((n = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            bool over = ms.Length + n > MaxBodyBytes;
            if (over) n = MaxBodyBytes - (int)ms.Length;
            if (n <= 0) break;
            ms.Write(chunk, 0, n);
            if (over) break;
        }
        return Value.OfStr(Utf8NoBom.GetString(ms.GetBuffer(), 0, (int)ms.Length));
    }

    private static IkdMap NewResult(string method, string url)
    {
        var res = new IkdMap();
        res.Pairs["method"] = Value.OfStr(method);
        res.Pairs["url"] = Value.OfStr(url);
        res.Pairs["status"] = Value.Of(0L);
        res.Pairs["ok"] = Value.False;
        res.Pairs["body"] = Value.OfStr("");
        res.Pairs["headers"] = Value.OfRef(new IkdMap());
        res.Pairs["finalUrl"] = Value.OfStr(url);
        res.Pairs["redirected"] = Value.False;
        res.Pairs["elapsedMs"] = Value.Of(0L);
        res.Pairs["error"] = Value.OfStr("");
        res.Pairs["errorType"] = Value.OfStr("");
        return res;
    }

    private static Value Fail(IkdMap res, Stopwatch sw, string type, string message)
    {
        res.Pairs["elapsedMs"] = Value.Of(sw.ElapsedMilliseconds);
        if (type.Length > 0)
        {
            res.Pairs["error"] = Value.OfStr(message);
            res.Pairs["errorType"] = Value.OfStr(type);
        }
        return Value.OfRef(res);
    }

    /// <summary>请求头按「请求头 → 内容头」顺序尝试，Content-Type 先删后加避免拼接。</summary>
    private static void ApplyRequestHeader(HttpRequestMessage req, bool hasContent,
        string key, string value)
    {
        if (key.Length == 0) return;
        if (req.Headers.TryAddWithoutValidation(key, value)) return;
        if (!hasContent || req.Content is null) return;
        if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
        {
            req.Content.Headers.Remove(key);
            req.Content.Headers.TryAddWithoutValidation(key, value);
            return;
        }
        req.Content.Headers.TryAddWithoutValidation(key, value);
    }

    // ---------------------------------------------------------------
    //  表单编解码 / JSON 挂载
    // ---------------------------------------------------------------

    /// <summary>请求成功且 body 是合法 JSON 时，把解析结果放进 json 字段（否则 null）。</summary>
    private static void AttachJson(Value res)
    {
        if (res.AsRef is not IkdMap m) return;
        if (m.Pairs.TryGetValue("errorType", out var et) && et.AsString.Value.Length > 0) return;
        if (m.Pairs.TryGetValue("body", out var bv) && bv.IsStr)
        {
            try { m.Pairs["json"] = Json.Decode(bv.AsString.Value); }
            catch (Exception) { m.Pairs["json"] = Value.Null; }
        }
    }

    private static string EncodeForm(Value paramsValue)
    {
        if (paramsValue.AsRef is not IkdMap m)
            throw new IkdRuntimeException("TypeError", "params 必须是 Map");
        var parts = new List<string>();
        foreach (var kv in m.Pairs)
            parts.Add(Uri.EscapeDataString(kv.Key.ToString() ?? "")
                      + "=" + Uri.EscapeDataString(kv.Value.ToStr()));
        return string.Join("&", parts);
    }

    private static Value DecodeForm(string text)
    {
        var map = new IkdMap();
        foreach (var pair in text.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string k = eq < 0 ? pair : pair[..eq];
            string v = eq < 0 ? "" : pair[(eq + 1)..];
            map.Pairs[Uri.UnescapeDataString(k.Replace('+', ' '))] =
                Value.OfStr(Uri.UnescapeDataString(v.Replace('+', ' ')));
        }
        return Value.OfRef(map);
    }

    // ---------------------------------------------------------------
    //  小工具
    // ---------------------------------------------------------------

    private static Value Arg(Value[] args, int i, string what)
        => i < args.Length ? args[i] : throw new IkdRuntimeException("TypeError", what + " 是必填参数");

    private static string StrArg(Value[] args, int i, string what)
    {
        Value v = Arg(args, i, what);
        if (!v.IsStr) throw new IkdRuntimeException("TypeError", what + " 必须是 Str");
        return v.AsString.Value;
    }

    /// <summary>复制一份 headers Map 并补上默认头（已有同名头则不覆盖）。</summary>
    private static Value WithDefaultHeader(Value headers, string key, string value)
    {
        var map = new IkdMap();
        if (!headers.IsNull && headers.AsRef is IkdMap src)
            foreach (var kv in src.Pairs) map.Pairs[kv.Key] = kv.Value;
        bool has = map.Pairs.Keys.Any(k => string.Equals(k.ToString(), key, StringComparison.OrdinalIgnoreCase));
        if (!has) map.Pairs[key] = Value.OfStr(value);
        return Value.OfRef(map);
    }
}