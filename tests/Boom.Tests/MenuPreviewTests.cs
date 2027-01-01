using Boom.Launcher;
using static Boom.Tests.Check;
using static Boom.Launcher.MenuPipe;
using Inbox = System.Collections.Concurrent.BlockingCollection<Boom.Launcher.MenuPipe.Notice>;

namespace Boom.Tests;

internal static class MenuPreviewTests
{
    public static void Transfer()
    {
        const uint top = 0x123456, bottom = 0x987654;
        const int first = 0, side = 1, last = 1;
        using var inbox = new Inbox();
        using var commands = new Inbox();
        var name = Guid.NewGuid().ToString();
        const int timeout = 5000;
        void Expect(Inbox queue, Notice notice)
        {
            Equal(true, queue.TryTake(out var value, timeout));
            Equal(notice, value);
        }

        using var server = Listen(name, inbox.Add);
        using var client = Connect(name, commands.Add);
        var input = new MenuPreview(MenuPreview.HANDHELD);
        input.Main[first] = top;
        input.Pad[^last] = bottom;
        var pair = MenuPreview.Handheld(input.Main, input.Pad);
        input.Main[first] = uint.MinValue;
        input.Pad[^last] = uint.MinValue;
        void CheckPair(MenuPreview preview)
        {
            Equal(true, client.Send(Notice.Windows, preview));
            Expect(inbox, Notice.Windows);
            var received = server.TakePreview()!;
            Equal(preview.Format, received.Format);
            Equal(top, received.Main[first]);
            Equal(bottom, received.Pad[^last]);
            Equal(true, server.TakePreview() == null);
            Equal(true, server.Send(Notice.Activate));
            Expect(commands, Notice.Activate);
        }

        var latest = WindowIcon.Round((x, y) => x < y ? top : bottom);
        Equal(true, client.SendIcon(WindowIcon.LAUNCHER));
        Equal(true, client.SendIcon(latest));
        CheckPair(pair);
        Equal(true, latest.Pixels.SequenceEqual(server.TakeIcon()!.Pixels));
        Equal(true, server.TakeIcon() == null);
        Equal(true, client.SendIcon(WindowIcon.LAUNCHER));
        CheckPair(MenuPreview.Television(pad => (new[] { pad ? bottom : top }, side, side))!);
        Equal(true, MenuPreview.Television(_ => null) == null);
        Equal(true, MenuPreview.Television(pad => pad ? null : (new[] { top }, side, side)) == null);
        Equal(true, MenuPreview.Television(_ => (Array.Empty<uint>(), side, side)) == null);
        const int columns = 2;
        var split = MenuPreview.Television(_ => (new[] { top, bottom }, columns, side))!;
        Equal(top, split.Main[first]);
        Equal(bottom, split.Main[split.MainWidth - last]);
        Equal(top, split.Pad[split.PadWidth]);
        Equal(bottom, split.Pad[^last]);
        Equal(true, client.Send(Notice.Inset));
        Expect(inbox, Notice.Inset);
        Equal(true, WindowIcon.LAUNCHER.Pixels.SequenceEqual(server.TakeIcon()!.Pixels));
        Equal(true, server.TakePreview() == null);
    }
}
