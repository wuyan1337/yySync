using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
namespace MusicRpc.Win32Api;
internal static class Memory
{
    private static readonly Dictionary<(int, nint), (nint pStart, byte[] memory)> ModuleCache = new();
    private static readonly Lock CacheLock = new();
    private const int MaxCodeSectionBytes = 512 * 1024 * 1024;
    public static bool FindPattern(string pattern, int processId, nint moduleBaseAddress, out nint pointer)
    {
        pointer = nint.Zero;
        (nint pStart, byte[] memoryBlock) cacheEntry;
        lock (CacheLock)
        {
            if (!ModuleCache.TryGetValue((processId, moduleBaseAddress), out cacheEntry))
            {
                if (!TryReadCodeSection(processId, moduleBaseAddress, out cacheEntry)) return false;
                ModuleCache[(processId, moduleBaseAddress)] = cacheEntry;
            }
        }
        pointer = FindPattern(pattern, cacheEntry.pStart, cacheEntry.memoryBlock);
        return pointer != nint.Zero;
    }
    public static void ClearModuleCache()
    {
        lock (CacheLock)
        {
            ModuleCache.Clear();
        }
    }
    private static bool TryReadCodeSection(int processId, nint moduleBaseAddress,
        out (nint pStart, byte[] memoryBlock) section)
    {
        section = default;
        try
        {
            using var memory = new ProcessMemory(processId);
            var ntOffset = memory.ReadInt32(moduleBaseAddress, 0x3C);
            var ntHeader = moduleBaseAddress + ntOffset;
            var fileHeader = ntHeader + 4;
            var optHeader = fileHeader + 20;
            var sectionSize = memory.ReadInt16(fileHeader, 16);
            var sections = memory.ReadInt16(ntHeader, 6);
            if (sections is <= 0 or > 96) return false;
            var cursor = optHeader + sectionSize;
            for (var i = 0; i < sections; i++)
            {
                if (memory.ReadInt64(cursor) == 0x747865742E)
                {
                    var pOffset = memory.ReadInt32(cursor, 12);
                    var pSize = memory.ReadInt32(cursor, 8);
                    if (pSize is <= 0 or > MaxCodeSectionBytes) return false;
                    var pStart = moduleBaseAddress + pOffset;
                    if (!memory.TryReadRegion(pStart, pSize, out var block)) return false;
                    section = (pStart, block);
                    return true;
                }
                cursor += 40;
            }
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }
    internal static nint FindPattern(string pattern, nint pStart, byte[] memoryBlock)
    {
        if (string.IsNullOrEmpty(pattern) || pStart == nint.Zero || memoryBlock.Length == 0)
        {
            return nint.Zero;
        }
        var patternBytes = ParseSignature(pattern);
        var firstByte = patternBytes[0];
        var lastStart = memoryBlock.Length - patternBytes.Length;
        for (var i = 0; i <= lastStart; i++)
        {
            if (firstByte != 0xFFFF)
            {
                i = Array.IndexOf(memoryBlock, (byte)firstByte, i, lastStart - i + 1);
                if (i == -1)
                {
                    break;
                }
            }
            var found = true;
            for (var j = 1; j < patternBytes.Length; j++)
            {
                if (patternBytes[j] == 0xFFFF || patternBytes[j] == memoryBlock[i + j]) continue;
                found = false;
                break;
            }
            if (found)
            {
                return nint.Add(pStart, i);
            }
        }
        return nint.Zero;
    }
    private static ushort[] ParseSignature(string signature)
    {
        var bytesStr = signature.Split(' ');
        var bytes = new ushort[bytesStr.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            var str = bytesStr[i];
            if (str.Contains('?'))
            {
                bytes[i] = 0xFFFF;
            }
            else
            {
                bytes[i] = Convert.ToByte(str, 16);
            }
        }
        return bytes;
    }
}
internal sealed partial class ProcessMemory(nint process) : IDisposable
{
    private bool _disposed;
    public int ProcessId { get; }
    public ProcessMemory(int processId) : this(OpenProcess(
        0x0010,
        false, 
        processId))
    {
        ProcessId = processId;
    }
    public void Dispose()
    {
        if (_disposed) return;
        if (process != IntPtr.Zero)
        {
            CloseHandle(process);
        }
        _disposed = true;
    }
    public bool TryRead(IntPtr address, Span<byte> destination)
    {
        if (process == IntPtr.Zero || destination.IsEmpty) return false;
        return ReadProcessMemory(process, address, ref MemoryMarshal.GetReference(destination), destination.Length,
                   out var bytesRead) && bytesRead == destination.Length;
    }
    public byte[] ReadBytes(IntPtr offset, int length)
    {
        if (length <= 0) return [];
        var result = new byte[length];
        if (!TryRead(offset, result))
        {
            Array.Clear(result);
        }
        return result;
    }
    public bool TryReadRegion(IntPtr address, int length, out byte[] data)
    {
        const int chunkSize = 1 << 20;
        const int pageSize = 4096;
        data = new byte[length];
        var readAnything = false;
        for (var offset = 0; offset < length; offset += chunkSize)
        {
            var size = Math.Min(chunkSize, length - offset);
            if (TryRead(address + offset, data.AsSpan(offset, size)))
            {
                readAnything = true;
                continue;
            }
            for (var page = 0; page < size; page += pageSize)
            {
                var pageLength = Math.Min(pageSize, size - page);
                if (TryRead(address + offset + page, data.AsSpan(offset + page, pageLength)))
                {
                    readAnything = true;
                }
            }
        }
        return readAnything;
    }
    public float ReadFloat(IntPtr address, int offset = 0)
        => BitConverter.ToSingle(ReadBytes(IntPtr.Add(address, offset), 4), 0);
    public double ReadDouble(IntPtr address, int offset = 0)
        => BitConverter.ToDouble(ReadBytes(IntPtr.Add(address, offset), 8), 0);
    public long ReadInt64(IntPtr address, int offset = 0)
        => BitConverter.ToInt64(ReadBytes(IntPtr.Add(address, offset), 8), 0);
    public ulong ReadUInt64(IntPtr address, int offset = 0)
        => BitConverter.ToUInt64(ReadBytes(IntPtr.Add(address, offset), 8), 0);
    public short ReadInt16(IntPtr address, int offset = 0)
        => BitConverter.ToInt16(ReadBytes(IntPtr.Add(address, offset), 2), 0);
    public int ReadInt32(IntPtr address, int offset = 0)
        => BitConverter.ToInt32(ReadBytes(IntPtr.Add(address, offset), 4), 0);
    public uint ReadUInt32(IntPtr address, int offset = 0)
        => BitConverter.ToUInt32(ReadBytes(IntPtr.Add(address, offset), 4), 0);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReadProcessMemory(
        IntPtr hProcess,
        IntPtr lpBaseAddress,
        ref byte lpBuffer,
        nint nSize,
        out nint lpNumberOfBytesRead);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(
        int dwDesiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
        int dwProcessId);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);
}