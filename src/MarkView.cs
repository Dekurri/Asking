// 把一张小图放大，在上面圈重点。
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PointF = System.Drawing.PointF;

/// 盖住整块屏幕，中间是图。画的线直接记在这张图上，关掉就留着
class MarkView : Grid {
    public event Action Done;
    readonly Pic pic;
    readonly Ink ink;
    readonly double zoom; // 图上一个像素画成多大
    readonly Grid sheet;
    readonly int born = Environment.TickCount;

    /// wide、high：这块屏幕多大；scale：一个界面单位等于几个屏幕像素
    public MarkView(Pic p, double wide, double high, double scale) {
        pic = p;
        Width = wide;
        Height = high;
        zoom = Math.Min(3 / scale, Math.Min((wide - 120) / p.Area.Width, (high - 130) / p.Area.Height));
        ink = new Ink(p.Strokes, zoom, p.Area.Location, Math.Max(2.5, Pictures.Thick(p.Shot) * zoom));
        Background = Look.B(0xFF1B1E24);
        UseLayoutRounding = true;
        Focusable = true;
        FocusVisualStyle = null;
        TextElement.SetFontFamily(this, Look.Font);
        TextOptions.SetTextFormattingMode(this, Look.Mode);

        ImageSource face;
        using (var c = p.Shot.Clone(p.Area, System.Drawing.Imaging.PixelFormat.Format24bppRgb)) face = Look.Source(c);
        var img = new Image { Source = face, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        sheet = new Grid {
            Width = p.Area.Width * zoom, Height = p.Area.Height * zoom, ClipToBounds = true, Cursor = Cursors.Pen,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        sheet.Children.Add(img);
        sheet.Children.Add(ink);
        Children.Add(sheet);
        var tip = Look.Hint(VerticalAlignment.Top, new Thickness(0, 20, 0, 0));
        tip.Text = "按住鼠标，圈出重点";
        var keys = Look.Hint(VerticalAlignment.Bottom, new Thickness(0, 0, 0, 20));
        keys.Text = "Ctrl+Z 撤销一笔　　Esc 或者点图外面，圈好了回去";
        var cross = Look.Button("Plain", "×", Leave);
        cross.FontSize = 24;
        cross.Foreground = Brushes.White;
        cross.ToolTip = "圈好了，回去";
        cross.HorizontalAlignment = HorizontalAlignment.Right;
        cross.VerticalAlignment = VerticalAlignment.Top;
        cross.Margin = new Thickness(0, 10, 16, 0);
        foreach (var e in new UIElement[] { tip, keys, cross }) Children.Add(e);

        sheet.MouseLeftButtonDown += (o, e) => { e.Handled = true; sheet.CaptureMouse(); Down(e.GetPosition(sheet)); };
        sheet.MouseMove += (o, e) => Drag(e.GetPosition(sheet));
        sheet.MouseLeftButtonUp += (o, e) => { e.Handled = true; sheet.ReleaseMouseCapture(); Up(); };
        sheet.LostMouseCapture += delegate { Up(); };
        // 刚打开时点到外面不算，多半是双击小图的第二下
        MouseLeftButtonDown += delegate { if (unchecked(Environment.TickCount - born) > 400) Leave(); };
        PreviewKeyDown += (o, e) => {
            if (e.Key == Key.Escape || e.Key == Key.Enter) { e.Handled = true; Leave(); }
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Undo(); }
        };
        Loaded += delegate { Focus(); };
    }
    PointF Pixel(Point p) { return new PointF((float)(p.X / zoom) + pic.Area.X, (float)(p.Y / zoom) + pic.Area.Y); }
    // 位置都从图的左上角算起
    public void Down(Point p) { ink.Begin(Pixel(p)); }
    public void Drag(Point p) { if (ink.Drawing) ink.Move(Pixel(p), pic.Area); }
    public void Up() { if (ink.Drawing) ink.End(); }
    public bool Undo() { return !ink.Drawing && ink.Undo(); }
    public void Leave() { Up(); if (Done != null) Done(); }
    public Size Sheet { get { return new Size(sheet.Width, sheet.Height); } }
}
