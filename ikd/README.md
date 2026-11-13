# ikd

一门用 C# 实现的面向对象编程语言：自研字节码 + 内置虚拟机，编译器命令为 **ikd**。源文件扩展名 `.ikd`，可把程序打包成独立 `.exe`。

## 要求

- Windows x64
- 从源码构建需要 [.NET SDK 10](https://dotnet.microsoft.com/)
- 发布后的 `dist\ikd.exe` 为自包含单文件，**不需要**安装 .NET 即可运行

## 快速上手

```text
ikd run examples\hello.ikd
ikd build examples\hello.ikd -o hello.exe
ikd repl
ikd new myapp
```

Hello：

```ikd
create fn main(args) {
    println("Hello, ikd!");
    return 0;
}
```

面向对象：

```ikd
interface Speak {
    fn speak(): Str;
}

class Animal : Speak {
    let name: Str;
    init(name) { this.name = name; }
    fn speak(): Str { return "..."; }
}

class Dog : Animal {
    init(name) { super.init(name); }
    override fn speak(): Str { return "汪"; }
}

create fn main(args) {
    let a: Speak = Dog("旺财");
    println(a.speak());
    return 0;
}
```

## 命令

| 命令 | 作用 |
|---|---|
| `ikd run <file.ikd\|file.ikdb> [-- args...]` | 编译并运行，或直接运行镜像 |
| `ikd build <file.ikd> [-o out.exe]` | 生成独立可执行文件 |
| `ikd build <file.ikd> -o out.ikdb` | 只生成程序镜像（可再 `run` / 打包成 exe） |
| `ikd build <file.ikdb> -o out.exe` | 把已有镜像打包成可执行文件 |
| `ikd check <file.ikd>` | 只检查，不运行 |
| `ikd disasm <file.ikd\|file.ikdb>` | 反汇编字节码 |
| `ikd new <dir>` | 生成示例项目 |
| `ikd repl` | 交互式求值 |
| `ikd version` | 版本号 |
| `ikd help` | 帮助 |

诊断格式：`路径(行,列): 错误[E0xxx]: 说明`，并附源码行与 `^` 指示。

## 从源码构建

在 `ikd` 目录执行：

```powershell
.\build.ps1
```

会还原、测试、发布 `dist\ikd.exe`，并跑一遍 `examples`。

手动发布：

```powershell
dotnet publish src\Ikd.Cli\Ikd.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

## 文档

- [语言规范](docs/language.md)
- [错误码](docs/errors.md)
- [字节码](docs/bytecode.md)
- [自举](docs/selfhost.md)

## 项目结构

```text
ikd/
  src/Ikd.Compiler   词法 / 语法 / 代码生成（C# 宿主实现）
  src/Ikd.Runtime    虚拟机 / 对象模型 / 标准库
  src/Ikd.Cli        命令行，发布为 ikd.exe
  tests/Ikd.Tests    自写测试框架
  examples/          示例程序
  selfhost/          ikd 版编译器（自举：lexer / parser / emitter / main）
  docs/              语言规范、错误码、字节码、自举
```

自举编译器可以编译它自己：先由 C# 编译器生成 stage1，再由 stage1 生成 stage2，
两者镜像逐字节相同（见 [docs/selfhost.md](docs/selfhost.md)，验收入口
`selfhost/verify.ps1`）。

无第三方 NuGet 依赖。
