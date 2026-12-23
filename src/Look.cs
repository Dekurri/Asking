// 外观：颜色、按钮样式、小图，还有带影子的圆角窗口。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Documents;
using System.Windows.Shapes;
using GdiBitmap = System.Drawing.Bitmap;

static class Look {
    public static Brush B(uint c) {
        var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c));
        b.Freeze();
        return b;
    }
    public static readonly Brush Ink = B(0xFF23262D), Mute = B(0xFF737986), Line = B(0xFFE4E2DC), Panel = B(0xFFFDFCF9),
        Soft = B(0xFFF3F1EB), Mark = B(0xFFFF5C35), Good = B(0xFF2C8A5B), Bad = B(0xFFC03A1C), Link = B(0xFF2B5FA8);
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
<Style x:Key='Name' TargetType='ButtonBase'><Setter Property='Foreground' Value='#23262D'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Border x:Name='b' CornerRadius='9' Background='Transparent' Padding='7,5,7,5'><ContentPresenter VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#F3F1EB'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#F3F1EB'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Round' TargetType='ButtonBase'><Setter Property='Width' Value='36'/><Setter Property='Height' Value='36'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Grid><Ellipse x:Name='e' Fill='#FF5C35'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='e' Property='Fill' Value='#E94A24'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='e' Property='Stroke' Value='#23262D'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Bare' TargetType='ButtonBase'><Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Border x:Name='b' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.35'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Drop' TargetType='ButtonBase'><Setter Property='Width' Value='18'/><Setter Property='Height' Value='18'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'><Grid><Ellipse x:Name='e' Fill='White' Stroke='#C9C6BE'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='e' Property='Stroke' Value='#23262D'/><Setter TargetName='e' Property='Fill' Value='#F3F1EB'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Switch' TargetType='CheckBox'><Setter Property='Foreground' Value='#737986'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><ContentPresenter VerticalAlignment='Center' Margin='0,0,7,0'/><Border x:Name='b' Width='30' Height='17' CornerRadius='8.5' Background='#CFCCC4' VerticalAlignment='Center'><Ellipse x:Name='d' Width='13' Height='13' Fill='White' HorizontalAlignment='Left' Margin='2,0,2,0'/></Border></StackPanel>
 <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#23262D'/><Setter TargetName='d' Property='HorizontalAlignment' Value='Right'/><Setter Property='Foreground' Value='#23262D'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#FF5C35'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Check' TargetType='CheckBox'><Setter Property='Foreground' Value='#23262D'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='r' CornerRadius='7' Background='Transparent' Padding='8,4,4,4'><DockPanel><Border x:Name='b' Width='16' Height='16' CornerRadius='4' BorderThickness='1.3' BorderBrush='#B5B1A7' Background='White' Margin='0,0,9,0' VerticalAlignment='Center'><Path x:Name='t' Data='M1,5 L4,8 L10,1.5' Stroke='White' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Width='10' Height='8' Stretch='Uniform' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/></Border><ContentPresenter VerticalAlignment='Center'/></DockPanel></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='r' Property='Background' Value='#F3F1EB'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF5C35'/></Trigger><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#23262D'/><Setter TargetName='b' Property='BorderBrush' Value='#23262D'/><Setter TargetName='t' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key='Box' TargetType='Control'><Setter Property='Height' Value='34'/><Setter Property='Foreground' Value='#23262D'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Control'><Border x:Name='b' CornerRadius='8' BorderThickness='1' BorderBrush='#E4E2DC' Background='White' Padding='10,0,10,0'><ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#FF5C35'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='1,0,1,0' Background='#33000000'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");
    public static Style Get(string k) { return (Style)all[k]; }
    public static Style Bar { get { return (Style)all[typeof(ScrollBar)]; } }

    public static TextBlock Text(string s, double size, Brush c) {
        return new TextBlock {
            Text = s, FontSize = size, Foreground = c, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        };
    }
    public static Button Button(string style, object content, Action click) {
        var b = new Button { Style = Get(style), Content = content, VerticalAlignment = VerticalAlignment.Center };
        b.Click += delegate { click(); };
        return b;
    }
    /// 删东西的按钮：点一下先问，再点一下才算。鼠标移开就当没点过
    public static Button Sure(string say, string ask, Action yes) {
        bool armed = false;
        Button b = null;
        Action calm = () => { armed = false; b.Content = say; b.ClearValue(Control.ForegroundProperty); };
        b = Button("Plain", say, () => { if (armed) { calm(); yes(); } else { armed = true; b.Content = ask; b.Foreground = Bad; } });
        b.MouseLeave += delegate { calm(); };
        return b;
    }
    public static CheckBox Switch(string s, bool on) {
        return new CheckBox {
            Style = Get("Switch"), Content = s, FontSize = 13, IsChecked = on, VerticalAlignment = VerticalAlignment.Center
        };
    }
    public static Path Icon(string data, double size, Brush c = null, double thick = 2.2) {
        return new Path {
            Data = Geometry.Parse(data), Stroke = c ?? Brushes.White, StrokeThickness = thick, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = size, Height = size, Stretch = Stretch.Uniform
        };
    }
    public const string Up = "M8,14 V2 M3,7 L8,2 L13,7", Cross = "M0,0 L8,8 M8,0 L0,8",
        Snap = "M1,5 V1 H5 M12,1 H16 V5 M16,12 V16 H12 M5,16 H1 V12 M5,8.5 H12 M8.5,5 V12"; // Snap：取景框里一个加号
    public static T At<T>(T e, int row, int col) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); return e; }
    public static StackPanel Row(params UIElement[] a) {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var e in a) p.Children.Add(e);
        return p;
    }
    /// 小窗最上面那一条，按着能拖动窗口
    public static Border Head(UIElement left, UIElement right) {
        var d = Ends(left, right);
        d.Margin = new Thickness(20, 7, 8, 7);
        return new TopBar {
            Child = d, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll
        };
    }
    /// 只能上下滚的一块
    public static ScrollViewer Scroll() {
        var v = new ScrollViewer {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false
        };
        v.Resources.Add(typeof(ScrollBar), Bar);
        return v;
    }
    /// 右边的东西靠右
    public static DockPanel Ends(UIElement left, UIElement right) {
        var d = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(right, Dock.Right);
        d.Children.Add(right);
        d.Children.Add(left);
        return d;
    }

    public static BitmapSource Source(GdiBitmap b) {
        var d = b.LockBits(
            new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try {
            var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgr24, null, d.Scan0, d.Stride * b.Height, d.Stride);
            s.Freeze();
            return s;
        } finally { b.UnlockBits(d); }
    }
    /// 问题旁边的小图：框住、圈住或贴的那一块，带着圈画的线。放上去能看大一点，所以不缩得太小
    public static List<ImageSource> Crops(Pic p) {
        var o = new List<ImageSource>();
        if (p.Part != null) o.Add(Face(p, p.Part.Value, 1040));
        return o;
    }
    public static BitmapSource Face(Pic p, System.Drawing.Rectangle r, int most) { using (var b = Pictures.Face(p, r, most)) return Source(b); }
    /// 存下来的小图
    public static ImageSource Open(string data) {
        try {
            var s = new BitmapImage();
            s.BeginInit();
            s.CacheOption = BitmapCacheOption.OnLoad;
            s.StreamSource = new System.IO.MemoryStream(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1)));
            s.EndInit();
            s.Freeze();
            return s;
        }
        catch (Exception) { return null; }
    }
    /// 框住的部分，做成一小块。鼠标放上去看大的
    public static UIElement Thumb(ImageSource s, double high) {
        double w = Math.Max(30, Math.Min(150, s.Width / s.Height * (high - 2)));
        var face = new ImageBrush(s) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Left };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        return new Border {
            ToolTip = new Image { Source = s, MaxWidth = 520, MaxHeight = 400, StretchDirection = StretchDirection.DownOnly },
            Height = high, Width = w + 2, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.2), BorderBrush = Mark,
            Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = face
        };
    }
    /// 输入框里的小图：点一下打开，右上角的 × 去掉
    public static UIElement Card(ImageSource s, double high, Action open, Action drop) {
        var pic = (FrameworkElement)Thumb(s, high);
        pic.ToolTip = "点开放大，圈重点";
        pic.Margin = new Thickness(0, 6, 7, 0);
        var face = Button("Bare", pic, open);
        var x = Button("Drop", Icon(Cross, 7, Ink, 1.3), drop);
        x.ToolTip = "去掉这张图";
        x.HorizontalAlignment = HorizontalAlignment.Right;
        x.VerticalAlignment = VerticalAlignment.Top;
        var g = new Grid { Margin = new Thickness(0, 0, 5, 6) };
        g.Children.Add(face);
        g.Children.Add(x);
        return g;
    }
    /// 写在画面上的白字，带点影子
    public static TextBlock Hint(VerticalAlignment side, Thickness margin) {
        var t = Text("", 13, Brushes.White);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = side;
        t.Margin = margin;
        t.IsHitTestVisible = false;
        t.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.7 };
        return t;
    }
    public static bool Shift { get { return (Keyboard.Modifiers & ModifierKeys.Shift) != 0; } }
}

/// 小窗顶上那一条
class TopBar : Border {
    /// 这个东西在不在顶上那一条里
    public static bool Has(object o) {
        for (var d = o as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is TopBar) return true;
        return false;
    }
}

/// 圆角、带影子的窗口。影子画在单独一层，不然字会发虚
class Sheet : Window {
    public Func<object, bool> Twice; // 双击了哪里；返回 true 就是有用，不再当成拖动
    public const double Edge = 22; public static bool Leaving; // 平时关窗口只是收起来
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) {
        base.OnClosing(e);
        if (!Leaving) { e.Cancel = true; Hide(); }
    }
    public static Grid Frame(UIElement body) {
        var g = new Grid { SnapsToDevicePixels = true, UseLayoutRounding = true };
        g.Children.Add(
            new Border {
                Margin = new Thickness(Edge), CornerRadius = new CornerRadius(18), Background = Look.Panel,
                Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0.3 }
            });
        g.Children.Add(
            new Border {
                Margin = new Thickness(Edge), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
                BorderBrush = Look.B(0x14000000), Background = Look.Panel, Child = body
            });
        TextElement.SetFontFamily(g, Look.Font); TextElement.SetForeground(g, Look.Ink); TextOptions.SetTextFormattingMode(g, Look.Mode);
        return g;
    }
    public Sheet(UIElement body, string title) {
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Content = Frame(body);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2 && Twice != null && Twice(e.OriginalSource)) return;
        if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { }
    }
}
