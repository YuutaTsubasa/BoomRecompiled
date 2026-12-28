using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CognitiveComplexityAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor TOO_COMPLEX = new("YTS0022", "Keep methods within cognitive complexity 15",
        "Split this member: its cognitive complexity is {0}, at most {1} is allowed", "Style", DiagnosticSeverity.Error,
        isEnabledByDefault: true);
    private const int MAX_COMPLEXITY = 15;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [TOO_COMPLEX];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(_Check, SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
            SyntaxKind.DestructorDeclaration, SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration,
            SyntaxKind.GetAccessorDeclaration, SyntaxKind.SetAccessorDeclaration, SyntaxKind.InitAccessorDeclaration,
            SyntaxKind.AddAccessorDeclaration, SyntaxKind.RemoveAccessorDeclaration, SyntaxKind.ArrowExpressionClause);
    }

    private static void _Check(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is ArrowExpressionClauseSyntax { Parent: not (PropertyDeclarationSyntax or IndexerDeclarationSyntax) })
            return;

        var walker = new CognitiveWalker(context.SemanticModel, context.ContainingSymbol as IMethodSymbol, context.CancellationToken);
        walker.Visit(context.Node);
        if (walker.Score > MAX_COMPLEXITY)
            context.ReportDiagnostic(Diagnostic.Create(TOO_COMPLEX, _Where(context.Node), walker.Score, MAX_COMPLEXITY));
    }

    private static Location _Where(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.GetLocation(),
        ConstructorDeclarationSyntax constructor => constructor.Identifier.GetLocation(),
        AccessorDeclarationSyntax accessor => accessor.Keyword.GetLocation(),
        _ => node.GetFirstToken().GetLocation()
    };
}
