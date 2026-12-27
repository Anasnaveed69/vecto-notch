using System;
using System.Runtime.InteropServices;

namespace VectoNotch
{
    /// <summary>Tray icon through the Win32 API directly, which avoids loading Windows Forms.</summary>
    internal sealed class TrayIcon
    {
        public const int Message = 0x8001;
        readonly IntPtr hwnd;
        readonly IntPtr[] icon = new IntPtr[1];
        public Action Open, OpenSettings, Quit, TurnOff;

        public TrayIcon(IntPtr hwnd)
        {
            this.hwnd = hwnd;
            Native.PrivateExtractIcons(Program.ExePath, 0, 32, 32, icon, IntPtr.Zero, 1, 0);
            Add();
        }

        Native.NOTIFYICONDATA Data()
        {
            var d = new Native.NOTIFYICONDATA { hWnd = hwnd, uID = 1, uFlags = 7, uCallbackMessage = Message, hIcon = icon[0], szTip = "Vecto Notch" };
            d.cbSize = Marshal.SizeOf(d);
            return d;
        }

        public void Add() { var d = Data(); Native.Shell_NotifyIcon(0, ref d); }

        public void Remove()
        {
            var d = Data();
            Native.Shell_NotifyIcon(2, ref d);
            Native.DestroyIcon(icon[0]);
        }

        public void OnMessage(int mouse)
        {
            if (mouse == 0x202) Open();
            else if (mouse == 0x205) Menu();
        }

        void Menu()
        {
            var m = Native.CreatePopupMenu();
            bool auto = Startup.On;
            Native.AppendMenu(m, 0, new IntPtr(1), "Open Vecto Notch");
            Native.AppendMenu(m, 0, new IntPtr(2), "Settings");
            Native.AppendMenu(m, auto ? 8u : 0u, new IntPtr(3), "Start with Windows");
            Native.AppendMenu(m, 0x800, IntPtr.Zero, null);
            Native.AppendMenu(m, 0, new IntPtr(4), "Quit for now");
            Native.AppendMenu(m, 0, new IntPtr(5), "Turn off completely");
            Native.POINT p;
            Native.GetCursorPos(out p);
            Native.SetForegroundWindow(hwnd);       // otherwise the menu does not close when clicking elsewhere
            int id = Native.TrackPopupMenu(m, 0x100 | 0x2, p.X, p.Y, 0, hwnd, IntPtr.Zero);
            Native.DestroyMenu(m);
            if (id == 1) Open();
            else if (id == 2) OpenSettings();
            else if (id == 3) Startup.On = !auto;
            else if (id == 4) Quit();
            else if (id == 5) TurnOff();
        }
    }
}
