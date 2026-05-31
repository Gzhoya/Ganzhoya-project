using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace InPro.Services;

public static class IconConverterService
{
    private static readonly int[] Sizes = { 16, 24, 32, 48, 64, 128, 256 };

    public static void ConvertPngToIco(string pngPath, string outputIcoPath)
    {
        using var src = new Bitmap(pngPath);
        var pngFrames = new List<byte[]>();

        foreach (var size in Sizes)
        {
            using var resized = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(resized);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, size, size);

            using var ms = new MemoryStream();
            resized.Save(ms, ImageFormat.Png);
            pngFrames.Add(ms.ToArray());
        }

        using var fs = new FileStream(outputIcoPath, FileMode.Create);
        using var bw = new BinaryWriter(fs);
        bw.Write((short)0); // reserved
        bw.Write((short)1); // ICO type
        bw.Write((short)Sizes.Length);

        var offset = 6 + Sizes.Length * 16;
        for (var i = 0; i < Sizes.Length; i++)
        {
            var s = Sizes[i] >= 256 ? 0 : Sizes[i];
            bw.Write((byte)s);
            bw.Write((byte)s);
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((short)1);
            bw.Write((short)32);
            bw.Write(pngFrames[i].Length);
            bw.Write(offset);
            offset += pngFrames[i].Length;
        }

        foreach (var d in pngFrames)
            bw.Write(d);
    }

    private static readonly string PortableMarker = Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath)!, ".portable");

    public static string DefaultIcoDir =>
        File.Exists(PortableMarker)
            ? Path.GetDirectoryName(Environment.ProcessPath)!
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro");

    public static string DefaultIcoPath =>
        Path.Combine(DefaultIcoDir, "InPro.ico");
}
