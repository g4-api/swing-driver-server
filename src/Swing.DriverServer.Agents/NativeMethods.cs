using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Reads windows and processes through the Windows API.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class NativeMethods
{
    #region *** Constants    ***
    // The longest class name or title that is read; longer ones are cut.
    private const int MaximumText = 512;
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Lists the visible top-level windows of the desktop with their class, title and process.
    /// </summary>
    /// <returns>The windows from front to back.</returns>
    public static unsafe List<(string ClassName, string Title, int ProcessId)> GetVisibleWindows()
    {
        var windows = new List<(string ClassName, string Title, int ProcessId)>();

        // The callback is a function pointer, so the list travels through a handle.
        var handle = GCHandle.Alloc(windows);

        // Free the handle in every case, because a leaked one keeps the list alive for ever.
        try
        {
            _ = SearchWindow(&AddWindow, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return windows;
    }

    /// <summary>
    /// Tells whether a process is a 32-bit process on 64-bit Windows.
    /// </summary>
    /// <param name="processHandle">The handle of the process.</param>
    /// <param name="isWow64">Whether the process is a 32-bit process.</param>
    /// <returns>False when Windows cannot tell.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "IsWow64Process", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TestWow64Process(
        IntPtr processHandle,
        [MarshalAs(UnmanagedType.Bool)] out bool isWow64
    );

    // Receives one window of the enumeration and always asks for the next one.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe int AddWindow(IntPtr window, IntPtr parameter)
    {
        // Skip hidden windows, because AWT keeps helper windows that no user sees.
        if (TestWindowVisible(window) == 0)
        {
            return 1;
        }

        // Read the class, the title and the process into the list of the caller.
        var windows = (List<(string ClassName, string Title, int ProcessId)>)GCHandle.FromIntPtr(parameter).Target;
        var buffer = stackalloc char[MaximumText];
        var classLength = GetClassName(window, buffer, MaximumText);
        var className = new string(buffer, startIndex: 0, classLength);
        var titleLength = GetWindowText(window, buffer, MaximumText);
        var title = new string(buffer, startIndex: 0, titleLength);
        _ = GetWindowThreadProcessId(window, out var processId);
        windows.Add((className, title, processId));

        return 1;
    }

    [LibraryImport("user32.dll", EntryPoint = "EnumWindows")]
    private static unsafe partial int SearchWindow(
        delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> callback,
        IntPtr parameter
    );

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(IntPtr window, char* text, int maximumLength);

    // Windows answers for the owner of the window here, so a window that hangs does not block the call.
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    private static unsafe partial int GetWindowText(IntPtr window, char* text, int maximumLength);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowThreadProcessId(IntPtr window, out int processId);

    [LibraryImport("user32.dll", EntryPoint = "IsWindowVisible")]
    private static partial int TestWindowVisible(IntPtr window);
    #endregion
}
