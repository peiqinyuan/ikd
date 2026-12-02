using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace Ikd.Runtime;

public sealed class NativeModule
{
    public string Name { get; }
    public Dictionary<string, Value> Members { get; } = new(StringComparer.Ordinal);

    public NativeModule(string name) => Name = name;
}

/// <summary>内置方法/函数的类型签名（供编译器类型检查使用）。</summary>
public sealed class BuiltinSig
{
    public string Name { get; }
    /// <summary>参数类型名：Int/Float/Str/Bool/Any/List/Map/Fn。</summary>
    public string[] Params { get; }
    public string Return { get; }

    public BuiltinSig(string name, string[] paras, string ret)
    {
        Name = name;
        Params = paras;
        Return = ret;
    }
}

/// <summary>标准库：模块、预置函数、内置方法分发与签名。</summary>
public static class StdLib
{
    private static readonly Dictionary<string, NativeModule> ModuleMap = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, IkdNativeFn> NativeMap = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, BuiltinSig[]> SignatureMap = new(StringComparer.Ordinal);

    static StdLib()
    {
        RegisterNatives();
        RegisterModules();
        RegisterSignatures();
    }

    public static IReadOnlyDictionary<string, NativeModule> Modules => ModuleMap;

    public static bool TryGetModule(string path, out NativeModule module)
        => ModuleMap.TryGetValue(path, out module!);

    public static IkdNativeFn? GetNative(string name)
        => NativeMap.TryGetValue(name, out var f) ? f : null;

    public static BuiltinSig[]? GetSignatures(string kind)
        => SignatureMap.TryGetValue(kind, out var s) ? s : null;

    private static void AddNative(string name, int arity, NativeFn fn)
        => NativeMap[name] = new IkdNativeFn(name, arity, fn);

    // ---------------------------------------------------------------
    //  预置全局函数
    // ---------------------------------------------------------------

    private static void RegisterNatives()
    {
        AddNative("print", 1, (_, a) =>
        {
            Console.Write(a[0].ToStr());
            return Value.Null;
        });
        AddNative("println", 1, (_, a) =>
        {
            Console.WriteLine(a[0].ToStr());
            return Value.Null;
        });
        AddNative("readLine", 0, (_, _) =>
        {
            var line = Console.ReadLine();
            return line is null ? Value.Null : Value.OfStr(line);
        });
        AddNative("toStr", 1, (_, a) => Value.OfStr(a[0].ToStr()));
        AddNative("toInt", 1, (_, a) => Value.Of(ToIntOrThrow(a[0])));
        AddNative("toFloat", 1, (_, a) => Value.Of(ToFloatOrThrow(a[0])));
        AddNative("len", 1, (_, a) => Value.Of((long)LengthOf(a[0])));
        AddNative("sizeof", 1, (_, a) => Value.Of(SizeOf(a[0])));
        AddNative("readText", 1, (_, a) => IoReadText(a));
        AddNative("writeText", 2, (_, a) => IoWriteText(a));
        AddNative("readBytes", 1, (_, a) => IoReadBytes(a));
        AddNative("readBytesAt", 3, (_, a) => IoReadBytesAt(a));
        AddNative("writeBytes", 2, (_, a) => IoWriteBytes(a));
        AddNative("ord", 1, (_, a) => Value.Of(OrdOf(a[0])));
        AddNative("chr", 1, (_, a) => Value.OfStr(ChrOf(a[0])));
        AddNative("typeOf", 1, (_, a) => Value.OfStr(TypeNameOf(a[0])));
        AddNative("range", 2, (_, a) => Value.OfRef(new IkdRange(a[0].AsLong, a[1].AsLong, 1)));
        AddNative("range3", 3, (_, a) =>
        {
            long step = a[2].AsLong;
            if (step == 0) throw new IkdRuntimeException("ValueError", "range 的步长不能为 0");
            return Value.OfRef(new IkdRange(a[0].AsLong, a[1].AsLong, step));
        });
        AddNative("assert", 1, (_, a) =>
        {
            if (!a[0].Truthy)
                throw new IkdRuntimeException("AssertionError", "断言失败");
            return Value.Null;
        });
        AddNative("assertMsg", 2, (_, a) =>
        {
            if (!a[0].Truthy)
                throw new IkdRuntimeException("AssertionError", a[1].ToStr());
            return Value.Null;
        });
        // Ptr<T>：指针原语（可指向列表元素 / 对象字段 / 局部变量单元）
        AddNative("ptr.of", 3, (_, a) => Value.OfRef(PtrOf(ToElementType(a[0], a[1].AsRef, a[2].AsLong), a[1].AsRef, a[2].AsLong)));
        AddNative("ptr.field", 2, (_, a) => Value.OfRef(PtrField(a[0], a[1])));
        AddNative("ptr.get", 1, (_, a) => PtrGet(a[0]));
        AddNative("ptr.set", 2, (_, a) => PtrSet(a[0], a[1]));
        AddNative("ptr.add", 2, (_, a) => Value.OfRef(PtrOffset(a[0], a[1].AsLong)));
        AddNative("ptr.sub", 2, (_, a) => Value.OfRef(PtrOffset(a[0], -a[1].AsLong)));
        AddNative("ptr.diff", 2, (_, a) => Value.Of(PtrDiff(a[0], a[1])));
        AddNative("ptr.cast", 2, (_, a) => Value.OfRef(PtrCast(ToElementType(a[0], null, 0), a[1])));
        // List() / List(1, 2, 3)
        AddNative("List", -1, (_, a) => Value.OfRef(new IkdList(a)));
        // Map() / Map("k", v, "k2", v2)
        AddNative("Map", -1, (_, a) =>
        {
            if (a.Length % 2 != 0)
                throw new IkdRuntimeException("TypeError",
                    $"Map 需要偶数个参数（键, 值, 键, 值...），实得 {a.Length} 个");
            var m = new IkdMap();
            for (int i = 0; i < a.Length; i += 2)
            {
                var k = IkdMap.NormalizeKey(a[i]);
                if (k is null)
                    throw new IkdRuntimeException("TypeError", "该值不能作为映射的键");
                m.Pairs[k] = a[i + 1];
            }
            return Value.OfRef(m);
        });
        AddNative("Box", -1, (vm, a) =>
        {
            if (a.Length is not (3 or 4))
                throw new IkdRuntimeException("TypeError", "Box 需要 3 个参数（长、宽、高）或 4 个（另加元素类型标签）");

            long len = a[0].Kind == ValueKind.Int ? a[0].AsLong : throw new IkdRuntimeException("TypeError", "Box 的长必须是 Int");
            long wid = a[1].Kind == ValueKind.Int ? a[1].AsLong : throw new IkdRuntimeException("TypeError", "Box 的宽必须是 Int");
            long hei = a[2].Kind == ValueKind.Int ? a[2].AsLong : throw new IkdRuntimeException("TypeError", "Box 的高必须是 Int");
            if (len < 0 || wid < 0 || hei < 0)
                throw new IkdRuntimeException("ValueError", "Box 的长宽高必须为非负数");

            // 第 4 个参数是元素类型标签（由编译器在 Box<T>(...) 时自动附加）
            string tag = a.Length == 4 ? a[3].ToStr() : "";
            if (tag == "Any") tag = "";   // Box<Any> 等价于未标注，不做类型检查
            else if (!string.IsNullOrEmpty(tag) && !IsValidTagName(tag))
                throw new IkdRuntimeException("ValueError", $"Box 的元素类型标签 '{tag}' 不是合法的类型名");

            IkdBox box;
            try
            {
                box = new IkdBox(len, wid, hei, tag);
            }
            catch (OverflowException)
            {
                throw new IkdRuntimeException("ValueError", "Box 容量溢出（长×宽×高超出 Int64 范围）");
            }
            vm.RegisterBox();
            return Value.OfRef(box);
        });
    }

    // ---- Ptr<T> 辅助 ----

    private static IkdPtr AsPtr(Value v) => v.AsRef is IkdPtr p
        ? p
        : throw new IkdRuntimeException("TypeError", $"此处需要指针，但读到 {TypeNameOf(v)}");

    /// <summary>从运行时值推断元素类型（用于 ptr.of / ptr.field 的省写形式）。</summary>
    private static TypeDesc ElementTypeOf(Value v) => v.Kind switch
    {
        ValueKind.Int => new TypeDesc { Kind = TypeDesc.TypeDescKind.Int },
        ValueKind.Float => new TypeDesc { Kind = TypeDesc.TypeDescKind.Float },
        ValueKind.Bool => new TypeDesc { Kind = TypeDesc.TypeDescKind.Bool },
        ValueKind.Null => new TypeDesc { Kind = TypeDesc.TypeDescKind.Any },
        ValueKind.Ref when v.AsRef is IkdString => new TypeDesc { Kind = TypeDesc.TypeDescKind.Str },
        ValueKind.Ref when v.AsRef is IkdList => new TypeDesc { Kind = TypeDesc.TypeDescKind.List },
        ValueKind.Ref when v.AsRef is IkdMap => new TypeDesc { Kind = TypeDesc.TypeDescKind.Map },
        ValueKind.Ref when v.AsRef is IkdBox => new TypeDesc { Kind = TypeDesc.TypeDescKind.Box },
        ValueKind.Ref when v.AsRef is IkdPtr => new TypeDesc { Kind = TypeDesc.TypeDescKind.Ptr, Args = new[] { new TypeDesc { Kind = TypeDesc.TypeDescKind.Any } } },
        ValueKind.Ref when v.AsRef is IkdInstance i => new TypeDesc { Kind = TypeDesc.TypeDescKind.Class, Resolved = i.Class },
        _ => new TypeDesc { Kind = TypeDesc.TypeDescKind.Any },
    };

    /// <summary>ptr.of / ptr.cast 的元素类型参数：接受 TypeDesc、类型标记（Int）或类型名（Str）。</summary>
    private static TypeDesc ToElementType(Value tag, object? target, long index)
    {
        if (tag.Kind == ValueKind.Ref && tag.AsRef is TypeDesc td) return td;

        string? name = tag.Kind == ValueKind.Int
            ? TagName((int)tag.AsLong)
            : tag.Kind == ValueKind.Ref && tag.AsRef is IkdString s ? s.Value : null;
        if (name is not null)
        {
            var byName = TypeDescFromName(name);
            if (byName.Kind != TypeDesc.TypeDescKind.Any) return byName;
        }

        return ElementTypeOf(target switch
        {
            IkdList l when index >= 0 && index < l.Items.Count => l.Items[(int)index],
            IkdInstance inst when index >= 0 && index < inst.Fields.Length => inst.Fields[(int)index],
            _ => Value.Null,
        });
    }

    private static string TagName(int tag) => tag switch
    {
        0 => "Int", 1 => "Float", 2 => "Str", 3 => "Bool", 4 => "Null", 6 => "Any",
        11 => "List", 12 => "Map", 13 => "Fn", 15 => "Box", 16 => "Ptr",
        _ => "",
    };

    private static TypeDesc TypeDescFromName(string name) => name switch
    {
        "Int" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Int },
        "Float" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Float },
        "Str" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Str },
        "Bool" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Bool },
        "Null" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Null },
        "Any" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Any },
        "List" => new TypeDesc { Kind = TypeDesc.TypeDescKind.List },
        "Map" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Map },
        "Fn" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Fn },
        "Box" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Box },
        "Ptr" => new TypeDesc { Kind = TypeDesc.TypeDescKind.Ptr, Args = new[] { new TypeDesc { Kind = TypeDesc.TypeDescKind.Any } } },
        _ => new TypeDesc { Kind = TypeDesc.TypeDescKind.Any },
    };

    /// <summary>ptr.field(obj, "x")：指向对象字段。</summary>
    private static IkdPtr PtrField(Value target, Value name)
    {
        if (target.AsRef is not IkdInstance inst)
            throw new IkdRuntimeException("TypeError", $"ptr.field 需要对象，实得 {TypeNameOf(target)}");
        string nm = name.ToStr();
        int fi = Array.IndexOf(inst.Class.FieldNames, nm);
        if (fi < 0)
            throw new IkdRuntimeException("AttributeError", $"{inst.Class.Name} 没有字段 {nm}");
        return new IkdPtr { ElementType = ElementTypeOf(inst.Fields[fi]), Target = inst, Index = fi };
    }

    private static IkdPtr PtrOf(TypeDesc? elementType, object? target, long index)
    {
        if (elementType is null) throw new IkdRuntimeException("TypeError", "ptr.of 缺少元素类型");
        if (target is null) return new IkdPtr { ElementType = elementType };
        return target switch {
            Cell => new IkdPtr { ElementType = elementType, Target = target, Index = 0 },
            IkdList => new IkdPtr { ElementType = elementType, Target = target, Index = index },
            IkdInstance => new IkdPtr { ElementType = elementType, Target = target, Index = index },
            _ => throw new IkdRuntimeException("TypeError", $"不能对 {TypeNameOf(Value.OfRef(target))} 取地址"),
        };
    }

    private static Value PtrGet(Value p)
    {
        var ptr = AsPtr(p);
        if (ptr.IsNull) throw new IkdRuntimeException("NullReferenceError", "空指针不能解引用");
        return ptr.Target switch {
            Cell c => c.Value,
            IkdList l => ListGet(l, ptr.Index),
            IkdInstance i => FieldGet(i, ptr.Index),
            _ => throw new IkdRuntimeException("TypeError", $"指针指向的存储不支持读取"),
        };
    }

    private static Value PtrSet(Value p, Value v)
    {
        var ptr = AsPtr(p);
        if (ptr.IsNull) throw new IkdRuntimeException("NullReferenceError", "空指针不能赋值");
        return ptr.Target switch {
            Cell c => c.Value = v,
            IkdList l => ListSet(l, ptr.Index, v),
            IkdInstance i => FieldSet(i, ptr.Index, v),
            _ => throw new IkdRuntimeException("TypeError", $"指针指向的存储不支持写入"),
        };
    }

    private static IkdPtr PtrOffset(Value p, long delta)
    {
        var ptr = AsPtr(p);
        if (ptr.IsNull) throw new IkdRuntimeException("NullReferenceError", "空指针不能偏移");
        return new IkdPtr { ElementType = ptr.ElementType, Target = ptr.Target, Index = ptr.Index + delta };
    }

    private static long PtrDiff(Value a, Value b)
    {
        var x = AsPtr(a);
        var y = AsPtr(b);
        if (x.IsNull || y.IsNull) throw new IkdRuntimeException("NullReferenceError", "空指针不能求差");
        if (x.Target != y.Target)
            throw new IkdRuntimeException("TypeError", "两个指针必须指向同一存储才能求差");
        return x.Index - y.Index;
    }

    private static IkdPtr PtrCast(TypeDesc elementType, Value p)
    {
        var ptr = AsPtr(p);
        return new IkdPtr { ElementType = elementType, Target = ptr.Target, Index = ptr.Index };
    }

    private static Value ListGet(IkdList l, long i)
    {
        if (i < 0 || i >= l.Items.Count)
            throw new IkdRuntimeException("IndexError", $"下标 {i} 超出范围 (长度 {l.Items.Count})");
        return l.Items[(int)i];
    }

    private static Value ListSet(IkdList l, long i, Value v)
    {
        if (i < 0 || i >= l.Items.Count)
            throw new IkdRuntimeException("IndexError", $"下标 {i} 超出范围 (长度 {l.Items.Count})");
        return l.Items[(int)i] = v;
    }

    private static Value FieldGet(IkdInstance i, long f)
    {
        if (f < 0 || f >= i.Fields.Length)
            throw new IkdRuntimeException("IndexError", $"字段下标 {f} 超出范围 (字段数 {i.Fields.Length})");
        return i.Fields[(int)f];
    }

    private static Value FieldSet(IkdInstance i, long f, Value v)
    {
        if (f < 0 || f >= i.Fields.Length)
            throw new IkdRuntimeException("IndexError", $"字段下标 {f} 超出范围 (字段数 {i.Fields.Length})");
        if (i.Class.IsStruct)
            throw new IkdRuntimeException("TypeError", "struct 字段只读，不能通过指针写入");
        return i.Fields[(int)f] = v;
    }

    public static int LengthOf(Value v) => v.Kind switch
    {
        ValueKind.Ref when v.AsRef is IkdString s => s.Value.Length,
        ValueKind.Ref when v.AsRef is IkdList l => l.Items.Count,
        ValueKind.Ref when v.AsRef is IkdMap m => m.Pairs.Count,
        ValueKind.Ref when v.AsRef is IkdBox b => b.Items.Count,
        _ => throw new IkdRuntimeException("TypeError", $"len() 不支持类型 {TypeNameOf(v)}"),
    };

    /// <summary>近似内存占用（字节）：标量按值本身大小，引用类型含对象头并按元素累加。</summary>
    public static long SizeOf(Value v) => v.Kind switch
    {
        ValueKind.Null => 0,
        ValueKind.Bool => 1,
        ValueKind.Int => 8,
        ValueKind.Float => 8,
        ValueKind.Ref => v.AsRef switch
        {
            IkdString s => 16 + 2L * s.Value.Length,
            IkdList l => 16 + 16L * l.Items.Count,
            IkdMap m => 16 + 48L * m.Pairs.Count,
            IkdInstance i => 16 + 16L * i.Fields.Length,
            IkdClass c => 48 + 16L * c.FieldCount,
            IkdEnumValue e => 24 + 8L * e.Payload.Length,
            IkdEnumType e => 48 + 8L * e.CaseNames.Length,
            EnumCaseCtor => 32,
            IkdClosure => 48,
            IkdFunction f => 64 + 8L * f.LocalCount,
            IkdNativeFn => 32,
            IkdBoundMethod => 32,
            IkdRange => 24,
            IkdBox b => 24 + 16L * b.Items.Count,
            IkdPtr p => 8,
            IkdNamespace => 48,
            IkdError => 24,
            _ => 32,
        },
        _ => 16,
    };

    public static string TypeNameOf(Value v) => v.Kind switch
    {
        ValueKind.Null => "Null",
        ValueKind.Bool => "Bool",
        ValueKind.Int => "Int",
        ValueKind.Float => "Float",
        ValueKind.Ref => v.AsRef switch
        {
            IkdString => "Str",
            IkdList => "List",
            IkdMap => "Map",
            IkdInstance i => i.Class.Name,
            IkdClass c => "Class<" + c.Name + ">",
            IkdEnumType e => "Enum<" + e.Name + ">",
            IkdEnumValue e => e.EnumName,
            EnumCaseCtor ec => "Fn",
            IkdClosure => "Fn",
            IkdNativeFn => "Fn",
            IkdBoundMethod => "Fn",
            IkdNamespace ns => "Module<" + ns.Name + ">",
            IkdError => "Error",
            IkdRange => "Range",
            IkdBox => "Box",
            IkdPtr p => "Ptr<" + p.ElementType + ">",
            null => "Null",
            _ => "Object",
        },
        _ => "Object",
    };

    public static long ToIntOrThrow(Value v) => v.Kind switch
    {
        ValueKind.Int => v.AsLong,
        ValueKind.Float => (long)Math.Truncate(v.AsDouble),
        ValueKind.Bool => v.AsLong,
        ValueKind.Ref when v.AsRef is IkdString s => long.TryParse(s.Value.Trim(), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var r) ? r : throw new IkdRuntimeException(
            "ValueError", $"无法把 \"{s.Value}\" 转成 Int"),
        _ => throw new IkdRuntimeException("TypeError", $"无法把 {TypeNameOf(v)} 转成 Int"),
    };

    public static double ToFloatOrThrow(Value v) => v.Kind switch
    {
        ValueKind.Float => v.AsDouble,
        ValueKind.Int => v.AsLong,
        ValueKind.Bool => v.AsLong,
        ValueKind.Ref when v.AsRef is IkdString s => double.TryParse(s.Value.Trim(), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var r) ? r : throw new IkdRuntimeException(
            "ValueError", $"无法把 \"{s.Value}\" 转成 Float"),
        _ => throw new IkdRuntimeException("TypeError", $"无法把 {TypeNameOf(v)} 转成 Float"),
    };

    // ---------------------------------------------------------------
    //  std 模块
    // ---------------------------------------------------------------

    /// <summary>元素类型标签必须是合法的名字；用户类名与内置类型名都允许，运行时拿它和 typeOf 对比。</summary>
    private static bool IsValidTagName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 64) return false;
        if (!char.IsLetter(name[0]) && name[0] != '_') return false;
        for (int i = 1; i < name.Length; i++)
            if (!char.IsLetterOrDigit(name[i]) && name[i] != '_') return false;
        return true;
    }

    private static void RegisterModules()
    {
        var io = new NativeModule("io");
        io.Members["print"] = Value.OfRef(NativeMap["print"]);
        io.Members["println"] = Value.OfRef(NativeMap["println"]);
        io.Members["readLine"] = Value.OfRef(NativeMap["readLine"]);

        // ---- 文件读写 ----
        io.Members["readText"] = Value.OfRef(NativeMap["readText"]);
        io.Members["writeText"] = Value.OfRef(NativeMap["writeText"]);
        io.Members["readBytes"] = Value.OfRef(NativeMap["readBytes"]);
        io.Members["readBytesAt"] = Value.OfRef(NativeMap["readBytesAt"]);
        io.Members["writeBytes"] = Value.OfRef(NativeMap["writeBytes"]);
        io.Members["appendFile"] = Value.OfRef(IoFn("appendFile", 2, a => IoAppendFile(a)));

        io.Members["appendBytes"] = Value.OfRef(IoFn("appendBytes", 2, a =>
        {
            string p = IoPath(a[0], "路径");
            try
            {
                byte[] data = BytesOf(a[1], "字节列表");
                IoEnsureParent(p);
                using var fs = new FileStream(p, FileMode.Append, FileAccess.Write);
                fs.Write(data, 0, data.Length);
                return Value.Null;
            }
            catch (IkdRuntimeException) { throw; }
            catch (Exception e) { return IoError($"追加失败 {p}: {e.Message}"); }
        }));

        io.Members["readLines"] = Value.OfRef(IoFn("readLines", 1, a =>
        {
            string p = IoPath(a[0], "路径");
            if (!File.Exists(p)) return IoError($"找不到文件 {p}");
            try
            {
                var list = new IkdList();
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                    list.Items.Add(Value.OfStr(line));
                return Value.OfRef(list);
            }
            catch (Exception e) { return IoError($"读取失败 {p}: {e.Message}"); }
        }));

        io.Members["appendText"] = Value.OfRef(IoFn("appendText", 2, a =>
        {
            string p = IoPath(a[0], "路径");
            string t = a[1].ToStr();
            try { File.AppendAllText(IoEnsureParent(p), t, Utf8NoBom); return Value.Null; }
            catch (Exception e) { return IoError($"追加失败 {p}: {e.Message}"); }
        }));

        io.Members["copy"] = Value.OfRef(IoFn("copy", 2, a =>
        {
            string s = IoPath(a[0], "源路径");
            string d = IoPath(a[1], "目标路径");
            if (!File.Exists(s)) return IoError($"找不到文件 {s}");
            try
            {
                File.Copy(s, IoEnsureParent(d), true);
                return Value.Of(new FileInfo(d).Length);
            }
            catch (Exception e) { return IoError($"复制失败 {s} → {d}: {e.Message}"); }
        }));

        io.Members["move"] = Value.OfRef(IoFn("move", 2, a =>
        {
            string s = IoPath(a[0], "源路径");
            string d = IoPath(a[1], "目标路径");
            if (!File.Exists(s)) return IoError($"找不到文件 {s}");
            try { File.Move(s, IoEnsureParent(d), true); return Value.Null; }
            catch (Exception e) { return IoError($"移动失败 {s} → {d}: {e.Message}"); }
        }));

        // ---- 查询 ----
        io.Members["exists"] = Value.OfRef(IoFn("exists", 1, a =>
            Value.Of(SafeExists(IoPath(a[0], "路径")))));

        io.Members["isFile"] = Value.OfRef(IoFn("isFile", 1, a =>
            Value.Of(File.Exists(IoPath(a[0], "路径")))));

        io.Members["isDir"] = Value.OfRef(IoFn("isDir", 1, a =>
            Value.Of(Directory.Exists(IoPath(a[0], "路径")))));

        io.Members["fileSize"] = Value.OfRef(IoFn("fileSize", 1, a =>
        {
            string p = IoPath(a[0], "路径");
            if (!File.Exists(p)) return IoError($"找不到文件 {p}");
            try { return Value.Of(new FileInfo(p).Length); }
            catch (Exception e) { return IoError($"读取失败 {p}: {e.Message}"); }
        }));

        // ---- 目录 ----
        io.Members["makeDir"] = Value.OfRef(IoFn("makeDir", 1, a =>
        {
            string p = IoPath(a[0], "路径");
            bool existed = Directory.Exists(p);
            try { Directory.CreateDirectory(p); return Value.Of(!existed); }
            catch (Exception e) { return IoError($"建目录失败 {p}: {e.Message}"); }
        }));

        io.Members["listDir"] = Value.OfRef(IoFn("listDir", 1, a =>
        {
            string p = IoPath(a[0], "路径");
            if (!Directory.Exists(p)) return IoError($"找不到目录 {p}");
            try
            {
                var names = Directory.GetFileSystemEntries(p);
                Array.Sort(names, StringComparer.Ordinal);
                var list = new IkdList();
                foreach (var n in names) list.Items.Add(Value.OfStr(Path.GetFileName(n)));
                return Value.OfRef(list);
            }
            catch (Exception e) { return IoError($"列目录失败 {p}: {e.Message}"); }
        }));

        io.Members["delete"] = Value.OfRef(IoFn("delete", 1, a =>
        {
            string p = IoPath(a[0], "路径");
            try
            {
                if (File.Exists(p)) { File.Delete(p); return Value.True; }
                if (Directory.Exists(p))
                {
                    if (Directory.EnumerateFileSystemEntries(p).Any())
                        return IoError($"目录非空，拒绝删除 {p}");
                    Directory.Delete(p);
                    return Value.True;
                }
                return Value.False;
            }
            catch (IkdRuntimeException) { throw; }
            catch (Exception e) { return IoError($"删除失败 {p}: {e.Message}"); }
        }));

        // ---- 路径 ----
        io.Members["joinPath"] = Value.OfRef(IoFn("joinPath", -1, a =>
        {
            if (a.Length < 1)
                throw new IkdRuntimeException("TypeError", "函数 joinPath 至少需要 1 个参数，实得 0 个");
            var parts = new string[a.Length];
            for (int i = 0; i < a.Length; i++) parts[i] = IoPath(a[i], "路径");
            return Value.OfStr(Path.Combine(parts));
        }));
        io.Members["parentDir"] = Value.OfRef(IoFn("parentDir", 1, a =>
            Value.OfStr(Path.GetDirectoryName(IoPath(a[0], "路径")) ?? "")));
        io.Members["fileName"] = Value.OfRef(IoFn("fileName", 1, a =>
            Value.OfStr(Path.GetFileName(IoPath(a[0], "路径")))));
        io.Members["baseName"] = Value.OfRef(IoFn("baseName", 1, a =>
            Value.OfStr(Path.GetFileNameWithoutExtension(IoPath(a[0], "路径")))));
        io.Members["extension"] = Value.OfRef(IoFn("extension", 1, a =>
            Value.OfStr(Path.GetExtension(IoPath(a[0], "路径")))));
        io.Members["absolute"] = Value.OfRef(IoFn("absolute", 1, a =>
            Value.OfStr(IoFull(IoPath(a[0], "路径")))));
        io.Members["cwd"] = Value.OfRef(IoFn("cwd", 0, _ =>
            Value.OfStr(Directory.GetCurrentDirectory())));

        ModuleMap["std.io"] = io;

        var math = new NativeModule("math");
        math.Members["abs"] = MathFn("abs", 1, a => Math.Abs(a[0].AsLong));
        math.Members["absf"] = MathFn("absf", 1, a => Math.Abs(ToFloatOrThrow(a[0])));
        math.Members["min"] = new IkdNativeFn("min", 2, (_, a) =>
            Value.Of(Math.Min(a[0].AsLong, a[1].AsLong)));
        math.Members["max"] = new IkdNativeFn("max", 2, (_, a) =>
            Value.Of(Math.Max(a[0].AsLong, a[1].AsLong)));
        math.Members["minf"] = new IkdNativeFn("minf", 2, (_, a) =>
            Value.Of(Math.Min(ToFloatOrThrow(a[0]), ToFloatOrThrow(a[1]))));
        math.Members["maxf"] = new IkdNativeFn("maxf", 2, (_, a) =>
            Value.Of(Math.Max(ToFloatOrThrow(a[0]), ToFloatOrThrow(a[1]))));
        math.Members["sqrt"] = FloatFn("sqrt", a => Math.Sqrt(a));
        math.Members["pow"] = new IkdNativeFn("pow", 2, (_, a) =>
            Value.Of(Math.Pow(ToFloatOrThrow(a[0]), ToFloatOrThrow(a[1]))));
        math.Members["floor"] = FloatFn("floor", a => Math.Floor(a));
        math.Members["ceil"] = FloatFn("ceil", a => Math.Ceiling(a));
        math.Members["round"] = FloatFn("round", Math.Round);
        math.Members["sin"] = FloatFn("sin", Math.Sin);
        math.Members["cos"] = FloatFn("cos", Math.Cos);
        math.Members["tan"] = FloatFn("tan", Math.Tan);
        math.Members["log"] = FloatFn("log", Math.Log);
        math.Members["exp"] = FloatFn("exp", Math.Exp);
        math.Members["pi"] = Value.Of(Math.PI);
        math.Members["e"] = Value.Of(Math.E);
        math.Members["random"] = new IkdNativeFn("random", 0, (_, _) =>
            Value.Of(Random.Shared.NextDouble()));
        ModuleMap["std.math"] = math;

        var str = new NativeModule("str");
        str.Members["len"] = StrFn("len", 1, s => Value.Of((long)s.Value.Length));
        str.Members["upper"] = StrFn("upper", 1, s => Value.OfStr(s.Value.ToUpperInvariant()));
        str.Members["lower"] = StrFn("lower", 1, s => Value.OfStr(s.Value.ToLowerInvariant()));
        str.Members["trim"] = StrFn("trim", 1, s => Value.OfStr(s.Value.Trim()));
        str.Members["split"] = new IkdNativeFn("split", 2, (_, a) =>
            Value.OfRef(new IkdList(a[0].AsString.Value.Split(a[1].ToStr()).Select(Value.OfStr))));
        str.Members["contains"] = new IkdNativeFn("contains", 2, (_, a) =>
            Value.Of(a[0].AsString.Value.Contains(a[1].ToStr(), StringComparison.Ordinal)));
        str.Members["join"] = new IkdNativeFn("join", 2, (_, a) =>
        {
            if (a[0].AsRef is not IkdList l)
                throw new IkdRuntimeException("TypeError", "str.join 需要 List");
            return Value.OfStr(string.Join(a[1].ToStr(), l.Items.Select(x => x.ToStr())));
        });
        ModuleMap["std.str"] = str;

        var re = new NativeModule("re");
        foreach (var (name, arity, fn) in Re.Members)
            re.Members[name] = Value.OfRef(new IkdNativeFn(name, arity, fn));
        ModuleMap["std.re"] = re;

        var errors = new NativeModule("errors");
        errors.Members["runtimeError"] = new IkdNativeFn("runtimeError", 1, (_, a) =>
            throw new IkdRuntimeException("RuntimeError", a[0].ToStr()));
        errors.Members["valueError"] = new IkdNativeFn("valueError", 1, (_, a) =>
            throw new IkdRuntimeException("ValueError", a[0].ToStr()));
        errors.Members["typeError"] = new IkdNativeFn("typeError", 1, (_, a) =>
            throw new IkdRuntimeException("TypeError", a[0].ToStr()));
        ModuleMap["std.errors"] = errors;

        var list = new NativeModule("list");
        list.Members["new"] = new IkdNativeFn("new", 0, (_, _) => Value.OfRef(new IkdList()));
        list.Members["of"] = new IkdNativeFn("of", 1, (_, a) =>
            Value.OfRef(new IkdList(new[] { a[0] })));
        ModuleMap["std.list"] = list;

        var map = new NativeModule("map");
        map.Members["new"] = new IkdNativeFn("new", 0, (_, _) => Value.OfRef(new IkdMap()));
        ModuleMap["std.map"] = map;

        var http = new NativeModule("http");
        foreach (var (name, arity, fn) in Http.Members)
            http.Members[name] = Value.OfRef(new IkdNativeFn(name, arity, fn));
        ModuleMap["std.http"] = http;

        var cxf = new NativeModule("colourfulX");
        foreach (var (name, arity, fn) in ColourfulX.Members)
            cxf.Members[name] = Value.OfRef(new IkdNativeFn("cx." + name, arity, fn));
        foreach (var (name, val) in ColourfulX.Constants)
            cxf.Members[name] = val;
        ModuleMap["std.colourfulX"] = cxf;

        var touf = new NativeModule("Touf");
        foreach (var (name, arity, fn) in Touf.Members)
            touf.Members[name] = Value.OfRef(new IkdNativeFn("touf." + name, arity, fn));
        ModuleMap["stdio.Touf"] = touf;
    }

    /// <summary>
    /// 是否为内置模块路径。内置模块不参与源码导入解析（不找 .ikd 文件）。
    /// 除 "std.*" 外，图形控件库使用 "stdio.Touf" 这一历史命名。
    /// </summary>
    public static bool IsBuiltinModule(string path)
        => path.StartsWith("std.", StringComparison.Ordinal)
           || path.StartsWith("stdio.", StringComparison.Ordinal);

    private static IkdNativeFn MathFn(string name, int arity, Func<Value[], double> f)
        => new(name, arity, (_, a) => Value.Of(f(a)));

    private static IkdNativeFn FloatFn(string name, Func<double, double> f)
        => new(name, 1, (_, a) => Value.Of(f(ToFloatOrThrow(a[0]))));

    private static IkdNativeFn StrFn(string name, int arity, Func<IkdString, Value> f)
        => new(name, arity, (_, a) => f(a[0].AsString));

    // ---------------------------------------------------------------
    //  文件 / 路径辅助
    // ---------------------------------------------------------------

    /// <summary>写入一律用无 BOM 的 UTF-8，保证产物字节可预测。</summary>
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private static IkdNativeFn IoFn(string name, int arity, Func<Value[], Value> f)
        => new(name, arity, (_, a) => f(a));

    private static string IoPath(Value v, string what)
    {
        if (!v.IsStr) throw new IkdRuntimeException("TypeError", $"{what}必须是 Str");
        string s = v.AsString.Value;
        if (s.Length == 0) throw new IkdRuntimeException("ValueError", $"{what}不能为空");
        return s;
    }

    private static Value IoError(string message)
        => throw new IkdRuntimeException("IOError", message);

    /// <summary>readText(path) → 整个文件的文本（UTF-8）。</summary>
    private static Value IoReadText(Value[] a)
    {
        string p = IoPath(a[0], "路径");
        if (!File.Exists(p)) return IoError($"找不到文件 {p}");
        try { return Value.OfStr(File.ReadAllText(p, Encoding.UTF8)); }
        catch (Exception e) { return IoError($"读取失败 {p}: {e.Message}"); }
    }

    /// <summary>writeText(path, text) → null；自动创建父目录，无 BOM。</summary>
    private static Value IoWriteText(Value[] a)
    {
        string p = IoPath(a[0], "路径");
        string t = a[1].ToStr();
        try { File.WriteAllText(IoEnsureParent(p), t, Utf8NoBom); return Value.Null; }
        catch (Exception e) { return IoError($"写入失败 {p}: {e.Message}"); }
    }

    /// <summary>readBytes(path) → List&lt;Int&gt;（每项 0..255），逐字节无损。</summary>
    private static Value IoReadBytes(Value[] a)
    {
        string p = IoPath(a[0], "路径");
        if (!File.Exists(p)) return IoError($"找不到文件 {p}");
        try
        {
            byte[] data = File.ReadAllBytes(p);
            var list = new IkdList();
            foreach (byte b in data) list.Items.Add(Value.Of((long)b));
            return Value.OfRef(list);
        }
        catch (Exception e) { return IoError($"读取失败 {p}: {e.Message}"); }
    }

    /// <summary>readBytesAt(path, offset, count) → 从 offset 起最多 count 个字节（不足则截断）。</summary>
    private static Value IoReadBytesAt(Value[] a)
    {
        string p = IoPath(a[0], "路径");
        long offset = ToIntOrThrow(a[1]);
        long count = ToIntOrThrow(a[2]);
        if (offset < 0) throw new IkdRuntimeException("ValueError", $"offset 不能为负：{offset}");
        if (count < 0) throw new IkdRuntimeException("ValueError", $"count 不能为负：{count}");
        if (!File.Exists(p)) return IoError($"找不到文件 {p}");
        try
        {
            using var fs = File.OpenRead(p);
            if (offset > fs.Length) offset = fs.Length;
            long want = Math.Min(count, fs.Length - offset);
            if (want > int.MaxValue) want = int.MaxValue;
            fs.Seek(offset, SeekOrigin.Begin);
            var bytes = new byte[(int)want];
            int read = 0;
            while (read < bytes.Length)
            {
                int n = fs.Read(bytes, read, bytes.Length - read);
                if (n <= 0) break;
                read += n;
            }
            var list = new IkdList();
            for (int i = 0; i < read; i++) list.Items.Add(Value.Of((long)bytes[i]));
            return Value.OfRef(list);
        }
        catch (Exception e) { return IoError($"读取失败 {p}: {e.Message}"); }
    }

    /// <summary>appendFile(dst, src)：把 src 文件的字节流式追加到 dst 末尾，返回追加字节数。</summary>
    private static Value IoAppendFile(Value[] a)
    {
        string dst = IoPath(a[0], "目标路径");
        string src = IoPath(a[1], "源路径");
        if (!File.Exists(src)) return IoError($"找不到文件 {src}");
        try
        {
            IoEnsureParent(dst);
            using var input = File.OpenRead(src);
            using var output = new FileStream(dst, FileMode.Append, FileAccess.Write, FileShare.Read);
            long before = output.Length;
            input.CopyTo(output);
            return Value.Of(output.Length - before);
        }
        catch (IkdRuntimeException) { throw; }
        catch (Exception e) { return IoError($"追加失败 {dst}: {e.Message}"); }
    }

    /// <summary>writeBytes(path, bytes) → null；自动创建父目录，逐字节无损。</summary>
    private static Value IoWriteBytes(Value[] a)
    {
        string p = IoPath(a[0], "路径");
        try { File.WriteAllBytes(IoEnsureParent(p), BytesOf(a[1], "字节列表")); return Value.Null; }
        catch (IkdRuntimeException) { throw; }
        catch (Exception e) { return IoError($"写入失败 {p}: {e.Message}"); }
    }

    /// <summary>把 List&lt;Int&gt;（每项 0..255）转成字节数组；越界或类型不对抛运行时错误。</summary>
    private static byte[] BytesOf(Value v, string what)
    {
        if (v.AsRef is not IkdList list)
            throw new IkdRuntimeException("TypeError", $"{what}必须是 List");
        var bytes = new byte[list.Items.Count];
        for (int i = 0; i < bytes.Length; i++)
        {
            Value item = list.Items[i];
            if (!item.IsInt)
                throw new IkdRuntimeException("TypeError", $"{what}的第 {i} 项必须是 Int");
            long n = item.AsLong;
            if (n < 0 || n > 255)
                throw new IkdRuntimeException("ValueError",
                    $"{what}的第 {i} 项越界: {n}（应在 0..255）");
            bytes[i] = (byte)n;
        }
        return bytes;
    }

    /// <summary>ord(s) → 首个字符的 Unicode 码点；代理对合成成一个码点。</summary>
    private static long OrdOf(Value v)
    {
        if (!v.IsStr)
            throw new IkdRuntimeException("TypeError", "ord 的参数必须是 Str");
        string s = v.AsString.Value;
        if (s.Length == 0)
            throw new IkdRuntimeException("ValueError", "ord 不能作用于空字符串");
        if (char.IsHighSurrogate(s[0]) && s.Length > 1 && char.IsLowSurrogate(s[1]))
            return char.ConvertToUtf32(s[0], s[1]);
        return s[0];
    }

    /// <summary>chr(n) → 码点 n 对应的字符串（非 BMP 会得到代理对）。</summary>
    private static string ChrOf(Value v)
    {
        if (!v.IsInt)
            throw new IkdRuntimeException("TypeError", "chr 的参数必须是 Int");
        long n = v.AsLong;
        if (n < 0 || n > 0x10FFFF)
            throw new IkdRuntimeException("ValueError",
                $"chr 的码点越界: {n}（应在 0..1114111）");
        if (n >= 0xD800 && n <= 0xDFFF)
            throw new IkdRuntimeException("ValueError", $"chr 的码点落在代理区: {n}");
        return char.ConvertFromUtf32((int)n);
    }

    /// <summary>写前自动创建父目录，返回规范化路径。</summary>
    private static string IoEnsureParent(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        return path;
    }

    private static string IoFull(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception e)
        { throw new IkdRuntimeException("IOError", $"路径无效 {path}: {e.Message}"); }
    }

    private static bool SafeExists(string path)
    {
        try { return File.Exists(path) || Directory.Exists(path); }
        catch { return false; }
    }

    // ---------------------------------------------------------------
    //  内置方法分发
    // ---------------------------------------------------------------

    /// <summary>按接收者类型查找内置方法。</summary>
    public static IkdNativeFn? GetBuiltinMethod(Value recv, string name)
    {
        if (recv.Kind != ValueKind.Ref) return GetScalarMethod(recv.Kind, name);

        return recv.AsRef switch
        {
            IkdString s => GetStringMethod(s, name),
            IkdList l => GetListMethod(l, name),
            IkdMap m => GetMapMethod(m, name),
            IkdError e => GetErrorMethod(e, name),
            IkdEnumType en => GetEnumTypeMethod(en, name),
            IkdBox b => GetBoxMethod(b, name),
            _ => null,
        };
    }

    private static IkdNativeFn? GetScalarMethod(ValueKind kind, string name)
    {
        if (name == "toStr")
            return new IkdNativeFn("toStr", 0, (_, a) => Value.OfStr(a[0].ToStr()));

        if (kind == ValueKind.Int)
        {
            switch (name)
            {
                case "abs": return new IkdNativeFn("abs", 0, (_, a) => Value.Of(Math.Abs(a[0].AsLong)));
                case "toFloat": return new IkdNativeFn("toFloat", 0, (_, a) => Value.Of((double)a[0].AsLong));
                case "min": return new IkdNativeFn("min", 1, (_, a) => Value.Of(Math.Min(a[0].AsLong, a[1].AsLong)));
                case "max": return new IkdNativeFn("max", 1, (_, a) => Value.Of(Math.Max(a[0].AsLong, a[1].AsLong)));
            }
        }
        else if (kind == ValueKind.Float)
        {
            switch (name)
            {
                case "floor": return new IkdNativeFn("floor", 0, (_, a) => Value.Of(Math.Floor(a[0].AsDouble)));
                case "ceil": return new IkdNativeFn("ceil", 0, (_, a) => Value.Of(Math.Ceiling(a[0].AsDouble)));
                case "round": return new IkdNativeFn("round", 0, (_, a) => Value.Of(Math.Round(a[0].AsDouble)));
                case "abs": return new IkdNativeFn("abs", 0, (_, a) => Value.Of(Math.Abs(a[0].AsDouble)));
                case "toInt": return new IkdNativeFn("toInt", 0, (_, a) => Value.Of((long)Math.Truncate(a[0].AsDouble)));
            }
        }
        return null;
    }

    private static IkdNativeFn? GetStringMethod(IkdString s, string name)
    {
        switch (name)
        {
            case "toStr":
            case "clone": return new IkdNativeFn(name, 0, (_, a) => a[0]);
            case "len": return new IkdNativeFn("len", 0, (_, a) => Value.Of((long)a[0].AsString.Value.Length));
            case "upper": return new IkdNativeFn("upper", 0, (_, a) => Value.OfStr(a[0].AsString.Value.ToUpperInvariant()));
            case "lower": return new IkdNativeFn("lower", 0, (_, a) => Value.OfStr(a[0].AsString.Value.ToLowerInvariant()));
            case "trim": return new IkdNativeFn("trim", 0, (_, a) => Value.OfStr(a[0].AsString.Value.Trim()));
            case "isEmpty": return new IkdNativeFn("isEmpty", 0, (_, a) => Value.Of(a[0].AsString.Value.Length == 0));
            case "contains": return new IkdNativeFn("contains", 1, (_, a) =>
                Value.Of(a[0].AsString.Value.Contains(a[1].ToStr(), StringComparison.Ordinal)));
            case "startsWith": return new IkdNativeFn("startsWith", 1, (_, a) =>
                Value.Of(a[0].AsString.Value.StartsWith(a[1].ToStr(), StringComparison.Ordinal)));
            case "endsWith": return new IkdNativeFn("endsWith", 1, (_, a) =>
                Value.Of(a[0].AsString.Value.EndsWith(a[1].ToStr(), StringComparison.Ordinal)));
            case "indexOf": return new IkdNativeFn("indexOf", 1, (_, a) =>
                Value.Of((long)a[0].AsString.Value.IndexOf(a[1].ToStr(), StringComparison.Ordinal)));
            case "replace": return new IkdNativeFn("replace", 2, (_, a) =>
                Value.OfStr(a[0].AsString.Value.Replace(a[1].ToStr(), a[2].ToStr())));
            case "split": return new IkdNativeFn("split", 1, (_, a) =>
                Value.OfRef(new IkdList(a[0].AsString.Value.Split(a[1].ToStr()).Select(Value.OfStr))));
            case "substr": return new IkdNativeFn("substr", 2, (_, a) =>
            {
                var src = a[0].AsString.Value;
                int start = (int)Math.Clamp(a[1].AsLong, 0, src.Length);
                int len = (int)Math.Clamp(a[2].AsLong, 0, src.Length - start);
                return Value.OfStr(src.Substring(start, len));
            });
            case "charAt": return new IkdNativeFn("charAt", 1, (_, a) =>
            {
                var src = a[0].AsString.Value;
                long i = a[1].AsLong;
                if (i < 0 || i >= src.Length)
                    throw new IkdRuntimeException("IndexError", $"下标 {i} 超出范围 (长度 {src.Length})");
                return Value.OfStr(src[(int)i].ToString());
            });
            case "chars": return new IkdNativeFn("chars", 0, (_, a) =>
                Value.OfRef(new IkdList(a[0].AsString.Value.Select(c => Value.OfStr(c.ToString())))));
            case "bytes": return new IkdNativeFn("bytes", 0, (_, a) =>
                Value.OfRef(new IkdList(Encoding.UTF8.GetBytes(a[0].AsString.Value)
                    .Select(b => Value.Of((long)b)))));
            case "codePoints": return new IkdNativeFn("codePoints", 0, (_, a) =>
            {
                var src = a[0].AsString.Value;
                var list = new IkdList();
                for (int i = 0; i < src.Length; i++)
                {
                    if (char.IsHighSurrogate(src[i]) && i + 1 < src.Length && char.IsLowSurrogate(src[i + 1]))
                    { list.Items.Add(Value.Of((long)char.ConvertToUtf32(src[i], src[i + 1]))); i++; }
                    else list.Items.Add(Value.Of((long)src[i]));
                }
                return Value.OfRef(list);
            });
            case "toInt": return new IkdNativeFn("toInt", 0, (_, a) => Value.Of(ToIntOrThrow(a[0])));
            case "toFloat": return new IkdNativeFn("toFloat", 0, (_, a) => Value.Of(ToFloatOrThrow(a[0])));
            default: return null;
        }
    }

    private static IkdNativeFn? GetListMethod(IkdList l, string name)
    {
        switch (name)
        {
            case "len":
            case "count": return new IkdNativeFn(name, 0, (_, a) => Value.Of((long)((IkdList)a[0].AsRef!).Items.Count));
            case "isEmpty": return new IkdNativeFn("isEmpty", 0, (_, a) => Value.Of(((IkdList)a[0].AsRef!).Items.Count == 0));
            case "push": return new IkdNativeFn("push", 1, (_, a) =>
            {
                ((IkdList)a[0].AsRef!).Items.Add(a[1]);
                return a[0];
            });
            case "pop": return new IkdNativeFn("pop", 0, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                if (list.Items.Count == 0)
                    throw new IkdRuntimeException("IndexError", "对空列表执行 pop");
                var v = list.Items[^1];
                list.Items.RemoveAt(list.Items.Count - 1);
                return v;
            });
            case "insert": return new IkdNativeFn("insert", 2, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                long idx = a[1].AsLong;
                if (idx < 0 || idx > list.Items.Count)
                    throw new IkdRuntimeException("IndexError", $"下标 {idx} 超出范围 (长度 {list.Items.Count})");
                list.Items.Insert((int)idx, a[2]);
                return a[0];
            });
            case "removeAt": return new IkdNativeFn("removeAt", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                long idx = a[1].AsLong;
                if (idx < 0 || idx >= list.Items.Count)
                    throw new IkdRuntimeException("IndexError", $"下标 {idx} 超出范围 (长度 {list.Items.Count})");
                var v = list.Items[(int)idx];
                list.Items.RemoveAt((int)idx);
                return v;
            });
            case "remove": return new IkdNativeFn("remove", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                return Value.Of(list.Items.Remove(a[1]));
            });
            case "clear": return new IkdNativeFn("clear", 0, (_, a) =>
            {
                ((IkdList)a[0].AsRef!).Items.Clear();
                return Value.Null;
            });
            case "get": return new IkdNativeFn("get", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                long idx = a[1].AsLong;
                if (idx < 0 || idx >= list.Items.Count)
                    throw new IkdRuntimeException("IndexError", $"下标 {idx} 超出范围 (长度 {list.Items.Count})");
                return list.Items[(int)idx];
            });
            case "set": return new IkdNativeFn("set", 2, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                long idx = a[1].AsLong;
                if (idx < 0 || idx >= list.Items.Count)
                    throw new IkdRuntimeException("IndexError", $"下标 {idx} 超出范围 (长度 {list.Items.Count})");
                list.Items[(int)idx] = a[2];
                return a[2];
            });
            case "indexOf": return new IkdNativeFn("indexOf", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                for (int i = 0; i < list.Items.Count; i++)
                    if (ValuesEqual(list.Items[i], a[1])) return Value.Of((long)i);
                return Value.Of(-1L);
            });
            case "contains": return new IkdNativeFn("contains", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                foreach (var x in list.Items)
                    if (ValuesEqual(x, a[1])) return Value.True;
                return Value.False;
            });
            case "slice": return new IkdNativeFn("slice", 2, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                int start = (int)Math.Clamp(a[1].AsLong, 0, list.Items.Count);
                int end = (int)Math.Clamp(a[2].AsLong, start, list.Items.Count);
                return Value.OfRef(new IkdList(list.Items.Skip(start).Take(end - start)));
            });
            case "reverse": return new IkdNativeFn("reverse", 0, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                list.Items.Reverse();
                return a[0];
            });
            case "join": return new IkdNativeFn("join", 1, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                return Value.OfStr(string.Join(a[1].ToStr(), list.Items.Select(x => x.ToStr())));
            });
            case "first": return new IkdNativeFn("first", 0, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                if (list.Items.Count == 0)
                    throw new IkdRuntimeException("IndexError", "空列表没有 first");
                return list.Items[0];
            });
            case "last": return new IkdNativeFn("last", 0, (_, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                if (list.Items.Count == 0)
                    throw new IkdRuntimeException("IndexError", "空列表没有 last");
                return list.Items[^1];
            });
            case "toStr": return new IkdNativeFn("toStr", 0, (_, a) => Value.OfStr(a[0].ToStr()));
            case "sort": return SortList(a: null, ascending: true);
            case "sortDesc": return SortList(a: null, ascending: false);
            case "sortWith": return SortWith();
            case "map": return new IkdNativeFn("map", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                var result = new IkdList();
                foreach (var x in list.Items)
                    result.Items.Add(vm.Invoke(a[1], new[] { x }));
                return Value.OfRef(result);
            });
            case "filter": return new IkdNativeFn("filter", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                var result = new IkdList();
                foreach (var x in list.Items)
                    if (vm.Invoke(a[1], new[] { x }).Truthy) result.Items.Add(x);
                return Value.OfRef(result);
            });
            case "forEach": return new IkdNativeFn("forEach", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                foreach (var x in list.Items) vm.Invoke(a[1], new[] { x });
                return Value.Null;
            });
            case "any": return new IkdNativeFn("any", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                foreach (var x in list.Items)
                    if (vm.Invoke(a[1], new[] { x }).Truthy) return Value.True;
                return Value.False;
            });
            case "all": return new IkdNativeFn("all", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                foreach (var x in list.Items)
                    if (!vm.Invoke(a[1], new[] { x }).Truthy) return Value.False;
                return Value.True;
            });
            case "fold": return new IkdNativeFn("fold", 2, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                var acc = a[1];
                foreach (var x in list.Items)
                    acc = vm.Invoke(a[2], new[] { acc, x });
                return acc;
            });
            case "find": return new IkdNativeFn("find", 1, (vm, a) =>
            {
                var list = (IkdList)a[0].AsRef!;
                foreach (var x in list.Items)
                    if (vm.Invoke(a[1], new[] { x }).Truthy) return x;
                return Value.Null;
            });
            default: return null;
        }
    }

    private static IkdNativeFn SortList(object? a, bool ascending)
        => new(ascending ? "sort" : "sortDesc", 0, (_, args) =>
        {
            var list = (IkdList)args[0].AsRef!;
            list.Items.Sort((x, y) =>
            {
                int c = CompareValues(x, y);
                return ascending ? c : -c;
            });
            return args[0];
        });

    private static IkdNativeFn SortWith()
        => new("sortWith", 1, (vm, args) =>
        {
            var list = (IkdList)args[0].AsRef!;
            var cmp = args[1];
            list.Items.Sort((x, y) =>
            {
                var r = vm.Invoke(cmp, new[] { x, y });
                return (int)(r.Kind == ValueKind.Float ? (long)r.AsDouble : r.AsLong);
            });
            return args[0];
        });

    private static IkdNativeFn? GetMapMethod(IkdMap m, string name)
    {
        switch (name)
        {
            case "len":
            case "count": return new IkdNativeFn(name, 0, (_, a) => Value.Of((long)((IkdMap)a[0].AsRef!).Pairs.Count));
            case "isEmpty": return new IkdNativeFn("isEmpty", 0, (_, a) => Value.Of(((IkdMap)a[0].AsRef!).Pairs.Count == 0));
            case "get": return new IkdNativeFn("get", 1, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var key = IkdMap.NormalizeKey(a[1]);
                return key is not null && map.Pairs.TryGetValue(key, out var v) ? v : Value.Null;
            });
            case "getOr": return new IkdNativeFn("getOr", 2, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var key = IkdMap.NormalizeKey(a[1]);
                return key is not null && map.Pairs.TryGetValue(key, out var v) ? v : a[2];
            });
            case "set": return new IkdNativeFn("set", 2, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var key = IkdMap.NormalizeKey(a[1]);
                if (key is null) throw new IkdRuntimeException("TypeError", "该值不能作为映射的键");
                map.Pairs[key] = a[2];
                return a[0];
            });
            case "has": return new IkdNativeFn("has", 1, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var key = IkdMap.NormalizeKey(a[1]);
                return Value.Of(key is not null && map.Pairs.ContainsKey(key));
            });
            case "remove": return new IkdNativeFn("remove", 1, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var key = IkdMap.NormalizeKey(a[1]);
                return Value.Of(key is not null && map.Pairs.Remove(key));
            });
            case "clear": return new IkdNativeFn("clear", 0, (_, a) =>
            {
                ((IkdMap)a[0].AsRef!).Pairs.Clear();
                return Value.Null;
            });
            case "keys": return new IkdNativeFn("keys", 0, (_, a) =>
                Value.OfRef(new IkdList(((IkdMap)a[0].AsRef!).Pairs.Keys
                    .Select(k => k is string sk ? Value.OfStr(sk) : Value.Of((long)k!)))) );
            case "values": return new IkdNativeFn("values", 0, (_, a) =>
                Value.OfRef(new IkdList(((IkdMap)a[0].AsRef!).Pairs.Values.ToList())));
            case "entries": return new IkdNativeFn("entries", 0, (_, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                var result = new IkdList();
                foreach (var kv in map.Pairs)
                {
                    var pair = new IkdList();
                    pair.Items.Add(kv.Key is string sk ? Value.OfStr(sk) : Value.Of((long)kv.Key!));
                    pair.Items.Add(kv.Value);
                    result.Items.Add(Value.OfRef(pair));
                }
                return Value.OfRef(result);
            });
            case "forEach": return new IkdNativeFn("forEach", 1, (vm, a) =>
            {
                var map = (IkdMap)a[0].AsRef!;
                foreach (var kv in map.Pairs.ToList())
                {
                    var key = kv.Key is string sk ? Value.OfStr(sk) : Value.Of((long)kv.Key!);
                    vm.Invoke(a[1], new[] { key, kv.Value });
                }
                return Value.Null;
            });
            case "toStr": return new IkdNativeFn("toStr", 0, (_, a) => Value.OfStr(a[0].ToStr()));
            default: return null;
        }
    }

    private static IkdNativeFn? GetErrorMethod(IkdError e, string name)
    {
        switch (name)
        {
            case "toStr": return new IkdNativeFn("toStr", 0, (_, a) => Value.OfStr(a[0].ToStr()));
            case "toString": return new IkdNativeFn("toString", 0, (_, a) => Value.OfStr(a[0].ToStr()));
            default: return null;
        }
    }

    private static IkdNativeFn? GetEnumTypeMethod(IkdEnumType e, string name)
    {
        switch (name)
        {
            case "cases":
                return new IkdNativeFn("cases", 0, (_, a) =>
                    Value.OfRef(new IkdList(((IkdEnumType)a[0].AsRef!).CaseNames.Select(c => Value.OfStr(c)))));
            default:
                return null;
        }
    }

    /// <summary>对 Box 内容做确定性序列化后按指定算法哈希，返回小写十六进制字符串。</summary>
    private static string BoxHash(IkdBox box, string algo)
    {
        HashAlgorithm h;
        try
        {
            h = algo.ToUpperInvariant().Replace("-", "").Replace("_", "") switch
            {
                "MD5" => MD5.Create(),
                "SHA1" => SHA1.Create(),
                "SHA256" => SHA256.Create(),
                "SHA512" => SHA512.Create(),
                _ => throw new IkdRuntimeException("ValueError",
                    $"不支持的哈希算法 \"{algo}\"（可选 MD5 / SHA1 / SHA256 / SHA512）"),
            };
        }
        catch (IkdRuntimeException) { throw; }
        catch (Exception ex)
        {
            throw new IkdRuntimeException("ValueError", $"无法创建哈希算法 \"{algo}\"：{ex.Message}");
        }

        using (h)
        {
            var buf = new List<byte>();
            AddHashBytes(buf, Encoding.UTF8.GetBytes("IKDBOX1"));
            AddHashBytes(buf, BitConverter.GetBytes(box.Length));
            AddHashBytes(buf, BitConverter.GetBytes(box.Width));
            AddHashBytes(buf, BitConverter.GetBytes(box.Height));
            AddHashBytes(buf, BitConverter.GetBytes(box.Items.Count));
            foreach (var x in box.Items) HashSerialize(x, buf);
            var digest = h.ComputeHash(buf.ToArray());
            var sb = new StringBuilder(digest.Length * 2);
            foreach (var b in digest) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    private static void HashSerialize(Value v, List<byte> buf)
    {
        switch (v.Kind)
        {
            case ValueKind.Null:
                buf.Add(0);
                break;
            case ValueKind.Bool:
                buf.Add(1);
                buf.Add(v.AsLong != 0 ? (byte)1 : (byte)0);
                break;
            case ValueKind.Int:
                buf.Add(2);
                AddHashBytes(buf, BitConverter.GetBytes(v.AsLong));
                break;
            case ValueKind.Float:
                buf.Add(3);
                AddHashBytes(buf, BitConverter.GetBytes(v.AsDouble));
                break;
            case ValueKind.Ref when v.AsRef is IkdString s:
                buf.Add(4);
                AddHashStr(buf, s.Value);
                break;
            case ValueKind.Ref when v.AsRef is IkdList l:
                buf.Add(5);
                AddHashBytes(buf, BitConverter.GetBytes(l.Items.Count));
                foreach (var x in l.Items) HashSerialize(x, buf);
                break;
            case ValueKind.Ref when v.AsRef is IkdMap m:
                buf.Add(6);
                // 键按字典序排序，保证同一 Map 无论插入顺序如何哈希一致
                var keys = m.Pairs.Keys.OrderBy(k => k?.ToString(), StringComparer.Ordinal).ToList();
                AddHashBytes(buf, BitConverter.GetBytes(keys.Count));
                foreach (var k in keys)
                {
                    HashKey(k, buf);
                    HashSerialize(m.Pairs[k], buf);
                }
                break;
            case ValueKind.Ref when v.AsRef is IkdBox bx:
                buf.Add(7);
                AddHashBytes(buf, BitConverter.GetBytes(bx.Length));
                AddHashBytes(buf, BitConverter.GetBytes(bx.Width));
                AddHashBytes(buf, BitConverter.GetBytes(bx.Height));
                AddHashBytes(buf, BitConverter.GetBytes(bx.Items.Count));
                foreach (var x in bx.Items) HashSerialize(x, buf);
                break;
            case ValueKind.Ref when v.AsRef is IkdInstance inst:
                buf.Add(8);
                AddHashStr(buf, inst.Class.Name);
                AddHashBytes(buf, BitConverter.GetBytes(inst.Fields.Length));
                foreach (var f in inst.Fields) HashSerialize(f, buf);
                break;
            case ValueKind.Ref when v.AsRef is IkdEnumValue ev:
                buf.Add(9);
                AddHashStr(buf, ev.EnumName + "." + ev.CaseName);
                AddHashBytes(buf, BitConverter.GetBytes(ev.Payload.Length));
                foreach (var p in ev.Payload) HashSerialize(p, buf);
                break;
            default:
                buf.Add(15);
                AddHashStr(buf, v.ToDisplayString());
                break;
        }
    }

    private static void HashKey(object? k, List<byte> buf)
    {
        switch (k)
        {
            case null: buf.Add(0); break;
            case bool b: buf.Add(1); buf.Add(b ? (byte)1 : (byte)0); break;
            case long l: buf.Add(2); AddHashBytes(buf, BitConverter.GetBytes(l)); break;
            case double d: buf.Add(3); AddHashBytes(buf, BitConverter.GetBytes(d)); break;
            case string s: buf.Add(4); AddHashStr(buf, s); break;
            default: buf.Add(15); AddHashStr(buf, k?.ToString() ?? ""); break;
        }
    }

    private static void AddHashStr(List<byte> buf, string s)
    {
        var u = Encoding.UTF8.GetBytes(s);
        AddHashBytes(buf, BitConverter.GetBytes(u.Length));
        buf.AddRange(u);
    }

    private static void AddHashBytes(List<byte> buf, byte[] bytes) => buf.AddRange(bytes);

    /// <summary>Box（按 sizeof 计容量的限容容器）的内置方法。</summary>
    private static IkdNativeFn? GetBoxMethod(IkdBox box, string name)
    {
        switch (name)
        {
            case "len":
            case "count":
                return new IkdNativeFn(name, 0, (_, a) => Value.Of((long)AsBox(a[0]).Items.Count));
            case "isEmpty":
                return new IkdNativeFn("isEmpty", 0, (_, a) => Value.Of(AsBox(a[0]).Items.Count == 0));
            case "capacity":
                return new IkdNativeFn("capacity", 0, (_, a) => Value.Of(AsBox(a[0]).Capacity));
            case "used":
                return new IkdNativeFn("used", 0, (_, a) => Value.Of(AsBox(a[0]).Used));
            case "free":
                return new IkdNativeFn("free", 0, (_, a) => Value.Of(AsBox(a[0]).Free));
            case "isFull":
                return new IkdNativeFn("isFull", 0, (_, a) => Value.Of(AsBox(a[0]).Free == 0));
            case "canFit":
                return new IkdNativeFn("canFit", 1, (_, a) => Value.Of(SizeOf(a[1]) <= AsBox(a[0]).Free));
            case "dims":
                return new IkdNativeFn("dims", 0, (_, a) =>
                {
                    var bx = AsBox(a[0]);
                    return Value.OfRef(new IkdList(new[]
                    {
                        Value.Of(bx.Length), Value.Of(bx.Width), Value.Of(bx.Height),
                    }));
                });
            case "put":
                return new IkdNativeFn("put", 1, (_, a) =>
                {
                    AsBox(a[0]).Add(a[1]);
                    return a[0];
                });
            case "push":
                return new IkdNativeFn("push", 1, (_, a) =>
                {
                    AsBox(a[0]).Add(a[1]);
                    return a[0];
                });
            case "pop":
                return new IkdNativeFn("pop", 0, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    if (b.Items.Count == 0)
                        throw new IkdRuntimeException("IndexError", "对空 Box 执行 pop");
                    return b.RemoveAt(b.Items.Count - 1);
                });
            case "get":
                return new IkdNativeFn("get", 1, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    return b.Items[BoxIndex(a[1], b.Items.Count, allowEnd: false)];
                });
            case "set":
                return new IkdNativeFn("set", 2, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    b.SetAt(BoxIndex(a[1], b.Items.Count, allowEnd: false), a[2]);
                    return a[2];
                });
            case "insert":
                return new IkdNativeFn("insert", 2, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    b.InsertAt(BoxIndex(a[1], b.Items.Count, allowEnd: true), a[2]);
                    return a[0];
                });
            case "removeAt":
                return new IkdNativeFn("removeAt", 1, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    return b.RemoveAt(BoxIndex(a[1], b.Items.Count, allowEnd: false));
                });
            case "remove":
                return new IkdNativeFn("remove", 1, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    for (int i = 0; i < b.Items.Count; i++)
                        if (ValuesEqual(b.Items[i], a[1])) { b.RemoveAt(i); return Value.True; }
                    return Value.False;
                });
            case "clear":
                return new IkdNativeFn("clear", 0, (_, a) =>
                {
                    AsBox(a[0]).Clear();
                    return Value.Null;
                });
            case "contains":
                return new IkdNativeFn("contains", 1, (_, a) =>
                {
                    foreach (var x in AsBox(a[0]).Items)
                        if (ValuesEqual(x, a[1])) return Value.True;
                    return Value.False;
                });
            case "indexOf":
                return new IkdNativeFn("indexOf", 1, (_, a) =>
                {
                    var b = AsBox(a[0]);
                    for (int i = 0; i < b.Items.Count; i++)
                        if (ValuesEqual(b.Items[i], a[1])) return Value.Of((long)i);
                    return Value.Of(-1L);
                });
            case "forEach":
                return new IkdNativeFn("forEach", 1, (vm, a) =>
                {
                    foreach (var x in AsBox(a[0]).Items)
                        vm.Invoke(a[1], new[] { x });
                    return Value.Null;
                });
            case "map":
                return new IkdNativeFn("map", 1, (vm, a) =>
                {
                    var items = AsBox(a[0]).Items.ToArray();
                    var result = new IkdList();
                    foreach (var x in items)
                        result.Items.Add(vm.Invoke(a[1], new[] { x }));
                    return Value.OfRef(result);
                });
            case "filter":
                return new IkdNativeFn("filter", 1, (vm, a) =>
                {
                    var items = AsBox(a[0]).Items.ToArray();
                    var result = new IkdList();
                    foreach (var x in items)
                        if (vm.Invoke(a[1], new[] { x }).Truthy) result.Items.Add(x);
                    return Value.OfRef(result);
                });
            case "fold":
                return new IkdNativeFn("fold", 2, (vm, a) =>
                {
                    var items = AsBox(a[0]).Items.ToArray();
                    var acc = a[1];
                    foreach (var x in items)
                        acc = vm.Invoke(a[2], new[] { acc, x });
                    return acc;
                });
            case "find":
                return new IkdNativeFn("find", 1, (vm, a) =>
                {
                    var items = AsBox(a[0]).Items.ToArray();
                    foreach (var x in items)
                        if (vm.Invoke(a[1], new[] { x }).Truthy) return x;
                    return Value.Null;
                });
            case "toList":
                return new IkdNativeFn("toList", 0, (_, a) =>
                    Value.OfRef(new IkdList(AsBox(a[0]).Items)));
            case "Hash_ENCRYPTION":
                return new IkdNativeFn("Hash_ENCRYPTION", -1, (_, a) =>
                    Value.OfStr(BoxHash(AsBox(a[0]), a.Length > 1 ? a[1].ToStr() : "SHA256")));
            case "toStr":
                return new IkdNativeFn("toStr", 0, (_, a) => Value.OfStr(a[0].ToStr()));
            default:
                return null;
        }
    }

    private static IkdBox AsBox(Value v) => (IkdBox)v.AsRef!;

    /// <summary>规范化并检查 Box 下标；<paramref name="allowEnd"/> 为 true 时允许 count（插入位置）。</summary>
    private static int BoxIndex(Value idx, int count, bool allowEnd)
    {
        long i = ToIntOrThrow(idx);
        if (i < 0) i += count;
        long max = allowEnd ? count : count - 1;
        if (i < 0 || i > max)
            throw new IkdRuntimeException("IndexError",
                $"下标 {i} 超出范围 (长度 {count})");
        return (int)i;
    }

    public static bool ValuesEqual(Value a, Value b) => ValuesEqual(a, b, 0);

    private static bool ValuesEqual(Value a, Value b, int depth)
    {
        if (a.Kind != b.Kind)
        {
            if ((a.Kind == ValueKind.Int || a.Kind == ValueKind.Float) &&
                (b.Kind == ValueKind.Int || b.Kind == ValueKind.Float))
                return a.Kind == ValueKind.Int ? (double)a.AsLong == b.AsDouble : a.AsDouble == (double)b.AsLong;
            return false;
        }
        return a.Kind switch
        {
            ValueKind.Null => true,
            ValueKind.Bool => a.AsLong == b.AsLong,
            ValueKind.Int => a.AsLong == b.AsLong,
            ValueKind.Float => a.AsDouble == b.AsDouble,
            _ => ReferenceEquals(a.AsRef, b.AsRef) ||
                 (a.AsRef is IkdString sa && b.AsRef is IkdString sb && sa.Value == sb.Value) ||
                 (a.AsRef is IkdEnumValue ea && b.AsRef is IkdEnumValue eb &&
                  ea.EnumName == eb.EnumName && ea.CaseIndex == eb.CaseIndex &&
                  ea.Payload.Length == eb.Payload.Length &&
                  ea.Payload.Zip(eb.Payload).All(p => ValuesEqual(p.First, p.Second, depth + 1))) ||
                 (depth < 64 && a.AsRef is IkdInstance ia && b.AsRef is IkdInstance ib &&
                  ReferenceEquals(ia.Class, ib.Class) && ia.Class.IsStruct &&
                  FieldsEqual(ia.Fields, ib.Fields, depth + 1)),
        };
    }

    private static bool FieldsEqual(Value[] x, Value[] y, int depth)
    {
        if (x.Length != y.Length) return false;
        for (int i = 0; i < x.Length; i++)
            if (!ValuesEqual(x[i], y[i], depth)) return false;
        return true;
    }

    public static int CompareValues(Value a, Value b)
    {
        if (a.IsStr && b.IsStr)
            return string.CompareOrdinal(a.AsString.Value, b.AsString.Value);
        if ((a.Kind == ValueKind.Int || a.Kind == ValueKind.Float) &&
            (b.Kind == ValueKind.Int || b.Kind == ValueKind.Float))
        {
            double x = a.Kind == ValueKind.Int ? a.AsLong : a.AsDouble;
            double y = b.Kind == ValueKind.Int ? b.AsLong : b.AsDouble;
            return x.CompareTo(y);
        }
        if (a.Kind == ValueKind.Bool && b.Kind == ValueKind.Bool)
            return a.AsLong.CompareTo(b.AsLong);
        throw new IkdRuntimeException("TypeError",
            $"无法比较 {TypeNameOf(a)} 与 {TypeNameOf(b)}");
    }

    // ---------------------------------------------------------------
    //  签名表（编译期类型检查）
    // ---------------------------------------------------------------

    private static void RegisterSignatures()
    {
        SignatureMap["Str"] = new[]
        {
            new BuiltinSig("len", Array.Empty<string>(), "Int"),
            new BuiltinSig("upper", Array.Empty<string>(), "Str"),
            new BuiltinSig("lower", Array.Empty<string>(), "Str"),
            new BuiltinSig("trim", Array.Empty<string>(), "Str"),
            new BuiltinSig("isEmpty", Array.Empty<string>(), "Bool"),
            new BuiltinSig("contains", new[] { "Str" }, "Bool"),
            new BuiltinSig("startsWith", new[] { "Str" }, "Bool"),
            new BuiltinSig("endsWith", new[] { "Str" }, "Bool"),
            new BuiltinSig("indexOf", new[] { "Str" }, "Int"),
            new BuiltinSig("replace", new[] { "Str", "Str" }, "Str"),
            new BuiltinSig("split", new[] { "Str" }, "List"),
            new BuiltinSig("substr", new[] { "Int", "Int" }, "Str"),
            new BuiltinSig("charAt", new[] { "Int" }, "Str"),
            new BuiltinSig("chars", Array.Empty<string>(), "List"),
            new BuiltinSig("toInt", Array.Empty<string>(), "Int"),
            new BuiltinSig("toFloat", Array.Empty<string>(), "Float"),
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Int"] = new[]
        {
            new BuiltinSig("abs", Array.Empty<string>(), "Int"),
            new BuiltinSig("toFloat", Array.Empty<string>(), "Float"),
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Float"] = new[]
        {
            new BuiltinSig("floor", Array.Empty<string>(), "Int"),
            new BuiltinSig("ceil", Array.Empty<string>(), "Int"),
            new BuiltinSig("round", Array.Empty<string>(), "Int"),
            new BuiltinSig("abs", Array.Empty<string>(), "Float"),
            new BuiltinSig("toInt", Array.Empty<string>(), "Int"),
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Bool"] = new[]
        {
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Null"] = new[]
        {
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Any"] = new[]
        {
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };

        SignatureMap["Error"] = new[]
        {
            new BuiltinSig("toStr", Array.Empty<string>(), "Str"),
        };
    }
}
