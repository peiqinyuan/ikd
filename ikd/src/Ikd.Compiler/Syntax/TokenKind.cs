namespace Ikd.Compiler.Syntax;

public enum TokenKind
{
    EndOfFile,
    Invalid,

    // 字面量与名称
    Identifier,
    IntLiteral,
    FloatLiteral,
    StringLiteral,   // Value = InterpolatedString

    // 关键字
    Class,
    Struct,
    Interface,
    Enum,
    Fn,
    Let,
    Var,
    Const,
    If,
    Else,
    While,
    Do,
    For,
    In,
    Loop,
    Break,
    Continue,
    Return,
    Match,
    When,
    Switch,
    Case,
    Default,
    Throw,
    Try,
    Catch,
    Finally,
    This,
    Super,
    New,
    Import,
    As,
    Pub,
    Static,
    Override,
    Abstract,
    Virtual,
    True,
    False,
    Null,
    And,
    Or,
    Not,
    Is,
    Macro,
    Create,
    // 标点
    LParen,          // (
    RParen,          // )
    LBrace,          // {
    RBrace,          // }
    LBracket,        // [
    RBracket,        // ]
    Comma,           // ,
    Dot,             // .
    Colon,           // :
    Semicolon,       // ;
    Question,        // ?
    QuestionDot,     // ?.
    QuestionQuestion,// ??
    FatArrow,        // =>
    Plus,            // +
    Minus,           // -
    Star,            // *
    Slash,           // /
    Percent,         // %
    Pipe,            // |
    PipePipe,        // ||
    AmpAmp,          // &&
    Assign,          // =
    EqEq,            // ==
    Bang,            // !
    BangEq,          // !=
    Lt,              // <
    LtEq,            // <=
    Gt,              // >
    GtEq,            // >=
    PlusEq,          // +=
    MinusEq,         // -=
    StarEq,          // *=
    SlashEq,         // /=
    PercentEq,       // %=

    // 位运算
    Amp,             // &
    Caret,           // ^
    Tilde,           // ~
    Shl,             // <<
    Shr,             // >>
    AmpEq,           // &=
    PipeEq,          // |=
    CaretEq,         // ^=
    ShlEq,           // <<=
    ShrEq,           // >>=
}

public static class TokenKindExtensions
{
    public static bool IsKeyword(this TokenKind kind)
        => kind >= TokenKind.Class && kind <= TokenKind.Create;

    /// <summary>用于诊断消息的人类可读文本。</summary>
    public static string Display(this TokenKind kind) => kind switch
    {
        TokenKind.EndOfFile => "文件结束",
        TokenKind.Identifier => "标识符",
        TokenKind.IntLiteral => "整数",
        TokenKind.FloatLiteral => "小数",
        TokenKind.StringLiteral => "字符串",
        TokenKind.Class => "'class'",
        TokenKind.Struct => "'struct'",
        TokenKind.Interface => "'interface'",
        TokenKind.Enum => "'enum'",
        TokenKind.Fn => "'fn'",
        TokenKind.Let => "'let'",
        TokenKind.Var => "'var'",
        TokenKind.Const => "'const'",
        TokenKind.If => "'if'",
        TokenKind.Else => "'else'",
        TokenKind.While => "'while'",
        TokenKind.Do => "'do'",
        TokenKind.For => "'for'",
        TokenKind.In => "'in'",
        TokenKind.Loop => "'loop'",
        TokenKind.Break => "'break'",
        TokenKind.Continue => "'continue'",
        TokenKind.Return => "'return'",
        TokenKind.Match => "'match'",
        TokenKind.When => "'when'",
        TokenKind.Switch => "'switch'",
        TokenKind.Case => "'case'",
        TokenKind.Default => "'default'",
        TokenKind.Throw => "'throw'",
        TokenKind.Try => "'try'",
        TokenKind.Catch => "'catch'",
        TokenKind.Finally => "'finally'",
        TokenKind.This => "'this'",
        TokenKind.Super => "'super'",
        TokenKind.New => "'new'",
        TokenKind.Import => "'import'",
        TokenKind.As => "'as'",
        TokenKind.Pub => "'pub'",
        TokenKind.Static => "'static'",
        TokenKind.Override => "'override'",
        TokenKind.Abstract => "'abstract'",
        TokenKind.Virtual => "'virtual'",
        TokenKind.True => "'true'",
        TokenKind.False => "'false'",
        TokenKind.Null => "'null'",
        TokenKind.And => "'and'",
        TokenKind.Or => "'or'",
        TokenKind.Not => "'not'",
        TokenKind.Is => "'is'",
        TokenKind.Macro => "'macro'",
        TokenKind.Create => "'create'",
        TokenKind.LParen => "'('",
        TokenKind.RParen => "')'",
        TokenKind.LBrace => "'{'",
        TokenKind.RBrace => "'}'",
        TokenKind.LBracket => "'['",
        TokenKind.RBracket => "']'",
        TokenKind.Comma => "','",
        TokenKind.Dot => "'.'",
        TokenKind.Colon => "':'",
        TokenKind.Semicolon => "';'",
        TokenKind.Question => "'?'",
        TokenKind.QuestionDot => "'?.'",
        TokenKind.QuestionQuestion => "'??'",
        TokenKind.FatArrow => "'=>'",
        TokenKind.Plus => "'+'",
        TokenKind.Minus => "'-'",
        TokenKind.Star => "'*'",
        TokenKind.Slash => "'/'",
        TokenKind.Percent => "'%'",
        TokenKind.Pipe => "'|'",
        TokenKind.PipePipe => "'||'",
        TokenKind.AmpAmp => "'&&'",
        TokenKind.Assign => "'='",
        TokenKind.EqEq => "'=='",
        TokenKind.Bang => "'!'",
        TokenKind.BangEq => "'!='",
        TokenKind.Lt => "'<'",
        TokenKind.LtEq => "'<='",
        TokenKind.Gt => "'>'",
        TokenKind.GtEq => "'>='",
        TokenKind.PlusEq => "'+='",
        TokenKind.MinusEq => "'-='",
        TokenKind.StarEq => "'*='",
        TokenKind.SlashEq => "'/='",
        TokenKind.PercentEq => "'%='",
        TokenKind.Amp => "'&'",
        TokenKind.Caret => "'^'",
        TokenKind.Tilde => "'~'",
        TokenKind.Shl => "'<<'",
        TokenKind.Shr => "'>>'",
        TokenKind.AmpEq => "'&='",
        TokenKind.PipeEq => "'|='",
        TokenKind.CaretEq => "'^='",
        TokenKind.ShlEq => "'<<='",
        TokenKind.ShrEq => "'>>='",
        _ => $"'{kind}'",
    };
}
