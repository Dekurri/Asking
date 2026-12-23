// 把各部分连起来：快捷键、托盘、三个窗口。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using GdiBitmap = System.Drawing.Bitmap;
using PointF = System.Drawing.PointF;

class Hub {
    readonly Settings set; public readonly Client client; public readonly AnswerView answer; public readonly SetView desk; public Sheet answerWin, deskWin; public Window ask; public AskView view; public Func<System.Drawing.Rectangle, GdiBitmap> Grab = Shot.Take;
    readonly List<Turn> talk = new List<Turn>(); CancellationTokenSource job; readonly DispatcherTimer paint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon(); readonly HwndSource hook; bool webNow; volatile string doing = ""; readonly System.Diagnostics.Stopwatch since = new System.Diagnostics.Stopwatch();

    public Hub(Settings s) {
        set = s; client = new Client(s); answer = new AnswerView(s) { Cost = t => client.Cost(t), Open = Browse, Copied = t => { try { Forms.Clipboard.SetDataObject(t.Replace("\n", "\r\n"), true, 5, 60); } catch (System.Runtime.InteropServices.ExternalException) { } } };
        desk = new SetView(s) { Hotkey = Register, Try = () => client.Try(Pictures.Number("4827"), "4827") };
        answer.Ask += q => { var t = new Turn { Question = q }; talk.Add(t); answer.Begin(t, null); Run(); };
        answer.Stop += () => { if (job != null) job.Cancel(); }; answer.New += Start; answer.Close += () => answerWin.Hide(); answer.Retry += () => { answer.Wipe(); Run(); };
        desk.Close += () => deskWin.Hide(); desk.Quit += () => Leave();
        paint.Tick += delegate { answer.Refresh(); if (answer.Busy) answer.Working(true, doing + (since.Elapsed.TotalSeconds < 3 ? "" : "　" + (int)since.Elapsed.TotalSeconds + " 秒")); };
        hook = new HwndSource(new HwndSourceParameters("ask-screen") { Width = 0, Height = 0, WindowStyle = 0 }); hook.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x312) { done = true; Start(); } return IntPtr.Zero; });
        tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath); tray.Text = "问屏幕"; tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) OpenDesk(); };
        var menu = new Forms.ContextMenuStrip(); var one = menu.Items.Add("问屏幕", null, delegate { Later(Start); }); var last = menu.Items.Add("上次的答案", null, delegate { ShowAnswer(); }); menu.Items.Add("设置", null, delegate { OpenDesk(); }); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add("退出", null, delegate { Leave(); });
        menu.Opening += delegate { one.Text = "问屏幕（" + SetView.KeyName(set.Mod, set.Vk) + "）"; last.Enabled = talk.Count > 0; }; tray.ContextMenuStrip = menu;
    }
    public void Open() {
        tray.Visible = true; bool ok = Register(set.Mod, set.Vk);
        OpenDesk(); if (!ok) desk.Tell("快捷键 " + SetView.KeyName(set.Mod, set.Vk) + " 被别的软件占用了，在下面换一个。", Look.Bad);
    }
    public void Shut() { Native.UnregisterHotKey(hook.Handle, 1); if (job != null) job.Cancel(); tray.Visible = false; tray.Dispose(); hook.Dispose(); }
    bool Register(int mod, int vk) {
        Native.UnregisterHotKey(hook.Handle, 1); if (Native.RegisterHotKey(hook.Handle, 1, (uint)mod | 0x4000, (uint)vk)) return true;
        Native.RegisterHotKey(hook.Handle, 1, (uint)set.Mod | 0x4000, (uint)set.Vk); return false; // 新的不行，就还用原来的
    }
    static void Leave() { Sheet.Leaving = true; Application.Current.Shutdown(); }
    static void Later(Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; t.Tick += delegate { t.Stop(); a(); }; t.Start(); } // 等菜单收起再截图
    static void Browse(string url) { Uri to; if (Uri.TryCreate(url, UriKind.Absolute, out to) && (to.Scheme == "https" || to.Scheme == "http")) try { Process.Start(new ProcessStartInfo(to.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { } }

    public void OpenDesk() {
        if (deskWin == null) { deskWin = new Sheet(desk, "问屏幕 设置") { SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen }; }
        desk.Fill(); deskWin.Show(); deskWin.Activate();
    }

    /// 截屏，进入圈画和提问。只截鼠标所在的那块屏幕
    public void Start() {
        if (ask != null) { ask.Activate(); return; }
        if (!set.Ready) { OpenDesk(); desk.Tell("先把接口填好，再来问。", Look.Bad); return; }
        var before = Native.GetForegroundWindow(); bool had = answerWin != null && answerWin.IsVisible; if (had) answerWin.Hide(); if (deskWin != null) deskWin.Hide(); Native.DwmFlush(); Native.DwmFlush();
        var r = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds; GdiBitmap shot;
        try { shot = Grab(r); } catch (System.ComponentModel.Win32Exception) { if (had) answerWin.Show(); return; } // 锁屏时截不了
        double scale; using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96.0;
        view = new AskView(shot, scale, set); var mine = view;
        ask = new Window { Title = "问屏幕", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = r.X / scale, Top = r.Y / scale, Width = r.Width / scale, Height = r.Height / scale, Content = view, Background = Brushes.Black };
        var win = ask; ask.SourceInitialized += delegate { Native.SetWindowPos(new WindowInteropHelper(win).Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14); };
        Action close = () => { ask = null; view = null; win.Close(); if (before != IntPtr.Zero) Native.SetForegroundWindow(before); };
        view.Cancel += () => { close(); shot.Dispose(); if (had) answerWin.Show(); };
        view.Send += async q => {
            bool only = mine.Only.IsChecked == true; webNow = mine.Web.IsChecked == true; var marks = mine.Strokes.ToList(); var crops = mine.Crops(); bool whole = marks.Count == 0 || !only;
            var area = Marks.Regions(marks, shot.Size).FirstOrDefault(); close(); if (job != null) { job.Cancel(); job = null; }
            var t = new Turn { Question = q, Whole = whole }; talk.Clear(); talk.Add(t); answer.Reset(); answer.Begin(t, crops); doing = "正在看…"; answer.Working(true, doing);
            Place(r, scale, area); ShowAnswer(); t.Pictures = await Task.Run(() => { using (shot) return Pictures.Build(shot, marks, only); }); if (talk.Count == 1 && talk[0] == t) Run();
        };
        ask.Closing += (o, e) => { if (ask == win) { ask = null; view = null; } }; // Alt+F4
        ask.Show(); ask.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(ask).Handle); view.Input.Focus();
    }
    /// 答案放右边；圈的地方在右边时就放左边，不挡住
    void Place(System.Drawing.Rectangle screen, double scale, System.Drawing.Rectangle area) {
        if (answerWin == null) {
            answerWin = new Sheet(answer, "问屏幕") { Topmost = true, ShowInTaskbar = false, ShowActivated = false, Width = set.Wide + Sheet.Edge * 2, Height = set.High + Sheet.Edge * 2, WindowStartupLocation = WindowStartupLocation.Manual };
            var grip = new System.Windows.Controls.Primitives.Thumb { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Sheet.Edge), Cursor = Cursors.SizeNWSE, Opacity = 0 }; ((Grid)answerWin.Content).Children.Add(grip);
            grip.DragDelta += (o, e) => { answerWin.Width = Math.Max(380, answerWin.Width + e.HorizontalChange); answerWin.Height = Math.Max(340, answerWin.Height + e.VerticalChange); };
            grip.DragCompleted += delegate { set.Wide = answerWin.Width - Sheet.Edge * 2; set.High = answerWin.Height - Sheet.Edge * 2; set.Save(); };
        }
        double w = screen.Width / scale, h = screen.Height / scale; answerWin.Height = Math.Min(answerWin.Height, h); bool right = area.IsEmpty || area.X + area.Width / 2 < screen.Width / 2;
        answerWin.Left = screen.X / scale + (right ? w - answerWin.Width - 14 : 14); answerWin.Top = screen.Y / scale + Math.Max(0, (h - answerWin.Height) / 2 - 10);
    }
    void ShowAnswer() { if (answerWin == null) return; answerWin.Show(); answerWin.Topmost = false; answerWin.Topmost = true; }

    async void Run() {
        if (job != null) job.Cancel(); var mine = job = new CancellationTokenSource(); string error = null; var turns = talk.ToList(); var now = turns[turns.Count - 1];
        doing = now.Pictures.Count > 0 ? "正在看…" : "正在想…"; answer.Working(true, doing); since.Restart(); paint.Start();
        try { await Task.Run(() => client.Ask(turns, webNow, s => { if (job == mine) doing = s; }, mine.Token)); }
        catch (OperationCanceledException) { now.Note = "停下了。"; } catch (UserError e) { error = e.Message; } catch (Exception e) { error = "出错了：" + e.Message; }
        if (job != mine) return; paint.Stop(); job = null; answer.Finish(error);
    }
}

static class Program {
    [STAThread] static void Main() {
        Native.SetProcessDPIAware(); using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) if (g.DpiX <= 96) Look.Mode = TextFormattingMode.Display;
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
        bool first, made;
        using (var one = new Mutex(true, "Local\\AskScreen", out first)) using (var knock = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\AskScreenKnock", out made)) {
            if (!first) { knock.Set(); return; } // 已经开着，就让它把设置打开
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var hub = new Hub(Settings.Load());
            var wait = ThreadPool.RegisterWaitForSingleObject(knock, (o, late) => app.Dispatcher.BeginInvoke((Action)hub.OpenDesk), null, -1, false);
            app.DispatcherUnhandledException += (o, e) => { e.Handled = true; MessageBox.Show("出错了：" + e.Exception.Message, "问屏幕"); };
            app.Exit += delegate { wait.Unregister(null); hub.Shut(); }; hub.Open(); app.Run();
        }
    }
}
