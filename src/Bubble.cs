// 小人说的话：旁边一个小气泡。不抢焦点；说完过一会儿自己收，人不在电脑前就一直等着。
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

class Bubble : Window {
    public const int Brief = 12;                // 平常的一句说多少秒
    const double Rim = 14, Lap = 10;            // Rim：四周留给影子的；Lap：和小人叠多少，图的边上是空的
    public event Action Tapped, Faded;          // Faded：说够时间，自己收了
    readonly Pet pet;
    readonly TextBlock head = Look.Text("", 14, Look.Ink), more = Look.Text("", 12.5, Look.Mute);
    readonly Polygon left = Tail("8,0 0,8 8,16"), right = Tail("0,0 8,8 0,16"); // 尖角，朝着小人
    readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    int rest; // 还说几秒。0：一直说

    public Bubble(Pet pet) {
        this.pet = pet;
        Title = "Asking 说的话";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Cursor = Cursors.Hand;
        head.FontWeight = FontWeights.SemiBold;
        head.MaxWidth = more.MaxWidth = 210;
        var words = new StackPanel();
        words.Children.Add(head);
        words.Children.Add(more);
        var row = Look.Row(left, new Border { Child = words, Background = Look.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8, 14, 9) }, right);
        row.Margin = new Thickness(Rim);
        row.Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.32 };
        System.Windows.Documents.TextElement.SetFontFamily(row, Look.Font);
        TextOptions.SetTextFormattingMode(row, Look.Mode);
        Content = row;
        MouseLeftButtonUp += (o, e) => { e.Handled = true; if (Tapped != null) Tapped(); };
        pet.LocationChanged += delegate { Place(); };
        pet.SizeChanged += delegate { Place(); };
        pet.IsVisibleChanged += delegate { if (!pet.IsVisible) Hide(); }; // 截图时跟着小人一起躲开
        beat.Tick += delegate {
            if (rest == 0 || pet.Away() > 5000 || IsMouseOver || --rest > 0) return;
            Hide();
            if (Faded != null) Faded();
        };
        IsVisibleChanged += delegate { beat.IsEnabled = IsVisible; };
        SourceInitialized += delegate {
            var h = (HwndSource)PresentationSource.FromVisual(this);
            Native.Quiet(h.Handle);
            h.AddHook((IntPtr w, int m, IntPtr a, IntPtr b, ref bool done) => { if (m != 0x21) return IntPtr.Zero; done = true; return new IntPtr(3); }); // 点它不激活
        };
    }
    static Polygon Tail(string points) {
        return new Polygon { Points = PointCollection.Parse(points), Fill = Look.Panel, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 14) };
    }
    public string Says { get { return IsVisible ? head.Text + "/" + more.Text : ""; } }
    /// good：好消息，标绿；secs：说几秒，0 就是一直说。小人不在就不说
    public void Say(string what, string hint, bool good, int secs) {
        if (!pet.IsVisible) return;
        head.Text = what;
        more.Text = hint;
        head.Foreground = good ? Look.Good : Look.Ink;
        rest = secs;
        bool fresh = !IsVisible;
        if (fresh) { Opacity = 0; Show(); }
        UpdateLayout();
        Place();
        if (fresh) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }
    /// 平时在小人左边；左边放不下就换到右边
    void Place() {
        if (!IsVisible) return;
        var a = pet.Area();
        bool west = a.IsEmpty || pet.Left + Lap - (ActualWidth - Rim) >= a.Left;
        left.Visibility = west ? Visibility.Collapsed : Visibility.Visible;
        right.Visibility = west ? Visibility.Visible : Visibility.Collapsed;
        UpdateLayout(); // 换了尖角，宽窄会变
        double wide = ActualWidth, high = ActualHeight;
        Left = west ? pet.Left + Lap + Rim - wide : pet.Left + pet.Width - Lap - Rim;
        Top = Math.Max(a.IsEmpty ? double.MinValue : a.Top - Rim, pet.Top + pet.Height * 0.5 + Rim - high);
    }
}
