using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AntigravityHub.Services;

/// <summary>
/// Captures interactive TUI screen output from a Windows console process inside an invisible
/// <c>conhost.exe</c> session without flashing a visible console window.
/// </summary>
internal static class ConPtyRunner
{
    private const uint CreateNewConsole = 0x00000010;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint StartfUseShowWindow = 0x00000001;
    private const short SwHide = 0;

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    private static readonly object ConsoleAttachLock = new();

    public static bool HasConsoleWindow() => GetConsoleWindow() != IntPtr.Zero;

    public static string CaptureUntilMatch(
        string executablePath,
        string workingDirectory,
        IReadOnlyDictionary<string, string> envOverrides,
        IReadOnlyList<string> stopNeedles,
        double timeoutSeconds = 10.0,
        short cols = 160,
        short rows = 35)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            return string.Empty;

        var envBlock = BuildUnicodeEnvironmentBlock(envOverrides);
        var si = new STARTUPINFO
        {
            cb = Marshal.SizeOf<STARTUPINFO>(),
            dwFlags = StartfUseShowWindow,
            wShowWindow = SwHide
        };

        var cmdLine = $"\"{executablePath}\"";
        if (!CreateProcessW(
                null,
                cmdLine,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                CreateNewConsole | CreateUnicodeEnvironment,
                envBlock,
                workingDirectory,
                ref si,
                out var pi))
        {
            return string.Empty;
        }

        CloseHandle(pi.hThread);
        var pid = (int)pi.dwProcessId;
        var lastSnapshot = string.Empty;

        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(Math.Max(1.0, timeoutSeconds));
            while (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(250);

                var snapshot = ReadHiddenConsoleScreen(pi.dwProcessId, cols, rows);
                if (!string.IsNullOrWhiteSpace(snapshot))
                {
                    lastSnapshot = snapshot;
                    foreach (var needle in stopNeedles)
                    {
                        if (!string.IsNullOrEmpty(needle)
                            && snapshot.Contains(needle, StringComparison.OrdinalIgnoreCase))
                        {
                            return snapshot;
                        }
                    }
                }

                if (HasProcessExited(pi.hProcess))
                    break;
            }
        }
        finally
        {
            KillProcessTreeQuietly(pid);
            CloseHandle(pi.hProcess);
        }

        return lastSnapshot;
    }

    private static string ReadHiddenConsoleScreen(uint pid, short maxCols, short maxRows)
    {
        lock (ConsoleAttachLock)
        {
            // Only attach when this process does not currently own a console window.
            if (GetConsoleWindow() != IntPtr.Zero)
                FreeConsole();

            if (!AttachConsole(pid))
                return string.Empty;

            var hConOut = InvalidHandleValue;
            try
            {
                hConOut = CreateFileW(
                    "CONOUT$",
                    GenericRead | GenericWrite,
                    FileShareRead | FileShareWrite,
                    IntPtr.Zero,
                    OpenExisting,
                    0,
                    IntPtr.Zero);

                if (hConOut == InvalidHandleValue || hConOut == IntPtr.Zero)
                    return string.Empty;

                if (!GetConsoleScreenBufferInfo(hConOut, out var csbi))
                    return string.Empty;

                int width = Math.Clamp((int)csbi.dwSize.X, 40, Math.Max((int)maxCols, 80));
                int topRow = Math.Max(0, (int)csbi.srWindow.Top);
                int bottomRow = Math.Max(topRow, (int)csbi.srWindow.Bottom);
                int rowCount = Math.Min(bottomRow - topRow + 1, Math.Max((int)maxRows, 35));

                var sb = new StringBuilder();
                var buffer = new char[width];
                for (int i = 0; i < rowCount; i++)
                {
                    var coord = new COORD { X = 0, Y = (short)(topRow + i) };
                    if (ReadConsoleOutputCharacterW(hConOut, buffer, (uint)width, coord, out var charsRead)
                        && charsRead > 0)
                    {
                        int count = (int)Math.Min(charsRead, (uint)buffer.Length);
                        var line = new string(buffer, 0, count).TrimEnd();
                        if (line.Length > 0)
                            sb.AppendLine(line);
                    }
                }
                return sb.ToString();
            }
            finally
            {
                if (hConOut != InvalidHandleValue && hConOut != IntPtr.Zero)
                    CloseHandle(hConOut);
                FreeConsole();
            }
        }
    }

    private static string BuildUnicodeEnvironmentBlock(IReadOnlyDictionary<string, string> envOverrides)
    {
        var merged = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string k && entry.Value is string v && !string.IsNullOrEmpty(k))
                merged[k] = v;
        }
        foreach (var kv in envOverrides)
        {
            if (!string.IsNullOrEmpty(kv.Key))
                merged[kv.Key] = kv.Value;
        }

        var sb = new StringBuilder();
        foreach (var kv in merged)
        {
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        }
        sb.Append('\0');
        return sb.ToString();
    }

    private static bool HasProcessExited(IntPtr hProcess)
        => WaitForSingleObject(hProcess, 0) == 0;

    private static void KillProcessTreeQuietly(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public uint dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COORD
    {
        public short X;
        public short Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SMALL_RECT
    {
        public short Left;
        public short Top;
        public short Right;
        public short Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CONSOLE_SCREEN_BUFFER_INFO
    {
        public COORD dwSize;
        public COORD dwCursorPosition;
        public ushort wAttributes;
        public SMALL_RECT srWindow;
        public COORD dwMaximumWindowSize;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        string lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        [MarshalAs(UnmanagedType.LPWStr)] string lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleScreenBufferInfo(
        IntPtr hConsoleOutput,
        out CONSOLE_SCREEN_BUFFER_INFO lpConsoleScreenBufferInfo);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ReadConsoleOutputCharacterW(
        IntPtr hConsoleOutput,
        [Out] char[] lpCharacter,
        uint nLength,
        COORD dwReadCoord,
        out uint lpNumberOfCharsRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
