using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace MusicRpc.Utils;
internal static partial class ProcessUtils
{
    public static nint GetModuleBaseAddress(int pid, string moduleName)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            foreach (ProcessModule module in process.Modules)
            {
                if (!module.ModuleName.Equals(moduleName, StringComparison.OrdinalIgnoreCase)) continue;
                return module.BaseAddress;
            }
        }
        catch
        {
        }
        var fallbackHandle = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, false, pid);
        if (fallbackHandle == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }
        try
        {
            var modules = new IntPtr[1024];
            if (EnumProcessModulesEx(fallbackHandle, modules, (uint)(modules.Length * IntPtr.Size), out var cbNeeded, LIST_MODULES_ALL))
            {
                var count = Math.Min(modules.Length, (int)(cbNeeded / IntPtr.Size));
                var buffer = new char[1024];
                for (var i = 0; i < count; i++)
                {
                    var length = GetModuleBaseName(fallbackHandle, modules[i], buffer, (uint)buffer.Length);
                    if (length == 0) continue;
                    var foundModuleName = new string(buffer, 0, (int)length);
                    if (!foundModuleName.Equals(moduleName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (GetModuleInformation(fallbackHandle, modules[i], out var moduleInfo, (uint)Marshal.SizeOf<MODULEINFO>()))
                    {
                        return moduleInfo.lpBaseOfDll;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ERROR] Failed to get modules via Win32 for PID {pid}: {ex.Message}");
        }
        finally
        {
            CloseHandle(fallbackHandle);
        }
        return IntPtr.Zero;
    }
    private const uint LIST_MODULES_ALL = 0x03;
    private const int PROCESS_QUERY_INFORMATION = 0x0400;
    private const int PROCESS_VM_READ = 0x0010;
    [LibraryImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumProcessModulesEx(IntPtr hProcess, [Out] IntPtr[] lphModule, uint cb, out uint lpcbNeeded, uint dwFilterFlag);
    [LibraryImport("psapi.dll", EntryPoint = "GetModuleBaseNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetModuleBaseName(IntPtr hProcess, IntPtr hModule, [Out] char[] lpBaseName, uint nSize);
    [LibraryImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetModuleInformation(IntPtr hProcess, IntPtr hModule, out MODULEINFO lpmodinfo, uint cb);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr OpenProcess(int dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr hObject);
    [StructLayout(LayoutKind.Sequential)]
    private struct MODULEINFO
    {
        public IntPtr lpBaseOfDll;
        public uint SizeOfImage;
        public IntPtr EntryPoint;
    }
}