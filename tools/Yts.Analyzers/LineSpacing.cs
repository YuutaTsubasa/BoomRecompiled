using Microsoft.CodeAnalysis;

namespace Yts.Analyzers;

internal static class LineSpacing
{
    private const int NO_LINES = 0, ONE_LINE = 1;

    public static bool HasBlankLine(SyntaxToken last, SyntaxToken next, CancellationToken cancellation)
    {
        var lines = last.SyntaxTree!.GetText(cancellation).Lines;
        var start = lines.GetLineFromPosition(last.Span.End).LineNumber + ONE_LINE;
        var end = lines.GetLineFromPosition(next.SpanStart).LineNumber;
        return Enumerable.Range(start, Math.Max(NO_LINES, end - start)).Any(i => string.IsNullOrWhiteSpace(lines[i].ToString()));
    }
}
