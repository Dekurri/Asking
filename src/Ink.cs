// 圈重点用的笔。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PointF = System.Drawing.PointF;

/// 盖在图上的一层，画圈的线。笔画记的是图上的像素，显示时按比例换算
class Ink : Canvas {
    readonly IList<IList<PointF>> strokes;
    readonly PointF from;
    readonly double zoom, thick;
    Polyline line;
    List<PointF> stroke;

    /// zoom：图上一个像素画成多大；from：这一层的左上角是图上的哪一点；thick：线多粗
    public Ink(IList<IList<PointF>> strokes, double zoom, PointF from, double thick) {
        this.strokes = strokes;
        this.zoom = zoom;
        this.from = from;
        this.thick = thick;
        IsHitTestVisible = false;
        Redraw();
    }
    public bool Drawing { get { return stroke != null; } }
    Point On(PointF q) { return new Point((q.X - from.X) * zoom, (q.Y - from.Y) * zoom); }
    Polyline Line() {
        return new Polyline {
            Stroke = Look.Mark, StrokeThickness = thick, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        };
    }
    public void Begin(PointF q) {
        stroke = new List<PointF> { q };
        line = Line();
        line.Points.Add(On(q));
        Children.Add(line);
    }
    /// 画出范围就贴着边
    public void Move(PointF q, System.Drawing.Rectangle keep) {
        q = new PointF(Math.Max(keep.Left, Math.Min(keep.Right - 1, q.X)), Math.Max(keep.Top, Math.Min(keep.Bottom - 1, q.Y)));
        stroke.Add(q);
        line.Points.Add(On(q));
    }
    /// 松手。只是点了一下不算画，返回有没有画上
    public bool End() {
        var s = stroke;
        stroke = null;
        if (Marks.Tiny(s)) { Children.Remove(line); return false; }
        strokes.Add(s);
        return true;
    }
    /// 撤掉最后一笔
    public bool Undo() {
        if (strokes.Count == 0) return false;
        strokes.RemoveAt(strokes.Count - 1);
        Children.RemoveAt(Children.Count - 1);
        return true;
    }
    public void Wipe() { strokes.Clear(); Children.Clear(); }
    /// 笔画在别处改过，重新画一遍
    public void Redraw() {
        Children.Clear();
        foreach (var s in strokes) {
            var l = Line();
            foreach (var q in s) l.Points.Add(On(q));
            Children.Add(l);
        }
    }
}
