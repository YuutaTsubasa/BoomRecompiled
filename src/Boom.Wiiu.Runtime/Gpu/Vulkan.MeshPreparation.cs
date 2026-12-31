using System.Text;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private sealed class MeshPreparation(ProgramCache cache, nint prepare)
    {
        private const uint REGION = 16 * 1024 * 1024, CHUNK = 2 * 1024 * 1024, OVERLAP = 8192;
        private const int MAX_COMPILES = 64, MAX_REGIONS = 16, HEADER = 32, WORD = sizeof(uint);
        private readonly byte[] _scratch = new byte[STAGE_LIMIT];
        private readonly HashSet<uint> _regions = [];
        private readonly Queue<uint> _chunks = [];
        private readonly Dictionary<int, Attrib[]> _layouts = [];
        private readonly Queue<GfdVariants.Mesh> _queue = [];
        private readonly Dictionary<string, byte[]> _ready = [];
        private readonly HashSet<string> _attempted = [];
        private Task<(string Key, byte[] Data)?>? _job;
        private int _compiled;
        internal bool Cold { get; set; }
        private int _remaining = GfdVariants.MAX_MESHES;

        internal void Observe(uint source, ShaderPair pair)
        {
            if (_remaining <= NO_BYTES) return;

            if (pair.Attribs.Length is GfdVariants.STATIC_ATTRIBUTES or GfdVariants.SKIN_ATTRIBUTES)
                _layouts.TryAdd(pair.Attribs.Length, pair.Attribs);

            var region = source / REGION * REGION;
            if (_regions.Count >= MAX_REGIONS || _regions.Contains(region) ||
                region < Runtime.DEFAULT_HEAP_START || region + REGION > Runtime.DEFAULT_HEAP_END) return;

            var length = HEADER + pair.PsCode.Length * WORD;
            if (!M.IsMapped(source - HEADER, (uint)length) ||
                !GfdVariants.PixelSource(M.Span(source - HEADER, length), pair.PsCode)) return;

            _regions.Add(region);
            Enumerable.Range(NO_BYTES, (int)(REGION / CHUNK)).ToList()
                .ForEach(index => _chunks.Enqueue(region + (uint)index * CHUNK));
        }

        internal void Advance()
        {
            if (_job is { IsCompleted: false }) return;

            if (_job?.GetAwaiter().GetResult() is { } result) _ready.TryAdd(result.Key, result.Data);
            _job = null;
            if (!Cold || _remaining <= NO_BYTES || _compiled >= MAX_COMPILES) return;

            if (Runtime.Coop?.Excavating != true)
            {
                _ready.Clear();
                _queue.Clear();
                _remaining = NO_BYTES;
                return;
            }

            if (_queue.Count == NO_BYTES && _chunks.TryDequeue(out var address))
            {
                var length = Math.Min(CHUNK + OVERLAP, Runtime.DEFAULT_HEAP_END - address);
                if (M.IsMapped(address, length))
                    GfdVariants.FindMeshes(M.Span(address, (int)length), (int)CHUNK, _queue);
            }

            if (!_queue.TryDequeue(out var mesh)) return;

            var count = mesh.Layout == GfdVariants.MeshLayout.Static ? GfdVariants.STATIC_ATTRIBUTES : GfdVariants.SKIN_ATTRIBUTES;
            var layout = mesh.Fragment ? [] : _layouts.GetValueOrDefault(count);
            if (layout == null) return;

            _remaining--;
            var doublePixels = RenderQuality.CURRENT.Television != RenderQuality.NATIVE;
            _job = Task.Run(() => _Compile(mesh, layout, doublePixels));
        }

        internal byte[]? Take(string path) => _ready.Remove(path, out var bytes) ? bytes : null;

        internal void Drain() => _job?.GetAwaiter().GetResult();

        private (string, byte[])? _Compile(GfdVariants.Mesh mesh, Attrib[] layout, bool doublePixels)
        {
            try
            {
                var source = mesh.Fragment ? ShaderDecompiler.PredictPixel(mesh, doublePixels) : ShaderDecompiler.PredictVertex(mesh, layout);
                if (source == null) return null;

                var key = cache.Key(mesh.Fragment ? PIXEL_STAGE : VERTEX_STAGE, source);
                if (!_attempted.Add(key) || File.Exists(key)) return null;

                _compiled++;
                var compile = (delegate* unmanaged<uint, byte*, int, byte*, uint, uint>)prepare;
                var text = Encoding.UTF8.GetBytes(source);
                fixed (byte* input = text, output = _scratch)
                {
                    var written = compile(mesh.Fragment ? PIXEL_ID : VERTEX_ID, input, text.Length, output, STAGE_LIMIT);
                    return written is > NO_BYTES and <= STAGE_LIMIT ? (key, _scratch[..(int)written]) : null;
                }
            }
            catch (Exception) { return null; }
        }
    }

    private const string PREPARE_STAGE = "boomPrepareStage";
    private static MeshPreparation? _meshes;

    internal static void ObserveMesh(uint source, ShaderPair pair) => _meshes?.Observe(source, pair);
}
