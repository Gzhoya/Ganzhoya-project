using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
var outputPath = args.Length > 0 ? args[0] : @"d:\Ganzhoya\project\InPro\app.ico";

// Electric cyan on deep space background
var accent = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0xE5, 0xFF)));
var bg = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0F)));

var pngList = new List<byte[]>();

foreach (var size in sizes)
{
    var isSmall = size <= 24;
    var isMedium = size >= 32 && size <= 48;
    var isLarge = size >= 64;

    var cx = size / 2.0;
    var cy = size / 2.0;
    var badgeR = size * 0.42;               // badge radius
    var badgeMargin = size * 0.06;
    var badgeStroke = isSmall ? 0.0
        : isMedium ? Math.Max(2.5, size * 0.06)
        : Math.Max(3.0, size * 0.022);

    // Mark parameters (inner radius for the Grok slash mark)
    var markR = badgeR * 0.68;
    var markStroke = isSmall ? Math.Max(3.0, size * 0.20)
        : isMedium ? Math.Max(5.0, size * 0.12)
        : Math.Max(6.0, size * 0.045);

    var drawing = new DrawingGroup();

    // ── Circular badge background ──
    var badgeOuter = new EllipseGeometry(new Point(cx, cy), badgeR + badgeMargin, badgeR + badgeMargin);
    badgeOuter.Freeze();
    var badgeInner = new EllipseGeometry(new Point(cx, cy), badgeR, badgeR);
    badgeInner.Freeze();
    drawing.Children.Add(new GeometryDrawing(bg, null, badgeInner));

    // ── Badge border ring ──
    if (!isSmall)
    {
        var ringPen = new Pen(accent, badgeStroke)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        ringPen.Freeze();
        drawing.Children.Add(new GeometryDrawing(null, ringPen, badgeInner));
    }

    // ── Grok mark: thick arc + diagonal slash (MIRRORED) ──
    // The original mark: arc on LEFT side, slash going up-right (pointing bottom-right).
    // Mirrored: arc on RIGHT side, slash going up-left (pointing bottom-left).

    var markPen = new Pen(accent, markStroke)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };
    markPen.Freeze();

    // Build the Grok single continuous path:
    //   (1) Arc from top, clockwise around RIGHT side, to lower-right
    //   (2) Diagonal slash back toward upper-left

    if (isSmall)
    {
        // 16/24: ultra-simplified — just a diagonal slash + top arc hint
        var sGeom = new StreamGeometry();
        using (var ctx = sGeom.Open())
        {
            var mTop = cy - markR;
            var mBot = cy + markR;
            var mLeft = cx - markR;
            var mRight = cx + markR;

            ctx.BeginFigure(new Point(mLeft + 0.3 * markR, mTop + 0.15 * markR), false, false);
            // Thick arc top
            ctx.QuadraticBezierTo(
                new Point(cx, mTop - 0.05 * markR),
                new Point(mRight - 0.2 * markR, mTop + 0.2 * markR),
                true, false);
            // Down the right side
            ctx.QuadraticBezierTo(
                new Point(mRight + 0.02 * markR, cy),
                new Point(mRight - 0.15 * markR, mBot - 0.5 * markR),
                true, false);
            // Slash toward bottom-left
            ctx.LineTo(new Point(mLeft + 0.2 * markR, mBot + 0.1 * markR), true, false);
        }
        sGeom.Freeze();
        drawing.Children.Add(new GeometryDrawing(null, markPen, sGeom));
    }
    else if (isMedium)
    {
        // 32/48: simplified arc + slash
        var sGeom = new StreamGeometry();
        using (var ctx = sGeom.Open())
        {
            // Start at top
            ctx.BeginFigure(new Point(cx, cy - markR), false, false);
            // Arc clockwise around right side to lower-right (about 240°)
            var arcEnd = AngleToPoint(cx, cy, markR, 45); // 45° = lower-right
            ctx.ArcTo(arcEnd,
                new Size(markR, markR), 0, false,
                SweepDirection.Clockwise, true, false);
            // Slash toward upper-left
            var slashEnd = AngleToPoint(cx, cy, markR * 0.85, -120); // upper-left area
            ctx.LineTo(slashEnd, true, false);
        }
        sGeom.Freeze();
        drawing.Children.Add(new GeometryDrawing(null, markPen, sGeom));
    }
    else
    {
        // 64+: full detailed Grok mark
        var sGeom = new StreamGeometry();
        using (var ctx = sGeom.Open())
        {
            // Arc: from top (-90°), clockwise to lower-right (about 50°)
            // That's about 220° of arc around the right side
            var arcStart = AngleToPoint(cx, cy, markR, -90); // top
            var arcEnd = AngleToPoint(cx, cy, markR, 55);    // lower-right
            ctx.BeginFigure(arcStart, false, false);
            ctx.ArcTo(arcEnd,
                new Size(markR, markR), 0, false,
                SweepDirection.Clockwise, true, false);

            // Slash: from lower-right back toward upper-left
            // The slash is the "spike" — it extends from arc endpoint
            var slashTip = AngleToPoint(cx, cy, markR * 0.72, -115);
            ctx.LineTo(slashTip, true, false);

            // Add a small terminal notch at the slash tip for style
            var notchAngle = Math.Atan2(slashTip.Y - arcEnd.Y, slashTip.X - arcEnd.X);
            var notchLen = markStroke * 0.8;
            var notchEnd = new Point(
                slashTip.X - notchLen * Math.Cos(notchAngle + 0.6),
                slashTip.Y - notchLen * Math.Sin(notchAngle + 0.6));
            ctx.LineTo(notchEnd, true, false);
        }
        sGeom.Freeze();
        drawing.Children.Add(new GeometryDrawing(null, markPen, sGeom));
    }

    drawing.Freeze();

    // ── Render to bitmap ──
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
        dc.DrawDrawing(drawing);

    var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    bmp.Render(visual);
    bmp.Freeze();

    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(bmp));
    using var ms = new MemoryStream();
    enc.Save(ms);
    pngList.Add(ms.ToArray());
}

WriteIco(outputPath, sizes, pngList);
Console.WriteLine($"Generated {outputPath} ({sizes.Length} sizes, {pngList.Sum(d => d.Length) / 1024} KB)");

// ═══════════ Helpers ═══════════

static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }

static Point AngleToPoint(double cx, double cy, double r, double deg)
{
    var rad = deg * Math.PI / 180.0;
    return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
}

static void WriteIco(string path, int[] sizes, List<byte[]> data)
{
    using var fs = new FileStream(path, FileMode.Create);
    using var bw = new BinaryWriter(fs);
    bw.Write((short)0); // reserved
    bw.Write((short)1); // ico type
    bw.Write((short)sizes.Length);
    var off = 6 + sizes.Length * 16;
    for (var i = 0; i < sizes.Length; i++)
    {
        var s = sizes[i] >= 256 ? 0 : sizes[i];
        bw.Write((byte)s);
        bw.Write((byte)s);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write((short)1);
        bw.Write((short)32);
        bw.Write(data[i].Length);
        bw.Write(off);
        off += data[i].Length;
    }
    foreach (var d in data) bw.Write(d);
}
