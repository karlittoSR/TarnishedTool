//

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TarnishedTool.Utilities
{
    /// <summary>
    /// Keeps an overlay drawn on top of the game out of the game's way: while the game is
    /// the foreground window, the overlay lets every mouse click through to the game, so a
    /// click on it can no longer take the focus away from the game. When another window is
    /// in front (the tool, the desktop), the overlay takes clicks again and can be dragged.
    /// Also makes the overlay open without taking the focus.
    /// </summary>
    public sealed class GameOverlayInput
    {
        private const string GameProcessName = "eldenring";

        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x20;
        private const uint EventSystemForeground = 0x0003;
        private const uint WinEventOutOfContext = 0x0000;

        private delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject,
            int idChild, uint eventThread, uint eventTime);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
            WinEventProc callback, uint processId, uint threadId, uint flags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        private readonly Window _window;
        // Held in a field: the native hook calls it for as long as the window lives.
        private readonly WinEventProc _onForegroundChanged;
        private IntPtr _hwnd;
        private IntPtr _hook;

        private GameOverlayInput(Window window)
        {
            _window = window;
            _onForegroundChanged = (_, _, foreground, _, _, _, _) => Update(foreground);

            window.ShowActivated = false;
            window.SourceInitialized += OnSourceInitialized;
            window.Closed += OnClosed;
        }

        /// <summary>Call from the overlay's constructor.</summary>
        public static void Attach(Window window) => _ = new GameOverlayInput(window);

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(_window).Handle;
            // Out of context: the callback runs on this (UI) thread, through its message loop.
            _hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero,
                _onForegroundChanged, 0, 0, WinEventOutOfContext);
            Update(User32.GetForegroundWindow());
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }

        private void Update(IntPtr foreground)
        {
            if (_hwnd == IntPtr.Zero) return;

            long style = GetWindowLongPtr(_hwnd, GwlExStyle).ToInt64();
            long wanted = IsGameWindow(foreground) ? style | WsExTransparent : style & ~WsExTransparent;
            if (wanted != style) SetWindowLongPtr(_hwnd, GwlExStyle, new IntPtr(wanted));
        }

        private static bool IsGameWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            User32.GetWindowThreadProcessId(hwnd, out uint processId);
            try
            {
                using var process = Process.GetProcessById((int)processId);
                return string.Equals(process.ProcessName, GameProcessName, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                // The process exited in the meantime.
                return false;
            }
        }
    }
}
