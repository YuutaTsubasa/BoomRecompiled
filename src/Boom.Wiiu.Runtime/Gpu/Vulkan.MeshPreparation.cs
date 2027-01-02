using System.Text;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private sealed class MeshPreparation(ProgramCache cache, nint prepare)
    {
        private const uint REGION = 16 * 1024 * 1024, CHUNK = 2 * 1024 * 1024, OVERLAP = 8192;
        private const int MAX_COMPILES = 64, MAX_REGIONS = 16, HEADER = 32, WORD = sizeof(uint);
        private const int FAST_PROCESSORS = 8, SCANS = 4, BATCH = 8, SINGLE = 1;
        internal static readonly bool BATCH_ENABLED = Environment.ProcessorCount >= FAST_PROCESSORS;
        private readonly byte[] _scratch = new byte[STAGE_LIMIT];
        private readonly HashSet<uint> _regions = [];
        private readonly Queue<uint> _chunks = [];
        private readonly Dictionary<int, Attrib[]> _layouts = [];
        private readonly Queue<GfdVariants.Mesh> _queue = [];
        private readonly HashSet<string> _attempted = [];
        internal readonly StageWorker Worker = new();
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
            if (Worker.Busy) return;

            Worker.Finish();
            if (!Cold || _remaining <= NO_BYTES || _compiled >= MAX_COMPILES) return;

            if (Runtime.Coop?.Excavating != true)
            {
                Worker.Clear();
                _queue.Clear();
                _remaining = NO_BYTES;
                return;
            }

            var limit = Math.Min(BATCH_ENABLED ? BATCH : SINGLE, Math.Min(_remaining, MAX_COMPILES - _compiled));
            _Scan(BATCH_ENABLED ? SCANS : SINGLE, limit);
            if (_queue.Count == NO_BYTES) return;

            var doublePixels = RenderQuality.CURRENT.Television != RenderQuality.NATIVE;
            var work = Enumerable.Range(NO_BYTES, Math.Min(limit, _queue.Count))
                .Select(_ => _Snapshot(_queue.Dequeue(), doublePixels)).OfType<Func<StageWorker.Result?>>().ToArray();
            _remaining -= work.Length;
            Worker.TryStart(work);
        }

        private void _Scan(int scans, int limit)
        {
            if (_queue.Count >= limit || !_chunks.TryDequeue(out var address)) return;

            var length = Math.Min(CHUNK + OVERLAP, Runtime.DEFAULT_HEAP_END - address);
            if (M.IsMapped(address, length))
                GfdVariants.FindMeshes(M.Span(address, (int)length), (int)CHUNK, _queue);
            if (scans <= SINGLE) return;

            _Scan(scans - SINGLE, limit);
        }

        private Func<StageWorker.Result?>? _Snapshot(GfdVariants.Mesh mesh, bool doublePixels)
        {
            var count = mesh.Layout == GfdVariants.MeshLayout.Static ? GfdVariants.STATIC_ATTRIBUTES : GfdVariants.SKIN_ATTRIBUTES;
            var layout = mesh.Fragment ? [] : _layouts.GetValueOrDefault(count);
            return layout == null ? null : () => _Compile(mesh, layout, doublePixels);
        }

        internal bool StartPixel(string source, IReadOnlySet<string> seen)
        {
            var path = cache.Key(PIXEL_STAGE, source);
            return Worker.StartPixel(Environment.ProcessorCount, path, seen, () => _Prepare(PIXEL_ID, path, source));
        }

        private StageWorker.Result? _Compile(GfdVariants.Mesh mesh, Attrib[] layout, bool doublePixels)
        {
            try
            {
                var source = mesh.Fragment ? ShaderDecompiler.PredictPixel(mesh, doublePixels) : ShaderDecompiler.PredictVertex(mesh, layout);
                if (source == null) return null;

                var key = cache.Key(mesh.Fragment ? PIXEL_STAGE : VERTEX_STAGE, source);
                if (!_attempted.Add(key) || File.Exists(key)) return null;

                _compiled++;
                return _Prepare(mesh.Fragment ? PIXEL_ID : VERTEX_ID, key, source);
            }
            catch (Exception) { return null; }
        }

        private StageWorker.Result? _Prepare(uint shader, string key, string source)
        {
            try
            {
                var compile = (delegate* unmanaged<uint, byte*, int, byte*, uint, uint>)prepare;
                var text = Encoding.UTF8.GetBytes(source);
                fixed (byte* input = text, output = _scratch)
                {
                    var written = compile(shader, input, text.Length, output, STAGE_LIMIT);
                    return written is > NO_BYTES and <= STAGE_LIMIT ? new(key, _scratch[..(int)written]) : null;
                }
            }
            catch (Exception) { return null; }
        }
    }

    private const string PREPARE_STAGE = "boomPrepareStage";
    private static MeshPreparation? _meshes;

    internal static void ObserveMesh(uint source, ShaderPair pair) => _meshes?.Observe(source, pair);
}
