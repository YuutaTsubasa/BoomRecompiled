using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Yts.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReviewStyleAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor FILE_SIZE = _Rule("YTS0013", "Keep source files within 400 lines");
    private static readonly DiagnosticDescriptor GUARDED_THROW = _Rule("YTS0014", "Guard the throw with a decision");
    private static readonly DiagnosticDescriptor MAGIC_LITERAL = _Rule("YTS0015", "Give the literal a domain name");
    private static readonly DiagnosticDescriptor MORE_ROOM = _Rule("YTS0016", "Leave a blank line after the guard");
    private static readonly DiagnosticDescriptor RECORD_KIND = _Rule("YTS0018", "Use a record struct for values or a class for reference types");
    private static readonly DiagnosticDescriptor RECORD_DATA = _Rule("YTS0023", "Pass record data through the primary constructor");
    private const int MAX_LINES = 400;
    private const int NO_LINES = 0, ONE_LINE = 1;
    private const string CATEGORY = "Style", WRITE = "Write", WRITE_LINE = "WriteLine";
    private const string CONSOLE_TYPE = "System.Console", WRITER_TYPE = "System.IO.TextWriter", UNSUPPORTED_TYPE = "System.NotSupportedException";
    private const string DECONSTRUCT = "Deconstruct", GENERATED_TYPE = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [FILE_SIZE, GUARDED_THROW, MAGIC_LITERAL, MORE_ROOM, RECORD_KIND, RECORD_DATA];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxTreeAction(_FileLength);
        context.RegisterSyntaxNodeAction(_Throw, SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression);
        context.RegisterSyntaxNodeAction(_Literal, SyntaxKind.CharacterLiteralExpression, SyntaxKind.StringLiteralExpression,
            SyntaxKind.InterpolatedStringExpression, SyntaxKind.DefaultExpression, SyntaxKind.DefaultLiteralExpression);
        context.RegisterSyntaxNodeAction(_Spacing, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(_RecordKind, SyntaxKind.RecordDeclaration);
        context.RegisterSyntaxNodeAction(_RecordProperty, SyntaxKind.PropertyDeclaration);
        context.RegisterSyntaxNodeAction(_RecordInitializer, SyntaxKind.ObjectInitializerExpression);
    }

    private static void _RecordProperty(SyntaxNodeAnalysisContext context)
    {
        var property = (PropertyDeclarationSyntax)context.Node;
        if (property.Parent is not RecordDeclarationSyntax
            || context.SemanticModel.GetDeclaredSymbol(property, context.CancellationToken) is not { IsStatic: false, GetMethod: not null } symbol
            || !_OpenWriter(symbol) || _Parameters(symbol.ContainingType) is not {} parameters)
            return;

        var writer = property.AccessorList?.Accessors.FirstOrDefault(accessor =>
            accessor.IsKind(SyntaxKind.InitAccessorDeclaration) || accessor.IsKind(SyntaxKind.SetAccessorDeclaration));
        if (writer == null || property.Initializer != null && parameters.Contains(property.Identifier.ValueText))
            return;

        context.ReportDiagnostic(Diagnostic.Create(RECORD_DATA, writer.GetLocation()));
    }

    private static void _RecordInitializer(SyntaxNodeAnalysisContext context)
    {
        var initializer = (InitializerExpressionSyntax)context.Node;
        if (initializer.Parent is not BaseObjectCreationExpressionSyntax creation
            || context.SemanticModel.GetTypeInfo(creation, context.CancellationToken).Type is not INamedTypeSymbol type || _Parameters(type) == null)
            return;

        var assignments = initializer.Expressions.OfType<AssignmentExpressionSyntax>()
            .Where(assignment => _OpenWriter(context.SemanticModel.GetSymbolInfo(assignment.Left, context.CancellationToken).Symbol)).ToArray();
        Array.ForEach(assignments, assignment => context.ReportDiagnostic(Diagnostic.Create(RECORD_DATA, assignment.GetLocation())));
    }

    private static bool _OpenWriter(ISymbol? member) => member switch
    {
        IPropertySymbol property => property.DeclaredAccessibility != Accessibility.Private
            && property.SetMethod is { DeclaredAccessibility: not Accessibility.Private },
        IFieldSymbol field => field.DeclaredAccessibility != Accessibility.Private,
        _ => false
    };

    private static ImmutableHashSet<string>? _Parameters(INamedTypeSymbol type) => !type.IsValueType && !type.IsRecord ? null
        : type.DeclaringSyntaxReferences.IsEmpty ? _CompiledParameters(type)
        : type.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()).OfType<RecordDeclarationSyntax>()
            .FirstOrDefault(record => record.ParameterList != null) is { ParameterList: {} list }
            ? list.Parameters.Select(parameter => parameter.Identifier.ValueText).ToImmutableHashSet()
            : null;

    private static ImmutableHashSet<string>? _CompiledParameters(INamedTypeSymbol type) =>
        type.GetMembers(DECONSTRUCT).OfType<IMethodSymbol>().FirstOrDefault(method => method.IsImplicitlyDeclared
            || method.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == GENERATED_TYPE)) is {} deconstruct
            ? deconstruct.Parameters.Select(parameter => parameter.Name).ToImmutableHashSet()
            : null;

    private static void _RecordKind(SyntaxNodeAnalysisContext context)
    {
        var record = (RecordDeclarationSyntax)context.Node;
        context.ReportDiagnostic(Diagnostic.Create(RECORD_KIND, record.Keyword.GetLocation()));
    }

    private static DiagnosticDescriptor _Rule(string id, string message) =>
        new(id, message, message, CATEGORY, DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static void _FileLength(SyntaxTreeAnalysisContext context)
    {
        var lines = context.Tree.GetText(context.CancellationToken).Lines;
        var count = lines.Count - (lines[^ONE_LINE].Span.IsEmpty ? ONE_LINE : NO_LINES);
        if (count > MAX_LINES)
            context.ReportDiagnostic(Diagnostic.Create(FILE_SIZE, Location.Create(context.Tree, lines[MAX_LINES].Span)));
    }

    private static void _Throw(SyntaxNodeAnalysisContext context)
    {
        var parents = context.Node.Ancestors().TakeWhile(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax));
        if (parents.Any(n => n is IfStatementSyntax or SwitchSectionSyntax or SwitchExpressionArmSyntax or ConditionalExpressionSyntax or CatchClauseSyntax
                || n.IsKind(SyntaxKind.CoalesceExpression)) || _UnsupportedOverride(context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(GUARDED_THROW, context.Node.GetLocation()));
    }

    private static bool _UnsupportedOverride(SyntaxNodeAnalysisContext context)
    {
        var thrown = context.Node switch
        {
            ThrowExpressionSyntax expression => expression.Expression,
            ThrowStatementSyntax statement => statement.Expression,
            _ => null
        };
        if (thrown is not BaseObjectCreationExpressionSyntax created
            || context.SemanticModel.GetTypeInfo(created, context.CancellationToken).Type?.ToDisplayString() != UNSUPPORTED_TYPE)
            return false;

        var body = context.Node.Parent switch
        {
            ArrowExpressionClauseSyntax arrow => arrow.Parent,
            BlockSyntax { Statements.Count: ONE_LINE } block => block.Parent,
            _ => null
        };
        var member = body is AccessorDeclarationSyntax accessor ? accessor.Parent?.Parent as BasePropertyDeclarationSyntax : body;
        return member is (MethodDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax) and MemberDeclarationSyntax declaration
            && declaration.Modifiers.Any(SyntaxKind.OverrideKeyword);
    }

    private static void _Literal(SyntaxNodeAnalysisContext context)
    {
        var node = context.Node;
        if (LiteralContext.AllowsLiteral(node))
            return;

        if (node is InterpolatedStringExpressionSyntax interpolation && interpolation.Contents.Any()
            && !interpolation.Contents.OfType<InterpolatedStringTextSyntax>().Any())
            return;

        if (node.IsKind(SyntaxKind.DefaultExpression) || node.IsKind(SyntaxKind.DefaultLiteralExpression))
        {
            var type = context.SemanticModel.GetTypeInfo(node, context.CancellationToken).ConvertedType;
            if (type?.SpecialType is not (SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16
                or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64
                or SpecialType.System_UInt64 or SpecialType.System_IntPtr or SpecialType.System_UIntPtr or SpecialType.System_Single
                or SpecialType.System_Double or SpecialType.System_Decimal))
                return;
        }
        else if ((node.IsKind(SyntaxKind.StringLiteralExpression) || node.IsKind(SyntaxKind.InterpolatedStringExpression))
            && _IsDiagnosticText(context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(MAGIC_LITERAL, node.GetLocation()));
    }

    private static bool _IsDiagnosticText(SyntaxNodeAnalysisContext context)
    {
        if (context.Node.Ancestors().Any(n => n is ThrowStatementSyntax or ThrowExpressionSyntax))
            return true;

        var call = context.Node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        return call != null && context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol method
            && method.Name is WRITE_LINE or WRITE && method.ContainingType.ToDisplayString() is CONSOLE_TYPE or WRITER_TYPE;
    }

    private static void _Spacing(SyntaxNodeAnalysisContext context)
    {
        var guard = (IfStatementSyntax)context.Node;
        var exit = guard.Statement is BlockSyntax block ? block.Statements.LastOrDefault() : guard.Statement;
        if (guard.Else != null || exit is not (ReturnStatementSyntax or ThrowStatementSyntax))
            return;

        var last = guard.GetLastToken();
        var next = last.GetNextToken();
        if (next.IsKind(SyntaxKind.None) || next.IsKind(SyntaxKind.CloseBraceToken) || next.IsKind(SyntaxKind.ElseKeyword))
            return;

        if (!LineSpacing.HasBlankLine(last, next, context.CancellationToken))
            context.ReportDiagnostic(Diagnostic.Create(MORE_ROOM, last.GetLocation()));
    }
}
