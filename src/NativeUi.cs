using System;
using System.Runtime.InteropServices;

namespace Pult
{
    internal static class NativeUi
    {
        private const int EM_SETCUEBANNER = 0x1501;
        private const int SW_RESTORE = 9;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        public static void SetCue(System.Windows.Forms.TextBox box, string cue)
        {
            if (box == null || box.IsDisposed || !box.IsHandleCreated || string.IsNullOrEmpty(cue))
            {
                return;
            }
            try
            {
                SendMessage(box.Handle, EM_SETCUEBANNER, new IntPtr(1), cue);
            }
            catch
            {
            }
        }

        public static void ActivateWindow(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
            {
                return;
            }
            if (IsIconic(handle))
            {
                ShowWindow(handle, SW_RESTORE);
            }
            SetForegroundWindow(handle);
        }
    }
}
