using System.Runtime.InteropServices;

namespace Quanta.Infrastructure.System;

internal readonly record struct PasteTarget(IntPtr Window, IntPtr Focus, uint ProcessId)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr ActiveWindow, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam,
        IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    internal static PasteTarget Capture()
    {
        var hwnd = GetForegroundWindow();
        var thread = GetWindowThreadProcessId(hwnd, out var pid);
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.ActiveWindow != hwnd)
            return new PasteTarget(hwnd, IntPtr.Zero, pid);
        return new PasteTarget(hwnd, info.Focus, pid);
    }

    internal bool Matches(PasteTarget current, uint sequence, uint actual) =>
        Focus != IntPtr.Zero && ProcessId != Environment.ProcessId && this == current && sequence != 0 && sequence == actual;

    // WM_PASTE goes only to the captured control. Never inject a global shortcut.
    internal bool TryPaste(uint sequence) => Matches(Capture(), sequence, GetClipboardSequenceNumber()) &&
        SendMessageTimeout(Focus, 0x0302, IntPtr.Zero, IntPtr.Zero, 0x0002, 300, out _) != IntPtr.Zero;
}
