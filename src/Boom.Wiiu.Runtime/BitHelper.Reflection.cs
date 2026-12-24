using System.Reflection;

internal static partial class BitHelper
{
    internal static BindingFlags PublicInstanceFields() => BindingFlags.Instance | BindingFlags.Public;

    internal static BindingFlags StaticMethods() => BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
}
