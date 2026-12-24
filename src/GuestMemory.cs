using System.Runtime.InteropServices;

namespace Boom;

internal static unsafe class GuestMemory
{
    private const ulong ADDRESS_SPACE = 0x1_0000_0000UL;
    private const uint MEM_RESERVE = 0x2000, MEM_COMMIT = 0x1000, PAGE_READ_WRITE = 0x04;
    private const int PROT_NONE = 0, READ_WRITE = 3, PRIVATE_ANONYMOUS = 0x22, NO_FILE = -1;
    private const int SUCCESS = 0;

    [DllImport("kernel32.dll", EntryPoint = "VirtualAlloc", SetLastError = true)]
    private static extern void* _VirtualAlloc(void* address, nuint size, uint type, uint protect);

    [DllImport("libc", EntryPoint = "mmap", SetLastError = true)]
    private static extern nint _Map(nint address, nuint size, int protection, int flags, int fd, nint offset);

    [DllImport("libc", EntryPoint = "mprotect", SetLastError = true)]
    private static extern int _Protect(byte* address, nuint size, int protection);

    public static byte* Reserve()
    {
        if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException("A 64-bit process is required.");

        var size = nuint.CreateChecked(ADDRESS_SPACE);
        if (OperatingSystem.IsWindows())
        {
            var windows = (byte*)_VirtualAlloc(null, size, MEM_RESERVE, PAGE_READ_WRITE);
            if (windows == null) throw new OutOfMemoryException("Could not reserve 4 GiB for guest memory.");

            return windows;
        }

        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Guest memory requires Windows or Linux x64.");

        const int ANY_ADDRESS = 0, FILE_OFFSET = 0, MAP_FAILED = -1;
        var linux = _Map(ANY_ADDRESS, size, PROT_NONE, PRIVATE_ANONYMOUS, NO_FILE, FILE_OFFSET);
        if (linux == MAP_FAILED || linux == ANY_ADDRESS)
            throw new OutOfMemoryException("Could not reserve 4 GiB for guest memory.");

        return (byte*)linux;
    }

    public static void Commit(byte* memory, uint address, uint size)
    {
        const uint EMPTY = 0;
        if (memory == null || size == EMPTY || (ulong)address + size > ADDRESS_SPACE)
            throw new ArgumentOutOfRangeException(nameof(size));

        var offset = address % (uint)Environment.SystemPageSize;
        var mapped = OperatingSystem.IsWindows()
            ? _VirtualAlloc(memory + address, size, MEM_COMMIT, PAGE_READ_WRITE) != null
            : _Protect(memory + (address - offset), (nuint)size + offset, READ_WRITE) == SUCCESS;
        if (!mapped) throw new OutOfMemoryException($"Could not commit guest memory 0x{address:X8}+0x{size:X}.");
    }
}
