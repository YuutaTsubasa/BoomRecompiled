using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SourceStyleAnalyzer : DiagnosticAnalyzer
{
    private const string CATEGORY = "Style";
    private const string BIT_HELPER_OPTION = "build_property.YtsBitHelperType", DEFAULT_HELPER = "BitHelper";

    private static readonly DiagnosticDescriptor MAGIC_NUMBER = new(
        "YTS0001", "Magic number", "Put '{0}' in a named constant",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor COMMENT = new(
        "YTS0002", "Comment in source", "Remove the comment and express its intent in code",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MAGIC_STRING = new(
        "YTS0003", "Unnamed UTF-8 literal", "Give UTF-8 literal '{0}' a named static readonly field",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor CONSTANT_NAME = new(
        "YTS0004", "Constant field name", "Name field '{0}' using UPPER_SNAKE_CASE",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NESTED_TYPE_ORDER = new(
        "YTS0005", "Nested type order", "Move nested type '{0}' above constant and static readonly fields",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor PRIVATE_METHOD_NAME = new(
        "YTS0006", "Private method name", "Name private method '{0}' using _PascalCase",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor PRIVATE_FIELD_NAME = new(
        "YTS0007", "Private field name", "Name private field '{0}' using _camelCase",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor FOR_LOOP = new(
        "YTS0008", "Prohibited loop", "Replace the '{0}' loop",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor WHILE_LOOP = new(
        "YTS0009", "Restricted loop", "Replace the '{0}' loop",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor LOOP_PRAGMA = new(
        "YTS0010", "Restricted loop pragma", "Do not suppress YTS0009 with a pragma",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true,
        customTags: [WellKnownDiagnosticTags.NotConfigurable]);

    private static readonly DiagnosticDescriptor BITWISE_OPERATOR = new(
        "YTS0011", "Restricted bitwise operator", "Replace '{0}' with explicit boolean logic or a named bit operation in {1}",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor EARLY_RETURN = new(
        "YTS0012", "Prefer an early return", "Invert this condition and return early",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NUMBER_ALIAS = new(
        "YTS0024", "Name numeric constants by purpose", "Replace '{0}' with a name describing what the value represents",
        CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private const string NUMBER_WORD = "(?:ZERO|ONE|TWO|THREE|FOUR|FIVE|SIX|SEVEN|EIGHT|NINE|TEN|ELEVEN|TWELVE|" +
        "THIRTEEN|FOURTEEN|FIFTEEN|SIXTEEN|SEVENTEEN|EIGHTEEN|NINETEEN|TWENTY|THIRTY|FORTY|FIFTY|SIXTY|" +
        "SEVENTY|EIGHTY|NINETY|HUNDRED|THOUSAND|MILLION|BILLION|TRILLION|QUADRILLION|QUINTILLION)";
    private static readonly Regex NUMBER_NAME = new(
        @"\A(?:(?:NEGATIVE|MINUS|POSITIVE|PLUS)_?)?" + NUMBER_WORD + @"(?:_?(?:(?:POINT|AND)_?)?" + NUMBER_WORD + @")*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [MAGIC_NUMBER, COMMENT, MAGIC_STRING, CONSTANT_NAME, NESTED_TYPE_ORDER, PRIVATE_METHOD_NAME,
            PRIVATE_FIELD_NAME, FOR_LOOP, WHILE_LOOP, LOOP_PRAGMA, BITWISE_OPERATOR, EARLY_RETURN, NUMBER_ALIAS];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(_CheckNumber, SyntaxKind.NumericLiteralExpression, SyntaxKind.SizeOfExpression);
        context.RegisterSyntaxNodeAction(_CheckUtf8Literal, SyntaxKind.Utf8StringLiteralExpression);
        context.RegisterSyntaxTreeAction(_CheckComments);
        context.RegisterSyntaxTreeAction(_CheckLoopPragmas);
        context.RegisterSyntaxNodeAction(_CheckFieldName, SyntaxKind.VariableDeclarator);
        context.RegisterSyntaxNodeAction(_CheckNumberAlias, SyntaxKind.VariableDeclarator);
        context.RegisterSyntaxNodeAction(_CheckNestedTypeOrder, SyntaxKind.ClassDeclaration,
            SyntaxKind.StructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.RecordDeclaration,
            SyntaxKind.RecordStructDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.DelegateDeclaration);
        context.RegisterSyntaxNodeAction(_CheckPrivateMethodName, SyntaxKind.MethodDeclaration);
        context.RegisterSyntaxNodeAction(_CheckEarlyReturn, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(_CheckForLoop,
            SyntaxKind.ForStatement, SyntaxKind.ForEachStatement, SyntaxKind.ForEachVariableStatement);
        context.RegisterSyntaxNodeAction(_CheckWhileLoop, SyntaxKind.WhileStatement, SyntaxKind.DoStatement);
        context.RegisterSyntaxNodeAction(_CheckBitwiseOperator,
            SyntaxKind.BitwiseAndExpression, SyntaxKind.BitwiseOrExpression, SyntaxKind.ExclusiveOrExpression,
            SyntaxKind.BitwiseNotExpression,
            SyntaxKind.LeftShiftExpression, SyntaxKind.RightShiftExpression, SyntaxKind.UnsignedRightShiftExpression,
            SyntaxKind.AndAssignmentExpression, SyntaxKind.OrAssignmentExpression, SyntaxKind.ExclusiveOrAssignmentExpression,
            SyntaxKind.LeftShiftAssignmentExpression, SyntaxKind.RightShiftAssignmentExpression,
            SyntaxKind.UnsignedRightShiftAssignmentExpression);
    }

    private static void _CheckEarlyReturn(SyntaxNodeAnalysisContext context)
    {
        var conditional = (IfStatementSyntax)context.Node;
        if (conditional.Else is not null || conditional.Parent is not BlockSyntax body
            || body.Parent is not (MethodDeclarationSyntax or LocalFunctionStatementSyntax)
            || body.Statements.LastOrDefault(statement => statement is not LocalFunctionStatementSyntax) != conditional
            || context.SemanticModel.GetDeclaredSymbol(body.Parent, context.CancellationToken)
                is not IMethodSymbol { ReturnsVoid: true })
            return;

        if (conditional.Statement is BlockSyntax { Statements.Count: 0 } or EmptyStatementSyntax)
            return;

        if (context.SemanticModel.AnalyzeControlFlow(conditional.Statement) is { Succeeded: true, EndPointIsReachable: true })
            context.ReportDiagnostic(Diagnostic.Create(EARLY_RETURN, conditional.IfKeyword.GetLocation()));
    }

    private static void _CheckBitwiseOperator(SyntaxNodeAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (!options.TryGetValue(BIT_HELPER_OPTION, out var helper) || string.IsNullOrWhiteSpace(helper))
            helper = DEFAULT_HELPER;

        if (context.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } method
            && method.ContainingType.ToDisplayString() == helper)
            return;

        var token = context.Node switch
        {
            BinaryExpressionSyntax expression => expression.OperatorToken,
            AssignmentExpressionSyntax assignment => assignment.OperatorToken,
            PrefixUnaryExpressionSyntax expression => expression.OperatorToken,
            _ => default
        };
        if (token == default)
            return;

        context.ReportDiagnostic(Diagnostic.Create(BITWISE_OPERATOR, token.GetLocation(), token.Text, helper));
    }

    private static void _CheckWhileLoop(SyntaxNodeAnalysisContext context)
    {
        var keyword = context.Node is WhileStatementSyntax loop
            ? loop.WhileKeyword
            : ((DoStatementSyntax)context.Node).DoKeyword;
        context.ReportDiagnostic(Diagnostic.Create(WHILE_LOOP, keyword.GetLocation(), keyword.Text));
    }

    private static void _CheckLoopPragmas(SyntaxTreeAnalysisContext context)
    {
        context.Tree.GetRoot(context.CancellationToken).DescendantTrivia()
            .Where(trivia => trivia.IsKind(SyntaxKind.PragmaWarningDirectiveTrivia))
            .Select(trivia => (PragmaWarningDirectiveTriviaSyntax)trivia.GetStructure()!)
            .Where(pragma => pragma.IsActive && pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword))
            .Where(pragma => pragma.ErrorCodes.Count == default || pragma.ErrorCodes.Any(code => code.ToString() == WHILE_LOOP.Id))
            .ToList()
            .ForEach(pragma => context.ReportDiagnostic(Diagnostic.Create(LOOP_PRAGMA, pragma.GetLocation())));
    }

    private static void _CheckForLoop(SyntaxNodeAnalysisContext context)
    {
        var keyword = context.Node is ForStatementSyntax loop
            ? loop.ForKeyword
            : ((CommonForEachStatementSyntax)context.Node).ForEachKeyword;
        context.ReportDiagnostic(Diagnostic.Create(FOR_LOOP, keyword.GetLocation(), keyword.Text));
    }

    private static void _CheckNumber(SyntaxNodeAnalysisContext context)
    {
        if (LiteralContext.AllowsLiteral(context.Node) || LiteralContext.IsNumericIdiom(context.Node, context.SemanticModel))
            return;

        context.ReportDiagnostic(Diagnostic.Create(MAGIC_NUMBER, context.Node.GetLocation(), context.Node.ToString()));
    }

    private static void _CheckUtf8Literal(SyntaxNodeAnalysisContext context)
    {
        var initializer = context.Node.FirstAncestorOrSelf<EqualsValueClauseSyntax>();
        if (initializer?.Parent is VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field }
            && field.Modifiers.Any(SyntaxKind.StaticKeyword)
            && field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
            return;

        context.ReportDiagnostic(Diagnostic.Create(MAGIC_STRING, context.Node.GetLocation(), context.Node.ToString()));
    }

    private static void _CheckComments(SyntaxTreeAnalysisContext context)
    {
        context.Tree.GetRoot(context.CancellationToken).DescendantTrivia()
            .Where(trivia => trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia)
            .ToList()
            .ForEach(comment => context.ReportDiagnostic(Diagnostic.Create(COMMENT, comment.GetLocation())));
    }

    private static void _CheckNumberAlias(SyntaxNodeAnalysisContext context)
    {
        var variable = (VariableDeclaratorSyntax)context.Node;
        var name = variable.Identifier;
        if (!NUMBER_NAME.IsMatch(name.ValueText))
            return;

        var type = context.SemanticModel.GetDeclaredSymbol(variable, context.CancellationToken) switch
        {
            IFieldSymbol { IsConst: true } field => field.Type,
            IFieldSymbol { IsStatic: true, IsReadOnly: true } field => field.Type,
            ILocalSymbol { IsConst: true } local => local.Type,
            _ => null
        };
        if (type?.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte
            or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32
            or SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_IntPtr or SpecialType.System_UIntPtr
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal)
            context.ReportDiagnostic(Diagnostic.Create(NUMBER_ALIAS, name.GetLocation(), name.ValueText));
    }

    private static void _CheckFieldName(SyntaxNodeAnalysisContext context)
    {
        const string CONSTANT_PATTERN = @"\A[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*\z";
        const string PRIVATE_FIELD_PATTERN = @"\A_[a-z][A-Za-z0-9]*\z";
        var variable = (VariableDeclaratorSyntax)context.Node;
        if (variable.Parent?.Parent is not FieldDeclarationSyntax field)
            return;

        var isConstant = LiteralContext.IsConstantField(field);
        if (!isConstant
            && context.SemanticModel.GetDeclaredSymbol(variable, context.CancellationToken)?.DeclaredAccessibility
                != Accessibility.Private)
            return;

        var name = variable.Identifier;
        var pattern = isConstant ? CONSTANT_PATTERN : PRIVATE_FIELD_PATTERN;
        if (!Regex.IsMatch(name.ValueText, pattern, RegexOptions.CultureInvariant))
        {
            var rule = isConstant ? CONSTANT_NAME : PRIVATE_FIELD_NAME;
            context.ReportDiagnostic(Diagnostic.Create(rule, name.GetLocation(), name.ValueText));
        }
    }

    private static void _CheckNestedTypeOrder(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.Parent is not TypeDeclarationSyntax containingType)
            return;

        var followsConstant = containingType.Members.TakeWhile(member => member.SpanStart < context.Node.SpanStart)
            .OfType<FieldDeclarationSyntax>()
            .Any(LiteralContext.IsConstantField);
        if (!followsConstant)
            return;

        var name = context.Node is BaseTypeDeclarationSyntax type
            ? type.Identifier
            : ((DelegateDeclarationSyntax)context.Node).Identifier;
        context.ReportDiagnostic(Diagnostic.Create(NESTED_TYPE_ORDER, name.GetLocation(), name.ValueText));
    }

    private static void _CheckPrivateMethodName(SyntaxNodeAnalysisContext context)
    {
        const string PRIVATE_METHOD_PATTERN = @"\A_[A-Z][A-Za-z0-9]*\z";
        var method = (MethodDeclarationSyntax)context.Node;
        if (method.ExplicitInterfaceSpecifier is not null
            || context.SemanticModel.GetDeclaredSymbol(method, context.CancellationToken)?.DeclaredAccessibility
                != Accessibility.Private)
            return;

        var name = method.Identifier;
        if (!Regex.IsMatch(name.ValueText, PRIVATE_METHOD_PATTERN, RegexOptions.CultureInvariant))
            context.ReportDiagnostic(Diagnostic.Create(PRIVATE_METHOD_NAME, name.GetLocation(), name.ValueText));
    }
}
