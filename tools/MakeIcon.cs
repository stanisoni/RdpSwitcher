// Рисует логотип RdpSwitcher и сохраняет src\app.ico (несколько размеров, 32-бит DIB).
// Запуск: tools\make-icon.cmd
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

    static int Main(string[] args)
    {
        string output = args.Length > 0 ? args[0] : "app.ico";
        var frames = new byte[Sizes.Length][];
        for (int i = 0; i < Sizes.Length; i++)
            using (Bitmap bmp = Draw(Sizes[i])) frames[i] = ToDib(bmp);

        using (var w = new BinaryWriter(File.Create(output)))
        {
            w.Write((short)0);
            w.Write((short)1);
            w.Write((short)Sizes.Length);
            int offset = 6 + 16 * Sizes.Length;
            for (int i = 0; i < Sizes.Length; i++)
            {
                w.Write((byte)(Sizes[i] >= 256 ? 0 : Sizes[i]));
                w.Write((byte)(Sizes[i] >= 256 ? 0 : Sizes[i]));
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((short)1);
                w.Write((short)32);
                w.Write(frames[i].Length);
                w.Write(offset);
                offset += frames[i].Length;
            }
            foreach (byte[] f in frames) w.Write(f);
        }
        if (args.Length > 1)
            using (Bitmap preview = Draw(256)) preview.Save(args[1], ImageFormat.Png);
        Console.WriteLine("Saved " + output);
        return 0;
    }

    // Логотип: синий скруглённый квадрат, в нём окно с вкладками сверху и подставка монитора.
    static Bitmap Draw(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float k = size / 256f;
            g.ScaleTransform(k, k);
            bool small = size <= 24;

            using (GraphicsPath bg = Rounded(8, 8, 240, 240, small ? 36 : 48))
            using (var fill = new LinearGradientBrush(new PointF(0, 8), new PointF(0, 248),
                       Color.FromArgb(30, 144, 255), Color.FromArgb(0, 84, 166)))
                g.FillPath(fill, bg);

            using (var white = new SolidBrush(Color.White))
            using (var dim = new SolidBrush(Color.FromArgb(small ? 170 : 130, 255, 255, 255)))
            using (var accent = new SolidBrush(Color.FromArgb(0, 120, 215)))
            {
                // вкладки: активная (слева) сливается с окном, остальные полупрозрачные
                using (GraphicsPath t1 = Rounded(38, 50, 78, 44, 12)) g.FillPath(white, t1);
                using (GraphicsPath t2 = Rounded(124, 56, 50, 36, 10)) g.FillPath(dim, t2);
                if (!small) using (GraphicsPath t3 = Rounded(182, 56, 36, 36, 10)) g.FillPath(dim, t3);

                // окно сеанса
                using (GraphicsPath screen = Rounded(38, 84, 180, 104, 14)) g.FillPath(white, screen);
                if (!small)
                {
                    g.FillRectangle(accent, 58, 106, 70, 12);
                    g.FillRectangle(accent, 58, 128, 110, 12);
                    g.FillRectangle(accent, 58, 150, 90, 12);
                }

                // подставка монитора
                g.FillRectangle(white, 112, 188, 32, 18);
                using (GraphicsPath stand = Rounded(80, 204, 96, 16, 8)) g.FillPath(white, stand);
            }
        }
        return bmp;
    }

    static GraphicsPath Rounded(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // Кадр ICO: BITMAPINFOHEADER + BGRA снизу вверх + пустая AND-маска.
    static byte[] ToDib(Bitmap bmp)
    {
        int n = bmp.Width;
        int maskRow = ((n + 31) / 32) * 4;
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(40);
            w.Write(n);
            w.Write(n * 2);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(0);
            w.Write(n * n * 4 + maskRow * n);
            w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = n - 1; y >= 0; y--)
                for (int x = 0; x < n; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
                }
            w.Write(new byte[maskRow * n]);
            return ms.ToArray();
        }
    }
}
