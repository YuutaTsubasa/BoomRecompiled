using static Boom.Ctr.BotLobby;

namespace Boom.Ctr;

internal sealed partial class BotRaceService : Service, IDisposable
{
    private enum Kind : byte { Advertise, Join, Accept, Send, Leave, Discover }
    private sealed class Binding(uint channel, uint peer)
    {
        internal uint Channel { get; } = channel;
        internal uint Peer { get; } = peer;
        internal KEvent Available { get; } = new(ONCE);
        internal Queue<byte[]> Packets { get; } = new();
    }

    private const string PORT = "nwm::UDS", SERVER = "--fi-host", PEER = "--fi-guest";
    private const string SECOND_PLAYER = "bot-p2", MARKER = "save.formatted", SAVE = "game_save.dat";
    private const string SESSION_ERROR = "Expected a local Fire & Ice session GUID.";
    private const string CLOSED = "[FI] Bot Racing connection closed.";
    private const string LISTEN = "--fi-listen", NETWORK_CONNECT = "--fi-connect";
    private const string PROMPT = "[FI] Paste the private Bot Racing invitation and press Enter.";
    private const string INVITATION = "[FI] Send this one-time invitation privately within one minute:";
    private const int ONCE = 0, SUCCESS = 0, NONE = 0, BODY = 1, MESSAGE = 0, DATA = 2;
    private const int MAX_QUEUED = 128, BROADCAST = 0xFFFF;
    private const uint LINK_LEVEL = Runtime.SHARED_PAGE + 0x66;
    private const byte FULL_SIGNAL = 3;
    private const uint BUSY = 0xC86113F0;

    private readonly object _gate = new();
    private readonly BotWire? _wire;
    private readonly Task _reader;
    private readonly Dictionary<uint, Binding> _bindings = new();
    private readonly byte[] _local = new byte[NODE];
    private KEvent _changes = new(ONCE);
    private BotLobby? _own, _seen;
    private byte[]? _other;
    private byte _self, _mask, _changed;
    private bool _joining, _closed;
    internal static bool SecondPlayer { get; private set; }

    internal static BotRaceService? Start(string[] args)
    {
        SecondPlayer = false;
        if (!ScreenComposition.FireAndIce) return null;

        var modes = args.Where(arg => arg is SERVER or PEER or LISTEN or NETWORK_CONNECT).ToArray();
        if (modes.Length == 0) return _Register(null);

        const int single = 1;
        if (modes.Length != single) throw new ArgumentException(BotNetwork.INVALID);

        int at = Array.IndexOf(args, modes[0]);
        if (modes[0] is LISTEN or NETWORK_CONNECT) return _Network(modes[0], args.ElementAtOrDefault(at + 1));

        if (at + 1 >= args.Length || !Guid.TryParse(args[at + 1], out var id) || id == Guid.Empty)
            throw new ArgumentException(SESSION_ERROR);

        SecondPlayer = args[at] == PEER;
        if (SecondPlayer) Hle.SaveDir = GuestSave(Hle.SaveDir);
        return _Register(new BotWire(id, !SecondPlayer));
    }

    private static BotRaceService _Network(string mode, string? address)
    {
        if (mode == LISTEN)
        {
            var endpoint = BotNetwork.Parse(address);
            return _Register(new BotWire(token => BotNetwork.Listen(endpoint, code =>
            {
                Console.WriteLine(INVITATION);
                Console.WriteLine(code);
            }, token)));
        }

        Console.WriteLine(PROMPT);
        var invitation = BotNetwork.Read(Console.ReadLine());
        SecondPlayer = true;
        return _Register(new BotWire(token => invitation.Connect(token)));
    }

    private static BotRaceService _Register(BotWire? wire)
    {
        var service = new BotRaceService(wire);
        Services.Register(PORT, () => service);
        return service;
    }

    internal static string GuestSave(string source)
    {
        var original = new DirectoryInfo(source);
        var root = original.Parent!.FullName;
        var player = Path.Combine(root, SECOND_PLAYER);
        var folder = Path.Combine(player, original.Name);
        if (Directory.Exists(folder)) return folder;

        var marker = Path.Combine(root, MARKER);
        Directory.CreateDirectory(folder);
        if (!File.Exists(marker)) return folder;

        var file = Path.Combine(original.FullName, SAVE);
        if (File.Exists(file)) File.Copy(file, Path.Combine(folder, SAVE));
        File.Copy(marker, Path.Combine(player, MARKER));
        return folder;
    }

    internal BotRaceService(BotWire? wire) : base(PORT)
    {
        _wire = wire;
        _reader = wire == null ? Task.CompletedTask : _Listen(wire);
    }

    public void Dispose()
    {
        _wire?.Dispose();
        _reader.GetAwaiter().GetResult();
    }

    private async Task _Listen(BotWire wire)
    {
        await wire.Listen(message =>
        {
            lock (_gate) _Receive(message);
        }).ConfigureAwait(false);
        lock (_gate)
        {
            Runtime.Log(CLOSED);
            _closed = true;
            _Leave(false);
        }
    }

    private void _State(byte self, byte mask)
    {
        _changed = (byte)BitHelper.Combine(_changed, BitHelper.Xor(_mask, mask));
        _self = self;
        _mask = mask;
        M.W8(LINK_LEVEL, mask == BOTH ? FULL_SIGNAL : (byte)NONE);
        _changes.Signal();
        Monitor.PulseAll(_gate);
    }

    private void _Leave(bool notify)
    {
        if (notify && (_self != NONE || _joining)) _wire?.Send([(byte)Kind.Leave]);
        _other = null;
        _joining = false;
        _own = _seen = null;
        _bindings.Clear();
        _State(NONE, NONE);
    }

    private void _Advertise()
    {
        if (_own == null || _mask != SOLO) return;

        _wire?.Send([(byte)Kind.Advertise, .. _own.Network, .. _own.Host]);
    }

    private void _Receive(byte[] packet)
    {
        var body = packet.AsSpan(BODY);
        switch ((Kind)packet[MESSAGE])
        {
            case Kind.Discover:
                _Advertise();
                break;
            case Kind.Advertise when body.Length == NETWORK + NODE && _self == NONE:
                _seen = new();
                body[..NETWORK].CopyTo(_seen.Network);
                body[NETWORK..].CopyTo(_seen.Host);
                break;
            case Kind.Join when _own != null && _mask == SOLO && body.Length == NETWORK + NODE:
                if (!body[..NETWORK].SequenceEqual(_own.Network))
                {
                    _Advertise();
                    return;
                }

                _other = body[NETWORK..].ToArray();
                _other[NODE_ID] = CLIENT;
                _own.Network[COUNT] = CLIENT;
                _wire?.Send([(byte)Kind.Accept]);
                _State(HOST, BOTH);
                break;
            case Kind.Accept when _joining && _seen != null:
                _joining = false;
                _other = _seen.Host;
                _seen.Network[COUNT] = CLIENT;
                _State(CLIENT, BOTH);
                break;
            case Kind.Send when _mask == BOTH && body.Length > BODY:
                _Deliver(body[0], body[BODY..].ToArray());
                break;
            case Kind.Leave:
                if (_own == null) _Leave(false);
                else
                {
                    Array.ForEach(_bindings.Values.ToArray(), binding => binding.Packets.Clear());
                    _other = null;
                    _own.Network[COUNT] = SOLO;
                    _State(HOST, SOLO);
                    _Advertise();
                }

                break;
        }
    }

    private void _Deliver(byte channel, byte[] data)
    {
        uint peer = _self == HOST ? CLIENT : HOST;
        Array.ForEach(_bindings.Values.ToArray(), binding =>
        {
            if (binding.Channel != channel || binding.Peer != BROADCAST && binding.Peer != peer ||
                binding.Packets.Count >= MAX_QUEUED) return;

            binding.Packets.Enqueue(data);
            binding.Available.Signal();
        });
    }
}
