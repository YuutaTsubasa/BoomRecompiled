using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public sealed class Cecd() : Service(PORT)
{
    private const string PORT = "cecd:u";
    private const int EMPTY = 0;
    private const string INFO_EVENT = "CEC info event";
    private const string STATE_EVENT = "CEC state event";
    private const uint MAILBOX_BYTES = 66u;
    private const int DATA_INDEX = 10;
    private const uint OPTION_FLAGS = 4u;
    private const int HEADER_SIZE = 21;
    private const uint MESSAGE_BYTES = 25u;
    private const int METADATA_BYTES = 27;
    private const int TITLE_INDEX = 11;
    private const int MESSAGE_INDEX = 12;
    private const int LIMIT_INDEX = 13;
    private const string DIRECTORY_NAME = "cec";
    private const string DATA_FILE = "{0:X8}_{1}.bin";
    private const int FIRST_DATA_INDEX = 5;
    private const int SLOT_MASK = 0x67;
    private const string FIELD_SEPARATOR = " ";
    private const int HANDLE_BYTES = 8;
    private const string ADDRESS_FORMAT = "X8";
    private const string REQUEST_TRACE = "[cecd] cmd 0x{0:X4} args {1}";
    private const int OPEN = 0x0001;
    private const int CAPACITY = 150;
    private const int FLAGS_INDEX = 4;
    private const int READ = 0x0002;
    private const int WRITE = 0x0005;
    private const int READ_MESSAGE = 0x0003;
    private const int READ_AUTHENTICATED = 0x0004;
    private const int WRITE_MESSAGE = 0x0006;
    private const int WRITE_AUTHENTICATED = 0x0007;
    private const int CHECK = 0x0009;
    private const int DELETE = 0x0008;
    private const int READ_DATA = 0x000A;
    private const int START = 0x000B;
    private const int STOP = 0x000C;
    private const int GET_INFO = 0x000D;
    private const int GET_STATE = 0x000E;
    private const int GET_INFO_EVENT = 0x000F;
    private const int GET_STATE_EVENT = 0x0010;
    private const int OPEN_WRITE = 0x0011;
    private const int OPEN_READ = 0x0012;
    private const string RESULT_TRACE = "[cecd]   -> 0x{0:X8} {1:X8}";
    private readonly KEvent _info = new(EMPTY) { Name = INFO_EVENT };
    private readonly KEvent _state = new(EMPTY) { Name = STATE_EVENT };
    private (uint Id, uint Type) _open;

    private static uint _Error(uint description) => Combine(Combine(Combine(description, ShiftLeft(MAILBOX_BYTES, DATA_INDEX)), ShiftLeft(OPTION_FLAGS, HEADER_SIZE)), ShiftLeft(MESSAGE_BYTES, METADATA_BYTES));
    private static readonly uint NO_DATA = _Error(1007), NOT_AUTHORIZED = _Error(1002);
    private static bool _IsDirectory(uint type) => type is DATA_INDEX or TITLE_INDEX or MESSAGE_INDEX or LIMIT_INDEX;

    private static string _FilePath(uint id, uint type) =>
    Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Hle.SaveDir))!, DIRECTORY_NAME, string.Format(DATA_FILE, id, type));

    private static byte[]? _Load(uint id, uint type) =>
    File.Exists(_FilePath(id, type))

        ? File.ReadAllBytes(_FilePath(id, type))

        : type == FIRST_DATA_INDEX

            ? [SLOT_MASK, SLOT_MASK, EMPTY, EMPTY, EMPTY, EMPTY, EMPTY, EMPTY]

            : null;

    private static void _Store(uint id, uint type, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_FilePath(id, type))!);
        File.WriteAllBytes(_FilePath(id, type), data);
    }

    private static void _Delete(uint id, uint type)
    {
        const uint entireBox = 11;
        const int firstType = 1, typeCount = 7;
        if (type != entireBox)
        {
            var file = _FilePath(id, type);
            if (File.Exists(file)) File.Delete(file);
            return;
        }

        Enumerable.Range(firstType, typeCount).Select(item => _FilePath(id, (uint)item))
            .Where(File.Exists).ToList().ForEach(File.Delete);
    }

    private static void _CopyOut(byte[] data, uint address, uint size)
    {
        var n = (int)Math.Min(size, (uint)data.Length);
        data.AsSpan(EMPTY, n).CopyTo(M.Span(address, n));
    }

    private static readonly bool TRACE = Environment.GetEnvironmentVariable("BOOM_CEC_LOG") == "1";

    private void _Open(IpcRequest r)
    {
        var (id, type, mode) = (r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_2], r[IpcRequest.PARAM_3]);
        _open = (id, type);
        if (_IsDirectory(type)) { r.Reply(EMPTY, [EMPTY]); return; }

        var data = _Load(id, type);

        if (type == CAPACITY && HasAny(mode, FLAGS_INDEX)) _Store(id, type, data = BitConverter.GetBytes((ulong)id));
        if (data is null && HasAny(mode, HANDLE_BYTES)) _Store(id, type, data = []);
        if (data is null) r.Reply(NO_DATA, [EMPTY]); else r.Ok((uint)data.Length);
    }

    private void _Read(IpcRequest r)
    {
        var data = _Load(_open.Id, _open.Type);
        if (data is null) { r.Reply(NOT_AUTHORIZED, [EMPTY]); return; }

        _CopyOut(data, r[IpcRequest.PARAM_3], r[IpcRequest.PARAM_1]);
        r.Ok((uint)Math.Min(r[IpcRequest.PARAM_1], (uint)data.Length));
    }

    public override void Handle(IpcRequest r)
    {
        if (TRACE) Runtime.Log(string.Format(REQUEST_TRACE, r.Command, string.Join(FIELD_SEPARATOR, Enumerable.Range(1, HANDLE_BYTES).Select(i => r[i].ToString(ADDRESS_FORMAT)))));
        switch (r.Command)
        {
            case OPEN: _Open(r); break;
            case READ: _Read(r); break;
            case WRITE:
                _Store(_open.Id, _open.Type, M.Span(r[IpcRequest.PARAM_3], (int)r[IpcRequest.PARAM_1]).ToArray());
                r.Ok();
                break;
            case READ_MESSAGE or READ_AUTHENTICATED: r.Reply(NO_DATA, [EMPTY]); break;
            case WRITE_MESSAGE or WRITE_AUTHENTICATED or CHECK: r.Ok(); break;
            case DELETE:
                _Delete(r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_2]);
                r.Ok();
                break;
            case READ_DATA: r.Ok(); break;
            case START or STOP:
                _state.Signal();
                r.Ok();
                break;
            case GET_INFO: r.Ok(); break;
            case GET_STATE: r.Ok(EMPTY); break;
            case GET_INFO_EVENT: r.Reply(EMPTY, null, [Kernel.Add(_info)]); break;
            case GET_STATE_EVENT: r.Reply(EMPTY, null, [Kernel.Add(_state)]); break;
            case OPEN_WRITE:
                if (_IsDirectory(r[IpcRequest.PARAM_3])) { r.Reply(NOT_AUTHORIZED); break; }

                _Store(r[IpcRequest.PARAM_2], r[IpcRequest.PARAM_3], M.Span(r[IpcRequest.PARAM_8], (int)r[IpcRequest.PARAM_1]).ToArray());
                r.Ok();
                break;
            case OPEN_READ:
                {
                    var data = _IsDirectory(r[IpcRequest.PARAM_3]) ? null : _Load(r[IpcRequest.PARAM_2], r[IpcRequest.PARAM_3]);
                    if (data is null) { r.Reply(_IsDirectory(r[IpcRequest.PARAM_3]) ? NOT_AUTHORIZED : NO_DATA, [EMPTY]); break; }

                    _CopyOut(data, r[IpcRequest.PARAM_8], r[IpcRequest.PARAM_1]);
                    r.Ok((uint)Math.Min(r[IpcRequest.PARAM_1], (uint)data.Length));
                    break;
                }
            default: Unknown(r); break;
        }

        if (!TRACE) return;

        Runtime.Log(string.Format(RESULT_TRACE, r[IpcRequest.PARAM_1], r[IpcRequest.PARAM_2]));
    }
}

public sealed class ErrF() : Service(PORT)
{
    private const string PORT = "err:f";
    private const int THROW = 0x0001;
    private const int BYTE_MASK = 0xFF;
    private const string FIELD_SEPARATOR = " ";
    private const int AID_INDEX = 5;
    private const int WORD_LIMIT = 12;
    private const string ADDRESS_FORMAT = "X8";
    private const string FATAL_TRACE = "[err:f] fatal error type {0} result 0x{1:X8} pc 0x{2:X8} process {3} words {4}";
    public override void Handle(IpcRequest r)
    {
        if (r.Command == THROW)
        {
            var type = Mask(r[IpcRequest.PARAM_1], BYTE_MASK);
            Runtime.Log(string.Format(FATAL_TRACE, type, r[IpcRequest.PARAM_2], r[IpcRequest.PARAM_3], r[IpcRequest.PARAM_4], string.Join(FIELD_SEPARATOR, Enumerable.Range(AID_INDEX, WORD_LIMIT).Select(i => r[i].ToString(ADDRESS_FORMAT)))));
        }

        r.Ok();
    }
}
