using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NestingDepthAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor TOO_DEEP = new("YTS0020", "Keep control flow within three levels",
        "Move this fourth nested control flow statement into its own method", "Style", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private const int MAX_DEPTH = 3;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [TOO_DEEP];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(_Check, SyntaxKind.IfStatement, SyntaxKind.SwitchStatement, SyntaxKind.TryStatement,
            SyntaxKind.UsingStatement, SyntaxKind.LockStatement, SyntaxKind.CheckedStatement, SyntaxKind.UncheckedStatement,
            SyntaxKind.ForStatement, SyntaxKind.ForEachStatement, SyntaxKind.ForEachVariableStatement, SyntaxKind.WhileStatement,
            SyntaxKind.DoStatement);
    }

    private static void _Check(SyntaxNodeAnalysisContext context)
    {
        if (!_Counts(context.Node))
            return;

        var outer = context.Node.Ancestors()
            .TakeWhile(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax))
            .Count(n => n is StatementSyntax && _Counts(n));
        if (outer == MAX_DEPTH)
            context.ReportDiagnostic(Diagnostic.Create(TOO_DEEP, context.Node.GetFirstToken().GetLocation()));
    }

    private static bool _Counts(SyntaxNode node) => node switch
    {
        IfStatementSyntax choice => choice.Parent is not ElseClauseSyntax,
        UsingStatementSyntax => node.Parent is not UsingStatementSyntax,
        _ => node.Kind() is SyntaxKind.SwitchStatement or SyntaxKind.TryStatement or SyntaxKind.LockStatement or SyntaxKind.CheckedStatement
            or SyntaxKind.UncheckedStatement or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement or SyntaxKind.ForEachVariableStatement
            or SyntaxKind.WhileStatement or SyntaxKind.DoStatement
    };
}
