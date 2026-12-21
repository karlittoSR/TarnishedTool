//

using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using TarnishedTool.Utilities;

namespace TarnishedTool.Views.Windows;

public class TopmostWindow : Window
{
    private const string GameProcessName = "eldenring";

    protected void AlwaysOnTopCheckBox_Checked(object sender, RoutedEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        User32.SetTopmost(hwnd);
    }

    protected void AlwaysOnTopCheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        User32.RemoveTopmost(hwnd);
    }

    // Closing a window hands the focus to another window of the tool, not to the game.
    // Hotkeys only fire while the game is in front, and the game takes a moment to accept
    // input again once it is clicked back into, so the next action seemed to hang.
    // Call from OnClosing, while this window still holds the focus: only a window the
    // user is closing is active, so a close caused by the tool shutting down does nothing.
    protected void ReturnFocusToGame()
    {
        if (!IsActive) return;

        Process[] processes = Process.GetProcessesByName(GameProcessName);
        try
        {
            foreach (var process in processes)
            {
                IntPtr hwnd = process.MainWindowHandle;
                if (hwnd == IntPtr.Zero) continue;

                if (User32.IsIconic(hwnd)) User32.ShowWindow(hwnd, User32.SwRestore);
                User32.SetForegroundWindow(hwnd);
                return;
            }
        }
        catch
        {
            // The game may exit while this runs; the focus then simply stays where it is.
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
