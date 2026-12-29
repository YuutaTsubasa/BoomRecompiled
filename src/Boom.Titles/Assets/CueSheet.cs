namespace Boom.Titles.Assets;

internal sealed class CueSheet
{
    private const int EMPTY = 0;
    internal const int MAX_PREVIEW_BYTES = 16 * 1024 * 1024;
    private const string BANK_EXTENSION = ".awb";
    private readonly AcbCueSheet _sheet;

    public CueSheet(DiscAsset asset)
    {
        if (asset.Bytes > MAX_PREVIEW_BYTES) throw new InvalidDataException("Title cue sheet is too large.");

        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        _sheet = new(stream.GetBuffer().AsMemory(EMPTY, (int)stream.Length));
    }

    public PcmClip Decode(GameDisc disc, string path, string name, Func<ReadOnlyMemory<byte>, short[]> decode)
    {
        var waves = _sheet.Waves(name);
        if (waves.Count == EMPTY) throw new InvalidDataException($"No waves for cue {name}.");

        var item = waves.First();
        if (item.Streamed)
            return new AwbBank(disc.Find(Path.ChangeExtension(path, BANK_EXTENSION))).Decode(item.Id, decode);

        var memory = _sheet.EmbeddedBank;
        return new AwbBank(new DiscAsset(path, memory.Length, stream => stream.Write(memory.Span))).Decode(item.Id, decode);
    }
}
