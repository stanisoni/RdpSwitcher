using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("RdpSwitcher")]
[assembly: System.Reflection.AssemblyProduct("RdpSwitcher")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace RdpSwitcher
{
    static class Program
    {
        const string MutexName = "RdpSwitcher_SingleInstance";
        const string ShowEventName = "RdpSwitcher_ShowCatalog";

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // Уже запущено — просим первый экземпляр показать каталог.
                    try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                    return;
                }
                bool startInTray = Array.IndexOf(args, "--tray") >= 0;
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    Native.EnableDpiAwareness();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new AppController(showEvent, !startInTray));
                }
            }
        }
    }

    interface ICatalogHost
    {
        Node Root { get; }
        void Changed();
        void Connect(Node n);
        void ShowCatalog();
        void NotifyHidden();
        void Exit();
        bool Autostart { get; set; }
    }

    class AppController : ApplicationContext, ICatalogHost
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        readonly Node root;
        readonly MainForm main;
        readonly TabBarController tabBar;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer saveTimer = new System.Windows.Forms.Timer { Interval = 700 };
        bool hiddenHintShown;

        public AppController(EventWaitHandle showEvent, bool showCatalog)
        {
            string warning;
            root = Store.Load(out warning);
            Sessions.FindNode = id => Model.FindById(root, id);
            Sessions.AllNodes = () => Model.All(root);

            main = new MainForm(this);
            IntPtr forceHandle = main.Handle;
            tabBar = new TabBarController(this);

            trayMenu.Items.Add("..."); // пустое меню не открывается; содержимое строится при открытии
            trayMenu.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e) { BuildTrayMenu(); e.Cancel = false; };
            tray = new NotifyIcon { Icon = Icons.AppIcon(SystemInformation.SmallIconSize.Width), Text = "RdpSwitcher", Visible = true, ContextMenuStrip = trayMenu };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowCatalog(); };

            saveTimer.Tick += delegate { saveTimer.Stop(); SaveNow(); };
            ThreadPool.RegisterWaitForSingleObject(showEvent, delegate { main.BeginInvoke(new Action(ShowCatalog)); }, null, -1, false);

            if (showCatalog) ShowCatalog();
            if (warning != null) MessageBox.Show(warning, "RdpSwitcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public Node Root { get { return root; } }

        public void Changed()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        void SaveNow()
        {
            try { Store.Save(root); }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось сохранить каталог:\n" + ex.Message, "RdpSwitcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void Connect(Node n)
        {
            try { Launcher.Connect(n); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "RdpSwitcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void ShowCatalog()
        {
            main.Show();
            if (main.WindowState == FormWindowState.Minimized) main.WindowState = FormWindowState.Normal;
            main.Activate();
        }

        public void NotifyHidden()
        {
            if (hiddenHintShown) return;
            hiddenHintShown = true;
            tray.ShowBalloonTip(4000, "RdpSwitcher работает в трее",
                "Панель вкладок появляется у верхнего края полноэкранного сеанса. Выход — правый клик по значку.", ToolTipIcon.Info);
        }

        void BuildTrayMenu()
        {
            trayMenu.Items.Clear();
            var catalog = new ToolStripMenuItem("Каталог подключений", null, delegate { ShowCatalog(); });
            catalog.Font = new Font(catalog.Font, FontStyle.Bold);
            trayMenu.Items.Add(catalog);
            var connect = new ToolStripMenuItem("Подключить");
            CatalogMenu.Fill(connect.DropDownItems, root, Connect);
            connect.Enabled = connect.DropDownItems.Count > 0;
            trayMenu.Items.Add(connect);
            trayMenu.Items.Add("Показать панель вкладок", null, delegate { tabBar.ShowAtCursor(); });
            trayMenu.Items.Add("Свернуть все сеансы", null, delegate { Sessions.MinimizeAll(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            var autostart = new ToolStripMenuItem("Запускать вместе с Windows") { Checked = Autostart };
            autostart.Click += delegate { Autostart = !Autostart; };
            trayMenu.Items.Add(autostart);
            trayMenu.Items.Add("Выход", null, delegate { Exit(); });
        }

        public bool Autostart
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("RdpSwitcher") != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("RdpSwitcher", "\"" + Application.ExecutablePath + "\" --tray");
                    else k.DeleteValue("RdpSwitcher", false);
                }
            }
        }

        public void Exit()
        {
            saveTimer.Stop();
            SaveNow();
            tabBar.Dispose();
            tray.Visible = false;
            tray.Dispose();
            main.ReallyClose = true;
            main.Close();
            ExitThread();
        }
    }
}
