// 界面。每个窗口的内容都是单独的控件，自测时不用真的弹窗，也能操作和画出来看。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using GdiBitmap = System.Drawing.Bitmap;
using PointF = System.Drawing.PointF;

static class Look {
    public static Brush B(uint c) { var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
    public static readonly Brush Ink = B(0xFF23262D), Mute = B(0xFF737986), Line = B(0xFFE4E2DC), Panel = B(0xFFFDFCF9), Soft = B(0xFFF3F1EB), Mark = B(0xFFFF5C35), Good = B(0xFF2C8A5B), Bad = B(0xFFC03A1C), Link = B(0xFF2B5FA8);
    public static readonly FontFamily Font = new FontFamily("Microsoft YaHei UI, Segoe UI");
    public static TextFormattingMode Mode = TextFormattingMode.Ideal; // 100% 缩放时换成 Display，小字更锐
    public static readonly double[] Sizes = { 13, 14.5, 17 };

    static readonly ResourceDictionary all = (ResourceDictionary)XamlReader.Parse(@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style x:Key='Chip' TargetType='ButtonBase'><Setter Property='Background' Value='White'/><Setter Property='Foreground' Value='#23262D'/><Setter Property='BorderBrush' Value='#E4E2DC'/><Setter Property='Padding' Value='12,4,12,5'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Border x:Name='b' CornerRadius='14' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#23262D'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF5C35'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Dark' TargetType='ButtonBase' BasedOn='{StaticResource Chip}'><Setter Property='Background' Value='#23262D'/><Setter Property='BorderBrush' Value='#23262D'/><Setter Property='Foreground' Value='White'/><Setter Property='Padding' Value='16,5,16,6'/></Style>
<Style x:Key='Pick' TargetType='RadioButton' BasedOn='{StaticResource Chip}'><Style.Triggers><Trigger Property='IsChecked' Value='True'><Setter Property='Background' Value='#23262D'/><Setter Property='BorderBrush' Value='#23262D'/><Setter Property='Foreground' Value='White'/></Trigger></Style.Triggers></Style>
<Style x:Key='Plain' TargetType='ButtonBase'><Setter Property='Foreground' Value='#737986'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Border Background='Transparent' Padding='6,3,6,3'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter><Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#23262D'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter Property='Foreground' Value='#FF5C35'/></Trigger></Style.Triggers></Style>
<Style x:Key='Item' TargetType='ButtonBase'><Setter Property='Foreground' Value='#23262D'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Border x:Name='b' CornerRadius='10' Background='Transparent' Padding='10,8,4,8'><ContentPresenter VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#F3F1EB'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#F3F1EB'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Round' TargetType='ButtonBase'><Setter Property='Width' Value='36'/><Setter Property='Height' Value='36'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Grid><Ellipse x:Name='e' Fill='#FF5C35'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='e' Property='Fill' Value='#E94A24'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='e' Property='Stroke' Value='#23262D'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Switch' TargetType='CheckBox'><Setter Property='Foreground' Value='#737986'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><ContentPresenter VerticalAlignment='Center' Margin='0,0,7,0'/><Border x:Name='b' Width='30' Height='17' CornerRadius='8.5' Background='#CFCCC4' VerticalAlignment='Center'><Ellipse x:Name='d' Width='13' Height='13' Fill='White' HorizontalAlignment='Left' Margin='2,0,2,0'/></Border></StackPanel>
 <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#23262D'/><Setter TargetName='d' Property='HorizontalAlignment' Value='Right'/><Setter Property='Foreground' Value='#23262D'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#FF5C35'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Box' TargetType='Control'><Setter Property='Height' Value='34'/><Setter Property='Foreground' Value='#23262D'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Control'><Border x:Name='b' CornerRadius='8' BorderThickness='1' BorderBrush='#E4E2DC' Background='White' Padding='10,0,10,0'><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF5C35'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='1,0,1,0' Background='#33000000'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");
    public static Style Get(string k) { return (Style)all[k]; }
    public static Style Bar { get { return (Style)all[typeof(ScrollBar)]; } }

    public static TextBlock Text(string s, double size, Brush c) { return new TextBlock { Text = s, FontSize = size, Foreground = c, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }; }
    public static Button Button(string style, object content, Action click) { var b = new Button { Style = Get(style), Content = content, VerticalAlignment = VerticalAlignment.Center }; b.Click += delegate { click(); }; return b; }
    /// 删东西的按钮：点一下先问，再点一下才算。鼠标移开就当没点过
    public static Button Sure(string say, string ask, Action yes) {
        bool armed = false; Button b = null; Action calm = () => { armed = false; b.Content = say; b.ClearValue(Control.ForegroundProperty); };
        b = Button("Plain", say, () => { if (armed) { calm(); yes(); } else { armed = true; b.Content = ask; b.Foreground = Bad; } }); b.MouseLeave += delegate { calm(); }; return b;
    }
    public static CheckBox Switch(string s, bool on) { return new CheckBox { Style = Get("Switch"), Content = s, FontSize = 13, IsChecked = on, VerticalAlignment = VerticalAlignment.Center }; }
    public static Path Icon(string data, double size) { return new Path { Data = Geometry.Parse(data), Stroke = Brushes.White, StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = size, Height = size, Stretch = Stretch.Uniform }; }
    public const string Up = "M8,14 V2 M3,7 L8,2 L13,7";
    public static T At<T>(T e, int row, int col) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); return e; }
    public static StackPanel Row(params UIElement[] a) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var e in a) p.Children.Add(e); return p; }
    /// 右边的东西靠右
    public static DockPanel Ends(UIElement left, UIElement right) { var d = new DockPanel { LastChildFill = true }; DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(left); return d; }

    public static BitmapSource Source(GdiBitmap b) {
        var d = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try { var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr24, null, d.Scan0, d.Stride * b.Height, d.Stride); s.Freeze(); return s; } finally { b.UnlockBits(d); }
    }
    /// 存下来的小图
    public static ImageSource Open(string data) {
        try { var s = new BitmapImage(); s.BeginInit(); s.CacheOption = BitmapCacheOption.OnLoad; s.StreamSource = new System.IO.MemoryStream(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1))); s.EndInit(); s.Freeze(); return s; }
        catch (Exception) { return null; }
    }
    /// 框住的部分，做成一小块。鼠标放上去看大的
    public static UIElement Thumb(ImageSource s, double high) {
        double w = Math.Max(30, Math.Min(150, s.Width / s.Height * (high - 2)));
        return new Border { ToolTip = new Image { Source = s, MaxWidth = 520, MaxHeight = 400, StretchDirection = StretchDirection.DownOnly }, Height = high, Width = w + 2, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.2), BorderBrush = Mark, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Background = new ImageBrush(s) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Left } };
    }
    public static bool Shift { get { return (Keyboard.Modifiers & ModifierKeys.Shift) != 0; } }
}

/// 圆角、带影子的窗口。影子画在单独一层，不然字会发虚
class Sheet : Window {
    public const double Edge = 22; public static bool Leaving; // 平时关窗口只是收起来
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { base.OnClosing(e); if (!Leaving) { e.Cancel = true; Hide(); } }
    public static Grid Frame(UIElement body) {
        var g = new Grid { SnapsToDevicePixels = true, UseLayoutRounding = true };
        g.Children.Add(new Border { Margin = new Thickness(Edge), CornerRadius = new CornerRadius(18), Background = Look.Panel, Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0.3 } });
        g.Children.Add(new Border { Margin = new Thickness(Edge), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), BorderBrush = Look.B(0x14000000), Background = Look.Panel, Child = body });
        TextElement.SetFontFamily(g, Look.Font); TextElement.SetForeground(g, Look.Ink); TextOptions.SetTextFormattingMode(g, Look.Mode);
        return g;
    }
    public Sheet(UIElement body, string title) {
        Title = title; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; Content = Frame(body);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } }
}

/// 简单的排版：加粗、标题、列表、代码、链接。接口偶尔还是会用这些记号
static class Prose {
    static readonly Regex Bits = new Regex(@"\*\*(?=\S)(.+?)(?<=\S)\*\*|`([^`\n]+)`|\[([^\]\n]+)\]\((https?://[^\s)]+)\)");
    public static void Fill(FlowDocument d, string text, double size, Action<string> open) {
        d.Blocks.Clear(); bool code = false; Paragraph box = null, last = null;
        foreach (string raw in text.Replace("\r", "").Trim().Split('\n')) {
            string s = raw.TrimEnd();
            if (Regex.IsMatch(s, @"^\s*```")) { code = !code; box = last = null; continue; }
            if (code) {
                if (box == null) d.Blocks.Add(box = new Paragraph { FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = size - 1, Background = Look.Soft, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 2, 0, 9) });
                else box.Inlines.Add(new LineBreak());
                box.Inlines.Add(new Run(s)); continue;
            }
            if (s.Trim().Length == 0) { last = null; continue; }
            if (Regex.IsMatch(s, @"^\s*([-*_])(\s*\1){2,}\s*$")) continue; // 分隔线
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8), LineHeight = size * 1.62 }; var m = Regex.Match(s, @"^\s*#{1,6}\s+(.+?)\s*#*$"); var li = Regex.Match(s, @"^(\s*)([-*•]|\d+[.、)])\s+(.+)$");
            if (m.Success) { p.FontWeight = FontWeights.Bold; Inline(p, m.Groups[1].Value.Replace("**", ""), size, open); }
            else if (li.Success) {
                bool dot = "-*•".Contains(li.Groups[2].Value); double left = size * 1.5 + Math.Min(3, li.Groups[1].Length / 2) * size;
                p.Margin = new Thickness(left, 0, 0, 5); p.TextIndent = -size * 1.3; p.Inlines.Add(new Run(dot ? "•　" : li.Groups[2].Value + " ")); Inline(p, li.Groups[3].Value, size, open);
            } else if (last != null) { last.Inlines.Add(new LineBreak()); Inline(last, s, size, open); continue; }
            else { Inline(p, s, size, open); last = p; }
            if (m.Success || li.Success) last = null;
            d.Blocks.Add(p);
        }
    }
    static void Inline(Paragraph p, string s, double size, Action<string> open) {
        int at = 0;
        foreach (Match m in Bits.Matches(s)) {
            if (m.Index > at) p.Inlines.Add(new Run(s.Substring(at, m.Index - at)));
            if (m.Groups[1].Success) p.Inlines.Add(new Run(m.Groups[1].Value.Replace("`", "")) { FontWeight = FontWeights.Bold });
            else if (m.Groups[2].Success) p.Inlines.Add(new Run(m.Groups[2].Value) { FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), Background = Look.Soft });
            else { string url = m.Groups[4].Value; p.Inlines.Add(LinkTo(m.Groups[3].Value, url, open)); }
            at = m.Index + m.Length;
        }
        if (at < s.Length) p.Inlines.Add(new Run(s.Substring(at)));
    }
    public static Hyperlink LinkTo(string text, string url, Action<string> open) {
        var h = new Hyperlink(new Run(text)) { Foreground = Look.Link, TextDecorations = null, ToolTip = url, Cursor = Cursors.Hand }; h.Click += delegate { open(url); }; return h;
    }
    public static string Plain(string s) { return Regex.Replace(Regex.Replace(s, @"\*\*(?=\S)(.+?)(?<=\S)\*\*", "$1"), @"(?m)^\s*#{1,6}\s+", "").Trim(); }
}

/// 输入框空着时轮流显示的小提示，看情况说话
static class Tips {
    public static int Start; // 每次打开从下一句说起
    /// deep、web：开关开没开，这家接口没有的就是 null
    public static List<string> For(bool box, bool whole, bool marked, bool? deep, bool? web) {
        string hard = "碰上难题？打开“深度思考”，我多琢磨一会儿"; var o = new List<string>();
        if (marked) o.AddRange(new[] { "重点收到！直接按回车，或者说说想问什么", "圈错了？按 Ctrl + Z，我当没看见" });
        else if (whole) o.AddRange(new[] { "都看着呢！按住鼠标圈一圈，告诉我重点在哪", "字特别小？按住鼠标圈一圈，我看得更准", "不圈也行，直接按回车，我就给你解释一下" });
        else if (box) o.AddRange(new[] { "看到啦！直接按回车，我就给你解释一下", "在框里按住鼠标圈一圈，我就知道重点在哪", "框歪了？在框外面重新拖一个就好" });
        else {
            o.AddRange(new[] { "想问什么？直接打字就行，我不会偷看屏幕", "按住鼠标拖个框，框住哪儿我就看哪儿", "懒得框？打开“整个屏幕”，我全都看" }); if (deep == true) o.Add("“深度思考”开着呢，赶时间就关掉，我答得快些");
            if (web != null) o.Add(web.Value ? "新鲜事也能问，我会上网帮你翻翻" : "想问新鲜事？打开“联网搜索”，我上网翻翻"); o.Add("以前问过的都在“历史”里，翻旧账我最在行");
        }
        if (deep == false) o.Insert(Math.Min(3, o.Count), hard); return o;
    }
}

/// 定住的画面 + 框选、圈重点 + 输入框
class AskView : Grid {
    public readonly GdiBitmap Shot; public readonly List<IList<PointF>> Strokes = new List<IList<PointF>>();
    public readonly TextBox Input; public readonly CheckBox All, Deep, Web; public readonly StackPanel Thumbs = new StackPanel { Orientation = Orientation.Horizontal }; public readonly Border Panel;
    public event Action<string> Send; public event Action Cancel;
    readonly double scale; readonly BitmapSource image; readonly Canvas ink = new Canvas(); readonly Path dim = new Path { Fill = Look.B(0x75131B26) }; readonly Rectangle edge = new Rectangle { Stroke = Look.Mark, StrokeThickness = 1.5, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; readonly TextBlock tip, keys, ghost; readonly StackPanel chips = new StackPanel { Orientation = Orientation.Horizontal }; readonly bool blank; readonly TranslateTransform shift = new TranslateTransform();
    Polyline line; List<PointF> stroke; PointF? corner; System.Drawing.Rectangle trial; bool inkLast, moved; Point? grab; string mood; int at; readonly System.Windows.Threading.DispatcherTimer turn = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
    public System.Drawing.Rectangle? Box { get; private set; } // 框住的地方，屏幕像素；null 就是没框。带上整个屏幕时不用框，直接画
    /// 要单独放大的那一块：框住的地方；带整个屏幕时，是圈的地方
    public System.Drawing.Rectangle? Part { get { return Whole ? Marks.Around(Strokes, Shot.Size) : Box; } }
    bool Whole { get { return All.IsChecked == true; } }

    /// scale：一个界面单位等于几个屏幕像素
    public AskView(GdiBitmap shot, double scale, Settings set, Client with = null) {
        Shot = shot; this.scale = scale; image = Look.Source(shot); Width = shot.Width / scale; Height = shot.Height / scale; ClipToBounds = true; Background = Brushes.Black; Cursor = Cursors.Cross; blank = global::Shot.Blank(shot);
        TextElement.SetFontFamily(this, Look.Font); TextElement.SetForeground(this, Look.Ink); TextOptions.SetTextFormattingMode(this, Look.Mode); UseLayoutRounding = true;
        var pic = new Image { Source = image, Width = Width, Height = Height, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.NearestNeighbor);
        Children.Add(pic); Children.Add(dim); Children.Add(edge); Children.Add(ink);
        tip = Look.Text("", 13, Brushes.White); tip.HorizontalAlignment = HorizontalAlignment.Center; tip.VerticalAlignment = VerticalAlignment.Top; tip.Margin = new Thickness(0, 16, 0, 0);
        keys = Look.Text("", 13, Brushes.White); keys.HorizontalAlignment = HorizontalAlignment.Center; keys.VerticalAlignment = VerticalAlignment.Bottom; keys.Margin = new Thickness(0, 0, 0, 16);
        foreach (var t in new[] { tip, keys }) { t.IsHitTestVisible = false; t.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.7 }; Children.Add(t); }

        Input = new TextBox { FontSize = 17, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.Ink, CaretBrush = Look.Mark, VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 38, MaxHeight = 130, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Cursor = Cursors.IBeam, MaxLength = 4000 };
        Input.Resources.Add(typeof(ScrollBar), Look.Bar); Input.TextChanged += delegate { inkLast = false; }; PreviewKeyDown += Keys;
        All = Look.Switch("整个屏幕", set.Whole); All.ToolTip = "把整个屏幕也发过去"; All.Margin = new Thickness(0, 0, 18, 0); All.Click += delegate { Box = null; if (!Whole) { Strokes.Clear(); ink.Children.Clear(); } inkLast = Strokes.Count > 0; Refresh(); Input.Focus(); }; /* 关掉时圈的线没处放，一起清掉 */ with = with ?? new Client(set); Deep = Look.Switch("深度思考", with.CanThink && set.Think); Deep.IsEnabled = with.CanThink; Deep.ToolTip = with.CanThink ? "先想清楚再回答，更准；关掉更快" : "这家接口的思考由服务商决定"; ToolTipService.SetShowOnDisabled(Deep, true); Deep.Margin = new Thickness(0, 0, 18, 0); bool can = with.CanSearch; Web = Look.Switch("联网搜索", can && set.Search); Web.IsEnabled = can; if (!can) { Web.ToolTip = "现在用的接口没有自带联网搜索"; ToolTipService.SetShowOnDisabled(Web, true); } Web.Margin = new Thickness(0, 0, 14, 0); Deep.Click += delegate { Tip(false); }; Web.Click += delegate { Tip(false); }; turn.Tick += delegate { if (Input.Text.Length == 0) Tip(true); }; IsVisibleChanged += delegate { turn.IsEnabled = IsVisible; };
        foreach (string c in new[] { "解释一下", "总结", "怎么解决" }) { string word = c; var b = Look.Button("Chip", c, () => Go(word)); b.FontSize = 13; b.Margin = new Thickness(0, 0, 8, 0); chips.Children.Add(b); }
        var bottom = Look.Ends(chips, Look.Row(All, Deep, Web, Look.Button("Round", Look.Icon(Look.Up, 15), () => Go(null)))); bottom.Margin = new Thickness(0, 12, 0, 0);
        var top = new DockPanel(); Thumbs.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(Thumbs);
        var cross = Look.Button("Plain", "×", Quit); cross.FontSize = 20; cross.ToolTip = "退出，什么都不发"; cross.VerticalAlignment = VerticalAlignment.Top; cross.Margin = new Thickness(8, 0, -4, 0); DockPanel.SetDock(cross, Dock.Right); top.Children.Add(cross);
        ghost = Look.Text("", 17, Look.B(0xFF9A9EA8)); ghost.IsHitTestVisible = false; ghost.Margin = new Thickness(3, 0, 0, 0); Input.TextChanged += delegate { ghost.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        var field = new Grid(); field.Children.Add(ghost); field.Children.Add(Input); top.Children.Add(field);
        var body = new StackPanel { Margin = new Thickness(18, 14, 16, 14) }; body.Children.Add(top); body.Children.Add(bottom);
        Panel = new Border { Child = Sheet.Frame(body), Width = Math.Min(784, Width - 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, Math.Min(70, Height / 12)), RenderTransform = shift, Cursor = Cursors.Arrow };
        Children.Add(Panel); Refresh();
        // 输入框挡住要看的地方时，按着它的空白处可以挪开
        Panel.MouseLeftButtonDown += (o, e) => { moved = true; grab = e.GetPosition(this); Panel.CaptureMouse(); e.Handled = true; };
        Panel.MouseMove += (o, e) => { if (grab == null) return; var p = e.GetPosition(this); shift.X += p.X - grab.Value.X; shift.Y += p.Y - grab.Value.Y; grab = p; };
        Panel.MouseLeftButtonUp += (o, e) => { grab = null; Panel.ReleaseMouseCapture(); e.Handled = true; };
        MouseLeftButtonDown += (o, e) => { CaptureMouse(); Down(e.GetPosition(this)); };
        MouseMove += (o, e) => { var p = e.GetPosition(this); if (stroke != null || corner != null) Drag(p); else Cursor = Whole || Inside(Pixel(p)) ? Cursors.Pen : Cursors.Cross; };
        MouseLeftButtonUp += (o, e) => { ReleaseMouseCapture(); Up(); };
        LostMouseCapture += delegate { Up(); };
    }
    PointF Pixel(Point p) { return new PointF((float)Math.Max(0, Math.Min(Shot.Width - 1, p.X * scale)), (float)Math.Max(0, Math.Min(Shot.Height - 1, p.Y * scale))); }
    bool Inside(PointF q) { return Box != null && Box.Value.Contains((int)q.X, (int)q.Y); }
    Rect Area(System.Drawing.Rectangle r) { return new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale); }
    /// 在框里按下是圈重点，在框外按下是框一块新的。带上整个屏幕时，哪里都能直接圈
    public void Down(Point p) {
        var q = Pixel(p); Panel.Opacity = 0.35; if (!Whole && !Inside(q)) { corner = q; trial = System.Drawing.Rectangle.Empty; return; }
        stroke = new List<PointF> { q }; line = new Polyline { Stroke = Look.Mark, StrokeThickness = 3.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
        line.Points.Add(p); ink.Children.Add(line);
    }
    public void Drag(Point p) {
        var q = Pixel(p); if (corner != null) { trial = Marks.Box(corner.Value, q, Shot.Size); Paint(trial); ink.Visibility = Visibility.Hidden; return; }
        var b = Whole ? new System.Drawing.Rectangle(System.Drawing.Point.Empty, Shot.Size) : Box.Value; q = new PointF(Math.Max(b.Left, Math.Min(b.Right - 1, q.X)), Math.Max(b.Top, Math.Min(b.Bottom - 1, q.Y))); stroke.Add(q); line.Points.Add(new Point(q.X / scale, q.Y / scale)); // 画出框就贴着边
    }
    public void Up() {
        if (corner != null) { corner = null; if (!Marks.Small(trial)) { Box = trial; Strokes.Clear(); ink.Children.Clear(); inkLast = true; Clear(); } }
        else if (stroke != null) { var s = stroke; stroke = null; if (Marks.Tiny(s)) ink.Children.Remove(line); else { Strokes.Add(s); inkLast = true; } }
        else return;
        Panel.Opacity = 1; ink.Visibility = Visibility.Visible; Refresh(); Input.Focus();
    }
    /// 输入框正好压在框上时，挪到上面去。用户自己挪过就不动了
    void Clear() {
        if (moved) return; double tall = Panel.ActualHeight, gap = Math.Min(70, Height / 12); var b = Area(Box.Value); bool hit = b.Bottom > Height - gap - tall && b.Right > (Width - Panel.Width) / 2 && b.Left < (Width + Panel.Width) / 2, top = hit && b.Top > tall + 50;
        Panel.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom; Panel.Margin = top ? new Thickness(0, 40, 0, 0) : new Thickness(0, 0, 0, gap);
    }
    /// 先撤圈的线，再撤框
    public bool Undo() {
        if (Strokes.Count > 0) { Strokes.RemoveAt(Strokes.Count - 1); ink.Children.RemoveAt(ink.Children.Count - 1); } else if (Box != null) Box = null; else return false;
        inkLast = Box != null || Strokes.Count > 0; Refresh(); return true;
    }
    /// 有没有图要发。没有就是单纯提问
    public bool Sees { get { return Box != null || Whole; } }
    public string Ghost { get { return ghost.Text; } }
    /// 换小提示。情况变了就从最要紧的那句说起，不然轮到下一句
    public void Tip(bool next) {
        string m = Strokes.Count > 0 ? "圈" : Whole ? "全" : Box != null ? "框" : "空"; if (m != mood) { at = mood == null ? Tips.Start++ : 0; mood = m; } else if (next) at++;
        var l = Tips.For(Box != null, Whole, Strokes.Count > 0, Deep.IsEnabled ? Deep.IsChecked : null, Web.IsEnabled ? Web.IsChecked : null); ghost.Text = l[at % l.Count];
        if (next) ghost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
    }
    void Paint(System.Drawing.Rectangle? r) {
        Geometry g = new RectangleGeometry(new Rect(0, 0, Width, Height)); edge.Visibility = r == null || r.Value.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (edge.Visibility == Visibility.Visible) { var a = Area(r.Value); g = Geometry.Combine(g, new RectangleGeometry(a), GeometryCombineMode.Exclude, null); edge.Margin = new Thickness(a.X, a.Y, 0, 0); edge.Width = a.Width; edge.Height = a.Height; }
        g.Freeze(); dim.Data = g; dim.Opacity = Whole ? 0.3 : 1; // 亮着的就是要发的
    }
    void Refresh() {
        Paint(Box); Thumbs.Children.Clear(); foreach (var c in Crops()) Thumbs.Children.Add(Look.Thumb(c, 36));
        Thumbs.Visibility = Part != null ? Visibility.Visible : Visibility.Collapsed; chips.Visibility = Sees ? Visibility.Visible : Visibility.Hidden;
        Tip(false);
        tip.Text = blank ? "画面是一片纯色，可能没截到。游戏请改成“无边框窗口”再试" : Whole ? "按住鼠标直接圈出重点；不圈也行" : Box == null ? "按住鼠标拖一个框，选出想问的地方；不框就是单纯提问" : "在框里按住鼠标，圈出重点；在框外重新拖，就换个地方";
        keys.Text = "Enter 发送" + (Strokes.Count > 0 ? "　　Ctrl+Z 撤销一笔" : Box != null ? "　　Ctrl+Z 取消框选" : "") + "　　Esc 退出，什么都不发";
    }
    /// 要单独放大的那一块，带着圈画的线
    public List<ImageSource> Crops() { var o = new List<ImageSource>(); var r = Part; if (r != null) using (var c = Pictures.Crop(Shot, r.Value, Strokes)) o.Add(Look.Source(c)); return o; }
    /// 按键。输入法正在选字时，Enter 和 Esc 归输入法，不会走到这里
    void Keys(object o, KeyEventArgs e) {
        if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button)) { if (Look.Shift) { int at = Input.SelectionStart; Input.SelectedText = "\n"; Input.Select(at + 1, 0); } else Go(null); e.Handled = true; }
        else if (e.Key == Key.Escape) { e.Handled = true; Quit(); }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && (inkLast || Input.Text.Length == 0)) e.Handled = Undo();
    }
    public void Quit() { if (Cancel != null) Cancel(); }
    /// word：点了哪个常用问题。已经打了字的话，一起带上。有图又没打字，就是让它解释
    public void Go(string word) {
        string s = Input.Text.Trim(); if (word != null) s = s.Length == 0 ? word : word + "：" + s;
        if (s.Length == 0 && Sees) s = "解释一下"; if (s.Length == 0) { Input.Focus(); return; } if (Send != null) Send(s);
    }
}

/// 答案小窗的内容
class AnswerView : Grid {
    class Item { public Turn Turn; public RichTextBox Box; public StackPanel Below, Mind; public string Seen = "", Mused = ""; public Button Head; public TextBlock Flow; public ScrollViewer View; public bool? Want; public bool Open; } // Mind：思考过程；Want：用户自己展开或收起过
    readonly List<Item> items = new List<Item>(); readonly StackPanel list = new StackPanel { Margin = new Thickness(20, 14, 14, 6) }; readonly ScrollViewer scroll; readonly TextBlock status, cost, ghost; readonly Button send, copy; readonly Settings set;
    public readonly TextBox Input; public event Action<string> Ask; public event Action Stop, New, Close, Retry, Old; public Action<string> Open = u => { }, Copied = t => { }; public Func<Turn, string> Cost = t => "";
    bool busy; public bool Busy { get { return busy; } }

    public AnswerView(Settings s) {
        set = s; RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); }); cross.FontSize = 19; cross.ToolTip = "收起";
        var fresh = Look.Button("Plain", "新问题", () => { if (New != null) New(); }); fresh.FontSize = 13; fresh.ToolTip = "重新截一次屏幕再问";
        var old = Look.Button("Plain", "历史", () => { if (Old != null) Old(); }); old.FontSize = 13; old.ToolTip = "以前问过的";
        var head = Look.Ends(Look.Text("Asking", 13, Look.Mute), Look.Row(old, fresh, cross)); head.Margin = new Thickness(20, 7, 8, 7);
        Children.Add(Look.At(new Border { Child = head, BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.SizeAll }, 0, 0));
        scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }; scroll.Resources.Add(typeof(ScrollBar), Look.Bar);
        scroll.PreviewMouseWheel += (o, e) => { scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * 0.6); e.Handled = true; }; Children.Add(Look.At(scroll, 1, 0));
        status = Look.Text("", 12.5, Look.Mute); cost = Look.Text("", 12.5, Look.Mute); status.TextWrapping = TextWrapping.NoWrap; status.TextTrimming = cost.TextTrimming = TextTrimming.CharacterEllipsis; cost.TextWrapping = TextWrapping.NoWrap;
        copy = Look.Button("Chip", "复制答案", () => { var t = Last; if (t == null || t.Answer.Length == 0) return; Copied(Prose.Plain(t.Answer)); copy.Content = "已复制"; }); copy.FontSize = 12.5; copy.MouseLeave += delegate { copy.Content = "复制答案"; };
        var left = new Grid(); left.Children.Add(status); left.Children.Add(cost); var foot = Look.Ends(left, copy); foot.Margin = new Thickness(20, 4, 20, 10); foot.MinHeight = 28; Children.Add(Look.At(foot, 2, 0));
        Input = new TextBox { FontSize = 14, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.Ink, CaretBrush = Look.Mark, VerticalContentAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 100, MinHeight = 30, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 4000 }; Input.Resources.Add(typeof(ScrollBar), Look.Bar);
        ghost = Look.Text(Near, 14, Look.B(0xFF9A9EA8)); ghost.IsHitTestVisible = false; ghost.Margin = new Thickness(3, 0, 0, 0); Input.TextChanged += delegate { ghost.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        Input.PreviewKeyDown += (o, e) => {
            if (e.Key == Key.Enter) { if (Look.Shift) { int at = Input.SelectionStart; Input.SelectedText = "\n"; Input.Select(at + 1, 0); } else if (!busy) Go(); e.Handled = true; }
            else if (e.Key == Key.Escape) { e.Handled = true; if (busy) Halt(); else if (Close != null) Close(); } };
        send = Look.Button("Round", null, () => { if (busy) Halt(); else Go(); }); send.Width = send.Height = 30; send.VerticalAlignment = VerticalAlignment.Bottom;
        var field = new Grid(); field.Children.Add(ghost); field.Children.Add(Input); var line = Look.Ends(field, send); line.Margin = new Thickness(12, 6, 7, 6);
        Children.Add(Look.At(new Border { Child = line, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = Look.Line, Background = Brushes.White, Margin = new Thickness(16, 0, 16, 16) }, 3, 0)); Working(false, "");
    }
    const string Plain = "接着问，我听着呢", Near = "接着问，刚才那张图我还记得", Far = "接着问，我只记得文字，看不到当时的图了";
    /// 打开以前的对话
    public void Load(Record r, IList<Turn> talk) {
        Reset(); for (int i = 0; i < talk.Count; i++) { Begin(talk[i], i > 0 ? null : r.Pictures.Select(Look.Open).Where(p => p != null)); Finish(null); } ghost.Text = r.Turns[0].Seen ? Far : Plain; scroll.UpdateLayout(); scroll.ScrollToTop();
    }
    public string Hint { get { return ghost.Text; } } public void Tell(string s) { cost.Text = s; } public string Told { get { return cost.Text; } }
    /// 接在花费后面：账户还剩多少
    public void Left(string s, string tip) { cost.Text += (cost.Text.Length > 0 ? "　" : "") + s; cost.ToolTip = tip; }
    void Halt() { if (Stop != null) Stop(); }
    public Turn Last { get { return items.Count == 0 ? null : items[items.Count - 1].Turn; } }
    public void Go() { string s = Input.Text.Trim(); if (s.Length == 0 || busy) return; Input.Text = ""; if (Ask != null) Ask(s); }
    public void Reset() { ghost.Text = Plain; Input.Text = ""; items.Clear(); list.Children.Clear(); Working(false, ""); }
    public void Begin(Turn t, IEnumerable<ImageSource> crops) {
        var pics = (crops ?? new ImageSource[0]).ToList(); if (items.Count == 0) ghost.Text = t.Whole || pics.Count > 0 ? Near : Plain; var q = new DockPanel(); foreach (var c in pics) q.Children.Add(Look.Thumb(c, 32)); q.Children.Add(Look.Text(t.Question, Look.Sizes[set.Size], Look.Ink));
        list.Children.Add(new Border { Child = q, Background = Look.Soft, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, items.Count == 0 ? 0 : 14, 6, 12) });
        var box = new RichTextBox { IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.Ink, Padding = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, FontSize = Look.Sizes[set.Size], FontFamily = Look.Font, FocusVisualStyle = null, Margin = new Thickness(-5, 0, -5, 0) };
        box.Document.PagePadding = new Thickness(0); box.Document.Blocks.Clear(); var below = new StackPanel(); var i = new Item { Turn = t, Box = box, Below = below };
        i.Head = Look.Button("Plain", "", () => { i.Want = !i.Open; Muse(i, Musing(i)); }); i.Head.FontSize = 12.5; i.Head.HorizontalAlignment = HorizontalAlignment.Left; i.Head.Margin = new Thickness(-6, 0, 0, 0);
        i.Flow = Look.Text("", 12.5, Look.Mute); i.Flow.LineHeight = 20; i.View = new ScrollViewer { Content = i.Flow, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, BorderBrush = Look.Line, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0), Margin = new Thickness(1, 3, 6, 0) };
        i.Mind = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) }; i.Mind.Children.Add(i.Head); i.Mind.Children.Add(i.View); list.Children.Add(i.Mind); list.Children.Add(box); list.Children.Add(below); items.Add(i); scroll.ScrollToEnd();
    }
    public void Working(bool on, string say) {
        busy = on; status.Text = say; status.Visibility = on ? Visibility.Visible : Visibility.Collapsed; cost.Visibility = on ? Visibility.Collapsed : Visibility.Visible; copy.Visibility = !on && Last != null && Last.Answer.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        send.Content = on ? (object)new Rectangle { Width = 10, Height = 10, RadiusX = 2, RadiusY = 2, Fill = Brushes.White } : Look.Icon(Look.Up, 13); send.ToolTip = on ? "停下" : null; if (!on) cost.ToolTip = null; if (!on) cost.Text = Last == null ? "" : Cost(Last);
    }
    /// 还在想，没开始回答
    bool Musing(Item i) { return busy && i == items[items.Count - 1] && i.Turn.Answer.Length == 0; }
    /// 思考过程：想的时候展开，只露最后几行；开始回答就收成一行。用户自己点过的，听用户的
    void Muse(Item i, bool live) {
        string s = i.Turn.Thought.Trim(); bool on = set.ShowThought && s.Length > 0; i.Mind.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) return;
        i.Open = i.Want ?? live; i.Head.Content = (live || i.Turn.Took == 0 ? "思考过程" : "想了 " + Math.Max(1, (i.Turn.Took + 500) / 1000) + " 秒") + (i.Open ? "　▾" : "　▸");
        i.View.Visibility = i.Open ? Visibility.Visible : Visibility.Collapsed; i.View.MaxHeight = live ? 140 : double.PositiveInfinity; if (!i.Open) return;
        s = live && s.Length > 1200 ? s.Substring(s.Length - 1200) : Prose.Plain(s); if (s != i.Mused) { i.Mused = s; i.Flow.Text = s; } if (live) i.View.ScrollToEnd();
    }
    /// 把新收到的字画出来。本来就在最底下时才跟着往下滚
    public void Refresh() {
        if (items.Count == 0) return; var i = items[items.Count - 1]; string s = i.Turn.Answer; bool end = scroll.VerticalOffset >= scroll.ScrollableHeight - 4;
        Muse(i, Musing(i)); if (s == i.Seen) { if (end) scroll.ScrollToEnd(); return; } i.Seen = s; Prose.Fill(i.Box.Document, s, Look.Sizes[set.Size], Open); if (end) scroll.ScrollToEnd();
    }
    /// 说完了、停下了或者出错了
    public void Finish(string error) {
        Refresh(); if (items.Count == 0) return; var i = items[items.Count - 1]; Muse(i, false); i.Below.Children.Clear(); i.Box.Visibility = i.Turn.Answer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (error != null) {
            var t = Look.Text(error, 13.5, Look.Bad); t.Margin = new Thickness(0, 2, 0, 8); i.Below.Children.Add(t);
            var b = Look.Button("Chip", "再试一次", () => { if (!busy && Retry != null) Retry(); }); b.FontSize = 12.5; b.HorizontalAlignment = HorizontalAlignment.Left; i.Below.Children.Add(b);
        } else if (i.Turn.Note.Length > 0) { var t = Look.Text(i.Turn.Note, 12.5, Look.Mute); t.Margin = new Thickness(0, 0, 0, 8); i.Below.Children.Add(t); }
        string looked = i.Turn.Looked; if (looked.Length > 0) { var t = Look.Text(looked, 12.5, Look.Mute); t.Margin = new Thickness(0, 4, 0, 2); t.MaxHeight = 38; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = looked; i.Below.Children.Add(t); }
        if (i.Turn.Sources.Count > 0) {
            var h = Look.Text("查了这些网页", 12.5, Look.Mute); h.Margin = new Thickness(0, 6, 0, 3); i.Below.Children.Add(h); int n = 0;
            foreach (var s in i.Turn.Sources) { var t = new TextBlock { FontSize = 13, Margin = new Thickness(0, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis }; t.Inlines.Add(new Run(++n + "　") { Foreground = Look.Link }); t.Inlines.Add(Prose.LinkTo(s.Title, s.Url, Open)); i.Below.Children.Add(t); }
        }
        Working(false, ""); scroll.UpdateLayout(); if (error != null) scroll.ScrollToEnd();
    }
    /// 再试一次：把刚才的错误擦掉
    public void Wipe() { if (items.Count == 0) return; var i = items[items.Count - 1]; i.Below.Children.Clear(); i.Box.Document.Blocks.Clear(); i.Box.Visibility = Visibility.Visible; i.Mind.Visibility = Visibility.Collapsed; i.Want = null; i.Seen = i.Mused = ""; }
    public string Head { get { return items[items.Count - 1].Head.Content as string; } } public Button HeadButton { get { return items[items.Count - 1].Head; } } public string Flow { get { var i = items[items.Count - 1]; return i.Mind.Visibility == Visibility.Visible && i.View.Visibility == Visibility.Visible ? i.Flow.Text : null; } } public bool Minds { get { return items[items.Count - 1].Mind.Visibility == Visibility.Visible; } } // 自测用
}

/// 历史记录，和答案在同一个小窗里
class PastView : Grid {
    readonly StackPanel list = new StackPanel { Margin = new Thickness(10, 8, 6, 8) }; readonly ScrollViewer scroll; readonly TextBlock none; readonly Button back, clear;
    public event Action Back, Close; public event Action<Record> Open, Gone; // Gone：删一条；null 是全部
    public PastView() {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); }); cross.FontSize = 19; cross.ToolTip = "收起"; back = Look.Button("Plain", "‹ 返回", () => { if (Back != null) Back(); }); back.FontSize = 13;
        clear = Look.Sure("全部清空", "真的全部清空？", () => { if (Gone != null) Gone(null); }); clear.FontSize = 13; back.Margin = new Thickness(-6, 0, 8, 0);
        var head = Look.Ends(Look.Row(back, Look.Text("历史", 13, Look.Mute)), Look.Row(clear, cross)); head.Margin = new Thickness(20, 7, 8, 7);
        Children.Add(Look.At(new Border { Child = head, BorderBrush = Look.Line, BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.SizeAll }, 0, 0));
        scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false }; scroll.Resources.Add(typeof(ScrollBar), Look.Bar); Children.Add(Look.At(scroll, 1, 0));
        none = Look.Text("", 14, Look.Mute); none.HorizontalAlignment = HorizontalAlignment.Center; Children.Add(Look.At(none, 1, 0));
        var foot = Look.Text("加密存在这台电脑上，最多留最近 " + Past.Most + " 次。", 12.5, Look.Mute); foot.Margin = new Thickness(20, 8, 20, 14); Children.Add(Look.At(foot, 2, 0)); Fill(null, false);
    }
    /// all：null 表示还在读
    public void Fill(IList<Record> all, bool canBack) {
        list.Children.Clear(); back.Visibility = canBack ? Visibility.Visible : Visibility.Collapsed; clear.Visibility = all != null && all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        none.Text = all == null ? "正在读…" : all.Count == 0 ? "还没有记录" : ""; if (all == null) return;
        foreach (var x in all) {
            var r = x; Button item = null; var del = Look.Sure("×", "删掉？", () => { list.Children.Remove(item); if (list.Children.Count == 0) { none.Text = "还没有记录"; clear.Visibility = Visibility.Collapsed; } if (Gone != null) Gone(r); }); del.FontSize = 14; del.ToolTip = "删掉这一条"; DockPanel.SetDock(del, Dock.Right);
            var row = new DockPanel(); row.Children.Add(del); var pic = r.Pictures.Select(Look.Open).FirstOrDefault(p => p != null);
            var hold = new Grid { Width = 72, Margin = new Thickness(0, 0, 12, 0) }; if (pic != null) hold.Children.Add(new Border { Height = 44, CornerRadius = new CornerRadius(7), Background = new ImageBrush(pic) { Stretch = Stretch.UniformToFill }, BorderBrush = Look.Line, BorderThickness = new Thickness(1) });
            else hold.Children.Add(new Border { Height = 44, CornerRadius = new CornerRadius(7), Background = Look.Soft, Child = new TextBlock { Text = r.Turns[0].Seen ? "整屏" : "文字", FontSize = 12, Foreground = Look.Mute, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }); row.Children.Add(hold);
            var q = Look.Text(Regex.Replace(r.Turns[0].Question, @"\s+", " "), 14, Look.Ink); q.TextWrapping = TextWrapping.NoWrap; q.TextTrimming = TextTrimming.CharacterEllipsis;
            var when = Look.Text(Past.Day(r.Local, DateTime.Now) + (r.Turns.Count > 1 ? "　问了 " + r.Turns.Count + " 次" : ""), 12, Look.Mute); when.Margin = new Thickness(0, 4, 0, 0);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(q); words.Children.Add(when); row.Children.Add(words);
            item = new Button { Style = Look.Get("Item"), Content = row }; item.Click += (o, e) => { if (e.OriginalSource == item && Open != null) Open(r); }; list.Children.Add(item);
        }
        scroll.ScrollToTop();
    }
    public int Count { get { return list.Children.Count; } }
}

/// 设置页的内容
class SetView : StackPanel {
    readonly Settings set; readonly TextBlock say, keySay; readonly TextBox url, model, hot; readonly PasswordBox key; readonly RadioButton open, anth; readonly RadioButton[] size = new RadioButton[3], coin = new RadioButton[2]; readonly CheckBox web, only, think, show, pet, walk, boot; readonly TextBlock bootSay; readonly TextBlock thinkSay; bool filling; string asked = "";
    public Func<System.Threading.Tasks.Task<string>> Try; public Func<int, int, bool> Hotkey = (m, v) => true; public event Action Close, Quit, Pet;

    static Grid Field(string name, UIElement e) {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 11), MinHeight = 34 }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        var t = Look.Text(name, 13, Look.Mute); t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(0, 0, 14, 0); g.Children.Add(t); g.Children.Add(Look.At(e, 0, 1)); return g;
    }
    /// 空着的时候，框里显示一句提示
    static Grid Hint(TextBox box, string s) {
        var g = new Grid(); var t = Look.Text(s, 13.5, Look.B(0xFF9A9EA8)); t.IsHitTestVisible = false; t.Margin = new Thickness(14, 0, 0, 0); box.TextChanged += delegate { t.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        g.Children.Add(box); g.Children.Add(t); return g;
    }
    static TextBox Box() { return new TextBox { Style = Look.Get("Box"), FontSize = 14 }; }
    static RadioButton Pick(string group, string s, Action f) { var r = new RadioButton { Style = Look.Get("Pick"), GroupName = group, Content = s, FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; r.Checked += delegate { f(); }; return r; }

    public SetView(Settings s) {
        set = s; Margin = new Thickness(20, 16, 30, 18); Width = 530;
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); }); cross.FontSize = 20; var title = Look.Text("设置", 17, Look.Ink); title.FontWeight = FontWeights.Bold; var ver = Look.Text(Boot.Version, 12.5, Look.Mute); ver.Margin = new Thickness(10, 4, 0, 0); var head = Look.Ends(Look.Row(title, ver), cross); head.Margin = new Thickness(10, 0, -10, 14); Children.Add(head);
        url = Box(); model = Box(); key = new PasswordBox { Style = Look.Get("Box"), FontSize = 14 }; hot = Box(); hot.Width = 130; hot.IsReadOnly = true; hot.Cursor = Cursors.Hand;
        open = Pick("format", "OpenAI 兼容", () => { }); anth = Pick("format", "Anthropic 兼容", () => { });
        Children.Add(Field("接口格式", Look.Row(open, anth))); Children.Add(Field("接口地址", Hint(url, "服务商给的 Base URL，https:// 开头"))); Children.Add(Field("Key", key)); Children.Add(Field("模型", Hint(model, "服务商写的模型名，要选能看图的")));
        say = Look.Text("Key 会加密存在本机。", 13, Look.Mute); say.Margin = new Thickness(12, 0, 0, 0); Button test = null; test = Look.Button("Dark", "保存并测试", async () => {
            string bad = Store(); if (bad != null) { Tell(bad, Look.Bad); return; } test.IsEnabled = false; Tell("正在测试…", Look.Mute);
            try { Tell(await Try(), Look.Good); } catch (UserError e) { Tell(e.Message, Look.Bad); } catch (Exception e) { Tell("出错了：" + e.Message, Look.Bad); } finally { test.IsEnabled = true; } });
        var line = new DockPanel(); test.FontSize = 13; line.Children.Add(test); line.Children.Add(say); Children.Add(Field("", line));
        Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(10, 5, 0, 16) });
        keySay = Look.Text("点一下，再按新的组合键", 12.5, Look.Mute); keySay.Margin = new Thickness(12, 0, 0, 0); Children.Add(Field("快捷键", Look.Row(hot, keySay)));
        hot.PreviewKeyDown += (o, e) => { e.Handled = true; Pressed(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers); };
        web = Look.Switch("联网搜索", true); web.Margin = new Thickness(0, 0, 26, 0); only = Look.Switch("带上整个屏幕", false); web.Click += delegate { set.Search = web.IsChecked == true; set.Save(); }; only.Click += delegate { set.Whole = only.IsChecked == true; set.Save(); };
        Children.Add(Field("默认打开", Look.Row(web, only)));
        think = Look.Switch("", true); think.Margin = new Thickness(-7, 0, 12, 0); thinkSay = Look.Text("", 12.5, Look.Mute); think.Click += delegate { set.Think = think.IsChecked == true; set.Save(); }; Children.Add(Field("深度思考", Look.Row(think, thinkSay)));
        show = Look.Switch("", true); show.Margin = new Thickness(-7, 0, 12, 0); show.Click += delegate { set.ShowThought = show.IsChecked == true; set.Save(); }; Children.Add(Field("思考过程", Look.Row(show, Look.Text("显示在答案上面，点一下展开或收起", 12.5, Look.Mute))));
        pet = Look.Switch("", true); pet.Margin = new Thickness(-7, 0, 12, 0); pet.Click += delegate { set.Pet = pet.IsChecked == true; walk.IsEnabled = set.Pet; set.Save(); if (Pet != null) Pet(); }; walk = Look.Switch("自己走动", false); walk.Margin = new Thickness(24, 0, 0, 0); walk.Click += delegate { set.Walk = walk.IsChecked == true; set.Save(); if (Pet != null) Pet(); }; Children.Add(Field("桌面小人", Look.Row(pet, Look.Text("点一下提问，右键出菜单", 12.5, Look.Mute), walk)));
        boot = Look.Switch("", false); boot.Margin = new Thickness(-7, 0, 12, 0); bootSay = Look.Text("", 12.5, Look.Mute); boot.Click += delegate { bool want = boot.IsChecked == true; bootSay.Text = Boot.Set(want) ? BootSays : "没改成，可能被安全软件拦下了"; boot.IsChecked = Boot.On; }; Children.Add(Field("开机启动", Look.Row(boot, bootSay)));
        for (int i = 0; i < 3; i++) { int n = i; size[i] = Pick("size", new[] { "小", "中", "大" }[i], () => { if (filling) return; set.Size = n; set.Save(); }); }
        for (int i = 0; i < 2; i++) { string c = new[] { "CNY", "USD" }[i]; coin[i] = Pick("coin", new[] { "人民币", "美元" }[i], () => { if (filling) return; set.Coin = c; set.Save(); }); } var money = Look.Text("金额显示", 13, Look.Mute); money.Margin = new Thickness(18, 0, 14, 0); Children.Add(Field("文字大小", Look.Row(Look.Row(size), money, Look.Row(coin))));
        var quit = Look.Button("Plain", "退出程序", () => { if (Quit != null) Quit(); }); quit.FontSize = 12.5; quit.Margin = new Thickness(0, 0, -6, 0); var foot = Look.Text("关掉这个窗口后，程序还在右下角。", 12.5, Look.Mute); foot.Margin = new Thickness(10, 0, 0, 0); Children.Add(Look.Ends(foot, quit)); Fill();
    }
    public void Tell(string s, Brush c) { say.Text = s; say.Foreground = c; }
    public string Said { get { return say.Text; } }
    public void Fill() {
        filling = true; url.Text = set.Url; model.Text = set.Model; key.Password = set.GetKey(); hot.Text = KeyName(set.Mod, set.Vk); web.IsChecked = set.Search; only.IsChecked = set.Whole; think.IsChecked = set.Think; show.IsChecked = set.ShowThought; pet.IsChecked = set.Pet; walk.IsChecked = set.Walk; walk.IsEnabled = set.Pet; boot.IsChecked = Boot.On; bootSay.Text = BootSays; Know(); size[Math.Max(0, Math.Min(2, set.Size))].IsChecked = true; coin[set.Coin == "USD" ? 1 : 0].IsChecked = true;
        anth.IsChecked = set.Anthropic; open.IsChecked = !set.Anthropic; filling = false;
    }
    const string BootSays = "登录 Windows 后自己打开，安静待在右下角"; public CheckBox BootBox { get { return boot; } } public CheckBox WalkBox { get { return walk; } }
    /// 思考开关对现在的接口有没有用
    void Know() { bool can = new Client(set).CanThink; think.IsEnabled = can; thinkSay.Text = can ? "先想清楚再回答，更准；关掉更快，但容易认错" : "这家接口的思考由服务商决定，这里管不了"; }
    public CheckBox Think { get { return think; } } public CheckBox ShowBox { get { return show; } } public RadioButton[] Coin { get { return coin; } } public string ThinkSaid { get { return thinkSay.Text; } } // 自测用
    /// 存下来，有问题就说哪里不对
    public string Store() {
        bool a = anth.IsChecked == true; Uri to; try { to = Client.Address(url.Text, a); } catch (UserError e) { return e.Message; }
        if (model.Text.Trim().Length == 0) return "还没填模型名。"; if (key.Password.Trim().Length == 0 && !to.IsLoopback) return "还没填 Key。";
        string old = ""; try { old = Client.Address(set.Url, set.Anthropic).Host; } catch (UserError) { }
        if (old.Length > 0 && old != to.Host && asked != to.Host && key.Password.Length > 0 && key.Password == set.GetKey()) { asked = to.Host; key.Password = ""; return "接口换了一家，Key 要重新填。"; } // 不把这家的 Key 发给别家
        set.Format = a ? "anthropic" : "openai"; set.Url = url.Text.Trim(); set.Model = model.Text.Trim(); try { set.SetKey(key.Password.Trim()); } catch (Exception) { return "Key 加密失败，没有保存。"; }
        Know(); return set.Save() ? null : "存不了设置，看看程序所在的文件夹能不能写。";
    }
    public void Enter(string u, string m, string k) { url.Text = u; model.Text = m; key.Password = k; } public string KeyBox { get { return key.Password; } } public RadioButton Anth { get { return anth; } } // 自测用
    public void Pressed(Key k, ModifierKeys mod) {
        if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin || k == Key.ImeProcessed || k == Key.None) return;
        int m = (int)(mod & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)), v = KeyInterop.VirtualKeyFromKey(k); bool f = k >= Key.F1 && k <= Key.F24;
        if (!f && (m & 3) == 0) { keySay.Text = "要带上 Ctrl 或 Alt，或者用 F1–F12"; return; }
        if (!Hotkey(m, v)) { keySay.Text = KeyName(m, v) + " 被别的软件占用了，换一个"; return; }
        set.Mod = m; set.Vk = v; set.Save(); hot.Text = KeyName(m, v); keySay.Text = "换好了";
    }
    public string KeySaid { get { return keySay.Text; } }
    public static string KeyName(int mod, int vk) {
        string k = KeyInterop.KeyFromVirtualKey(vk).ToString(); if (Regex.IsMatch(k, @"^D\d$")) k = k.Substring(1);
        return ((mod & 2) != 0 ? "Ctrl + " : "") + ((mod & 1) != 0 ? "Alt + " : "") + ((mod & 4) != 0 ? "Shift + " : "") + k;
    }
}
