using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DeviceManager.Core.Storage;

namespace DeviceManager.Core.Windows;

/// <summary>
/// Đọc cả thư mục trong một lần gọi, có định danh tệp và dung lượng cấp phát mà không phải mở từng tệp.
/// Vì vậy tệp đám mây không bao giờ bị tải về.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsLister : IDirectoryLister
{
    private const uint Directory = 0x10, ReparsePoint = 0x400, Offline = 0x1000, RecallOnOpen = 0x40000, RecallOnAccess = 0x400000;
    private const uint NameSurrogate = 0x20000000; // Junction, symlink, điểm gắn ổ.
    private const int BufferSize = 64 * 1024;
    private readonly ManagedLister _fallback = new();

    public IEnumerable<RawEntry> List(string folder)
    {
        using var handle = Native.CreateFileW(Native.LongPath(folder), Native.FileListDirectory, Native.ShareAll, 0, Native.OpenExisting, Native.BackupSemantics, 0);
        if (handle.IsInvalid) throw Error(Marshal.GetLastPInvokeError(), folder);

        var entries = new List<RawEntry>();
        var buffer = (byte*)NativeMemory.Alloc(BufferSize);
        try
        {
            while (Native.GetFileInformationByHandleEx(handle, Native.FileIdBothDirectoryInfo, buffer, BufferSize)) Read(buffer, entries);
            return Marshal.GetLastPInvokeError() switch
            {
                18 or 2 => entries, // Hết mục.
                // Hệ tệp hoặc ổ mạng không có kiểu truy vấn này: dùng cách thường, chấp nhận thiếu định danh tệp.
                1 or 50 or 87 or 124 when entries.Count == 0 => _fallback.List(folder),
                var error => throw Error(error, folder),
            };
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    /// <summary>Quét không đi theo liên kết, nên chỉ cần giải lối tắt ở thư mục gốc. Ổ mạng giữ nguyên tên người dùng đã chọn.</summary>
    public string Resolve(string folder)
    {
        using var handle = Native.CreateFileW(Native.LongPath(Path.GetFullPath(folder)), 0, Native.ShareAll, 0, Native.OpenExisting, Native.BackupSemantics, 0);
        if (handle.IsInvalid) return folder;
        var name = new char[32768];
        int length;
        fixed (char* p = name) length = (int)Native.GetFinalPathNameByHandleW(handle, p, (uint)name.Length, 0);
        return length > 6 && length < name.Length && name[5] == ':' ? new string(name, 4, length - 4) : folder; // Bỏ tiền tố \\?\.
    }

    // FILE_ID_BOTH_DIR_INFO
    private static void Read(byte* item, List<RawEntry> entries)
    {
        while (true)
        {
            var name = new string((char*)(item + 104), 0, *(int*)(item + 60) / 2);
            if (name is not ("." or ".."))
            {
                var attributes = *(uint*)(item + 56);
                var tag = (attributes & ReparsePoint) != 0 ? *(uint*)(item + 64) : 0;
                var cloudOnly = (attributes & (Offline | RecallOnOpen | RecallOnAccess)) != 0;
                var kind = (tag & NameSurrogate) != 0 ? EntryKind.Link : cloudOnly ? EntryKind.CloudOnly
                    : (attributes & Directory) != 0 ? EntryKind.Folder : EntryKind.File;
                entries.Add(new RawEntry(name, kind, *(long*)(item + 40), *(long*)(item + 48), Time(*(long*)(item + 24)), *(ulong*)(item + 96)));
            }
            var next = *(uint*)item;
            if (next == 0) return;
            item += next;
        }
    }

    public static DateTime Time(long fileTime) => fileTime is > 0 and < 2650467743999999999 ? DateTime.FromFileTimeUtc(fileTime) : default;

    private static Exception Error(int code, string folder)
    {
        var message = new Win32Exception(code).Message;
        return code switch
        {
            5 => new UnauthorizedAccessException(message),
            2 or 3 => new DirectoryNotFoundException(message),
            _ => new IOException($"{message} ({folder})"),
        };
    }
}
