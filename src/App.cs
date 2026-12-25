// 程序入口和开机启动。
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;

[assembly: System.Reflection.AssemblyTitle("Asking")]
[assembly: System.Reflection.AssemblyProduct("Asking")]
[assembly: System.Reflection.AssemblyVersion("2.3.1.0")]

/// 开机自动启动：当前 Windows 账号的“启动”记录，默认没有。程序挪了地方就算没开
static class Boot {
    const string Place = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static string Name = "Asking";
    public const string Quiet = "-quiet";
    static string Line { get { return "\"" + typeof(Boot).Assembly.Location + "\" " + Quiet; } }
    public static bool On {
        get {
            try {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Place))
                    return k != null && string.Equals(k.GetValue(Name) as string, Line, StringComparison.OrdinalIgnoreCase);
            } catch (Exception) { return false; }
        }
    }
    /// 改不了（被管理员或安全软件拦下）就返回 false
    public static bool Set(bool on) {
        try {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Place)) if (on) k.SetValue(Name, Line);
            else k.DeleteValue(Name, false);
        } catch (Exception) { return false; }
        return On == on;
    }
    public static string Version { get { return typeof(Boot).Assembly.GetName().Version.ToString(3); } }
}

static class Program {
    [STAThread] static void Main(string[] a) {
        if (a.Length == 1 && a[0] == "bell") { Environment.ExitCode = Doorbell.Ring(); return; } // Codex 来按门铃，见 Codex.cs
        Native.SetProcessDPIAware();
        using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) if (g.DpiX <= 96) Look.Mode = TextFormattingMode.Display;
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
        System.Net.ServicePointManager.DefaultConnectionLimit = 20; // 默认同一家只能同时连两条，后台还有在答的就会堵住
        bool first, made;
        using (var one = new Mutex(true, "Local\\Asking", out first))
        using (var knock = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\AskingKnock", out made)) {
            if (!first) { knock.Set(); return; } // 已经开着，就让它把设置打开
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var hub = new Hub(Settings.Load());
            var wait = ThreadPool.RegisterWaitForSingleObject(
                knock, (o, late) => app.Dispatcher.BeginInvoke((Action)hub.OpenDesk), null, -1, false);
            app.DispatcherUnhandledException += (o, e) => { e.Handled = true; MessageBox.Show("出错了：" + e.Exception.Message, "Asking"); };
            app.Exit += delegate { wait.Unregister(null); hub.Shut(); };
            hub.Open(a.Contains(Boot.Quiet));
            app.Run();
        }
    }
}
