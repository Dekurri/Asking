// 把各部分连起来：快捷键、托盘、小人和三个窗口。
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

[assembly: System.Reflection.AssemblyTitle("Asking")]
[assembly: System.Reflection.AssemblyProduct("Asking")]
[assembly: System.Reflection.AssemblyVersion("1.1.1.0")]

/// 开机自动启动：当前 Windows 账号的“启动”记录，默认没有。程序挪了地方就算没开
static class Boot {
    const string Place = @"Software\Microsoft\Windows\CurrentVersion\Run"; public static string Name = "Asking"; public const string Quiet = "-quiet";
    static string Line { get { return "\"" + typeof(Boot).Assembly.Location + "\" " + Quiet; } }
    public static bool On { get { try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Place)) return k != null && string.Equals(k.GetValue(Name) as string, Line, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } } }
    /// 改不了（被管理员或安全软件拦下）就返回 false
    public static bool Set(bool on) { try { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Place)) if (on) k.SetValue(Name, Line); else k.DeleteValue(Name, false); } catch (Exception) { return false; } return On == on; }
    public static string Version { get { return typeof(Boot).Assembly.GetName().Version.ToString(3); } }
}

class Hub {
    readonly Settings set; public readonly Client client; public readonly AnswerView answer; public readonly SetView desk; public double Scale { get { return scale; } } public Sheet answerWin, deskWin; public Window ask; public AskView view; public Func<System.Drawing.Rectangle, GdiBitmap> Grab = Shot.Take; public Func<int, int, bool> Hot; // Hot：登记快捷键，自测时换掉
    public readonly PastView past = new PastView(); public readonly Pet pet; readonly Grid pages = new Grid(); readonly double scale; public readonly Forms.ContextMenuStrip menu; public Action Names; Record now; IntPtr front;
    readonly List<Turn> talk = new List<Turn>(); CancellationTokenSource job; readonly DispatcherTimer paint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon(); readonly HwndSource hook; bool webNow, thinkNow; volatile string doing = ""; readonly System.Diagnostics.Stopwatch since = new System.Diagnostics.Stopwatch();

    public Hub(Settings s) {
        set = s; using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96.0; client = new Client(s); answer = new AnswerView(s) { Cost = t => client.Cost(t), Open = Browse, Copied = t => { try { Forms.Clipboard.SetDataObject(t.Replace("\n", "\r\n"), true, 5, 60); } catch (System.Runtime.InteropServices.ExternalException) { } } };
        Hot = Register; desk = new SetView(s) { Hotkey = (m, v) => Hot(m, v), Try = () => client.Try(Pictures.Number("4827"), "4827") };
        answer.Ask += q => { var t = new Turn { Question = q }; talk.Add(t); answer.Begin(t, null); Run(); };
        answer.Stop += () => { if (job != null) job.Cancel(); }; answer.New += Start; answer.Close += () => answerWin.Hide(); answer.Retry += () => { answer.Wipe(); Run(); };
        pages.Children.Add(answer); pages.Children.Add(past); Page(false); answer.Old += ShowPast; past.Back += () => Page(false); past.Close += () => answerWin.Hide(); past.Open += Reopen; past.Gone += Forget;
        pet = new Pet(scale, set.PetSize) { ToolTip = null, Keep = r => Pet.Fit(r, Grounds()), Area = () => Ground(new Rect(pet.Left, pet.Top, pet.Width, pet.Height)) }; pet.Tapped += Tap; pet.Dropped += () => { Settle(new Point(pet.Left, pet.Top)); set.PetMoved = true; set.PetX = pet.Left; set.PetY = pet.Top; set.Save(); }; pet.Sized += () => { set.PetSize = pet.Zoom; if (set.PetMoved) { set.PetX = pet.Nest; set.PetY = pet.Top; } set.Save(); }; desk.Pet += ShowPet;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Moved; Microsoft.Win32.SystemEvents.PowerModeChanged += Woke;
        desk.Close += () => deskWin.Hide(); desk.Quit += () => Leave();
        paint.Tick += delegate { answer.Refresh(); if (answer.Busy) answer.Working(true, doing + (since.Elapsed.TotalSeconds < 3 ? "" : "　" + (int)since.Elapsed.TotalSeconds + " 秒")); if (job != null) pet.Life.Do(Now(doing)); };
        hook = new HwndSource(new HwndSourceParameters("Asking") { Width = 0, Height = 0, WindowStyle = 0 }); hook.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x312) { done = true; Start(); } return IntPtr.Zero; });
        using (var i = typeof(Hub).Assembly.GetManifestResourceStream("app.ico")) tray.Icon = new System.Drawing.Icon(i, Forms.SystemInformation.SmallIconSize); tray.Text = "Asking"; tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) OpenDesk(); };
        menu = new Forms.ContextMenuStrip(); var one = menu.Items.Add("提问", null, delegate { Later(Start); }); var last = menu.Items.Add("上次的答案", null, delegate { ShowAnswer(); }); menu.Items.Add("历史", null, delegate { ShowPast(); }); menu.Items.Add("设置", null, delegate { OpenDesk(); }); var figure = new Forms.ToolStripMenuItem("显示小人", null, delegate { set.Pet = !set.Pet; set.Save(); ShowPet(); desk.Fill(); }); menu.Items.Add(figure); var nap = menu.Items.Add("让小人睡觉", null, delegate { pet.Life.Nap(); }); var size = menu.Items.Add("", null, delegate { pet.Resize(1); }); menu.Items.Add(new Forms.ToolStripSeparator()); menu.Items.Add("退出", null, delegate { Leave(); });
        Names = () => { one.Text = "提问（" + SetView.KeyName(set.Mod, set.Vk) + "）"; last.Enabled = talk.Count > 0; figure.Checked = nap.Enabled = set.Pet; nap.Text = pet.Life.Asleep ? "叫醒小人" : "让小人睡觉"; size.Enabled = pet.IsVisible && pet.Zoom != 1; size.Text = pet.Zoom == 1 ? "调小人大小：按住 Ctrl 滚滚轮" : "恢复原来大小（现在 " + Math.Round(pet.Zoom * 100) + "%）"; };
        menu.Opening += delegate { Names(); pet.CanTop = false; }; menu.Closed += delegate { pet.CanTop = true; }; pet.Menu += () => { front = Native.GetForegroundWindow(); Native.SetForegroundWindow(hook.Handle); menu.Show(Forms.Cursor.Position); }; // 先拿到焦点，点别处菜单才会自己收起
        tray.ContextMenuStrip = menu;
    }
    /// 接口填好了就安静待着，看得到小人就够了；boot：开机自己启动的
    public void Open(bool boot) {
        tray.Visible = true; bool ok = Hot(set.Mod, set.Vk); ShowPet();
        if (!ok || !set.Ready || !boot && !set.Pet) OpenDesk(); if (!ok) desk.Tell("快捷键 " + SetView.KeyName(set.Mod, set.Vk) + " 被别的软件占用了，在下面换一个。", Look.Bad);
    }
    public void Shut() { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Moved; Microsoft.Win32.SystemEvents.PowerModeChanged -= Woke; Native.UnregisterHotKey(hook.Handle, 1); Cut(); tray.Visible = false; tray.Dispose(); hook.Dispose(); }
    bool Register(int mod, int vk) {
        Native.UnregisterHotKey(hook.Handle, 1); if (Native.RegisterHotKey(hook.Handle, 1, (uint)mod | 0x4000, (uint)vk)) return true;
        Native.RegisterHotKey(hook.Handle, 1, (uint)set.Mod | 0x4000, (uint)set.Vk); return false; // 新的不行，就还用原来的
    }
    static void Leave() { Sheet.Leaving = true; Application.Current.Shutdown(); }
    static void Later(Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; t.Tick += delegate { t.Stop(); a(); }; t.Start(); } // 等菜单收起再截图
    static void Browse(string url) { Uri to; if (Uri.TryCreate(url, UriKind.Absolute, out to) && (to.Scheme == "https" || to.Scheme == "http")) try { Process.Start(new ProcessStartInfo(to.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { } }

    // ---- 桌面小人 ----
    /// 点一下就提问。只有答案还在写、窗口又收起来了，才是把它叫回来，免得打断
    void Tap() { if (answer.Busy && !answerWin.IsVisible) ShowAnswer(); else Start(); }
    /// 界面上写的进度，对应小人在演什么
    public static Doing Now(string doing) { return doing.StartsWith("正在写") ? Doing.Write : doing.StartsWith("正在想") || doing.StartsWith("正在看…") ? Doing.Think : Doing.Look; }
    IEnumerable<Rect> Grounds() { return Forms.Screen.AllScreens.Select(s => { var r = s.WorkingArea; return new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale); }); }
    Rect Ground(Rect me) { var mid = new Point(me.X + me.Width / 2, me.Y + me.Height / 2); return Grounds().Where(r => r.Contains(mid)).DefaultIfEmpty(Rect.Empty).First(); }
    void Settle(Point p) { pet.Put(Pet.Fit(new Rect(p.X, p.Y, pet.Width, pet.Height), Grounds())); }
    void Woke(object o, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Resume) pet.Dispatcher.BeginInvoke((Action)pet.Life.Hello); }
    bool placed; void Home() { placed = true; var r = Forms.Screen.PrimaryScreen.WorkingArea; Settle(set.PetMoved ? new Point(set.PetX, set.PetY) : new Point(r.Right / scale - pet.Width - 24, r.Bottom / scale - pet.Height - 24)); }
    void Moved(object o, EventArgs e) { pet.Dispatcher.BeginInvoke((Action)Home); } // 换了分辨率或拔了屏幕，别留在外面
    void ShowPet() { pet.Life.Roam = set.Walk; if (!set.Walk) pet.Life.Halt(); if (!set.Pet || ask != null) { pet.Hide(); return; } if (!pet.IsVisible) { if (!placed) Home(); pet.Show(); } } // 散步走开了的，藏起来再出来还在那儿

    // ---- 历史 ----
    void Page(bool old) { past.Visibility = old ? Visibility.Visible : Visibility.Collapsed; answer.Visibility = old ? Visibility.Collapsed : Visibility.Visible; }
    public async void ShowPast() {
        if (answerWin == null) Place(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds, System.Drawing.Rectangle.Empty);
        past.Fill(null, talk.Count > 0); Raise(true); var all = await Task.Run(() => Past.Load()); past.Fill(all, talk.Count > 0);
    }
    void Reopen(Record r) { if (now != null && now.Id == r.Id) { Page(false); return; } Cut(); now = r; talk.Clear(); talk.AddRange(r.Talk()); webNow = set.Search; thinkNow = set.Think; answer.Load(r, talk); Page(false); }
    /// 删掉的正好是开着的这次，就把它也清掉，不然接着问又会存回来
    void Forget(Record r) {
        bool mine = now != null && (r == null || r.Id == now.Id); if (mine) { if (job != null) { job.Cancel(); job = null; paint.Stop(); } pet.Life.End(null); now = null; talk.Clear(); answer.Reset(); }
        bool ok = Past.Delete(r); if (r == null || mine || !ok) ShowPast();
    }
    /// 存进历史。没有回答的不存
    void Keep() {
        if (now == null) return; var said = talk.Where(t => t.Answer.Length > 0).Select(Said.From).ToList(); if (said.Count == 0) return;
        now.Turns = said; now.When = DateTime.UtcNow.Ticks; if (!Past.Save(now)) answer.Tell("历史没存上，看看程序所在的文件夹能不能写");
    }
    /// 还在回答时要换别的：停下，已经写出来的留进历史
    void Cut() { pet.Life.End(null); if (job == null) return; job.Cancel(); job = null; paint.Stop(); talk[talk.Count - 1].Note = "停下了。"; Keep(); }

    public void OpenDesk() {
        if (deskWin == null) { deskWin = new Sheet(desk, "Asking 设置") { SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen }; }
        desk.Fill(); deskWin.Show(); deskWin.Activate();
    }

    /// 截屏，进入框选和提问。只截鼠标所在的那块屏幕
    public void Start() {
        if (ask != null) { ask.Activate(); return; }
        if (!set.Ready) { OpenDesk(); desk.Tell("先把接口填好，再来问。", Look.Bad); return; }
        var before = Native.GetForegroundWindow(); if (before == hook.Handle && front != IntPtr.Zero) before = front; bool had = answerWin != null && answerWin.IsVisible; if (had) answerWin.Hide(); if (deskWin != null) deskWin.Hide(); pet.Hide(); Native.DwmFlush(); Native.DwmFlush();
        var r = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds; GdiBitmap shot;
        try { shot = Grab(r); } catch (System.ComponentModel.Win32Exception) { if (had) answerWin.Show(); ShowPet(); return; } // 锁屏时截不了
        view = new AskView(shot, scale, set, client); var mine = view;
        ask = new Window { Title = "Asking", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = r.X / scale, Top = r.Y / scale, Width = r.Width / scale, Height = r.Height / scale, Content = view, Background = Brushes.Black };
        var win = ask; ask.SourceInitialized += delegate { Native.SetWindowPos(new WindowInteropHelper(win).Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14); };
        Action close = () => { ask = null; view = null; win.Close(); ShowPet(); if (before != IntPtr.Zero) Native.SetForegroundWindow(before); };
        view.Cancel += () => { close(); shot.Dispose(); if (had) answerWin.Show(); };
        view.Send += async q => {
            webNow = mine.Web.IsChecked == true; thinkNow = mine.Deep.IsChecked == true; var box = mine.Part; var marks = mine.Strokes.ToList(); var crops = mine.Crops(); bool whole = mine.All.IsChecked == true; close(); Cut();
            var t = new Turn { Question = q, Whole = whole, Marked = marks.Count > 0 }; talk.Clear(); talk.Add(t); var rec = now = new Record(); answer.Reset(); answer.Begin(t, crops); doing = whole || box != null ? "正在看…" : "正在想…"; answer.Working(true, doing); pet.Life.Do(Doing.Think);
            Place(r, box ?? System.Drawing.Rectangle.Empty); ShowAnswer(); t.Tiled = whole && box == null; t.Pictures = await Task.Run(() => { using (shot) { rec.Pictures = Pictures.Small(shot, box, marks); return Pictures.Build(shot, box, marks, whole); } }); if (talk.Count == 1 && talk[0] == t) Run();
        };
        ask.Closing += (o, e) => { if (ask == win) { ask = null; view = null; ShowPet(); } }; // Alt+F4
        ask.Show(); ask.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(ask).Handle); view.Input.Focus();
    }
    /// 答案放右边；框的地方在右边时就放左边，不挡住
    void Place(System.Drawing.Rectangle screen, System.Drawing.Rectangle area) {
        if (answerWin == null) {
            answerWin = new Sheet(pages, "Asking") { Topmost = true, ShowInTaskbar = false, ShowActivated = false, Width = set.Wide + Sheet.Edge * 2, Height = set.High + Sheet.Edge * 2, WindowStartupLocation = WindowStartupLocation.Manual };
            var grip = new System.Windows.Controls.Primitives.Thumb { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(Sheet.Edge), Cursor = Cursors.SizeNWSE, Opacity = 0 }; ((Grid)answerWin.Content).Children.Add(grip);
            grip.DragDelta += (o, e) => { answerWin.Width = Math.Max(380, answerWin.Width + e.HorizontalChange); answerWin.Height = Math.Max(340, answerWin.Height + e.VerticalChange); };
            grip.DragCompleted += delegate { set.Wide = answerWin.Width - Sheet.Edge * 2; set.High = answerWin.Height - Sheet.Edge * 2; set.Save(); };
        }
        double w = screen.Width / scale, h = screen.Height / scale; answerWin.Height = Math.Min(answerWin.Height, h); bool right = area.IsEmpty || area.X + area.Width / 2 < screen.Width / 2;
        answerWin.Left = screen.X / scale + (right ? w - answerWin.Width - 14 : 14); answerWin.Top = screen.Y / scale + Math.Max(0, (h - answerWin.Height) / 2 - 10);
    }
    void ShowAnswer() { if (answerWin != null) Raise(false); }
    void Raise(bool old) { Page(old); answerWin.Show(); answerWin.Topmost = false; answerWin.Topmost = true; }

    async void Run() {
        if (job != null) job.Cancel(); var mine = job = new CancellationTokenSource(); string error = null; var turns = talk.ToList(); var now = turns[turns.Count - 1]; now.Deep = thinkNow;
        doing = now.Pictures.Count > 0 ? "正在看…" : "正在想…"; answer.Working(true, doing); pet.Life.Do(Doing.Think); since.Restart(); paint.Start();
        try { await Task.Run(() => client.Ask(turns, webNow, s => { if (job == mine) doing = s; }, mine.Token)); }
        catch (OperationCanceledException) { now.Note = "停下了。"; } catch (UserError e) { error = e.Message; } catch (Exception e) { error = "出错了：" + e.Message; }
        if (job != mine) return; paint.Stop(); job = null; answer.Finish(error); pet.Life.End(error != null ? false : now.Note == "停下了。" ? (bool?)null : true); Keep(); if (error == null) Purse(now);
    }
    /// 答完了，看看账户还剩多少。查到时已经在问别的，就不写了
    async void Purse(Turn t) {
        var left = await Task.Run(() => client.Left()); if (left == null || answer.Busy || answer.Last != t) return; string tip; answer.Left(Money.Say(left, set.Coin, out tip), tip);
    }
}

static class Program {
    [STAThread] static void Main(string[] a) {
        Native.SetProcessDPIAware(); using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) if (g.DpiX <= 96) Look.Mode = TextFormattingMode.Display;
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072; // TLS 1.2
        bool first, made;
        using (var one = new Mutex(true, "Local\\Asking", out first)) using (var knock = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\AskingKnock", out made)) {
            if (!first) { knock.Set(); return; } // 已经开着，就让它把设置打开
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var hub = new Hub(Settings.Load());
            var wait = ThreadPool.RegisterWaitForSingleObject(knock, (o, late) => app.Dispatcher.BeginInvoke((Action)hub.OpenDesk), null, -1, false);
            app.DispatcherUnhandledException += (o, e) => { e.Handled = true; MessageBox.Show("出错了：" + e.Exception.Message, "Asking"); };
            app.Exit += delegate { wait.Unregister(null); hub.Shut(); }; hub.Open(a.Contains(Boot.Quiet)); app.Run();
        }
    }
}
