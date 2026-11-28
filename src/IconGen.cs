using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class IconGen
{
    private static void Main()
    {
        int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
        List<byte[]> pngs = new List<byte[]>();
        for (int i = 0; i < sizes.Length; i++) pngs.Add(Render(sizes[i]));

        using (FileStream fs = new FileStream("app.ico", FileMode.Create))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write((uint)pngs[i].Length);
                w.Write((uint)offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < pngs.Count; i++) w.Write(pngs[i]);
        }
        File.WriteAllBytes("icon_preview.png", pngs[pngs.Count - 1]);
        Console.WriteLine("icon generated");
    }

    private static byte[] Render(int size)
    {
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float k = size / 256f;
            RectangleF outer = new RectangleF(5 * k, 5 * k, 246 * k, 246 * k);
            using (GraphicsPath path = RoundRect(outer, 58 * k))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(outer,
                    Color.FromArgb(24, 25, 28), Color.FromArgb(3, 3, 4), 90f))
                {
                    g.FillPath(bg, path);
                }
                g.SetClip(path);
                using (LinearGradientBrush sheen = new LinearGradientBrush(
                    new RectangleF(0, 0, size, size * 0.55f),
                    Color.FromArgb(40, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    g.FillRectangle(sheen, 0, 0, size, size * 0.55f);
                }
                g.ResetClip();
                float bw = 8 * k;
                if (bw < 1.3f) bw = 1.3f;
                using (LinearGradientBrush border = new LinearGradientBrush(outer,
                    Color.FromArgb(245, 245, 245), Color.FromArgb(90, 90, 90), 55f))
                using (Pen pen = new Pen(border, bw))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
            }

            PointF[] mark = new PointF[] {
                new PointF(82 * k, 50 * k), new PointF(156 * k, 50 * k),
                new PointF(194 * k, 84 * k), new PointF(194 * k, 118 * k),
                new PointF(158 * k, 154 * k), new PointF(116 * k, 154 * k),
                new PointF(116 * k, 196 * k), new PointF(99 * k, 216 * k),
                new PointF(82 * k, 196 * k)
            };

            using (LinearGradientBrush ink = new LinearGradientBrush(
                new RectangleF(0, 40 * k, size, 180 * k),
                Color.FromArgb(255, 255, 255), Color.FromArgb(176, 178, 182), 90f))
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(mark);
                g.FillPath(ink, p);
            }

            using (SolidBrush hole = new SolidBrush(Color.FromArgb(8, 8, 9)))
            {
                g.FillPolygon(hole, new PointF[] {
                    new PointF(116 * k, 82 * k), new PointF(148 * k, 82 * k),
                    new PointF(164 * k, 96 * k), new PointF(164 * k, 114 * k),
                    new PointF(148 * k, 128 * k), new PointF(116 * k, 128 * k)
                });
                g.FillPolygon(hole, new PointF[] {
                    new PointF(194 * k, 96 * k), new PointF(180 * k, 108 * k),
                    new PointF(194 * k, 120 * k)
                });
            }

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        GraphicsPath p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
