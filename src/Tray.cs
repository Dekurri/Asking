// 常驻的两样：右下角的图标和桌面小人，还有它们共用的右键菜单。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

class Tray : IDisposable {
    public readonly Pet Pet;
    public readonly Forms.ContextMenuStrip Menu = new Forms.ContextMenuStrip();
    public event Action Ask, Last, Past, Desk, Quit, Switched; // Switched：在菜单里开关了小人
    public Func<bool> CanLast = () => false;                   // 有没有上次的答案
    public IntPtr Front;                                       // 打开菜单前，用户正在用哪个窗口
    readonly Settings set;
    readonly double scale;
    readonly Forms.NotifyIcon icon = new Forms.NotifyIcon();
    readonly Forms.ToolStripItem ask, last, nap, size;
    readonly Forms.ToolStripMenuItem figure;
    bool placed;

    /// self：自己的一个窗口，弹菜单时用
    public Tray(Settings set, double scale, IntPtr self) {
        this.set = set;
        this.scale = scale;
        Pet = new Pet(scale, set.PetSize) { ToolTip = null, Keep = r => Pet.Fit(r, Grounds()) };
        Pet.Area = () => Ground(new Rect(Pet.Left, Pet.Top, Pet.Width, Pet.Height));
        Pet.Dropped += () => {
            Settle(new Point(Pet.Left, Pet.Top));
            set.PetMoved = true;
            set.PetX = Pet.Left;
            set.PetY = Pet.Top;
            set.Save();
        };
        Pet.Sized += () => {
            set.PetSize = Pet.Zoom;
            if (set.PetMoved) { set.PetX = Pet.Nest; set.PetY = Pet.Top; }
            set.Save();
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += Moved;
        Microsoft.Win32.SystemEvents.PowerModeChanged += Woke;

        ask = Menu.Items.Add("提问", null, delegate { Later(() => Do(Ask)); });
        last = Menu.Items.Add("上次的答案", null, delegate { Do(Last); });
        Menu.Items.Add("历史", null, delegate { Do(Past); });
        Menu.Items.Add("设置", null, delegate { Do(Desk); });
        figure = new Forms.ToolStripMenuItem("显示小人", null, delegate { set.Pet = !set.Pet; set.Save(); Do(Switched); });
        Menu.Items.Add(figure);
        nap = Menu.Items.Add("让小人睡觉", null, delegate { Pet.Life.Nap(); });
        size = Menu.Items.Add("", null, delegate { Pet.Resize(1); });
        Menu.Items.Add(new Forms.ToolStripSeparator());
        Menu.Items.Add("退出", null, delegate { Do(Quit); });
        Menu.Opening += delegate { Names(); Pet.CanTop = false; };
        Menu.Closed += delegate { Pet.CanTop = true; };
        Pet.Menu += () => {
            Front = Native.GetForegroundWindow();
            Native.SetForegroundWindow(self); // 先拿到焦点，点别处菜单才会自己收起
            Menu.Show(Forms.Cursor.Position);
        };

        using (var i = typeof(Tray).Assembly.GetManifestResourceStream("app.ico"))
            icon.Icon = new System.Drawing.Icon(i, Forms.SystemInformation.SmallIconSize);
        icon.Text = "Asking";
        icon.ContextMenuStrip = Menu;
        icon.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) Do(Desk); };
    }
    static void Do(Action a) { if (a != null) a(); }
    /// 等菜单收起再截图
    static void Later(Action a) {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        t.Tick += delegate { t.Stop(); a(); };
        t.Start();
    }
    public void Open() { icon.Visible = true; }
    public void Dispose() {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= Moved;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= Woke;
        icon.Visible = false;
        icon.Dispose();
    }
    /// 菜单上的字，每次打开前按现在的情况写
    public void Names() {
        ask.Text = "提问（" + SetView.KeyName(set.Mod, set.Vk) + "）";
        last.Enabled = CanLast();
        figure.Checked = nap.Enabled = set.Pet;
        nap.Text = Pet.Life.Asleep ? "叫醒小人" : "让小人睡觉";
        size.Enabled = Pet.IsVisible && Pet.Zoom != 1;
        size.Text = Pet.Zoom == 1 ? "调小人大小：按住 Ctrl 滚滚轮" : "恢复原来大小（现在 " + Math.Round(Pet.Zoom * 100) + "%）";
    }

    // ---- 小人待在哪 ----
    /// 让小人出来或藏起来。hide：正在提问，先躲开。散步走开了的，藏起来再出来还在那儿
    public void Show(bool hide) {
        Pet.Life.Roam = set.Walk;
        if (!set.Walk) Pet.Life.Halt();
        if (!set.Pet || hide) { Pet.Hide(); return; }
        if (Pet.IsVisible) return;
        if (!placed) Home();
        Pet.Show();
    }
    /// 每块屏幕能放东西的范围
    IEnumerable<Rect> Grounds() {
        return Forms.Screen.AllScreens.Select(s => {
            var r = s.WorkingArea;
            return new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale);
        });
    }
    Rect Ground(Rect me) {
        var mid = new Point(me.X + me.Width / 2, me.Y + me.Height / 2);
        return Grounds().Where(r => r.Contains(mid)).DefaultIfEmpty(Rect.Empty).First();
    }
    void Settle(Point p) { Pet.Put(Pet.Fit(new Rect(p.X, p.Y, Pet.Width, Pet.Height), Grounds())); }
    /// 上次拖到的地方；没拖过就在右下角
    void Home() {
        placed = true;
        var r = Forms.Screen.PrimaryScreen.WorkingArea;
        Settle(set.PetMoved ? new Point(set.PetX, set.PetY)
            : new Point(r.Right / scale - Pet.Width - 24, r.Bottom / scale - Pet.Height - 24));
    }
    /// 换了分辨率或拔了屏幕，别留在外面
    void Moved(object o, EventArgs e) { Pet.Dispatcher.BeginInvoke((Action)Home); }
    /// 电脑睡醒了
    void Woke(object o, Microsoft.Win32.PowerModeChangedEventArgs e) {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume) Pet.Dispatcher.BeginInvoke((Action)Pet.Life.Hello);
    }
}
