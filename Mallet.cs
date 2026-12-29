using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class MakeIcon
{
    static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        using (var w = new BinaryWriter(File.Create(args[0])))
        {
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)sizes.Length);
            int off = 6 + sizes.Length * 16;
            var data = new MemoryStream();
            foreach (int n in sizes)
            {
                using (var b = new Bitmap(n, n))
                {
                    using (var g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.ScaleTransform(n / 128f, n / 128f);
                        using (var p = new GraphicsPath())
                        {
                            p.AddArc(4, 4, 52, 52, 180, 90);
                            p.AddArc(72, 4, 52, 52, 270, 90);
                            p.AddArc(72, 72, 52, 52, 0, 90);
                            p.AddArc(4, 72, 52, 52, 90, 90);
                            p.CloseFigure();
                            g.FillPath(new SolidBrush(Color.FromArgb(22, 22, 23)), p);
                            using (var line = new Pen(Color.FromArgb(125, 125, 125), 2))
                                g.DrawPath(line, p);
                        }
                        g.TranslateTransform(64, 64);
                        g.RotateTransform(40);
                        using (var grip = new Pen(Color.White, 16))
                        {
                            grip.EndCap = LineCap.Round;
                            g.DrawLine(grip, 0, -6, 0, 44);
                        }
                        using (var head = new GraphicsPath())
                        {
                            head.AddArc(-42, -39, 10, 10, 180, 90);
                            head.AddArc(32, -39, 10, 10, 270, 90);
                            head.AddArc(32, -12, 10, 10, 0, 90);
                            head.AddArc(-42, -12, 10, 10, 90, 90);
                            head.CloseFigure();
                            g.FillPath(Brushes.White, head);
                        }
                        if (n >= 32)
                            using (var mark = new Pen(Color.FromArgb(22, 22, 23), 3))
                            {
                                g.DrawLine(mark, -30, -41, -30, 0);
                                g.DrawLine(mark, 30, -41, 30, 0);
                            }
                        g.ResetTransform();
                        if (n == 128)
                            b.Save("ToolPreview.png", ImageFormat.Png);
                    }
                    var ms = new MemoryStream();
                    b.Save(ms, ImageFormat.Png);
                    byte[] bytes = ms.ToArray();
                    w.Write((byte)n);
                    w.Write((byte)n);
                    w.Write((short)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write(bytes.Length);
                    w.Write(off);
                    off += bytes.Length;
                    data.Write(bytes, 0, bytes.Length);
                }
            }
            w.Write(data.ToArray());
        }
    }
}
