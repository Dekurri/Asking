// 管窗口：提问画面、答案、设置，什么时候打开、放在哪。快捷键也在这里。
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using GdiBitmap = System.Drawing.Bitmap;

class Hub {
    public readonly Client client;
    public readonly AnswerView answer;
    public readonly PastView past = new PastView();
    public readonly SetView desk;
    public readonly Tray tray;
    public readonly Pet pet;
    public readonly Chat chat;
    public Sheet answerWin, deskWin;
    public Window ask, big; // big：点开的大图
    public AskView view;
    public MarkView mark;
    public Func<System.Drawing.Rectangle, GdiBitmap> Grab = Shot.Take;
    public Func<int, int, bool> Hot; // 登记快捷键，自测时换掉
    readonly Settings set;
    readonly double scale;
    readonly Grid pages = new Grid();
    readonly HwndSource hook;
    bool unseen;  // 答完时窗口收着，用户还没看到
    int listing;  // 第几次读历史，只认最后一次
    public double Scale { get { return scale; } }

    public Hub(Settings s) {
        set = s;
        using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96.0;
        hook = new HwndSource(new HwndSourceParameters("Asking") { Width = 0, Height = 0, WindowStyle = 0 });
        hook.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => {
            if (m == 0x312) { done = true; Start(); } // 按了快捷键
            return IntPtr.Zero;
        });
        Hot = Register;
        client = new Client(s);
        answer = new AnswerView(s) { Cost = t => client.Cost(t), Open = Browse, Copied = Copy };
        desk = new SetView(s) { Hotkey = (m, v) => Hot(m, v) };
        desk.Shops.Ask = p => client.List(p);
        desk.Shops.Try = (p, m) => client.Test(p, m, Pictures.Number("4827"), "4827");
        desk.Shops.Use += Use;
        desk.Shops.Changed += Named;
        tray = new Tray(s, scale, hook.Handle);
        pet = tray.Pet;
        chat = new Chat(s, client, answer, pet.Life);

        chat.Ended += front => {
            if (front) unseen = !answer.IsVisible;
            if (past.IsVisible) List();
        };
        answer.IsVisibleChanged += delegate { if (answer.IsVisible) unseen = false; };
        answer.New += Start;
        answer.More += More;
        answer.Pick.Use += Use;
        answer.Pick.Think += Think;
        answer.Pick.Manage += OpenDesk;
        answer.Swap += p => { Use(p, p.Model); chat.Again(); };
        answer.Big += p => Enlarge(p, answerWin, () => { answer.Field.Redraw(); answer.Input.Focus(); });
        answer.Close += () => answerWin.Hide();
        answer.Old += ShowPast;
        past.Back += () => Page(false);
        past.Close += () => answerWin.Hide();
        past.Open += r => { chat.Reopen(r); Page(false); };
        past.Gone += Forget;
        pages.Children.Add(answer);
        pages.Children.Add(past);
        Page(false);
        desk.Pet += ShowPet;
        desk.Close += () => deskWin.Hide();
        desk.Quit += Leave;

        pet.Tapped += Tap;
        tray.CanLast = () => chat.Any;
        tray.Ask += Start;
        tray.Last += ShowAnswer;
        tray.Past += ShowPast;
        tray.Desk += OpenDesk;
        tray.Quit += Leave;
        tray.Switched += () => { ShowPet(); desk.Fill(); };
    }
    /// 接口填好了就安静待着，看得到小人就够了；boot：开机自己启动的
    public void Open(bool boot) {
        tray.Open();
        bool ok = Hot(set.Mod, set.Vk);
        ShowPet();
        if (!ok || !set.Now.Ready || !boot && !set.Pet) OpenDesk();
        if (!ok) desk.Tell("快捷键 " + SetView.KeyName(set.Mod, set.Vk) + " 被别的软件占用了，在下面换一个。", Look.Bad);
    }
    public void Shut() {
        Native.UnregisterHotKey(hook.Handle, 1);
        chat.Shut();
        tray.Dispose();
        hook.Dispose();
    }
    static void Leave() { Sheet.Leaving = true; Application.Current.Shutdown(); }
    /// 换快捷键。新的不行，就还用原来的
    bool Register(int mod, int vk) {
        Native.UnregisterHotKey(hook.Handle, 1);
        if (Native.RegisterHotKey(hook.Handle, 1, (uint)mod | 0x4000, (uint)vk)) return true;
        Native.RegisterHotKey(hook.Handle, 1, (uint)set.Mod | 0x4000, (uint)set.Vk);
        return false;
    }
    static void Browse(string url) {
        Uri to;
        if (!Uri.TryCreate(url, UriKind.Absolute, out to) || to.Scheme != "https" && to.Scheme != "http") return;
        try { Process.Start(new ProcessStartInfo(to.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { }
    }
    static void Copy(string t) {
        try { Forms.Clipboard.SetDataObject(t.Replace("\n", "\r\n"), true, 5, 60); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
    void ShowPet() { tray.Show(ask != null || big != null); }
    /// 点一下小人：还在回答，就只把答案收起来或叫回来；答完了还没看，先给看；没这些事才是提问
    void Tap() {
        if (chat.Busy && answerWin.IsVisible) answerWin.Hide();
        else if (chat.Busy || unseen && chat.Any) ShowAnswer();
        else Start();
    }

    // ---- 换供应商和模型 ----
    /// 在哪里换都走这里，几个窗口一起变。正在写的答案不受影响，下一句才用新的
    public void Use(Shop p, string model) { set.Use(p, model); set.Save(); Named(); }
    /// 正在用的模型想多深
    public void Think(string level) { set.Now.Choose(set.Now.Model, level); set.Save(); Named(); }
    void Named() {
        answer.Pick.Refresh();
        if (view != null) view.Switch();
        desk.Switched();
    }

    // ---- 设置和历史 ----
    public void OpenDesk() {
        if (deskWin == null)
            MakeDesk();
        desk.Fill();
        deskWin.Topmost = ask != null; // 从提问画面里打开的，要盖在它上面
        deskWin.Show();
        deskWin.Activate();
    }
    /// 存的供应商多了会变高：超过屏幕就能滚，底下露不出来就往上挪
    void MakeDesk() {
        var area = SystemParameters.WorkArea;
        var scroll = Look.Scroll();
        scroll.Content = desk;
        scroll.MaxHeight = area.Height - Sheet.Edge * 2;
        deskWin = new Sheet(scroll, "Asking 设置") {
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        deskWin.SizeChanged += delegate {
            double low = area.Bottom - deskWin.ActualHeight;
            if (deskWin.Left < area.Right && deskWin.Left >= area.Left && deskWin.Top > low) deskWin.Top = Math.Max(area.Top, low);
        };
    }
    /// 小窗里显示哪一页：历史，还是答案
    void Page(bool old) {
        past.Visibility = old ? Visibility.Visible : Visibility.Collapsed;
        answer.Visibility = old ? Visibility.Collapsed : Visibility.Visible;
    }
    public void ShowPast() {
        if (answerWin == null) Place(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds, System.Drawing.Rectangle.Empty);
        past.Fill(null, chat.Any);
        Raise(true);
        List();
    }
    async void List() {
        int mine = ++listing;
        var all = await Task.Run(() => Past.Load());
        if (mine == listing) past.Fill(chat.With(all), chat.Any);
    }
    void Forget(Record r) {
        bool mine = chat.Forget(r), ok = Past.Delete(r);
        if (r == null || mine || !ok) ShowPast();
    }

    // ---- 提问 ----
    /// 新的问题。还在回答的那个不停，在后台答完
    public void Start() { Shoot(false); }
    /// 再截一张图，接着现在这次聊
    public void More() { if (!answer.Busy) Shoot(true); }
    /// 截屏，进入框选和提问。只截鼠标所在的那块屏幕
    void Shoot(bool more) {
        if (big != null) { big.Activate(); return; }
        if (ask != null) { ask.Activate(); return; }
        if (!set.Now.Ready) { OpenDesk(); desk.Tell("先把接口填好，再来问。", Look.Bad); return; }
        var before = Native.GetForegroundWindow();
        if (before == hook.Handle && tray.Front != IntPtr.Zero) before = tray.Front;
        bool had = answerWin != null && answerWin.IsVisible;
        var r = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        var shot = Take(r);
        if (shot == null) { if (had) answerWin.Show(); ShowPet(); return; }

        // 接着问：写了一半的一起带过去，开关和这次对话现在用的一样
        Draft rest = null;
        if (more) { rest = answer.Field.Take(); rest.Search = chat.Search; }
        var mine = view = new AskView(shot, scale, set, client, rest);
        var win = ask = Cover(r, mine);
        Action close = () => {
            ask = null;
            view = null;
            if (deskWin != null) deskWin.Topmost = false;
            win.Close();
            ShowPet();
            if (!more && before != IntPtr.Zero) Native.SetForegroundWindow(before);
        };
        mine.Cancel += () => {
            if (more) answer.Field.Give(mine.Field.Take()); else mine.Field.Wipe();
            close();
            shot.Dispose();
            if (had) answerWin.Show();
            if (more) { answerWin.Activate(); answer.Input.Focus(); }
        };
        mine.Send += d => {
            var box = mine.Part;
            close();
            chat.Put(d, more);
            if (!more) Place(r, box ?? System.Drawing.Rectangle.Empty); // 接着问就留在原来的地方
            ShowAnswer();
            if (more) answerWin.Activate();
        };
        mine.Big += p => Enlarge(p, win, mine.Redraw);
        mine.Pick.Use += Use;
        mine.Pick.Think += Think;
        mine.Pick.Manage += OpenDesk;
        // Alt+F4 和 Esc 一样
        win.Closing += (o, e) => { if (ask == win) { e.Cancel = true; win.Dispatcher.BeginInvoke(new Action(mine.Quit)); } };
        win.Show();
        win.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(win).Handle);
        mine.Input.Focus();
    }
    /// 把一张小图放大，在上面圈重点。from：从哪个窗口点开的；done：关掉以后
    void Enlarge(Pic p, Window from, Action done) {
        if (big != null) return;
        var r = Forms.Screen.FromHandle(new WindowInteropHelper(from).Handle).Bounds;
        var mine = mark = new MarkView(p, r.Width / scale, r.Height / scale, scale);
        var win = big = Cover(r, mine);
        win.Owner = from;
        mine.Done += win.Close;
        win.Closed += delegate {
            big = null;
            mark = null;
            ShowPet();
            from.Activate();
            done();
        };
        ShowPet();
        win.Show();
        win.Activate();
    }
    /// 先把自己的窗口都藏起来再截。锁屏时截不了，返回 null
    GdiBitmap Take(System.Drawing.Rectangle r) {
        if (answerWin != null) answerWin.Hide();
        if (deskWin != null) deskWin.Hide();
        pet.Hide();
        Native.DwmFlush();
        Native.DwmFlush();
        try { return Grab(r); } catch (System.ComponentModel.Win32Exception) { return null; }
    }
    /// 盖住整块屏幕的窗口
    Window Cover(System.Drawing.Rectangle r, UIElement content) {
        var w = new Window {
            Title = "Asking", Content = content, Background = Brushes.Black, Topmost = true, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = r.X / scale, Top = r.Y / scale, Width = r.Width / scale, Height = r.Height / scale
        };
        w.SourceInitialized += delegate {
            Native.SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14);
        };
        return w;
    }

    // ---- 答案窗口 ----
    /// 答案放右边；框的地方在右边时就放左边，不挡住
    void Place(System.Drawing.Rectangle screen, System.Drawing.Rectangle area) {
        if (answerWin == null) MakeAnswer();
        double w = screen.Width / scale, h = screen.Height / scale;
        bool right = area.IsEmpty || area.X + area.Width / 2 < screen.Width / 2;
        answerWin.Height = Math.Min(answerWin.Height, h);
        answerWin.Left = screen.X / scale + (right ? w - answerWin.Width - 14 : 14);
        answerWin.Top = screen.Y / scale + Math.Max(0, (h - answerWin.Height) / 2 - 10);
    }
    void MakeAnswer() {
        const double Rim = Sheet.Edge * 2;
        answerWin = new Sheet(pages, "Asking") {
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Width = set.Wide + Rim, Height = set.High + Rim
        };
        var grip = new Thumb {
            Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(Sheet.Edge), Cursor = Cursors.SizeNWSE, Opacity = 0
        };
        ((Grid)answerWin.Content).Children.Add(grip);
        grip.DragDelta += (o, e) => {
            answerWin.Width = Math.Max(380, answerWin.Width + e.HorizontalChange);
            answerWin.Height = Math.Max(340, answerWin.Height + e.VerticalChange);
        };
        grip.DragCompleted += delegate { set.Wide = answerWin.Width - Rim; set.High = answerWin.Height - Rim; set.Save(); };
    }
    void ShowAnswer() { if (answerWin != null) Raise(false); }
    void Raise(bool old) {
        Page(old);
        answerWin.Show();
        answerWin.Topmost = false;
        answerWin.Topmost = true;
    }
}
