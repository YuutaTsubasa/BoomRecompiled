using Boom.Cli;

const string info = "info", archive = "verify-cia";
const string extract = "extract";
const string romFsList = "romfs-ls";
const string rpx = "rpx";
const string symbols = "sym";
const string ppcScan = "ppc-scan";
const string ppcEmit = "ppc-emit";
const string splitBuild = "--split-build";
const string rpl = "rpl";
const string wuxList = "wux-ls";
const string wuxGet = "wux-get";
const string wux = "wux", volume = "rol-volume";
const string addOn = "rol-addon";
const string disassemble = "dis";
const string scan = "scan";
const string romFsFlag = "--romfs";
const string thumbFlag = "--thumb";
const int input = 1, secondary = 2, third = 3, fourth = 4, fifth = 5;
const int hex = 16, defaultCount = 32;

if (args.Length == 0) return Commands.Usage();

return args[0] switch
{
    info => Commands.Info(args[input]),
    archive when args.Length == third => GamePreparation.VerifyArchive(args[input], args[secondary]),
    volume when args.Length == secondary => GamePreparation.PrepareVolume(args[input], null),
    volume when args.Length == fourth => GamePreparation.PrepareVolume(args[input], args[secondary], int.Parse(args[third])),
    extract => Commands.Extract(args[input], args[secondary], args.Contains(romFsFlag)),
    romFsList => Commands.RomFsList(args[input]),
    rpx => WiiuCommands.RpxLoad(args[input]),
    symbols => WiiuCommands.Symbols(args[input], args[secondary..]),
    ppcScan => WiiuCommands.PpcScan(args[input]),
    ppcEmit => WiiuCommands.PpcEmit(args[input], args[secondary], args.Contains(splitBuild)),
    rpl => WiiuCommands.RplInfo(args[input]),
    wuxList => WiiuCommands.List(args[input], args[secondary], args[third], args.Length > fourth ? args[fourth] : null),
    wuxGet => WiiuCommands.Extract(args[input], args[secondary], args[third], args[fourth], args[fifth]),
    wux => Commands.Wux(args[input], args.Length > secondary ? args[secondary] : null),
    addOn when args.Length == secondary => Commands.AddOn(args[input]),
    disassemble => Commands.Disassemble(args[input], Convert.ToUInt32(args[secondary], hex), args.Length > third ? int.Parse(args[third]) : defaultCount, args.Contains(thumbFlag)),
    scan => Commands.Scan(args[input]),
    _ => Commands.Usage(),
};
