using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BlockSpacingAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor BLOCK_ROOM = new("YTS0019", "Leave a blank line after the block",
        "Leave a blank line between the closing brace and the next statement", "Style", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [BLOCK_ROOM];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(_Check, SyntaxKind.Block, SyntaxKind.SwitchStatement);
    }

    private static void _Check(SyntaxNodeAnalysisContext context)
    {
        var close = context.Node switch
        {
            BlockSyntax block => block.CloseBraceToken,
            SwitchStatementSyntax choice => choice.CloseBraceToken,
            _ => default
        };
        var next = close.GetNextToken();
        if (close.IsMissing || next.Kind() is SyntaxKind.None or SyntaxKind.ElseKeyword or SyntaxKind.CatchKeyword or SyntaxKind.FinallyKeyword
                or SyntaxKind.CloseParenToken or SyntaxKind.CommaToken or SyntaxKind.SemicolonToken or SyntaxKind.CloseBraceToken)
            return;

        if (next.Parent is DoStatementSyntax loop && loop.WhileKeyword == next)
            return;

        if (next.Parent?.FirstAncestorOrSelf<StatementSyntax>() is not { } statement || statement.SpanStart != next.SpanStart
            || statement.Parent is not (BlockSyntax or SwitchSectionSyntax))
            return;

        if (!LineSpacing.HasBlankLine(close, next, context.CancellationToken))
            context.ReportDiagnostic(Diagnostic.Create(BLOCK_ROOM, close.GetLocation()));
    }
}
