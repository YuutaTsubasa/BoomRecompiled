using System.Runtime.InteropServices;
using static Boom.Ctr.BotLobby;

namespace Boom.Ctr;

internal sealed partial class BotRaceService
{
    private const int SHUTDOWN = 3, EJECT = 5, ATTRIBUTES = 7, DESTROY = 8, DISCONNECT = 10, STATUS = 11;
    private const int GET_NODE = 13, SEARCH = 15, SET_APP = 16, GET_APP = 17, BIND = 18, UNBIND = 19;
    private const int PULL = 20, SET_CHANNEL = 21, SEND = 23, GET_CHANNEL = 26, INIT = 27, CREATE = 29;
    private const int CONNECT = 30, SCAN_NODES = 31, SET_FLAGS = 33;
    private const int SIZE_PARAM = 1, ID_PARAM = 1, DESTINATION = 2, CHANNEL_PARAM = 3, PEER_PARAM = 4;
    private const int INPUT = 3, RECEIVE_LIMIT = 3, SEND_LENGTH = 5, SEND_BUFFER = 8;
    private const int COMM_PARAM = 15, SUB_PARAM = 16, EVENT_PARAM = 18, BUFFER_PARAM = 20;
    private const int NODE_START = 2 * sizeof(uint), CAPACITY = 65536;

    public override void Handle(IpcRequest r)
    {
        lock (_gate) _Command(r);
    }

    private void _Command(IpcRequest r)
    {
        switch (r.Command)
        {
            case INIT:
                _changes = new(ONCE);
                _changed = NONE;
                M.Span(r.Buffer + NODE_START, NODE_ID).CopyTo(_local);
                _local[0] = SecondPlayer ? CLIENT : HOST;
                r.Reply(SUCCESS, null, [Kernel.Add(_changes)]);
                return;
            case SET_CHANNEL or SET_FLAGS or ATTRIBUTES: break;
            case SHUTDOWN or DISCONNECT or DESTROY or EJECT:
                _Leave(true);
                break;
            case CREATE:
                _own = new();
                _own.Create(M.Span(r[INPUT], NETWORK), _local);
                _seen = null;
                _State(HOST, SOLO);
                _Advertise();
                break;
            case SEARCH:
                _Search(r);
                return;
            case SCAN_NODES:
                var nodes = new byte[NODE * NODES];
                _seen?.Host.CopyTo(nodes, NONE);
                r.ReplyStatic([], nodes);
                return;
            case CONNECT:
                _Connect(r);
                return;
            case STATUS:
                r.Ok(Status(_self, _mask, _changed));
                _changed = NONE;
                return;
            case GET_NODE:
                _Node(r);
                return;
            case SET_APP:
                _SetApp(r);
                return;
            case GET_APP:
                _GetApp(r);
                return;
            case GET_CHANNEL:
                r.Ok((_own ?? _seen)?.Network[CHANNEL] ?? NONE);
                return;
            case BIND:
                var binding = new Binding((byte)r[CHANNEL_PARAM], (ushort)r[PEER_PARAM]);
                _bindings[r[ID_PARAM]] = binding;
                r.Reply(SUCCESS, null, [Kernel.Add(binding.Available)]);
                return;
            case UNBIND:
                _bindings.Remove(r[ID_PARAM]);
                break;
            case SEND:
                r.Reply(_Send(r) ? Kernel.OK : BUSY);
                return;
            case PULL:
                _Pull(r);
                return;
            default: Unknown(r); return;
        }

        r.Ok();
    }

    private void _Search(IpcRequest r)
    {
        var capacity = r[SIZE_PARAM];
        var address = r[BUFFER_PARAM];
        if (capacity > CAPACITY || address == 0) { r.Reply(BUSY); return; }

        if (_seen == null) _wire?.Send([(byte)Kind.Discover]);
        var room = _seen?.Matches(r[COMM_PARAM], r[SUB_PARAM]) == true ? _seen : null;
        var result = Scan((int)capacity, room);
        result.CopyTo(M.Span(address, result.Length));
        Kernel.Get<KEvent>(r[EVENT_PARAM])?.Signal();
        r.Ok();
    }

    private bool _Send(IpcRequest r)
    {
        if (_wire == null || _mask != BOTH || r[SEND_LENGTH] > BotWire.MAX_PACKET - DATA ||
            (ushort)r[DESTINATION] != BROADCAST && (ushort)r[DESTINATION] != (_self == HOST ? CLIENT : HOST)) return false;

        return _wire.Send([(byte)Kind.Send, (byte)r[CHANNEL_PARAM], .. M.Span(r[SEND_BUFFER], (int)r[SEND_LENGTH])]);
    }

    private void _Pull(IpcRequest r)
    {
        if (!_bindings.TryGetValue(r[ID_PARAM], out var binding) || !binding.Packets.TryDequeue(out var packet))
        {
            r.ReplyStatic([NONE, NONE], []);
            return;
        }

        if (binding.Packets.Count > 0) binding.Available.Signal();
        var length = Math.Min(r[RECEIVE_LIMIT], (uint)packet.Length);
        r.ReplyStatic([length, _self == HOST ? CLIENT : HOST], packet.AsSpan(NONE, (int)length));
    }

    private void _Connect(IpcRequest r)
    {
        if (_wire == null || _seen == null || _closed || !_wire.Send([(byte)Kind.Join, .. _seen.Network, .. _local]))
        {
            r.Reply(BUSY);
            return;
        }

        _joining = true;
        const int connectMs = 3000;
        Monitor.Wait(_gate, connectMs);
        if (_joining) _Leave(true);
        r.Reply(_self == CLIENT ? Kernel.OK : BUSY);
    }

    private void _Node(IpcRequest r)
    {
        var id = (ushort)r[ID_PARAM];
        var node = id == _self ? _local : _other;
        if (node == null || id is not (HOST or CLIENT)) r.Reply(Kernel.NOT_FOUND);
        else
        {
            node[NODE_ID] = (byte)id;
            r.Ok(MemoryMarshal.Cast<byte, uint>(node.AsSpan()).ToArray());
        }
    }

    private void _SetApp(IpcRequest r)
    {
        if (_own != null && r[SIZE_PARAM] <= MAX_APP)
        {
            var size = (byte)r[SIZE_PARAM];
            _own.Network[APP_SIZE] = size;
            M.Span(r[INPUT], size).CopyTo(_own.Network.AsSpan(APP));
            _Advertise();
        }

        r.Ok();
    }

    private void _GetApp(IpcRequest r)
    {
        var room = _own ?? _seen;
        var count = Math.Min(r[SIZE_PARAM], Math.Min(room?.Network[APP_SIZE] ?? NONE, (byte)MAX_APP));
        r.ReplyStatic([count], room == null ? [] : room.Network.AsSpan(APP, (int)count));
    }
}
