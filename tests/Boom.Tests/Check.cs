using System.Runtime.CompilerServices;

namespace Boom.Tests;

internal static class Check
{
    internal static void Throws<TException>(Action action, object? context = null,
        [CallerArgumentExpression(nameof(action))] string? expression = null) where TException : Exception
    {
        var rejected = false;
        try { action(); }
        catch (TException) { rejected = true; }

        if (!rejected)
            throw new InvalidOperationException($"{context} {expression} expected {typeof(TException).Name}");
    }

    internal static void Equal<T>(T expected, T actual, object? context = null,
        [CallerArgumentExpression(nameof(actual))] string? expression = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{context} {expression} expected {expected}, got {actual}");
    }
}
