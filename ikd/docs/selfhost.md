# 自举（self-hosting）

目标：用 ikd 重写编译器前端与字节码生成，让 ikd 编译器编译它自己的源码。

## 分层

| 层 | 语言 | 内容 |
| --- | --- | --- |
| 宿主 | C# | VM、对象模型、StdLib、镜像编解码、CLI |
| 自举编译器 | ikd | 词法、语法、语义检查、字节码生成、IKDB 序列化 |

自举编译器源码在 [`selfhost/`](../selfhost)：

- `lexer.ikd` — 词法器（与 C# `Lexer` 对齐：关键字、数字、字符串与 `${...}` 插值、嵌套注释、错误恢复）
- `parser.ikd` — 递归下降解析器 + AST 节点（诊断按 `(错误码, 起点, 长度)` 去重）
- `emitter.ikd` — 声明收集、语义检查、字节码发射、IKDB 序列化、多模块解析
- `main.ikd` — 入口：`tokens` / `parse` / `compile` 三个命令

## 命令

```powershell
# 输出 token 流（kind 逗号分隔 + errors=N）
ikd run selfhost/main.ikd tokens examples/hello.ikd

# 输出解析诊断（code,line,col,len 每行一条 + errors=N）
ikd run selfhost/main.ikd parse examples/hello.ikd

# 编译为 IKDB（支持多模块 import）
ikd run selfhost/main.ikd compile examples/app.ikd out.ikdb
ikd run out.ikdb
```

## 差分测试

| 测试 | 口径 |
| --- | --- |
| `SelfHostLexerTests` | 16 个示例 + 10 组样例片段的 token 流与错误计数，和 C# 词法器完全一致 |
| `SelfHostParserTests` | 示例与错误片段解析后的诊断序列（错误码/行/列/长度）完全一致 |
| `SelfHostEmitterTests` | 每个示例与自举源模块的 IKDB 镜像与 C# 编译器**逐字节一致**；运行时输出一致 |
| `SelfCompilesFixedPoint` | Stage 3 固化为回归测试：ikd 编译器编译 `selfhost/main.ikd` 与 C# 编译器逐字节一致（stage1==stage2）。仅 Release 执行（Debug VM 上自编译 20+ 分钟）；stage2==stage3 完整不动点由 verify.ps1 验证 |

完整验收（含自举不动点与 exe 打包，约十几分钟）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File selfhost\verify.ps1
```

## 阶段

1. **Stage 0**：ikd 词法器 —— 完成，token 流差分通过。
2. **Stage 1**：ikd 解析器 —— 完成，诊断差分通过。
3. **Stage 2**：ikd 字节码生成器 —— 完成，全部示例镜像逐字节一致。
4. **Stage 3**：自举不动点 —— 完成：
   - stage1 = C# 编译器编译 `selfhost/main.ikd`
   - stage2 = ikd 编译器（运行在 C# VM 上）编译同一份源码
   - stage3 = stage2 再编译同一份源码
   - 三者镜像逐字节相同（207,250 字节）
5. **Stage 4**：自举打包 exe —— 完成：
   `main.ikd exe hello.ikd hello.exe dist/ikd.exe` 产出独立可执行文件
   （stored deflate + `IKDX` 尾块），运行输出与宿主一致。
6. **Stage 5**：自产发布级编译器 —— 完成：
   `stage2.ikdb exe selfhost/main.ikd dist/ikd-self.exe dist/ikd.exe`
   用 ikd 编译器自己把 ikd 编译器打包成 `dist\ikd-self.exe`（带 `compile`
   / `parse` / `tokens` / `exe` 子命令）。验收项：其编译 box.ikd 与 C#
   编译器镜像逐字节一致；其编译 `selfhost/main.ikd` 与 stage1 逐字节
   一致（不动点经打包 exe 成立）；其打包 hello.exe 可独立运行。
   注意：`build.ps1` 会重建 `dist`，`ikd-self.exe` 由 `verify.ps1` 重新生成。

## 性能

自举编译器跑在 C# 虚拟机上，编译自身（约 8 千行 ikd）需要数分钟。这是解释执行的
固有开销；后续可以：

- 用 stage2/stage3 的 fixpoint 只验证一次，不做日常构建；
- 给 VM 增加热点缓存，或把词法器改成分块流式处理。
