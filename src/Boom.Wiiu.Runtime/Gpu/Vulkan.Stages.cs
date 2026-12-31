using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private sealed class Stages(string directory, nint entry)
    {
        private readonly ProgramCache _cache = new(Path.Combine(directory, STAGE_DIRECTORY), STAGE_VERSION, stages: true);
        private readonly HashSet<string> _seen = [];
        private readonly byte[] _buffer = new byte[STAGE_LIMIT];
        private readonly delegate* unmanaged<uint, byte*, int, byte*, uint, uint, uint> _load =
            (delegate* unmanaged<uint, byte*, int, byte*, uint, uint, uint>)entry;

        public bool TryCompile(uint shader, string source, byte* text, int length)
        {
            var path = _cache.Key(shader == VERTEX_ID ? VERTEX_STAGE : PIXEL_STAGE, source);
            if (!_seen.Add(path)) return false;

            var data = ProgramCache.Read(path, out var stage, STAGE_LIMIT);
            var bytes = data != null && stage == shader ? data.Length : NO_BYTES;
            if (bytes > NO_BYTES) data!.CopyTo(_buffer, NO_BYTES);
            uint written;
            fixed (byte* buffer = _buffer)
                written = _load(shader, text, length, buffer, (uint)bytes, STAGE_LIMIT);
            if (written is > NO_BYTES and <= STAGE_LIMIT)
                STAGE_WRITES.Enqueue(_cache, path, shader, _buffer.AsSpan(NO_BYTES, (int)written));

            return true;
        }
    }

    private const string LOAD_STAGE = "boomCachedStage", STAGE_DIRECTORY = "vk-stages", STAGE_VERSION = "shaderc-v1";
    private const string VERTEX_STAGE = "vertex", PIXEL_STAGE = "fragment";
    private const int STAGE_LIMIT = 256 * 1024;
    private const uint VERTEX_ID = 1;
    private static readonly StageWrites STAGE_WRITES = new();

    private static void _OpenStages(string directory)
    {
        Gl.CachedStage = NativeLibrary.TryGetExport(_library, LOAD_STAGE, out var entry)
            ? new Stages(directory, entry).TryCompile
            : null;
    }
}
