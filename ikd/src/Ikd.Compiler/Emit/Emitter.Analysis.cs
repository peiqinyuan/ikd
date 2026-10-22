using Ikd.Compiler.Syntax;

namespace Ikd.Compiler.Emit;

// ===================================================================
//  轻量控制流分析（仅用于编译期诊断，不做类型推断）
// ===================================================================

public sealed partial class Emitter
{
    /// <summary>块中是否存在一条必然离开当前函数的语句（走到它就不再往下执行）。</summary>
    private static bool BlockAlwaysExits(BlockStmt block)
    {
        if (block.Statements.Count == 0) return false;
        foreach (var stmt in block.Statements)
            if (StmtAlwaysExits(stmt))
                return true;
        return false;
    }

    /// <summary>语句是否在所有路径上离开当前函数（return / throw）。</summary>
    private static bool StmtAlwaysExits(Statement stmt) => stmt switch
    {
        ReturnStmt => true,
        ThrowStmt => true,
        BlockStmt b => BlockAlwaysExits(b),
        // if 语句的 else 分支在 AST 里既可能是块，也可能是 else-if
        IfStmt i => i.Else is { } els
                    && BlockAlwaysExits(i.Then)
                    && StmtAlwaysExits(els),
        // try：正常路径由 body 决定；有 catch 时异常路径也必须离开
        TryStmt t => BlockAlwaysExits(t.Body) && CatchAlwaysExits(t),
        _ => false,
    };

    private static bool CatchAlwaysExits(TryStmt t)
    {
        var caught = t.CatchBody;
        return caught is null || BlockAlwaysExits(caught);
    }

    /// <summary>该函数体是否保证返回（用于 E3026：声明了返回类型却没有返回值）。</summary>
    private static bool AlwaysReturns(BlockStmt body) => BlockAlwaysExits(body);

    /// <summary>返回类型是否为 Void（省略返回类型也算 Void，由调用方判空）。</summary>
    private static bool IsVoidReturn(TypeSyntax? type)
        => type is NamedTypeSyntax { Name: "Void" };

    private static string ReturnTypeText(TypeSyntax? type)
        => type is NamedTypeSyntax nt ? nt.Name : "?";
}
