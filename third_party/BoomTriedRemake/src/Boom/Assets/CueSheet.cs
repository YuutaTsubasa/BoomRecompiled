namespace Boom.Remake.Assets;

internal sealed class CueSheet
{
    private readonly AcbCueSheet _sheet;

    public CueSheet(DiscAsset asset)
    {
        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        _sheet = new(stream.GetBuffer().AsMemory(default, (int)stream.Length));
    }

    public IEnumerable<string> Names => _sheet.Names;
    public int? Duration(string cue) => _sheet.Duration(cue);

    public PcmClip Decode(GameDisc disc, string path, string name)
    {
        var item = _sheet.Waves(name).FirstOrDefault() ?? throw new InvalidDataException($"No waves for cue {name}.");
        if (item.Streamed)
            return new AwbBank(disc.Assets.Single(a => a.Path.Equals(Path.ChangeExtension(path, ".awb"), StringComparison.OrdinalIgnoreCase))).Decode(item.Id);

        var memory = _sheet.EmbeddedBank;
        return new AwbBank(new DiscAsset(path, memory.Length, stream => stream.Write(memory.Span))).Decode(item.Id);
    }
}
