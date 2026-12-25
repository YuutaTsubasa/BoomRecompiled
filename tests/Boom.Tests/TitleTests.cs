using System.Runtime.CompilerServices;
using Boom.Launcher;
using Boom.Titles;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class TitleTests
{
    internal static void StandaloneTitles()
    {
        RuntimeHelpers.RunClassConstructor(typeof(TitleScene).TypeHandle);
        const string missing = "unbound.cci";
        var files = new GameFiles(missing);
        using var scene = new TitleScene(files);
        Equal(files, scene.Files);
        Equal(false, scene.Ready);
        Equal(null, scene.Error);
    }
}
