using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Yts.Analyzers;

internal static class LiteralContext
{
    public static bool AllowsLiteral(SyntaxNode node) =>
        node.FirstAncestorOrSelf<AttributeSyntax>() is not null ||
        node.Ancestors().OfType<EqualsValueClauseSyntax>().Any(clause => clause.Parent switch
        {
            EnumMemberDeclarationSyntax => true,
            VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field } =>
                IsConstantField(field),
            VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax local } =>
                local.Modifiers.Any(SyntaxKind.ConstKeyword),
            _ => false
        });

    public static bool IsNumericIdiom(SyntaxNode node, SemanticModel model)
    {
        if (node is not LiteralExpressionSyntax { Token.Value: int value } literal || value is not (0 or 1))
            return false;

        return literal.Parent switch
        {
            ArgumentSyntax { Parent: BracketedArgumentListSyntax } => value == 0,
            ArgumentSyntax argument => _IsRangeStart(argument, model),
            PrefixUnaryExpressionSyntax prefix => value == 1 && prefix.IsKind(SyntaxKind.IndexExpression),
            BinaryExpressionSyntax binary when value == 1 => binary.Right == literal &&
                binary.Kind() is SyntaxKind.AddExpression or SyntaxKind.SubtractExpression,
            BinaryExpressionSyntax binary => binary.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
                or SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression
                or SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression,
            RelationalPatternSyntax or ConstantPatternSyntax or EqualsValueClauseSyntax { Parent: ParameterSyntax } => value == 0,
            _ => false
        };
    }

    private static bool _IsRangeStart(ArgumentSyntax argument, SemanticModel model)
    {
        if (argument.Parent?.Parent is not InvocationExpressionSyntax invocation ||
            invocation.ArgumentList.Arguments.First() != argument || argument.NameColon != null)
            return false;

        return model.GetSymbolInfo(invocation).Symbol is IMethodSymbol { Name: "Range" } method
            && method.ContainingType.ToDisplayString() == "System.Linq.Enumerable";
    }

    public static bool IsConstantField(FieldDeclarationSyntax field) =>
        field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
        field.Modifiers.Any(SyntaxKind.StaticKeyword) && field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
}
