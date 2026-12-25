using System.Runtime.InteropServices;

namespace WifiManager.Core.Tests;

/// <summary>Vùng nhớ thô ghi theo offset tuyệt đối, độc lập với các struct đang được kiểm thử.</summary>
internal sealed unsafe class NativeBuffer(int size) : IDisposable
{
    public byte* Pointer { get; } = (byte*)NativeMemory.AllocZeroed((nuint)size);

    public NativeBuffer Write<T>(int offset, T value)
        where T : unmanaged
    {
        Assert.InRange(offset, 0, size - sizeof(T));
        *(T*)(Pointer + offset) = value;
        return this;
    }

    public NativeBuffer Write(int offset, ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(new Span<byte>(Pointer + offset, size - offset));
        return this;
    }

    public NativeBuffer WriteText(int offset, string text) => Write(offset, MemoryMarshal.AsBytes(text.AsSpan()));

    /// <summary>DOT11_SSID: độ dài rồi tới 32 byte tên.</summary>
    public NativeBuffer WriteSsid(int offset, string ssid)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(ssid);
        return Write(offset, (uint)bytes.Length).Write(offset + 4, bytes);
    }

    public void Dispose() => NativeMemory.Free(Pointer);
}
