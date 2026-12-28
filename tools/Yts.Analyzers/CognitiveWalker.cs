using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Yts.Analyzers;

internal sealed class CognitiveWalker(SemanticModel model, IMethodSymbol? self, CancellationToken token) : CSharpSyntaxWalker
{
    private const int STEP = 1;
    private int _nesting;

    public int Score { get; private set; }

    public override void VisitIfStatement(IfStatementSyntax node)
    {
        Score += node.Parent is ElseClauseSyntax ? STEP : STEP + _nesting;
        Visit(node.Condition);
        _Nested(node.Statement);
        Visit(node.Else);
    }

    public override void VisitElseClause(ElseClauseSyntax node)
    {
        if (node.Statement is IfStatementSyntax)
        {
            Visit(node.Statement);
            return;
        }

        Score += STEP;
        _Nested(node.Statement);
    }

    public override void VisitConditionalExpression(ConditionalExpressionSyntax node)
    {
        _Structure();
        Visit(node.Condition);
        _Nested(node.WhenTrue);
        _Nested(node.WhenFalse);
    }

    public override void VisitSwitchStatement(SwitchStatementSyntax node)
    {
        _Structure();
        Visit(node.Expression);
        _nesting++;
        node.Sections.ToList().ForEach(Visit);
        _nesting--;
    }

    public override void VisitSwitchExpression(SwitchExpressionSyntax node)
    {
        _Structure();
        Visit(node.GoverningExpression);
        _nesting++;
        node.Arms.ToList().ForEach(Visit);
        _nesting--;
    }

    public override void VisitForStatement(ForStatementSyntax node)
    {
        _Structure();
        Visit(node.Declaration);
        node.Initializers.ToList().ForEach(Visit);
        Visit(node.Condition);
        node.Incrementors.ToList().ForEach(Visit);
        _Nested(node.Statement);
    }

    public override void VisitForEachStatement(ForEachStatementSyntax node)
    {
        _Structure();
        Visit(node.Expression);
        _Nested(node.Statement);
    }

    public override void VisitForEachVariableStatement(ForEachVariableStatementSyntax node)
    {
        _Structure();
        Visit(node.Expression);
        _Nested(node.Statement);
    }

    public override void VisitWhileStatement(WhileStatementSyntax node)
    {
        _Structure();
        Visit(node.Condition);
        _Nested(node.Statement);
    }

    public override void VisitDoStatement(DoStatementSyntax node)
    {
        _Structure();
        _Nested(node.Statement);
        Visit(node.Condition);
    }

    public override void VisitCatchClause(CatchClauseSyntax node)
    {
        _Structure();
        Visit(node.Declaration);
        Visit(node.Filter);
        _Nested(node.Block);
    }

    public override void VisitGotoStatement(GotoStatementSyntax node)
    {
        Score += STEP;
        base.VisitGotoStatement(node);
    }

    public override void VisitBinaryExpression(BinaryExpressionSyntax node)
    {
        if (_Logical(node.Kind()) && !_Chained(_Outer(node)))
            Score += _Sequences([.. _Operators(node)]);

        base.VisitBinaryExpression(node);
    }

    public override void VisitBinaryPattern(BinaryPatternSyntax node)
    {
        if (!_Chained(_Outer(node)))
            Score += _Sequences([.. _Operators(node)]);

        base.VisitBinaryPattern(node);
    }

    public override void VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        if (self is not null && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(node, token).Symbol?.OriginalDefinition, self))
            Score += STEP;

        base.VisitInvocationExpression(node);
    }

    public override void VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax node) => _Nested(node.Body);

    public override void VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax node) => _Nested(node.Body);

    public override void VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax node) => _Nested(node.Body);

    public override void VisitLocalFunctionStatement(LocalFunctionStatementSyntax node)
    {
        _Nested(node.Body);
        _Nested(node.ExpressionBody);
    }

    private void _Structure() => Score += STEP + _nesting;

    private void _Nested(SyntaxNode? node)
    {
        _nesting++;
        Visit(node);
        _nesting--;
    }

    private static bool _Logical(SyntaxKind kind) => kind is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression;

    private static bool _Chained(SyntaxNode? node) => node is BinaryPatternSyntax || node is BinaryExpressionSyntax binary && _Logical(binary.Kind());

    private static SyntaxNode? _Outer(SyntaxNode node) => node.Parent is ParenthesizedExpressionSyntax or ParenthesizedPatternSyntax ? _Outer(node.Parent) : node.Parent;

    private static int _Sequences(SyntaxKind[] operators) => operators.Length == 0 ? 0 : STEP + operators.Zip(operators.Skip(STEP)).Count(pair => pair.First != pair.Second);

    private static IEnumerable<SyntaxKind> _Operators(SyntaxNode node) => _Bare(node) switch
    {
        BinaryExpressionSyntax binary when _Logical(binary.Kind()) => [.. _Operators(binary.Left), binary.Kind(), .. _Operators(binary.Right)],
        BinaryPatternSyntax pattern => [.. _Operators(pattern.Left), pattern.Kind(), .. _Operators(pattern.Right)],
        _ => []
    };

    private static SyntaxNode _Bare(SyntaxNode node) => node switch
    {
        ParenthesizedExpressionSyntax parenthesized => _Bare(parenthesized.Expression),
        ParenthesizedPatternSyntax parenthesized => _Bare(parenthesized.Pattern),
        _ => node
    };
}
