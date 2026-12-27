using System;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace VectoNotch
{
    /// <summary>
    /// "Start with Windows". Programs in the registry's Run key wait until the desktop has settled, which can take
    /// half a minute. A task of the Windows scheduler starts right at sign-in, so the dock is there before the
    /// taskbar. It needs no administrator rights. Where it is not allowed, the Run key is used instead.
    /// </summary>
    internal static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "VectoNotch";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
#if PREVIEW
        static readonly string Task = "Vecto Notch test (" + Environment.UserName + ")";       // tools never touch the real one
#else
        static readonly string Task = "Vecto Notch (" + Environment.UserName + ")";
#endif

        // Plain late binding. The "dynamic" of C# would load 15 MB for these few calls.
        static object Call(object o, string name, params object[] a) { return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, a); }
        static object Get(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }

        static object Folder()
        {
            var s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            Call(s, "Connect");
            return Call(s, "GetFolder", "\\");
        }

        /// <summary>True only when the task starts this copy of the program.</summary>
        static bool HasTask
        {
            get
            {
                try
                {
                    var t = Call(Folder(), "GetTask", Task);
                    return (bool)Get(t, "Enabled") && ((string)Get(t, "Xml")).IndexOf(SecurityElement.Escape(Program.ExePath), StringComparison.OrdinalIgnoreCase) >= 0;
                }
                catch { return false; }             // there is none
            }
        }

        static bool HasRun
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        var v = k == null ? null : k.GetValue(RunName) as string;
                        return v != null && v.IndexOf(Program.ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
        }

        public static bool On
        {
            get { return HasTask || HasRun; }
            set
            {
                if (value) { if (Register()) Run(false); else Run(true); }
                else { Run(false); Remove(); }
            }
        }

        /// <summary>Moves the entry of an older version to the scheduler, unless it was switched off in the Windows Task Manager.</summary>
        public static void Update()
        {
            if (!HasRun) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Approved))
                {
                    var b = k == null ? null : k.GetValue(RunName) as byte[];
                    if (b != null && b.Length > 0 && (b[0] & 1) != 0) return;
                }
            }
            catch (Exception ex) { Log.Write(ex); return; }
            if (HasTask || Register()) Run(false);
        }

        static bool Register()
        {
            try
            {
                var me = WindowsIdentity.GetCurrent().User.Value;
                var xml = "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Description>Starts Vecto Notch when you sign in. Turn it off in the settings of Vecto Notch.</Description></RegistrationInfo>"
                    + "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + me + "</UserId></LogonTrigger></Triggers>"
                    + "<Principals><Principal id=\"Author\"><UserId>" + me + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"
                    + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>"
                    + "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(Program.ExePath) + "</Command></Exec></Actions></Task>";
                Call(Folder(), "RegisterTask", Task, xml, 6, null, null, 3, null);
                return HasTask;
            }
            catch (Exception ex) { Log.Write(ex); return false; }
        }

        static void Remove() { try { Call(Folder(), "DeleteTask", Task, 0); } catch { } }

        static void Run(bool on)
        {
#if !PREVIEW
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Program.ExePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex) { Log.Write(ex); }
#endif
        }
    }
}
