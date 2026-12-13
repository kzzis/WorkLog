using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WorkLog.Features.ActivityTracking;

namespace WorkLog.Infrastructure.Win32;

internal sealed class Win32WindowProbe : IWindowProbe
{
    public WindowInfo? GetForegroundWindow()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        if (NativeMethods.GetWindowThreadProcessId(hwnd, out var pid) == 0 || pid == 0) return null;

        string name;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            name = p.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // process gone or inaccessible: unknown
        }

        var sb = new StringBuilder(512);
        var len = NativeMethods.GetWindowTextW(hwnd, sb, sb.Capacity);
        return new WindowInfo(name, len > 0 ? sb.ToString() : "");
    }

    public TimeSpan? GetIdleTime()
    {
        var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
        if (!NativeMethods.GetLastInputInfo(ref info)) return null;
        // 32-bit tick counts wrap every ~49 days; unsigned subtraction handles it.
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
    }
}
