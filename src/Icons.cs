using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RdpSwitcher
{
    static class Icons
    {
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        public static Color ColorOf(ColorTag tag)
        {
            switch (tag)
            {
                case ColorTag.Red: return Color.FromArgb(220, 53, 69);
                case ColorTag.Orange: return Color.FromArgb(253, 126, 20);
                case ColorTag.Yellow: return Color.FromArgb(230, 180, 0);
                case ColorTag.Green: return Color.FromArgb(40, 167, 69);
                case ColorTag.Blue: return Color.FromArgb(0, 110, 230);
                case ColorTag.Purple: return Color.FromArgb(111, 66, 193);
                case ColorTag.Gray: return Color.FromArgb(128, 128, 128);
                default: return Color.Empty;
            }
        }

        public static string Key(Node n)
        {
            return (n.IsFolder ? "folder:" : "server:") + Model.Resolve(n).Color;
        }

        public static Image For(Node n, int size)
        {
            return Get(Key(n), size);
        }

        public static Image Get(string key, int size)
        {
            string cacheKey = key + "@" + size;
            Image img;
            if (cache.TryGetValue(cacheKey, out img)) return img;
            string[] parts = key.Split(':');
            var tag = (ColorTag)System.Enum.Parse(typeof(ColorTag), parts[1]);
            img = parts[0] == "folder" ? DrawFolder(tag, size) : DrawServer(tag, size);
            cache[cacheKey] = img;
            return img;
        }

        public static ImageList BuildImageList(int size)
        {
            var list = new ImageList { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
            foreach (ColorTag tag in System.Enum.GetValues(typeof(ColorTag)))
            {
                list.Images.Add("folder:" + tag, Get("folder:" + tag, size));
                list.Images.Add("server:" + tag, Get("server:" + tag, size));
            }
            return list;
        }

        static Bitmap Canvas(int size, out Graphics g)
        {
            var bmp = new Bitmap(size, size);
            g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 16f, size / 16f);
            return bmp;
        }

        static Image DrawFolder(ColorTag tag, int size)
        {
            Graphics g;
            Bitmap bmp = Canvas(size, out g);
            Color c = ColorOf(tag);
            if (c.IsEmpty) c = Color.FromArgb(226, 176, 60);
            using (var back = new SolidBrush(ControlPaint.Dark(c, 0.1f)))
            using (var front = new SolidBrush(c))
            {
                g.FillRectangle(back, 1, 3, 6, 3);
                g.FillRectangle(back, 1, 4, 14, 10);
                g.FillRectangle(front, 1, 6, 14, 8);
            }
            g.Dispose();
            return bmp;
        }

        static Image DrawServer(ColorTag tag, int size)
        {
            Graphics g;
            Bitmap bmp = Canvas(size, out g);
            Color c = ColorOf(tag);
            if (c.IsEmpty) c = Color.FromArgb(70, 100, 140);
            using (var frame = new SolidBrush(c))
            using (var screen = new SolidBrush(Color.FromArgb(235, 242, 250)))
            {
                g.FillRectangle(frame, 1, 2, 14, 10);
                g.FillRectangle(screen, 2.5f, 3.5f, 11, 7);
                g.FillRectangle(frame, 6, 12, 4, 1.5f);
                g.FillRectangle(frame, 4, 13.5f, 8, 1.5f);
            }
            g.Dispose();
            return bmp;
        }

        public static Image Dot(ColorTag tag, int size)
        {
            string key = "dot:" + tag + "@" + size;
            Image img;
            if (cache.TryGetValue(key, out img)) return img;
            var bmp = new Bitmap(size, size);
            Color c = ColorOf(tag);
            if (!c.IsEmpty)
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (var brush = new SolidBrush(c))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillEllipse(brush, 0, 0, size - 1, size - 1);
                }
            }
            cache[key] = bmp;
            return bmp;
        }

        // Логотип вшит в сборку ресурсом (src\app.ico); size — нужный размер, 0 — все размеры.
        public static Icon AppIcon(int size)
        {
            using (System.IO.Stream s = typeof(Icons).Assembly.GetManifestResourceStream("RdpSwitcher.app.ico"))
                return size > 0 ? new Icon(s, size, size) : new Icon(s);
        }
    }

    static class CatalogMenu
    {
        // Дерево каталога в виде вложенных меню (для трея и кнопки «+ Подключить»).
        public static void Fill(ToolStripItemCollection items, Node folder, System.Action<Node> connect)
        {
            foreach (Node child in folder.Children)
            {
                Node n = child;
                if (n.IsFolder)
                {
                    var sub = new ToolStripMenuItem(n.Name, Icons.For(n, 16));
                    Fill(sub.DropDownItems, n, connect);
                    if (sub.DropDownItems.Count > 0) items.Add(sub);
                }
                else items.Add(new ToolStripMenuItem(n.Name, Icons.For(n, 16), delegate { connect(n); }));
            }
        }
    }
}
