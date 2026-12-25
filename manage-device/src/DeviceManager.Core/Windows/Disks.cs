using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DeviceManager.Core.Hardware;
using Microsoft.Win32.SafeHandles;

namespace DeviceManager.Core.Windows;

/// <summary>Hỏi thẳng ổ đĩa bằng quyền thường: mở với quyền 0 nên không đọc hay ghi được dữ liệu trên ổ.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Disks
{
    private const uint DeviceProperty = 0, SeekPenaltyProperty = 7, ProtocolProperty = 50;
    private const int Header = 8, ProtocolData = 40, HealthLog = 512, BufferSize = 4096;

    public static IReadOnlyList<DiskHealth> Read()
    {
        var disks = new List<DiskHealth>();
        var buffer = new byte[BufferSize];
        for (var i = 0; i < 32; i++) // Số thứ tự có thể bị hở khi rút ổ.
        {
            using var disk = Native.CreateFileW($@"\\.\PhysicalDrive{i}", 0, Native.ShareAll, 0, Native.OpenExisting, 0, 0);
            if (disk.IsInvalid || !Query(disk, DeviceProperty, buffer)) continue;
            var nameAt = BitConverter.ToInt32(buffer, 16);
            var name = nameAt is > 0 and < BufferSize ? Text(buffer.AsSpan(nameAt)) : "";
            if (name.Length == 0) name = $"Ổ số {i}";
            const int usb = 7, nvme = 17;
            var bus = BitConverter.ToInt32(buffer, 28);
            if (bus == nvme && Query(disk, ProtocolProperty, buffer) && BitConverter.ToInt32(buffer, Header + 16) + Header is var at and > 0 and <= BufferSize - HealthLog)
                disks.Add(DiskHealth.FromNvmeLog(name, buffer.AsSpan(at, HealthLog)));
            else
                disks.Add(new DiskHealth(name, bus == usb ? "Ổ USB" : !Query(disk, SeekPenaltyProperty, buffer) ? "Ổ đĩa" : buffer[8] == 0 ? "SSD" : "Ổ cứng quay (HDD)"));
        }
        return disks;
    }

    private static bool Query(SafeFileHandle disk, uint property, byte[] result)
    {
        Array.Clear(result);
        var request = stackalloc uint[(Header + ProtocolData) / 4];
        new Span<uint>(request, (Header + ProtocolData) / 4).Clear();
        request[0] = property;
        if (property == ProtocolProperty)
            (request[2], request[3], request[4], request[6], request[7]) = (3, 2, 2, ProtocolData, HealthLog); // NVMe, đọc trang nhật ký số 2.
        fixed (byte* output = result)
            return Native.DeviceIoControl(disk, Native.IoctlStorageQueryProperty, request, Header + ProtocolData, output, BufferSize, out _, 0);
    }

    private static string Text(ReadOnlySpan<byte> bytes) => System.Text.Encoding.ASCII.GetString(bytes[..Math.Max(0, bytes.IndexOf((byte)0))]).Trim();
}
