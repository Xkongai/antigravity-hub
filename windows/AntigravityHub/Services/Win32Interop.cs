using System.Runtime.InteropServices;
using System.Windows;
using AntigravityHub.Models;

namespace AntigravityHub.Services;

public static class Win32Interop
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int MA_NOACTIVATE = 3;
    public const int SW_RESTORE = 9;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const int ProcessCommandLineInformation = 60;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle,
        int processInformationClass,
        IntPtr processInformation,
        uint processInformationLength,
        out uint returnLength);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachConsole(int dwProcessId);

    public static void ApplyNoActivateToolWindow(IntPtr hwnd)
    {
        var exStyle = GetWindowLongPtrCompat(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        SetWindowLongPtrCompat(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));
    }

    private static IntPtr GetWindowLongPtrCompat(IntPtr hwnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, nIndex) : new IntPtr(GetWindowLong32(hwnd, nIndex));

    private static IntPtr SetWindowLongPtrCompat(IntPtr hwnd, int nIndex, IntPtr newVal) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hwnd, nIndex, newVal) : new IntPtr(SetWindowLong32(hwnd, nIndex, newVal.ToInt32()));

    public static Win32Rect? GetWindowBoundsPx(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var rect, Marshal.SizeOf<RECT>()) == 0
            && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            return new Win32Rect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
        if (GetWindowRect(hwnd, out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            return new Win32Rect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
        return null;
    }

    public static (double scaleX, double scaleY) GetScaleForMonitor(IntPtr hMonitor)
    {
        if (hMonitor != IntPtr.Zero)
        {
            try
            {
                if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out var dpiX, out var dpiY) == 0 && dpiX > 0 && dpiY > 0)
                {
                    return (dpiX / 96.0, dpiY / 96.0);
                }
            }
            catch
            {
                // Fallback for older systems
            }
        }
        return (1.0, 1.0);
    }

    public static (double scaleX, double scaleY) GetScaleForPoint(int pxX, int pxY)
    {
        var hMon = MonitorFromPoint(new POINT { X = pxX, Y = pxY }, MONITOR_DEFAULTTONEAREST);
        return GetScaleForMonitor(hMon);
    }

    public static Rect GetWorkAreaDipsForPoint(int pxX, int pxY)
    {
        var hMon = MonitorFromPoint(new POINT { X = pxX, Y = pxY }, MONITOR_DEFAULTTONEAREST);
        return GetWorkAreaDipsForMonitor(hMon);
    }

    public static Rect GetWorkAreaDipsForCursor()
    {
        if (GetCursorPos(out var pt))
        {
            return GetWorkAreaDipsForPoint(pt.X, pt.Y);
        }
        return SystemParameters.WorkArea;
    }

    public static Rect GetWorkAreaDipsForWindow(IntPtr hwnd)
    {
        var hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        return GetWorkAreaDipsForMonitor(hMon);
    }

    private static Rect GetWorkAreaDipsForMonitor(IntPtr hMon)
    {
        if (hMon != IntPtr.Zero)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(hMon, ref mi))
            {
                var (sx, sy) = GetScaleForMonitor(hMon);
                var w = (mi.rcWork.Right - mi.rcWork.Left) / sx;
                var h = (mi.rcWork.Bottom - mi.rcWork.Top) / sy;
                return new Rect(mi.rcWork.Left / sx, mi.rcWork.Top / sy, w, h);
            }
        }
        return SystemParameters.WorkArea;
    }

    /// <summary>
    /// Reads the command line of a same-user process without spawning WMI/PowerShell.
    /// </summary>
    public static string? TryGetProcessCommandLine(int pid)
    {
        var hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess == IntPtr.Zero) return null;

        try
        {
            uint size = 4096;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    var status = NtQueryInformationProcess(hProcess, ProcessCommandLineInformation, buffer, size, out var needed);
                    if (status == 0)
                    {
                        var us = Marshal.PtrToStructure<UNICODE_STRING>(buffer);
                        if (us.Buffer == IntPtr.Zero || us.Length == 0) return string.Empty;
                        return Marshal.PtrToStringUni(us.Buffer, us.Length / 2);
                    }

                    // STATUS_INFO_LENGTH_MISMATCH (0xC0000004) or STATUS_BUFFER_TOO_SMALL (0xC0000023)
                    unchecked
                    {
                        if ((status == (int)0xC0000004 || status == (int)0xC0000023) && needed > size && needed <= 1_048_576)
                        {
                            size = needed;
                            continue;
                        }
                    }
                    return null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(hProcess);
        }
    }
}
