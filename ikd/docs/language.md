# ikd 语言规范（v0.2.0）

文件扩展名 `.ikd`。类 C 大括号风格；类型写在名字后面：`name: Type`。

## 注释与空白

```ikd
// 行注释
/* 块注释 */
```

语句末尾分号可选。

## 类型

| 类型 | 含义 |
|---|---|
| `Int` | 64 位整数 |
| `Float` | 双精度浮点 |
| `Str` | 字符串 |
| `Bool` | `true` / `false` |
| `Null` | `null` |
| `Any` | 任意值 |
| `Void` | 无返回值 |
| `List<T>` | 列表 |
| `Map<K, V>` | 映射 |
| `Box` | 限容容器，容量按字节计：`Box(len, wid, hei)` |
| `Ptr<T>` | 指针：指向列表元素 / 对象字段（见「指针」） |
| `Fn` | 函数值 |

字符串支持插值：`"你好 ${name}"`。`+` 可拼接字符串。

任何命名类型都可加后缀 `?` 表示"可空"（如 `TypeSym?`、`Int?`）：字段本就无运行时类型约束，`?` 目前是纯标注，编译期按 `Any` 处理，不做可空检查。

## 变量与函数

```ikd
create let x = 1          // 绑定后不可再赋给这个名字（字段语义见类）
create var y: Int = 2     // 可变
create const K = 3

create fn add(a: Int, b: Int): Int {
    return a + b
}

create fn greet(name) {          // 省略返回类型视为 Void
    println("hi " + name)
}
```

入口为 `create fn main(args)`。`args` 是 `List<Str>`。`main` 若返回 `Int`，作为进程退出码。

**`create` 是模块顶层定义的必需前缀**：顶层的 `let` / `var` / `const` / `fn` 必须写成 `create let` / `create var` / `create const` / `create fn`（有修饰符时 `create pub fn`，`create` 在最前）；漏写报 `E2012`。函数体内局部的 `let` / `var` / `const` / 局部 `fn`、类字段与方法**不加** `create`；`create` 写在非顶层报 `E2011`。

`create` 是上下文关键字：只有出现在语句开头、且后面紧跟定义关键字时才按前缀解析；`obj.create(...)`、名为 `create` 的变量/成员都不受影响。

`let` 绑定不可重新赋值，需要可变用 `var`；`let` / `const` 被重新赋值都报 `E3030`。`return` 出现在函数外报 `E3015`。声明了非 `Void` 返回类型的函数必须在所有路径上 `return` 或 `throw`，否则报 `E3026`。

## 闭包

```ikd
create let f = |x| x * 2
create let g = fn (a) { return a + 1 }
```

闭包按引用捕获外层变量。

## 类、继承、接口

单继承、多接口。`pub` 决定名字能否被其他模块导入（见「模块」）；类成员级的访问控制尚未实现，见文末「已知限制」。支持 `static`、`abstract`、`virtual`、`override`。

```ikd
interface Shape {
    fn area(): Float
}

abstract class Animal {
    let name: Str
    init(name) { this.name = name }
    abstract fn speak(): Str
    fn greet(): Str { return this.name + ": " + this.speak() }
}

class Dog : Animal, Shape {
    init(name) { super.init(name) }
    override fn speak(): Str { return "汪" }
    fn area(): Float { return 1.0 }
}
```

- 构造：`Dog("旺财")` 或 `new Dog("旺财")`
- 当前实例：`this`；基类：`super.init(...)`、`super.method()`
- 静态：`ClassName.member`

### virtual / override

方法默认是 **final**（不可覆盖）；要让子类覆盖，必须在基类方法上加 `virtual`。`abstract` 方法本身已隐含 virtual，不必再写。

```ikd
class Shape {
    virtual fn name(): Str { return "shape"; }   // 子类可以覆盖
    fn tag(): Str { return "[" + this.name() + "]"; }  // final，子类不能声明同名方法
}

class Circle : Shape {
    override fn name(): Str { return "circle"; }
}
```

规则：

- `override fn` 要求**基类（或接口）存在同名的 virtual / abstract 方法**，否则报 `E3038`。
- 基类方法不是 virtual 就用 `override` 覆盖，或子类声明同名方法把它遮蔽，都报 `E3039`。
- `override` 的形参数必须与基类一致，否则报 `E3009`。
- 接口方法天然可被实现，实现接口的类方法**不必**加 `override`；要写也可以（表示"我实现的是接口的要求"）。
- `static` 方法不是虚方法；`static` + `virtual` / `static` + `override`、`virtual` + `abstract`、`virtual` + `override` 写在构造器/顶层函数/局部变量上，都报 `E2011`。

运行时是**动态派发**：通过基类引用调用，拿到的是实例真实类型的方法。`super.method()` 跳过当前类、从基类开始找。

见 `examples/override.ikd`。

## struct（不可变记录）

`struct` 声明一个**不可变记录**：字段在构造时按声明顺序传入，之后只读；`==` / `!=` 按字段结构比较。它不像 `class` 那样有方法、构造器、继承和接口。

```ikd
struct Point {
    x: Int;
    y: Int;
}

create let p = Point(1, 2)
println(toStr(p.x))          // 1
println(toStr(p == Point(1, 2)))   // true
p.x = 3                      // 运行时 TypeError：字段只读
```

规则：

- 字段写作 `名字: 类型;`，不能给默认值，也不能声明 `fn` / `init`。
- 构造：`Point(1, 2)` 或 `new Point(1, 2)`，参数个数必须与字段数一致（`E3004`）。
- 字段只读：构造后任何赋值（含 `+=`）都抛 `TypeError`；`InitField` 只由合成构造器使用。
- 不能继承 struct，也不能从 struct 继承（`E3010`）；struct 自身不能有基类或接口。
- 判等是结构化的、可递归：两个同类型 struct 逐字段用 `==` 比较，嵌套 struct 也成立；超过 64 层后退化为引用比较，避免环导致栈溢出。
- `typeOf(p)` 是 `"Point"`，`p is Point` 为 `true`，`sizeof(p)` 按实例字段计。
- 不可变是**浅层**的：字段本身不能重新赋值，但字段引用的 `List` / `Map` 仍可被修改。
- struct 不可迭代（`for x in p` 抛 `TypeError`）。

见 `examples/struct.ikd`。

## 枚举与 match

`match` 是表达式，支持字面量、`is Type`、枚举解构、`when` 守卫、`_`。

分支体既可以是表达式，也可以是**值块** `{ ... }`（块的值是最后一条表达式语句；若最后一条不是表达式则为 `null`）：

```ikd
enum Op { Add(Int), Div(Int) }

create fn ev(op, a, b) {
    return match op {
        Op.Add(_) => a + b,
        Op.Div(_) => {
            if (b == 0) { throw "div by zero" }
            a / b
        },
    }
}
```

> **注意**：`=>` 后的 `{` 一律表示值块。要在分支里放映射字面量请加括号：`_ => ({"v": 1})`。

## 控制流

```ikd
if (x > 0) { ... } else { ... }
while (ok) { ... }
do { ... } while (ok)          // 先执行一次，再判断
for x in xs { ... }
loop { break }
switch (n) { case 1 { ... } default { ... } }
return expr
```

三元：`cond ? a : b`。

`return` / `throw` / `break` / `continue` 之后、同一块里还没执行的语句会产生 `E3027` 警告（仍然会编译，只是永远执行不到）。

### switch

`switch` 按值匹配，命中即执行整个 case 块并结束——**没有 C 式贯穿**，不需要在末尾写 `break`；`default` 可选。subject 只求值一次，`case` 的值可以是任意表达式，用 `==` 比较：

```ikd
switch (n) {
    case 0 { println("零") }
    case 1 { println("一") }
    default { println("其它") }
}
```

`switch` 里可以写 `break` 提前结束整个 switch；`continue` 仍然作用于外层循环。

### 标签

`while` / `do` / `for` / `loop` / `switch` 可以带标签，`break 标签` / `continue 标签` 直接跳到对应层：

```ikd
outer: for a in xs {
    for b in ys {
        if (skip(b)) { continue outer }
        if (a == b) { break outer }
    }
}
```

标签只能用于上述语句；找不到标签、或 `continue` 指向 `switch`，分别报 `E3016` / `E3017`。

### if 表达式

写在**表达式位置**（赋值、返回、实参、match 分支等）时，`if` 是表达式，且必须有 `else`：

```ikd
create let s = if (n > 0) "正" else "非正"

create fn classify(n) {
    return if (n > 0) "正" else if (n == 0) "零" else "负"
}

println(toStr(if (ok) 1 else 0))

create let v = if (c) { let t = 41; t + 1 } else { 0 }   // 分支可用值块
```

作为**语句开头**的 `if` 走语句形式，分支必须是块：`if (c) { ... } else { ... }`。

## 异常

```ikd
try { throw "boom" }
catch e { println(toStr(e)) }
finally { }
```

## 模块

```ikd
import "std.io"
import "./util.ikd" as util
```

用户模块路径相对当前文件；可省略 `.ikd`。只有 `pub` 的类 / 枚举 / 函数才能被其他模块访问；顶层 `let` / `var` / `const` 不导出，访问未导出的名字会抛运行时 `AttributeError`。默认别名是文件名（去掉后缀）。

## 泛型

运行期类型擦除；编译期检查类型实参个数（E3022），不做类型兼容性检查。

```ikd
class Box<T> {
    let value: T
    init(value) { this.value = value }
    fn get(): T { return this.value }
}

create fn id<T>(x: T): T { return x }
```

`List` 接受 0 或 1 个实参，`Map` 接受 0 或 2 个（键、值），内置 `Box` 不接受实参；用户泛型类 / 接口的实参个数必须与声明一致，否则报 `E3022`。

## 运算符

算术 `+ - * / %`，位运算 `& | ^ << >> ~`（操作数必须是 `Int`；位移位数 < 0 报 `ValueError`，≥ 64 时左移得 0、右移按符号补齐），比较 `== != < <= > >=`，逻辑 `&& || !` 以及 `and or not`，空合并 `??`，可选成员 `?.`，复合赋值 `+= -= *= /= %= &= |= ^= <<= >>=`。

位运算优先级与 C 一致（由低到高）：`|` → `^` → `&` → `==`/`!=` → 比较 → `<<`/`>>` → `+`/`-` → `*`/`/`/`%`。

## 集合字面量

```ikd
create let xs = [1, 2, 3]
create let m = {"a": 1, "b": 2}
xs[0]
m["a"]
```

也可以用构造函数创建：`List()`、`List(1, 2, 3)`、`Map()`、`Map("a", 1, "b", 2)`（键值成对，奇数个参数报运行时错误）。

常用方法：列表 `push pop insert remove get set contains`，映射 `get set has remove keys values`，字符串 `len contains`。

字符串与码点：

| 方法 | 说明 |
|---|---|
| `s.bytes()` | 按 UTF-8 编码，返回 `List<Int>`（每项 `0..255`） |
| `s.codePoints()` | 按 Unicode 码点拆开，返回 `List<Int>`；非 BMP 字符合成一个码点 |
| `s.chars()` | 按 UTF-16 码元拆开，返回 `List<Str>`（每个是 1 个字符） |
| `s.charAt(i)` | 第 `i` 个 UTF-16 码元，返回 `Str`；越界报 `IndexError` |

`bytes()` / `codePoints()` 与全局的 `ord` / `chr` 配合，可在不引入 `byte` 类型的前提下处理二进制与字符编码。

## Box（限容容器）

`Box(len, wid, hei)` 创建一个容量为 `len × wid × hei` **字节**的容器。元素本身不额外占容量，每次写入按 `sizeof` 的近似大小累计；放不下时抛 `OverflowError`，可用 `try / catch` 捕获。

```ikd
create let b: Box = Box(4, 2, 2);   // 容量 16 字节
b.push(1);                   // Int 占 8 字节
b.push(2);                   // 再 8 字节，正好满
println(toStr(b.used()));    // 16
println(toStr(b.free()));    // 0
try { b.push(3); } catch e { println(toStr(e)); }   // OverflowError: Box 空间不足…
```

| 成员 | 说明 |
|---|---|
| `len()` / `count()` / `isEmpty()` | 元素个数 / 是否为空 |
| `capacity()` / `used()` / `free()` | 容量、已用、剩余字节数 |
| `isFull()` | 剩余为 0 时 `true` |
| `canFit(v)` | 该值按 `sizeof` 还放得下吗（不实际放入） |
| `dims()` | 返回 `[长, 宽, 高]` |
| `put(v)` / `push(v)` / `pop()` | 尾部追加（两写法等价）/ 弹出最后一个元素 |
| `get(i)` / `set(i, v)` / `b[i]` / `b[i] = v` | 按下标读写，支持负下标；替换后若超容量抛 `OverflowError` 且原值不变 |
| `insert(i, v)` / `removeAt(i)` / `remove(v)` | 插入 / 按下标删除 / 按值删除（删除会返还空间） |
| `contains(v)` / `indexOf(v)` | 查找 |
| `clear()` | 清空，空间全部返还 |
| `toList()` | 复制为普通 `List` |
| `forEach(fn)` / `map(fn)` / `filter(fn)` / `fold(acc, fn)` / `find(fn)` | 高阶方法；`map` / `filter` 返回新 `List` |

### Box.Hash_ENCRYPTION()

对 Box 内**全部数据**做确定性序列化后哈希，返回小写十六进制字符串。默认 `SHA256`，可传算法名选择：`"MD5"` / `"SHA1"` / `"SHA256"` / `"SHA512"`（大小写、`-` / `_` 分隔均可，如 `"sha-256"`）。不支持的算法抛 `ValueError`。

```ikd
create let b = Box(9, 9, 9);
b.put("机密数据");
create let h1 = b.Hash_ENCRYPTION();          // SHA-256，64 个十六进制字符
create let h2 = b.Hash_ENCRYPTION("MD5");     // 32 个字符
create let h3 = b.Hash_ENCRYPTION("SHA512");  // 128 个字符
println(toStr(h1 == b.Hash_ENCRYPTION()));   // true：内容不变哈希不变
b.put("再放一个");
println(toStr(h1 != b.Hash_ENCRYPTION()));   // true：内容变了哈希就变
```

序列化规则保证**内容相同则哈希相同**，与放入顺序无关（`Map` 的键按字典序排列后再哈希）；支持嵌套的 `List` / `Map` / `Box` / 实例（按字段顺序）/ 枚举。它适合做**完整性校验**（放满后校验有没有被动过），不是加密。

- 可迭代：`for x in b { ... }`。
- `typeOf(b)` 是 `"Box"`，`b is Box` 为 `true`。
- `sizeof(b)` = `24 + 16 × 元素数`；`sizeof(Box)` 在编译期折叠为 `24`。
- **每个程序最多创建 20 个 `Box`**：第 21 个抛 `RuntimeError`（按创建次数计，释放/回收不会返还额度）；每次 `ikd run`、每个打包的 exe 都是独立的程序，额度各自重置。
- 同名的用户类（如 `class Box<T>`）会遮蔽内置的 `Box` 构造函数，按普通类实例化处理（不受 20 个限额影响）。

见 `examples/box.ikd`。

## 指针（Ptr）

指针指向一块**可寻址的存储**：列表元素或对象字段。它不是原始内存地址，而是带元素类型标签的句柄；
底层由运行时维护，因此容器重新分配或对象被回收后，旧指针不再有效（编译期不做逃逸分析）。

```ikd
create let xs = [10, 20, 30]
create let p = ptr.of("Int", xs, 1)      // 指向 xs[1]
println(toStr(ptr.get(p)))        // 20
ptr.set(p, 99)                    // 写回
println(toStr(xs.get(1)))         // 99

create let q = ptr.add(p, 1)             // 偏移 1 个元素
println(toStr(ptr.get(q)))        // 30
println(toStr(ptr.diff(q, p)))    // 1
println(toStr(ptr.get(ptr.sub(q, 1))))   // 99

class Vec2 { var x: Float; var y: Float }
create let v = Vec2()
create let px = ptr.field(v, "x")
ptr.set(px, 1.5)
println(toStr(v.x))               // 1.5
```

| 函数 | 说明 |
|---|---|
| `ptr.of(type, target, index)` | 指向 `target[index]`；`type` 写类型名（如 `"Int"`），写 `null` 时从元素当前值推断 |
| `ptr.field(obj, name)` | 指向对象字段，元素类型从字段值推断 |
| `ptr.get(p)` | 读；空指针抛 `NullReferenceError`，越界抛 `IndexError` |
| `ptr.set(p, v)` | 写；`struct` 字段只读，抛 `TypeError` |
| `ptr.add(p, n)` / `ptr.sub(p, n)` | 按元素偏移，返回新指针 |
| `ptr.diff(a, b)` | 同一存储上的元素差；不同存储抛 `TypeError` |
| `ptr.cast(type, p)` | 只改元素类型标签，不重新解释存储 |

规则：

- 空指针用 `null` 表示：`ptr.of("Int", null, 0)`；`toStr(p)` 输出 `Ptr<Int>`，空指针输出 `null`。
- `sizeof(p)` 为 `8`；`sizeof(Ptr<T>)` 在编译期折叠为 `8`。
- 元素类型标签只影响 `toStr` 与 `ptr.cast`，不参与类型检查（见文末「已知限制」）。
- 指针可以读写普通局部变量无法共享的存储：两个指针指向同一元素时互相可见。
- `List` 追加元素可能触发内部重新分配，此前取得的指针可能失效。

见 `examples/pointer.ikd`。

## 宏（macro）

宏在编译期把名字替换成它的体，不产生函数对象，也没有调用帧。只有两种形式：

```ikd
macro PI = 3.14                      // 常量宏
macro MAX(a, b) { if (a > b) { a } else { b } }   // 函数式宏
```

规则：

- 只能定义在**模块顶层**（放进函数或块里报 `E2011`），模块内可见；所有宏在编译最前面统一登记，因此顶层函数体可以引用文本位置更靠后的宏。
- 函数宏的实参**只求值一次**（先存进临时变量，宏体里按形参名读取），与函数调用一致；参数个数不符报 `E3004`。
- 宏体在调用处原地展开，其中的 `return` / `break` / `continue` 作用于**调用者**的函数与循环。
- 宏体内的同名局部变量会遮蔽同名形参。
- 宏名优先于全局名与类型名；重复定义、或与已有变量 / 类型重名报 `E3008`。
- 常量宏被当成函数调用、函数宏被当成值使用，报 `E3003`；宏在展开中引用 / 调用自身报 `E3037`。

```ikd
macro SQUARE(x) { x * x }
println(toStr(SQUARE(4)))               // 16

macro DONE(n) { if (n > 3) { break } }  // 宏体里的 break 作用于调用者的 for
for i in range(0, 10) {
    DONE(i)
    println(toStr(SQUARE(i)))
}
```

## 预置函数

全局可用（不必 import）：`print`、`println`、`readLine`、`toStr`、`toInt`、`toFloat`、`len`、`sizeof`、`typeOf`、`range`、`assert`、`List`、`Map`、`Box`、`ord`、`chr`、`readText`、`writeText`、`readBytes`、`readBytesAt`、`writeBytes`。

`readText(path)` 读整个文件、`writeText(path, text)` 写整个文件（自动建父目录、UTF-8 无 BOM），是 `std.io` 同名函数的全局别名，方便快脚本；编译期就会检查参数个数。`readBytes` / `writeBytes` 同理，是逐字节无损的二进制版本（见 `std.io`）。

`ord(s)` 返回字符串**首个字符**的 Unicode 码点（`Int`）；非 BMP 字符（如 `𝄞` 是 `U+1D11E`）会由代理对合成成一个码点。`chr(n)` 是逆运算，返回码点 `n` 对应的字符串；`n` 越界（不在 `0..1114111`）或落在代理区（`0xD800..0xDFFF`）报 `ValueError`。

```ikd
println(toStr(ord("A")))     // 65
println(toStr(ord("中")))    // 20013
println(chr(65) + chr(66))   // AB
```

`sizeof(值)` 返回近似内存占用（字节）：`Null` 0、`Bool` 1、`Int` / `Float` 8、`Str` 16 + 2 × 字符数、`List` 16 + 16 × 元素数、`Map` 16 + 48 × 条目数、`Box` 24 + 16 × 元素数、实例 16 + 16 × 字段数、闭包 48。写成 `sizeof(Int)`、`sizeof(Str)`、`sizeof(Box)` 这类内置类型名时在编译期折叠成该类型的基础大小。

## 标准库模块

`import "std.xxx"` 引入，别名默认是最后一段：`import "std.http"` → `http`（可用 `as` 改名）。

内置模块全部在 `std.` 前缀下，唯一例外是控件库 `stdio.Touf`（见下文），写法同样是 `import "stdio.Touf" as touf;`。

| 模块 | 成员 |
|---|---|
| `std.io` | `print` `println` `readLine` `readText` `writeText` `readBytes` `readBytesAt` `writeBytes` `appendBytes` `appendFile` `readLines` `appendText` `copy` `move` `delete` `exists` `isFile` `isDir` `fileSize` `makeDir` `listDir` `joinPath` `parentDir` `fileName` `baseName` `extension` `absolute` `cwd` |
| `std.math` | `abs` `absf` `min` `max` `minf` `maxf` `sqrt` `pow` `floor` `ceil` `round` `sin` `cos` `tan` `log` `exp` `pi` `e` `random` |
| `std.str` | `len` `upper` `lower` `trim` `split` `contains` `join` |
| `std.re` | `test` `first` `find` `replace` `split` `escape` `isValid` |
| `std.list` | `new` `of` |
| `std.map` | `new` |
| `std.errors` | `runtimeError` `valueError` `typeError` |
| `std.http` | `request` `get` `post` `put` `patch` `delete` `head` `options` `getJson` `postJson` `header` `query` `encodeForm` `decodeForm` `jsonEncode` `jsonDecode` |
| `std.colourfulX` | `messageBox` `create` `pump` `close` `autoClose` `setTitle` `alive` `sleepMs` `beginPaint` `setColor` `fillRect` `drawText` `drawLine` `endPaint` `invalidate` `getSize` `setSize` `move` `getPosition` `onClose` `onKey` `onChar` `onMouse` `onResize` `onPaint` `requestClose` `rgb` `hex` `components` `red` `green` `blue` |
| `stdio.Touf` | `window` `pump` `alive` `close` `setTitle` `autoClose` `sleep` `msgBox` `font` `measure` `label` `button` `input` `password` `area` `check` `radio` `group` `list` `combo` `progress` `slider` `text` `setText` `value` `setValue` `checked` `setChecked` `enabled` `setEnabled` `visible` `setVisible` `place` `focus` `items` `item` `addItem` `clearItems` `selectItem` `selItem` `onClick` `onChange` `onClose` `every` `stopTimer` `click` `openFile` `saveFile` |

### std.io

```ikd
import "std.io";
```

文件读写：

| 函数 | 说明 |
|---|---|
| `readText(path)` | 读整个文件为 `Str`（UTF-8） |
| `readLines(path)` | 按行读，返回 `List<Str>` |
| `writeText(path, text)` | 覆盖写；父目录不存在时自动创建 |
| `appendText(path, text)` | 追加写；文件不存在则创建 |
| `readBytes(path)` | 读整个文件为 `List<Int>`，每项 `0..255`，**逐字节无损** |
| `readBytesAt(path, offset, count)` | 从 `offset` 起读最多 `count` 字节（不足则截断）；大文件分块读用 |
| `writeBytes(path, bytes)` | 把 `List<Int>`（每项 `0..255`）覆盖写成字节；父目录自动创建 |
| `appendBytes(path, bytes)` | 把字节追加到文件末尾 |
| `appendFile(dst, src)` | 把 `src` 文件的字节**流式**追加到 `dst` 末尾，返回追加字节数；大文件不占内存 |
| `copy(src, dst)` | 复制，返回字节数 `Int`；父目录自动创建 |
| `move(src, dst)` | 移动/改名（目标已存在则覆盖） |
| `delete(path)` | 删文件或空目录；成功 `true`，不存在 `false`；**非空目录报 `IOError`** |
| `fileSize(path)` | 字节数 `Int` |

`readBytes` / `writeBytes` 用于处理**二进制数据**（如自举时读写字节码镜像）：值统一用 `List<Int>` 表示，每项必须是 `Int` 且在 `0..255`，否则抛 `TypeError` / `ValueError`。大文件（如复制宿主 exe）改用 `readBytesAt` 分块读、`appendFile` 流式追加，避免把整个文件读成 `List<Int>`。

```ikd
// 把 u32 按小端写进文件
create fn u32le(n) {
    let b = [];
    b.push(n % 256);
    b.push((n / 256) % 256);
    b.push((n / 65536) % 256);
    b.push((n / 16777216) % 256);
    return b;
}
io.writeBytes("out/n.bin", u32le(0x01020304));
println(toStr(io.readBytes("out/n.bin")));  // [4, 3, 2, 1]
```

查询：

| 函数 | 说明 |
|---|---|
| `exists(path)` | 文件或目录是否存在 |
| `isFile(path)` / `isDir(path)` | 类型判断 |
| `makeDir(path)` | 建目录（含中间层）；新建 `true`，已存在 `false` |
| `listDir(path)` | 目录项名 `List<Str>`，**按序号字典序排序** |

路径（跨平台，Windows 下用 `\`）：

| 函数 | 说明 |
|---|---|
| `joinPath(a, b, …)` | 拼接任意段 |
| `parentDir(path)` | 父目录 |
| `fileName(path)` | 最后一段 |
| `baseName(path)` | 去掉扩展名 |
| `extension(path)` | 扩展名（含 `.`，无则 `""`） |
| `absolute(path)` | 转成绝对路径 |
| `cwd()` | 当前工作目录 |

所有路径参数必须是 `Str` 且非空，否则抛 `TypeError` / `ValueError`。**I/O 失败不返回特殊值，而是抛 `IOError`**，用 `try / catch` 捕获（`toStr(e)` 形如 `IOError: 找不到文件 …`）。

```ikd
import "std.io";

io.writeText("out/report.txt", "hello\n");
println(io.readText("out/report.txt"));

try {
    io.delete("out/report.txt");
    println(toStr(io.exists("out/report.txt")));
} catch e {
    println(toStr(e));
}
```

写入一律 **UTF-8 且不带 BOM**。`readText` / `writeText` / `readBytes` / `writeBytes` 也是全局预置函数。

见 `examples/files.ikd`。

### std.re

正则库，基于 .NET `System.Text.RegularExpressions`，零第三方依赖。`import "std.re"` 后别名 `re`。

| 函数 | 说明 |
|---|---|
| `test(pattern, text, flags?)` | 是否匹配，返回 `Bool` |
| `first(pattern, text, flags?)` | 第一个匹配的结果 `Map`；无匹配返回 `null` |
| `find(pattern, text, flags?)` | 所有非重叠匹配的结果 `Map` 列表 |
| `replace(pattern, text, replacement, flags?)` | 替换，支持 `$1` / `${name}` / `$$` |
| `split(pattern, text, flags?)` | 按正则切分，返回 `List<Str>` |
| `escape(text)` | 转义为字面量模式 |
| `isValid(pattern, flags?)` | 模式是否合法，不抛异常 |

`flags` 是可选字符串，可组合：`i` 忽略大小写、`m` 多行（`^` `$` 匹配行首行尾）、`s` 单行（`.` 也匹配换行）、`x` 忽略模式中的空白。出现未知字符抛 `ValueError`。

`first` / `find` 的每项结果是一个 `Map`：

| 键 | 说明 |
|---|---|
| `text` | 完整匹配的子串 |
| `index` / `length` | 起始位置与长度 |
| `groups` | 编号捕获组列表；未参与匹配的组是 `null` |
| `named` | 命名捕获组 `Map`，只含成功匹配的项 |

```ikd
import "std.re"

create fn main(args) {
    println(toStr(re.test("\\d+", "a123")));              // true
    let m = re.first("(?<year>\\d{4})-(\\d{2})", "2026-11");
    println(m.get("named").get("year"));                  // 2026
    println(toStr(m.get("groups").get(0)));               // 11
    println(re.replace("(\\w+)@(\\w+)", "a@b", "$2@$1")); // b@a
    println(toStr(re.split("\\s*,\\s*", "a, b ,c")));     // [a, b, c]
    println(toStr(len(re.find("\\d+", "a1b22"))));        // 2
    return 0;
}
```

三个注意点：

- 函数叫 `first` 而不是 `match`——`match` 是 ikd 的关键字，不能做成员名，写 `re.match(...)` 会直接报语法错。
- `${name}` 在 ikd 字符串里是插值语法。要给 `replace` 传命名组反向引用，得写成 `\${name}`，例如 `"\${d}@\${h}"`。
- 非法模式抛 `ValueError`，参数类型不符抛 `TypeError`，单次匹配超过 1 秒抛 `RuntimeError`（防止灾难性回溯）。

### std.http

纯托管实现（`System.Net.Http`），**不依赖任何第三方库**。

#### 请求

```ikd
http.request(method, url)
http.request(method, url, body)
http.request(method, url, body, headers)
http.request(method, url, body, headers, timeoutSeconds)
```

| 参数 | 类型 | 说明 |
|---|---|---|
| `method` | `Str` | `GET` / `POST` / `HEAD` …，大小写不敏感 |
| `url` | `Str` | 必须以 `http://` 或 `https://` 开头 |
| `body` | `Str` 或 `null` | 请求体，省略或 `null` 表示无 |
| `headers` | `Map` | 自定义请求头；`Content-Type` 覆盖默认值 |
| `timeoutSeconds` | `Int` | 1~600，缺省 30 |

还有便捷方法。**`get` / `head` 没有请求体，第二个参数就是 headers**：

```ikd
http.get(url, headers?, timeoutSeconds?)
http.head(url, headers?, timeoutSeconds?)

http.post(url, body?, headers?, timeoutSeconds?)
http.put(url, body?, headers?, timeoutSeconds?)
http.patch(url, body?, headers?, timeoutSeconds?)
http.delete(url, body?, headers?, timeoutSeconds?)
http.options(url, body?, headers?, timeoutSeconds?)
```

#### JSON

```ikd
http.getJson(url, headers?, timeoutSeconds?)      // 自动加 Accept: application/json
http.postJson(url, data, headers?, timeoutSeconds?) // data 自动序列化，加 Content-Type
```

两者在响应里多一个 `json` 字段：请求成功且响应体是合法 JSON 时是解析后的值，否则是 `null`。

```ikd
create let r = http.getJson("https://api.example.com/items/1");
if (r.get("ok")) { println(toStr(r.get("json").get("id"))); }

create let p = http.postJson("https://api.example.com/items", {"name": "ikd", "n": 3});
```

底层编解码也可以单独用（**不联网**）：

```ikd
http.jsonEncode(value) → Str
http.jsonDecode(text)  → value    // 非法输入抛 ValueError
```

支持的类型：`null`、`Bool`、`Int`、`Float`、`Str`、`List`、`Map`；Map 的键按字符串序列化。`Float` 用最短往返表示，`NaN` / `Infinity` 编码成 `null`。字符串里的 `"` `\` 和控制字符按 JSON 规则转义，解码支持 `\uXXXX`（含代理对）。嵌套超过 64 层报错。

#### 查询串与表单

```ikd
http.query(url, params)      → Str   // 追加查询串；url 已有 ? 就接 &
http.encodeForm(params)      → Str   // k=v&k=v，键值都 URL 编码
http.decodeForm(text)        → Map   // 上者的逆运算
```

```ikd
create let url = http.query("https://api.example.com/search", {"q": "中文 test", "n": 3});
// https://api.example.com/search?q=%E4%B8%AD%E6%96%87%20test&n=3
create let r = http.get(url);
```

#### 响应

`request` 及所有便捷方法、`getJson` / `postJson` 都返回 `Map`：

| 键 | 类型 | 说明 |
|---|---|---|
| `status` | `Int` | HTTP 状态码；没拿到响应时为 `0` |
| `ok` | `Bool` | `200 <= status < 300` |
| `body` | `Str` | 响应体，失败时 `""`（上限 32 MB） |
| `headers` | `Map` | 响应头，**键一律小写** |
| `json` | 任意 | 仅 `getJson` / `postJson`：解析后的 JSON，非法则为 `null` |
| `finalUrl` | `Str` | 跟随重定向后的最终 URL |
| `redirected` | `Bool` | 是否发生过重定向 |
| `elapsedMs` | `Int` | 本次请求耗时（毫秒） |
| `error` | `Str` | **catch 到的错误信息**，成功时 `""` |
| `errorType` | `Str` | 错误类别，成功时 `""` |
| `method` `url` | `Str` | 回显请求 |

响应头键虽是小写，读起来仍建议用大小写不敏感的辅助函数：

```ikd
http.header(resp, "Content-Type") → Str    // 没有返回 ""
```

#### 错误分类

连接不上、DNS 失败、超时、协议错误**都不抛异常**，而是写进 `error` / `errorType`、`status` 置 `0`；只有参数个数或类型不对才抛运行时错误。

| `errorType` | 含义 |
|---|---|
| `ValueError` | URL 协议不对、方法名非法、参数类型不对 |
| `TimeoutError` | 超过 `timeoutSeconds` |
| `NetworkError` | 连接被拒绝 / 不可达 / DNS 失败等 socket 层问题 |
| `HttpRequestException` | 其他协议层错误 |

自动处理：`gzip` / `deflate` / `br` 解压、跟随重定向（最多 10 跳）、连接复用。

```ikd
import "std.http";

create let r = http.request("GET", "https://www.example.com/", null, null, 10);
if (!r.get("ok")) {
    println(r.get("errorType") + ": " + r.get("error"));
} else {
    println(toStr(r.get("status")) + "，" + toStr(len(r.get("body"))) + " 字节");
}
```

见 `examples/http.ikd`。

### std.colourfulX

图形库（窗口 / 双缓冲绘制 / 几何 / 事件回调 / 颜色工具）。零第三方依赖，直接走 Win32；仅 Windows 可用，无桌面会话（如纯服务环境）下 `create` 抛 `WindowError`。

| 函数 | 说明 |
|---|---|
| `messageBox(title, text, icon?)` | **模态弹窗**，阻塞直到用户点确定；`icon`: `"info"`（默认）/ `"warning"` / `"error"` / `"question"`；返回按钮 `Int` |
| `create(title, width, height)` | 创建并显示顶层窗口（可调大小边框），返回句柄 `Int`；宽高须在 `1..32767` |
| `pump()` | 处理一轮窗口消息（不阻塞）；**还有存活窗口返回 `true`，全部关闭返回 `false`** |
| `close(handle)` | 关闭窗口；活着 `true`，已关闭 `false` |
| `autoClose(handle, ms)` | `ms` 毫秒后自动关闭（`1..3600000`），提示框 / 冒烟测试用 |
| `setTitle(handle, title)` | 改窗口标题 |
| `alive()` | 是否还有存活窗口 |
| `sleepMs(ms)` | 休眠（`0..60000`），帧循环里配合 `pump` 控制节奏 |
| `beginPaint(handle)` | 取绘制上下文（`Int`），选中 stock 笔刷 / 画笔 / GUI 字体，背景透明 |
| `setColor(p, color)` | 设置当前颜色，**`0xRRGGBB`**（Int），同时作用于填充 / 画笔 / 文字 |
| `fillRect(p, x, y, w, h)` | 实心矩形（用当前填充色）；宽或高 ≤0 跳过不报错 |
| `drawText(p, x, y, text)` | 画文字（左上角坐标，透明背景） |
| `drawLine(p, x1, y1, x2, y2)` | 画线（用当前画笔色） |
| `endPaint(p)` | 把缓冲一次性贴到屏幕（**幂等**，不释放上下文）；之后仍可继续画 |
| `invalidate(handle)` | 触发一次窗口重绘 |
| `getSize(handle)` | 客户区尺寸，`Map{width, height}` |
| `setSize(handle, w, h)` | 改客户区尺寸（按边框折算窗口大小），触发 `onResize` |
| `move(handle, x, y)` | 移动窗口（屏幕坐标） |
| `getPosition(handle)` | 窗口位置，`Map{x, y}` |
| `onClose(handle, fn)` | 注册关闭回调 `fn(ev)`；回调返回 `false` 可**拦截关闭**（"确认退出"） |
| `onKey(handle, fn)` | 键盘按下 `fn(vk)`（虚拟键码：27=Esc、13=Enter、32=空格、37..40=方向键） |
| `onChar(handle, fn)` | 字符输入 `fn(code)`（WM_CHAR） |
| `onMouse(handle, fn)` | 鼠标 `fn(ev)`；`ev` 是 Map：`x` `y` `button`（0 无/1 左/2 右/3 中）`action`（`"move"`/`"down"`/`"up"`） |
| `onResize(handle, fn)` | 尺寸变化 `fn(w, h)`（新客户区尺寸；`setSize` 同步触发） |
| `onPaint(handle, fn)` | 系统重绘 `fn(ev)`（移动/遮挡/`invalidate` 后触发；回调里重画并 `endPaint`） |
| `requestClose(handle)` | 程序化请求关闭（等价点 X），走 `WM_CLOSE`、可被 `onClose` 拦截 |
| `rgb(r, g, b)` | 三分量（各 `0..255`）→ `0xRRGGBB` 颜色 `Int` |
| `hex("#FF8800")` | 十六进制串（`#` 可省、支持 3 位简写 `#F80`）→ 颜色 `Int`；非法抛 `ValueError` |
| `components(color)` | 颜色 → `[r, g, b]` |
| `red(c)` / `green(c)` / `blue(c)` | 取单个分量（`0..255`） |

约定与错误：

- 窗口必须在**创建它的线程**上 `pump`；ikd 程序单线程，直接写 `while (cx.pump()) { ... }` 主循环即可。注意：只要还有任何存活窗口 `pump()` 就返回 `true`，所以**每个用完的窗口都要 `close`**。
- 句柄是 `Int`；非 `Int` 句柄抛 `TypeError`，句柄为 0 / 已关闭 / 越界抛 `ValueError`。
- 桌面层面失败（注册类 / 创建窗口失败）抛 `WindowError`。
- **绘制是双缓冲**：`beginPaint` 返回的上下文就是窗口句柄（幂等），所有绘制画进每窗口的**离屏缓冲**（初始白色，随 resize 自动重建），`endPaint` 一次性贴屏。resize 后旧上下文依然有效。这消除了立即模式的闪烁。
- 事件回调在 `pump()` 期间触发；回调里抛出的异常会被吞掉（不会崩程序，但中断本次分发）；**回调里不要再调 `pump`**。
- 颜色统一 `0xRRGGBB`（如 `0xE74C3C` 红、`0x2ECC71` 绿），越界（`<0` 或 `>0xFFFFFF`）抛 `ValueError`。
- 常用调色板常量：`cx.RED` `cx.ORANGE` `cx.YELLOW` `cx.GREEN` `cx.TEAL` `cx.BLUE` `cx.PURPLE` `cx.PINK` `cx.WHITE` `cx.BLACK` `cx.GRAY` `cx.DARK`。

```ikd
import "std.colourfulX" as cx;

// 阻塞弹窗（点确定才继续）
cx.messageBox("colourfulX", "你好，图形世界！", "info");

// 窗口主循环 + 绘制 + 事件
create let w = cx.create("演示", 640, 420);
cx.onKey(w, |vk| { if (vk == 27) { cx.requestClose(w); } return 0; });
cx.onClose(w, |ev| true);
cx.autoClose(w, 1000);               // 1 秒后自动关闭（可省）
create var frame = 0;
while (cx.pump()) {
    let p = cx.beginPaint(w);
    cx.setColor(p, cx.BLUE);
    cx.fillRect(p, 20 + frame % 200, 40, 100, 60);
    cx.setColor(p, cx.hex("#2C3E50"));
    cx.drawText(p, 20, 130, "colourfulX " + toStr(frame));
    cx.endPaint(p);
    frame += 1;
    cx.sleepMs(16);                  // ~60 FPS 的节奏
}
```

见 `examples/colourfulx.ikd`（窗口 600ms 自动关闭，流水线可无人值守运行）。

### stdio.Touf

控件库（保留模式，原生 Win32 控件）。与 `std.colourfulX` 的分工：colourfulX 给的是**画布**（自己画笔刷），Touf 给的是**控件**（按钮 / 输入框 / 列表 / 下拉框 / 进度条 / 滑块，由系统绘制，自带焦点、键盘、输入法、无障碍）。两者可以在同一个程序里并用，但**不要在同一窗口混用**——Touf 的控件是子窗口，colourfulX 的 `beginPaint` 会画到父窗口客户区上、盖住控件。

零第三方依赖；仅 Windows；无桌面会话（如纯服务环境）下 `window` 抛 `WindowError`。

#### 窗口

| 函数 | 说明 |
|---|---|
| `window(title, width, height)` | 创建并显示窗口，返回句柄 `Int`；宽高 `1..32767`（含边框） |
| `pump()` | 处理一轮消息，不阻塞；**还有窗口活着返回 `true`** |
| `alive()` | 是否还有存活窗口 |
| `close(win)` | 关闭窗口；已关闭 / 陌生句柄返回 `false`，不抛错 |
| `setTitle(win, title)` | 改标题 |
| `autoClose(win, ms)` | `ms` 毫秒后自动关闭（`1..3600000`），冒烟测试 / 演示用 |
| `sleep(ms)` | 休眠 `0..60000` |
| `msgBox(title, text, icon?)` | 模态提示框；`icon`：`"info"`（默认）/ `"warning"` / `"error"` / `"question"` |
| `font(win, pt)` | 全窗口字号（磅，`6..72`），已创建的控件一起换字体 |
| `measure(text, pt)` | 文本度量 → `Map{width, height}`，排版算宽度用 |
| `onClose(win, fn)` | 关闭回调 `fn(ev)`，返回 `false` 可拦截（仅用户点 X 时触发） |

#### 控件

除 `list` / `progress` 外，签名都是 `(win, text, x, y, w, h)`，返回控件句柄 `Int`。坐标是**客户区像素**，原点左上。

| 函数 | 说明 |
|---|---|
| `label(win, text, x, y, w, h)` | 静态文字 |
| `button(win, text, x, y, w, h)` | 按钮 |
| `input(win, text, x, y, w, h)` | 单行输入框 |
| `password(win, text, x, y, w, h)` | 密码框（显示为圆点） |
| `area(win, text, x, y, w, h)` | 多行文本框（回车换行、竖向滚动条） |
| `check(win, text, x, y, w, h)` | 复选框 |
| `radio(win, text, x, y, w, h)` | 单选框；**同一窗口内连续创建的单选框互斥** |
| `group(win, text, x, y, w, h)` | 分组框（先创建它，再创建里面的控件，视觉上就框住） |
| `list(win, x, y, w, h)` | 列表框（空，用 `addItem` 填） |
| `combo(win, items, x, y, w, h)` | 只读下拉框；`items` 是 `List<Str>`，`h` 含展开区高度 |
| `progress(win, x, y, w, h)` | 进度条（`0..100`） |
| `slider(win, min, max, x, y, w, h)` | 横向滑块，范围 `0..32767` 且 `max > min` |

#### 读写

| 函数 | 说明 |
|---|---|
| `text(ctrl)` / `setText(ctrl, s)` | 读 / 写标题或内容（对 `edit` 是文本） |
| `value(ctrl)` / `setValue(ctrl, n)` | `progress` 位置、`slider` 位置、`combo` / `list` 选中序号（无选中为 `-1`） |
| `checked(ctrl)` / `setChecked(ctrl, b)` | 复选框 / 单选框状态 |
| `enabled(ctrl)` / `setEnabled(ctrl, b)` | 是否可用（禁用后变灰、不响应输入） |
| `visible(ctrl)` / `setVisible(ctrl, b)` | 显示 / 隐藏 |
| `place(ctrl, x, y, w, h)` | 移动并改尺寸（窗口 resize 后手动重排） |
| `focus(ctrl)` | 设置键盘焦点 |
| `items(ctrl)` | `combo` / `list` 的全部项 → `List<Str>` |
| `item(ctrl, i)` | 第 `i` 项文本；越界抛 `ValueError` |
| `addItem(ctrl, s)` | 追加一项 |
| `clearItems(ctrl)` | 清空 |
| `selectItem(ctrl, i)` / `selItem(ctrl)` | 设置 / 读选中序号 |

类型不匹配（例如对 `label` 调 `value`）抛 `TypeError`；句柄无效或窗口已关抛 `ValueError`。

#### 事件

| 函数 | 说明 |
|---|---|
| `onClick(ctrl, fn)` | 按钮点击 / 复选框、单选框状态改变；回调 `fn(ctrl)` |
| `onChange(ctrl, fn)` | 输入框内容变化、`combo` / `list` 换选中项、`slider` 拖动；回调 `fn(ctrl)` |
| `onClose(win, fn)` | 见上 |
| `every(win, ms, fn)` | 周期定时器，回调 `fn(id)`，返回定时器 id `Int`（从 2 起，1 留给 `autoClose`） |
| `stopTimer(win, id)` | 停掉定时器；已停 / 窗口已关都静默成功 |
| `click(ctrl)` | 程序化点击一次（测试与自动化用），会同步触发 `onClick` |

回调在 `pump()` 或 `click()` 期间**同步**执行；回调里抛的异常会被吞掉（不会崩进程，但中断本次分发）。回调里可以安全地 `setText` / 关窗。

#### 文件对话框

| 函数 | 说明 |
|---|---|
| `openFile(title?, filter?)` | 打开文件对话框，返回路径；取消返回 `""` |
| `saveFile(title?, filter?)` | 保存文件对话框，同上 |

`filter` 写法是用 `|` 分隔的「描述|通配」对，例如 `"文本|*.txt|所有文件|*.*"`。

```ikd
import "stdio.Touf" as touf;

create fn main(args) {
    var w = 0;
    try { w = touf.window("记事", 520, 360); }
    catch e { println("无桌面环境"); return 0; }

    touf.font(w, 10);
    let name = touf.input(w, "未命名", 16, 16, 300, 26);
    let body = touf.area(w, "", 16, 52, 488, 200);
    let save = touf.button(w, "保存", 16, 264, 96, 30);
    let open = touf.button(w, "打开", 124, 264, 96, 30);
    let bar = touf.progress(w, 232, 268, 272, 16);

    touf.onClick(save, fn(id) {
        let path = touf.saveFile("保存", "文本|*.txt|所有文件|*.*");
        if (path != "") {
            writeText(path, touf.text(body));
            touf.setValue(bar, 100);
            touf.setTitle(w, touf.text(name) + " — 已保存");
        }
        return 0;
    });
    touf.onClick(open, fn(id) {
        let path = touf.openFile("打开", "文本|*.txt|所有文件|*.*");
        if (path != "") { touf.setText(body, readText(path)); }
        return 0;
    });

    while (touf.pump()) { touf.sleep(16); }
    return 0;
}
```

见 `examples/touf.ikd`（1200ms 自动关闭，流水线可无人值守运行）。

约定与注意：

- **没有自动布局**：坐标自己算。需要随窗口改尺寸时监听不了 `resize`（Touf 未暴露），简单做法是固定尺寸窗口，或在 `pump` 循环里用 `place` 手动重排。
- 外观由 `ikd.exe` 的清单决定：已声明 comctl32 v6 与系统级 DPI 感知，所以控件是现代主题、字体按 DPI 放大；**坐标仍是物理像素**，高分屏下布局要自行按比例放大。
- `combo` 是只读下拉框（`CBS_DROPDOWNLIST`）；要能打字请用 `input` + `list` 自己拼。
- 还没有的东西：菜单栏、状态栏、表格、树、选项卡、工具提示、拖放、右键菜单。需要时按同一套路在 `Touf.cs` 里加一个 `CreateWindowExW` 包装即可。

## 程序结构建议

一个可执行程序至少包含 `main`。用 `ikd build` 把字节码封进 `ikd.exe` 副本的尾部，得到可双击运行的用户程序。

源文件必须是 UTF-8（可带 BOM）；编码无效报 `E4003`。

## 已知限制（v0.2.0）

- **类型标注不做检查**：`let x: Int = "abc"`、把 `Int` 传给 `fn f(s: Str)` 都不会报错；E3002（类型不匹配）、E3005（参数类型不对）尚未产出。类型标注目前只用于文档，以及 `is` / `as` 的运行时判断。
- **类成员没有访问控制**：`pub` 只影响模块导出；"默认成员私有"和 E3020（访问权限不允许）还没实现，`let` 字段也能在任意位置赋值。
- **`match` 穷尽性**：非穷尽只在运行时抛错，编译期不产出 E3029 警告（不可达的 match 分支会报 E3034 警告）。
- **泛型**：只做运行时类型擦除；类型实参个数已检查（E3022），泛型参数之间的兼容性（E3028）不检查。
- 其余"预留但尚未产出"的错误码见 [错误码](errors.md) 末尾。
