using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Urar.Data;

/// <summary>
/// Finds the program file of a running process. Windows' limited-information query works for many games that
/// the normal .NET call refuses (for example ones protected by anti-cheat), so it is tried first.
/// </summary>
internal static class ProcessPaths
{
    private const uint QueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr handle, uint flags, StringBuilder text, ref int size);

    /// <summary>The program's full path, or null when it cannot be read.</summary>
    public static string? TryGet(Process process)
    {
        if (OperatingSystem.IsWindows())
        {
            var handle = OpenProcess(QueryLimitedInformation, false, process.Id);
            if (handle != IntPtr.Zero)
            {
                try
                {
                    var text = new StringBuilder(1024);
                    var size = text.Capacity;
                    if (QueryFullProcessImageName(handle, 0, text, ref size))
                    {
                        return text.ToString();
                    }
                }
                finally
                {
                    CloseHandle(handle);
                }
            }
        }

        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
