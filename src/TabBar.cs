using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace RdpSwitcher
{
    // Строка вкладок, появляющаяся у верхнего края монитора поверх полноэкранного mstsc.
    class TabBar : Form
    {
        static readonly Color Back = Color.FromArgb(32, 32, 32);
        static readonly Color Tab = Color.FromArgb(58, 58, 58);
        static readonly Color TabHover = Color.FromArgb(80, 80, 80);
        static readonly Color Active = Color.FromArgb(0, 120, 215);

        readonly ICatalogHost host;
        readonly FlowLayoutPanel tabs = new FlowLayoutPanel();
        readonly FlowLayoutPanel tools = new FlowLayoutPanel();
        readonly ToolTip tips = new ToolTip();
        float scale = 1f;
        public bool MenuOpen;
        public IntPtr Current;

        public TabBar(ICatalogHost host)
        {
            this.host = host;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Back;

            tabs.Dock = DockStyle.Fill;
            tabs.WrapContents = false;
            tools.Dock = DockStyle.Right;
            tools.WrapContents = false;
            tools.AutoSize = true;
            tools.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Controls.Add(tabs);
            Controls.Add(tools);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 /* WS_EX_TOOLWINDOW: не показывать в Alt+Tab */ | 0x8 /* WS_EX_TOPMOST */;
                return cp;
            }
        }

        public void ShowOn(Rectangle monitor, float dpiScale, IntPtr current)
        {
            scale = dpiScale;
            Current = current;
            Bounds = new Rectangle(monitor.Left, monitor.Top, monitor.Width, S(36));
            Rebuild();
            if (!Visible) Show();
            KeepOnTop();
        }

        public void KeepOnTop()
        {
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        int S(int px) { return (int)Math.Round(px * scale); }

        void Rebuild()
        {
            var font = new Font("Segoe UI", 13f * scale, GraphicsUnit.Pixel);
            tabs.SuspendLayout();
            tools.SuspendLayout();
            ClearPanel(tabs);
            ClearPanel(tools);
            tabs.Padding = new Padding(S(4), S(3), 0, 0);
            tools.Padding = new Padding(0, S(3), S(4), 0);

            foreach (SessionInfo s in Sessions.List())
            {
                IntPtr h = s.Handle;
                Button b = MakeButton(s.Title, font, h == Current, S(260));
                if (s.Color != ColorTag.None)
                {
                    b.Image = Icons.Dot(s.Color, S(10));
                    b.TextImageRelation = TextImageRelation.ImageBeforeText;
                    b.ImageAlign = ContentAlignment.MiddleLeft;
                }
                b.Click += delegate { SwitchTo(h); };
                tabs.Controls.Add(b);
            }
            if (tabs.Controls.Count == 0)
                tabs.Controls.Add(new Label { Text = "Нет открытых сеансов", ForeColor = Color.Gray, Font = font, AutoSize = true, Margin = new Padding(S(8), S(8), 0, 0) });

            Button connect = MakeButton("+  Подключить", font, false, 0);
            connect.Click += delegate { ShowConnectMenu(connect); };
            Button catalog = MakeButton("☰", font, false, 0);
            catalog.Click += delegate { Hide(); host.ShowCatalog(); };
            Button minimize = MakeButton("—", font, false, 0);
            minimize.Click += delegate { Hide(); if (Sessions.IsSession(Current)) Native.ShowWindow(Current, Native.SW_MINIMIZE); };
            Button minimizeAll = MakeButton("⇓ Все", font, false, 0);
            minimizeAll.Click += delegate { Hide(); Sessions.MinimizeAll(); };
            Button close = MakeButton("✕", font, false, 0);
            // mstsc сам спросит подтверждение отключения.
            close.Click += delegate { Hide(); if (Sessions.IsSession(Current)) Native.PostMessage(Current, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); };
            tips.SetToolTip(catalog, "Каталог подключений");
            tips.SetToolTip(minimize, "Свернуть текущий сеанс");
            tips.SetToolTip(minimizeAll, "Свернуть все сеансы");
            tips.SetToolTip(close, "Отключить текущий сеанс");
            tools.Controls.AddRange(new Control[] { connect, catalog, minimize, minimizeAll, close });

            tools.ResumeLayout();
            tabs.ResumeLayout();
        }

        void SwitchTo(IntPtr h)
        {
            Hide();
            Current = h;
            Sessions.Activate(h);
        }

        void ShowConnectMenu(Control anchor)
        {
            var menu = new ContextMenuStrip();
            CatalogMenu.Fill(menu.Items, host.Root, delegate(Node n) { Hide(); host.Connect(n); });
            if (menu.Items.Count == 0) menu.Items.Add(new ToolStripMenuItem("Каталог пуст") { Enabled = false });
            MenuOpen = true;
            menu.Closed += delegate { MenuOpen = false; };
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        static void ClearPanel(Control panel)
        {
            while (panel.Controls.Count > 0)
            {
                Control c = panel.Controls[0];
                panel.Controls.RemoveAt(0);
                c.Dispose();
            }
        }

        Button MakeButton(string text, Font font, bool active, int maxWidth)
        {
            var b = new Button
            {
                Text = text,
                Font = font,
                ForeColor = Color.White,
                BackColor = active ? Active : Tab,
                FlatStyle = FlatStyle.Flat,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                AutoEllipsis = true,
                TabStop = false,
                Cursor = Cursors.Hand,
                Padding = new Padding(S(8), 0, S(8), 0),
                Margin = new Padding(0, 0, S(3), 0),
                MinimumSize = new Size(S(34), S(29)),
                MaximumSize = new Size(maxWidth, S(29))
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = active ? Active : TabHover;
            return b;
        }
    }

    // Следит за мышью: задержали курсор у верхнего края полноэкранного сеанса — показываем вкладки.
    class TabBarController : IDisposable
    {
        const int TriggerDelayMs = 250;
        const int HideDelayMs = 600;

        readonly TabBar bar;
        readonly Timer timer = new Timer { Interval = 80 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        long edgeSince = -1;
        long lastInside;
        IntPtr lastSession;

        public TabBarController(ICatalogHost host)
        {
            bar = new TabBar(host);
            IntPtr forceHandle = bar.Handle;
            timer.Tick += OnTick;
            timer.Start();
        }

        public void ShowAtCursor()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            Show(Native.MonitorFromPoint(p, Native.MONITOR_DEFAULTTONEAREST));
        }

        void Show(IntPtr monitor)
        {
            bar.ShowOn(Native.MonitorRect(monitor), Native.DpiScale(monitor), lastSession);
            lastInside = clock.ElapsedMilliseconds;
        }

        void OnTick(object sender, EventArgs e)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (Sessions.IsSession(fg)) lastSession = fg;

            Native.POINT p;
            if (!Native.GetCursorPos(out p)) return;
            long now = clock.ElapsedMilliseconds;

            if (bar.Visible)
            {
                Rectangle r = bar.Bounds;
                r.Inflate(0, 8);
                if (bar.MenuOpen || r.Contains(p.X, p.Y)) lastInside = now;
                else if (now - lastInside > HideDelayMs) bar.Hide();
                else bar.KeepOnTop();
                return;
            }

            IntPtr monitor = Native.MonitorFromPoint(p, Native.MONITOR_DEFAULTTONEAREST);
            Rectangle mr = Native.MonitorRect(monitor);
            if (p.Y <= mr.Top + 1 && Sessions.IsSession(fg) && Native.CoversMonitor(fg, mr))
            {
                if (edgeSince < 0) edgeSince = now;
                else if (now - edgeSince >= TriggerDelayMs)
                {
                    Show(monitor);
                    edgeSince = -1;
                }
            }
            else edgeSince = -1;
        }

        public void Dispose()
        {
            timer.Stop();
            bar.Close();
        }
    }
}
