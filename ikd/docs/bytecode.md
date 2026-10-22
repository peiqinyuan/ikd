# 字节码与打包格式

ikd 的编译产物是**程序镜像**（`ProgramImage`）：每个源文件编译成一个**模块镜像**（`ModuleImage`），多个模块按导入顺序拼成程序，虚拟机直接解释其中的栈式字节码。

| 项目 | 值 |
|---|---|
| 程序镜像魔数 | `IKDB` |
| `ikd build` 尾部魔数 | `IKDX` |
| 镜像版本 | `2` |
| 字节序 | 小端 |

## 基本编码

| 类型 | 编码 |
|---|---|
| `u8` / `bool` | 1 字节；bool 用 `0` / `1` |
| `u16` / `u32` / `i32` | 小端 |
| `i64` | 8 字节小端 |
| `Str` | `u32` 字节长度 + UTF-8 字节 |
| `Strs` / `Ints` | `u32` 个数 + 逐项 |
| `Bytes` | `u32` 长度 + 原始字节 |
| 常量 `Value` | 1 字节 `ValueKind` + 载荷 |

`ValueKind`：

| 值 | 种类 | 载荷 |
|---|---|---|
| 0 | `Null` | 无 |
| 1 | `Bool` | 8 字节，`0` / `1` |
| 2 | `Int` | 8 字节有符号 |
| 3 | `Float` | 8 字节 IEEE-754 位模式 |
| 4 | `Ref` | 只允许字符串，按 `Str` 编码 |

常量池只接受标量与字符串；其它引用值在序列化时直接报错（"镜像常量只支持标量与字符串"）。

## 程序镜像（IKDB）

```
magic        4 字节  "IKDB"
version      i32     当前为 1
entryPath    Str     入口源文件路径（用户写法）
entryName    Str     入口模块名（绝对路径，运行时按名查找）

interfaces   u32 个数 + 每项：
               id            i32
               name          Str
               methodNames   Strs

nativeNames  Strs    原生函数名表；运行时按名字从 StdLib 解析

modules      u32 个数 + 每项（见下）
```

### 模块镜像

```
name          Str    模块名（绝对路径，或 "std.xxx"）
path          Str    源文件路径
imports       Strs   导入表：用户模块名（绝对路径）或 "std.xxx"

constants     u32 个数 + Value...
functions     u32 个数 + 函数...
classes       u32 个数 + 类...
enums         u32 个数 + 枚举...
typeDescs     u32 个数 + TypeDesc...

globalCount   i32
globalNames   Strs   全局槽名字（下标即全局槽号）
exportNames   Strs   对外可见的全局名（只有 pub 的类/枚举/函数）
cellGlobals   Ints   预留：需要预建 Cell 的全局槽下标，目前恒为空
initFunction  i32    模块初始化函数的 Functions 下标；-1 表示没有
```

### 函数

```
name          Str
arity         i32     形参个数（以 Cell 形式传入）
code          Bytes   字节码
constants     u32 个数 + Value...
localCount    i32     局部槽上限（含临时槽）
maxStack      i32     栈深上限（生成时按表达式深度 + 余量计算）
lineIps       Ints    升序指令偏移
lineNums      Ints    与 lineIps 一一对应的源码行号
upvalues      u32 个数 + 每项：
                isLocal   bool
                isGlobal  bool
                index     i32
modulePath    Str     所属模块路径（栈回溯用）
isMethod      bool    是否作为方法调用（隐含 this）
paramNames    u32 个数 + Str...   形参名（报错/反射用）
```

### 类

```
name              Str
baseIndex         i32     模块内基类下标，-1 表示无
interfaceIds      Ints    实现/继承的接口 id
fieldNames        Strs    实例字段名（含继承来的，按扁平化后的顺序）
fieldCount        i32     实例字段总数
isAbstract        bool
isStruct          bool    不可变记录：字段只读、结构化判等
methods           u32 个数 + (name Str, funcIndex i32)
staticMethods     u32 个数 + (name Str, funcIndex i32)
staticFieldNames  Strs    静态字段名
typeParams        Strs    类型形参名（擦除前的声明信息）
```

### 枚举

```
name          Str
caseNames     Strs
caseArities   Ints     每个分支的载荷个数
typeParams    Strs
```

### 类型描述（TypeDesc）

用于 `is` / `as` 与参数类型信息的运行时表示：

```
kind          u8       TypeDescKind
classIndex    i32      模块内类下标（kind=Class 时有效）
interfaceId   i32      程序级接口 id（kind=Interface 时有效）
enumIndex     i32      模块内枚举下标（kind=Enum 时有效）
args          u32 个数 + 递归的 TypeDesc...
```

`TypeDescKind` 依次为：`Int Float Str Bool Null Void Any Error Class Interface Enum List Map Fn TypeParam Box`（值为 `0..15`，新增只能往后加）。

## exe 尾部（IKDX）

`ikd build` 复制当前 `ikd.exe` 作为宿主，在文件末尾追加：

```
[宿主 exe 原始字节]
[deflate 压缩后的镜像]        packed
[u32 packedLen]
[u32 rawLen]
["IKDX"]                     4 字节
```

启动时 `TryReadFromExe`：

1. 文件至少 12 字节，末尾 4 字节必须是 `IKDX`；
2. 从倒数第 12 字节读出 `packedLen`、`rawLen`；
3. 校验 `packedLen > 0`、`rawLen > 0`、`rawLen <= 1 GiB`、`packedLen + 12 <= 文件长度`；
4. 定位到 `packed` 起点，`Deflate` 解压，要求解压长度恰好等于 `rawLen`；
5. 按上文格式反序列化，得到 `ProgramImage`。

命中时直接进入虚拟机运行内嵌程序（`help` / `version` 等元命令除外），不再读取源码。因此产物 exe 可拷到任意目录，不依赖源码和 .NET SDK。

> 自举提示：载荷是标准 deflate 流，但**不需要实现压缩算法**。deflate 的 stored block（`BFINAL=1`、`BTYPE=00`、`LEN`、`~LEN`、原始字节）解压后就是原样数据，用位运算和 `appendBytes` 即可在 ikd 里拼出合法载荷。

## 操作码

操作码是 `Op : byte`，编号按声明顺序从 `0` 开始（**不承诺跨版本稳定**，只用于同一镜像内）。`u16` / `u32` 操作数是紧跟在操作码后的立即数，跳转一律是**绝对指令偏移**。

### 常量与栈

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `Nop` | — | 空操作 |
| `Const` | u32 常量下标 | push 常量 |
| `Null` / `True` / `False` | — | push 字面量 |
| `Pop` | — | 弹出栈顶 |
| `PopN` | u8 n | 连续弹出 n 个 |
| `Dup` | — | 复制栈顶 |

### 局部变量与闭包捕获

`*Cell` 变体用于被闭包捕获的变量：槽里存的是堆上的 `Cell`，通过它读写。

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `LoadLocal` / `LoadLocalCell` | u16 槽号 | push 局部值（Cell 版解包） |
| `DefLocal` / `DefLocalCell` | u16 槽号 | 弹出值并定义局部（Cell 版包成 `Cell`） |
| `StoreLocal` / `StoreLocalCell` | u16 槽号 | 弹出值写入并**保留**（赋值表达式的值） |
| `LoadUpvalue` | u16 序号 | push 闭包捕获值 |
| `StoreUpvalue` | u16 序号 | 写入并保留 |

### 模块全局

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `LoadGlobal` / `LoadGlobalCell` | u32 槽号 | 读全局 |
| `DefGlobal` / `DefGlobalCell` | u32 槽号 | 定义全局（Cell 版包成 `Cell`） |
| `StoreGlobal` / `StoreGlobalCell` | u32 槽号 | 写入并保留 |

### 成员、调用与返回

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `GetProp` | u32 名字下标 | `recv → value`；空安全链由 `IsType Null` + 跳转配合 |
| `SetProp` | u32 名字下标 | `recv value → value` |
| `CallProp` | u32 名字下标, u8 实参数 | 在接收者上按名调用 |
| `GetSuper` | u32 名字下标 | 从基类取方法 |
| `CallSuper` | u32 名字下标, u8 实参数 | 跳过当前类调用基类方法 |
| `Call` | u8 实参数 | 调用可调用值 |
| `Return` | — | 弹出返回值并返回 |

### 对象、枚举与类型

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `NewInstance` | u32 类下标 | 新建实例并调用 `init` |
| `LoadClass` | u32 类下标 | push 类值 |
| `LoadEnumType` | u32 枚举下标 | push 枚举类型值 |
| `GetEnumConst` | u32 枚举下标, u32 分支下标 | push 无载荷枚举值 |
| `NewEnumCase` | u32 枚举下标, u32 分支下标, u8 载荷数 | 构造带载荷枚举值 |
| `IsEnumCase` | u32 枚举下标, u32 分支下标 | 判断枚举分支 |
| `GetEnumPayload` | u32 载荷下标 | 取当前枚举值的载荷 |
| `IsType` | u32 TypeDesc 下标 | `value → bool`，`is` 与空安全用 |
| `Cast` | u32 TypeDesc 下标 | `value → value`，`as` 用 |
| `InitField` | u32 名字下标 | `recv value → value`；struct 合成构造器专用，绕过字段只读 |

### 控制流与异常

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `Jump` | u32 目标 ip | 无条件跳转 |
| `JumpIfFalse` / `JumpIfTrue` | u32 目标 ip | 弹出条件并跳转 |
| `TryPush` | u32 handler ip | 压入 try 条目 |
| `TryPop` | — | 弹出最近一条 try 条目 |
| `Throw` | — | 弹出错误值并抛出 |
| `MatchFail` | — | 弹出 subject，抛"match 没有匹配任何分支" |

`throw` 时虚拟机回退到 `TryPush` 记录的栈深，跳到 handler，并压入错误值；`finally` 在跳出 try 范围时内联执行。

### 运算与容器

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `Add` `Sub` `Mul` `Div` `Mod` `Neg` | — | 算术 |
| `BAnd` `BOr` `BXor` `BNot` | — | 位运算（操作数必须是 `Int`） |
| `Shl` `Shr` | — | 位移；位数 < 0 抛 `ValueError`，≥ 64 时左移得 0、右移按符号补齐 |
| `Not` | — | 逻辑非 |
| `Eq` `Ne` `Lt` `Le` `Gt` `Ge` | — | 比较 |
| `Concat` | u8 段数 | 字符串拼接（插值） |
| `IndexGet` | — | `target index → value` |
| `IndexSet` | — | `target index value → value` |
| `NewList` | u32 元素数 | 构造列表 |
| `NewMap` | u32 键值对数 | 构造映射 |

### 迭代、模块与其它

| 操作码 | 操作数 | 效果 |
|---|---|---|
| `IterNew` | — | `iterable → iterator` |
| `IterNext` | u32 失败跳转 ip | peek 迭代器：有值则 push，否则弹出并跳转 |
| `Import` | u32 import 下标 | push 模块命名空间 |
| `LoadNative` | u32 native 下标 | push 原生函数 |
| `LoadThis` | — | push `this` |
| `Closure` | u32 函数下标, u8 upvalue 数, 每项 (u8 flags, u16 index) | 创建闭包 |

`Closure` 的 `flags`：

- `bit0` = 取当前帧的局部槽（`index` 是槽号）；
- `bit1` = 取模块全局槽；
- 都为 0 = 取父闭包的 upvalue 数组。

## 行号表

`lineIps[i]` 是第 i 个断点的指令偏移，`lineNums[i]` 是对应源码行号，两者等长且 `lineIps` 升序。`IkdFunction.GetLine(ip)` 二分查找，用于运行时错误栈：

```
运行时错误: 下标 3 超出范围 (长度 2)
  at f (D:\irsin\ikd\examples\demo.ikd:7)
```

## `ikd disasm` 示例

```
;; module D:\irsin\ikd\examples\hello.ikd (D:\irsin\ikd\examples\hello.ikd)
;; globals=1 functions=2 classes=0 enums=0

== <init>/0 (locals=0, stack=9, module=D:\irsin\ikd\examples\hello.ikd) ==
0000  Closure fn#1 []
0006  DefGlobalCell 0
0011  Null
0012  Return

== main/1 (locals=2, stack=10, module=D:\irsin\ikd\examples\hello.ikd) ==
0000  LoadLocal 0
0003  DefLocalCell 0
0006  LoadNative 0  ;
0011  Const 0  ; "Hello, ikd!"
0016  Call 1
0018  Pop
0019  Const 1  ; 0
0024  DefLocal 1
0027  LoadLocal 1
0030  Return
0031  Null
0032  Return
```

`<init>` 是模块初始化函数：先把 `main` 闭包写进全局槽 0，再返回 `null`。`main` 结尾还有一条兜底 `Null; Return`，函数体没有显式结束时为隐式 `null`。

## 当前限制

- `.ikdb` 文件就是 `ImageCodec.Serialize` 的字节流：`ikd build x.ikd -o x.ikdb` 生成，`ikd run x.ikdb` 直接运行，`ikd build x.ikdb -o x.exe` 打包成可执行文件，`ikd disasm x.ikdb` 反汇编。
- 反序列化会读版本号，但**不做版本兼容检查**；格式变更（当前版本 `2`）时只能靠重新编译。
- 操作码编号与字段顺序属于实现细节，跨版本不保证兼容。
- `cellGlobals` 与 `typeParams` 目前主要是预留/声明信息，通用逻辑不依赖它们。
