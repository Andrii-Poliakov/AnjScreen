using System.Runtime.InteropServices;

namespace AnjScreen.Interop;

/// <summary>Moves files and folders to the Recycle Bin (never deletes them for good).</summary>
internal static class RecycleBin
{
    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public nint hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public nint hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
#pragma warning disable SYSLIB1054 // The struct holds strings, which source-generated interop does not marshal.
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT operation);
#pragma warning restore SYSLIB1054

    /// <summary>True if every path went to the Recycle Bin.</summary>
    public static bool Send(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return true;
        }

        var operation = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            // A list of full paths, each ending in \0, and the list ending in an extra \0.
            pFrom = string.Join('\0', paths.Select(Path.GetFullPath)) + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        return SHFileOperation(ref operation) == 0 && operation.fAnyOperationsAborted == 0 && !paths.Any(p => File.Exists(p) || Directory.Exists(p));
    }
}
