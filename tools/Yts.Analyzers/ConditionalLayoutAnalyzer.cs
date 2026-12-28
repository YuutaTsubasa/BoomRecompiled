using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ConditionalLayoutAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor LAYOUT = new("YTS0017", "Indent nested conditional branches",
        "Align '?' and ':' at the start of separate lines and indent the nested pair one level deeper",
        "Style", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [LAYOUT];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(_Check, SyntaxKind.ConditionalExpression);
    }

    private static void _Check(SyntaxNodeAnalysisContext context)
    {
        var conditional = (ConditionalExpressionSyntax)context.Node;
        var left = _Nested(conditional.WhenTrue);
        var right = _Nested(conditional.WhenFalse);
        if (left == null && right == null)
            return;

        var source = conditional.SyntaxTree.GetText(context.CancellationToken);
        string Indent(SyntaxToken token) => source.ToString(TextSpan.FromBounds(
            source.Lines.GetLineFromPosition(token.SpanStart).Start, token.SpanStart));
        var outer = Indent(conditional.QuestionToken);
        if (!string.IsNullOrWhiteSpace(outer) || Indent(conditional.ColonToken) != outer)
        {
            context.ReportDiagnostic(Diagnostic.Create(LAYOUT, conditional.QuestionToken.GetLocation()));
            return;
        }

        CheckBranch(left);
        CheckBranch(right);

        void CheckBranch(ConditionalExpressionSyntax? branch)
        {
            if (branch == null)
                return;

            var inner = Indent(branch.QuestionToken);
            if ((inner != outer + "    " && inner != outer + "\t") || Indent(branch.ColonToken) != inner)
                context.ReportDiagnostic(Diagnostic.Create(LAYOUT, branch.QuestionToken.GetLocation()));
        }
    }

    private static ConditionalExpressionSyntax? _Nested(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax parenthesized => _Nested(parenthesized.Expression),
        ConditionalExpressionSyntax conditional => conditional,
        _ => null
    };
}
