using System.Security.Cryptography;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Cli;

internal static partial class Commands
{
    private const int SUCCESS = 0, USAGE_ERROR = 1, DISC_KEY_ERROR = 2;
    private const int EXE_NAME_WIDTH = 8, FILE_SIZE_WIDTH = 12, PARTITION_WIDTH = 24;
    private const int GAME_PARTITION = 0;
    public const string EX_HEADER = "exheader.bin", EXECUTABLE = "code.bin";
    private const char LIST_SEPARATOR = ' ', PATH_SEPARATOR = '/';
    private const string TITLE_ID_FORMAT = "X16";

    public static int Usage()
    {
        Console.Error.WriteLine("""
            boom info <game.cci>                 card image, NCCH, ExHeader summary
            boom extract <game.cci> <dir> [--romfs]
                                                 write exheader.bin, code.bin (decompressed), romfs.txt
            boom romfs-ls <game.cci>             list RomFS files
            boom wux <game.wux> [discKeyHex]     WUX summary; with a key, check the partition table
            boom dis <code.bin> <addr> [count] [--thumb]
            boom rol-addon <dlc-folder-or-wua>   check local Rise of Lyric add-on structure
            boom scan <dir>                      instruction statistics over <dir>/code.bin
            """);
        return USAGE_ERROR;
    }

    public static int AddOn(string path)
    {
        var status = LyricAddOn.Inspect(path);
        Console.WriteLine(status switch
        {
            AddOnStatus.NotFound => "No Rise of Lyric add-on found. Select the extracted DLC folder or WUA.",
            AddOnStatus.WrongGame => "Wrong title or region. Choose the US Rise of Lyric DLC, not the game or update.",
            AddOnStatus.InvalidContent => "Invalid or incomplete Rise of Lyric add-on content or metadata.",
            AddOnStatus.MissingTicket => "Rise of Lyric add-on detected. Missing code/title.tik. Not mounted.",
            AddOnStatus.InvalidTicket => "Rise of Lyric add-on detected. Cannot read the title ticket.",
            AddOnStatus.NoEntries => "Rise of Lyric add-on detected. No content entries in the ticket.",
            _ => "Rise of Lyric add-on structure read. In-game availability not tested."
        });
        return status == AddOnStatus.Loaded ? SUCCESS : USAGE_ERROR;
    }

    public static int Info(string path)
    {
        using var card = new Ncsd(path);
        Console.WriteLine($"media id {card.MediaId:X16}");
        Enumerable.Range(0, card.Partitions.Length).Where(i => card.Partitions[i].Size != 0).ToList()
            .ForEach(i => Console.WriteLine($"partition {i}: offset 0x{card.Partitions[i].Offset:X} size 0x{card.Partitions[i].Size:X}"));
        var ncch = card.OpenPartition(GAME_PARTITION);
        Console.WriteLine($"program {ncch.ProgramId:X16} product {ncch.ProductCode} noCrypto {ncch.NoCrypto}");
        Console.WriteLine($"exefs 0x{ncch.ExeFsOffset:X}+0x{ncch.ExeFsSize:X} romfs 0x{ncch.RomFsOffset:X}+0x{ncch.RomFsSize:X}");
        var ex = ncch.ReadExHeader();
        Console.WriteLine($"title {ex.Title} compressed {ex.CodeCompressed} stack 0x{ex.StackSize:X} bss 0x{ex.BssSize:X}");
        Console.WriteLine($"text {ex.Text}\nro   {ex.ReadOnly}\ndata {ex.Data}");
        Console.WriteLine($"dependencies: {string.Join(LIST_SEPARATOR, ex.Dependencies.Select(d => d.ToString(TITLE_ID_FORMAT)))}");
        Console.WriteLine($"services: {string.Join(LIST_SEPARATOR, ex.ServiceAccess)}");
        var exefs = ncch.OpenExeFs();
        exefs.Files.ToList().ForEach(pair =>
        {
            var (name, (off, size)) = pair;
            Console.WriteLine($"exefs {name,-EXE_NAME_WIDTH} 0x{off:X8} 0x{size:X}");
        });
        return SUCCESS;
    }

    public static int Extract(string path, string dir, bool romfs, bool listFiles = true)
    {
        const string codeName = ".code", manifest = "romfs.txt", assets = "romfs";
        const string listEntry = "{0,12} {1}";
        const int pageBytes = 0x1000;
        Directory.CreateDirectory(dir);
        using var card = new Ncsd(path);
        var ncch = card.OpenPartition(GAME_PARTITION);
        var ex = ncch.ReadExHeader();
        File.WriteAllBytes(Path.Combine(dir, EX_HEADER), ex.Raw);
        var exefs = ncch.OpenExeFs();
        var code = exefs.Read(codeName);
        if (ex.CodeCompressed) code = Blz.Decompress(code);
        File.WriteAllBytes(Path.Combine(dir, EXECUTABLE), code);
        Console.WriteLine($"code.bin {code.Length} bytes sha256 {Convert.ToHexStringLower(SHA256.HashData(code))}");
        var expected = ex.Text.Pages * pageBytes + ex.ReadOnly.Pages * pageBytes + ex.Data.Size;
        Console.WriteLine($"expected text+ro pages+data = {expected}");

        if (!romfs && !listFiles) return SUCCESS;

        var fs = ncch.OpenRomFs();
        var files = fs.Files.ToList();
        using (var list = new StreamWriter(Path.Combine(dir, manifest)))
            files.ForEach(f => list.WriteLine(listEntry, f.Size, f.Path));
        Console.WriteLine($"romfs {files.Count} files, {files.Sum(f => f.Size)} bytes");
        if (!romfs) return SUCCESS;

        files.ForEach(f =>
        {
            var target = Path.Combine(dir, assets + f.Path.Replace(PATH_SEPARATOR, Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = File.Create(target);
            fs.CopyTo(f, output);
        });
        return SUCCESS;
    }

    public static int RomFsList(string path)
    {
        using var card = new Ncsd(path);
        card.OpenPartition(GAME_PARTITION).OpenRomFs().Files.ToList()
            .ForEach(f => Console.WriteLine($"{f.Size,FILE_SIZE_WIDTH} {f.Path}"));
        return SUCCESS;
    }

    public static int Wux(string path, string? discKeyHex)
    {
        using var wux = new WuxImage(path);
        Console.WriteLine($"product {wux.ReadProductCode()}");
        Console.WriteLine($"sector 0x{wux.SectorSize:X}, {wux.SectorCount} sectors ({wux.UniqueSectorCount} unique), WUD size {wux.UncompressedSize}");
        if (discKeyHex is null)
        {
            Console.WriteLine("partition table is encrypted; pass the disc key (32 hex digits) to check it.");
            return SUCCESS;
        }

        var table = wux.TryDecryptPartitionTable(Convert.FromHexString(discKeyHex));
        Console.WriteLine(table is null ? "disc key does NOT match" : "disc key OK (partition table magic found)");
        if (table is null) return DISC_KEY_ERROR;

        WudDisc.ParsePartitions(table).ToList()
            .ForEach(partition => Console.WriteLine($"partition {partition.Name,-PARTITION_WIDTH} offset 0x{partition.Offset:X}"));
        return SUCCESS;
    }
}
