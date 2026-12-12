using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace RdpSwitcher.Tests
{
    // Автотесты без внешних зависимостей: SelfTest.exe [папка-для-скриншотов]
    static class SelfTest
    {
        static int failures;

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Run("Каталог: наследование", Inheritance);
            Run("Каталог: сохранение и загрузка", StoreRoundTrip);
            Run("Каталог: перенос из %APPDATA%", MigrateLegacy);
            Run("Каталог: дублирование", CloneNewIds);
            Run("Логотип в ресурсах", () => { using (Icon i = Icons.AppIcon(16)) Equal(16, i.Width, "размер"); });
            Run("RDP-файл", RdpFile);
            Run("Повторное подключение: тот же сервер", SameServer);
            if (args.Length > 0) Run("Скриншоты окон", () => Screenshots(args[0]));

            Console.WriteLine(failures == 0 ? "ВСЕ ТЕСТЫ ПРОЙДЕНЫ" : "ОШИБОК: " + failures);
            return failures == 0 ? 0 : 1;
        }

        static void Run(string name, Action test)
        {
            try
            {
                test();
                Console.WriteLine("OK    " + name);
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine("FAIL  " + name + ": " + ex.Message);
            }
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static void Equal(object expected, object actual, string what)
        {
            if (!Equals(expected, actual)) throw new Exception(what + ": ожидалось «" + expected + "», получено «" + actual + "»");
        }

        // ---------- каталог ----------

        static Node SampleCatalog()
        {
            Node root = Store.NewRoot();
            root.Monitor = MonitorChoice.Second;
            var prod = new Node { IsFolder = true, Name = "Прод", Expanded = true, Color = ColorTag.Red, User = "admin", Domain = "CORP", Password = Secret.Protect("pw1") };
            var test = new Node { IsFolder = true, Name = "Тест", Expanded = true, Color = ColorTag.Green, User = "tester" };
            Model.Move(prod, root, -1);
            Model.Move(test, root, -1);
            Model.Move(new Node { Name = "SQL01", Host = "10.0.0.5", Description = "Основная база" }, prod, -1);
            Model.Move(new Node { Name = "1C-APP", Host = "app01.corp.local", Drives = YesNo.Yes }, prod, -1);
            Model.Move(new Node { Name = "TEST01", Host = "10.0.1.20", Port = 3390, Fullscreen = YesNo.No }, test, -1);
            return root;
        }

        static void Inheritance()
        {
            Node root = SampleCatalog();
            Node sql = Model.All(root).First(n => n.Name == "SQL01");
            Effective e = Model.Resolve(sql);
            Equal("CORP\\admin", e.FullUser, "пользователь");
            Equal("pw1", e.Password, "пароль");
            Equal(MonitorChoice.Second, e.Monitor, "монитор");
            Equal(ColorTag.Red, e.Color, "цвет");
            Equal(true, e.Fullscreen, "полный экран по умолчанию");
            Equal(false, e.Drives, "диски по умолчанию");

            Node test01 = Model.All(root).First(n => n.Name == "TEST01");
            Effective x = Model.Resolve(test01);
            Equal("tester", x.FullUser, "пользователь без домена");
            Equal("", x.Password, "пароль не задан");
            Equal(false, x.Fullscreen, "полный экран выключен");
        }

        static void StoreRoundTrip()
        {
            string original = Store.FilePath;
            Store.FilePath = Path.Combine(Path.GetTempPath(), "rdpswitcher-test-" + Guid.NewGuid().ToString("N"), "catalog.xml");
            try
            {
                Node root = SampleCatalog();
                Store.Save(root);
                Store.Save(root); // второе сохранение создаёт .bak
                Check(File.Exists(Store.FilePath + ".bak"), "нет резервной копии");
                string xml = File.ReadAllText(Store.FilePath);
                Check(xml.IndexOf("pw1") < 0, "пароль сохранён открытым текстом");

                string warning;
                Node loaded = Store.Load(out warning);
                Equal(null, warning, "предупреждение");
                Equal(5, Model.All(loaded).Count(n => n != loaded), "узлов");
                Node sql = Model.All(loaded).First(n => n.Name == "SQL01");
                Equal("pw1", Model.Resolve(sql).Password, "пароль после загрузки");
                Equal("Основная база", sql.Description, "описание");

                File.WriteAllText(Store.FilePath, "<broken");
                loaded = Store.Load(out warning);
                Check(warning != null, "нет предупреждения о повреждённом файле");
                Equal(5, Model.All(loaded).Count(n => n != loaded), "узлов из резервной копии");
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(Store.FilePath), true);
                Store.FilePath = original;
            }
        }

        static void MigrateLegacy()
        {
            string original = Store.FilePath, originalLegacy = Store.LegacyFilePath;
            string dir = Path.Combine(Path.GetTempPath(), "rdpswitcher-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Store.LegacyFilePath = Path.Combine(dir, "appdata", "catalog.xml");
                Store.FilePath = Store.LegacyFilePath;
                Store.Save(SampleCatalog());
                Store.FilePath = Path.Combine(dir, "portable", "catalog.xml");

                string warning;
                Node loaded = Store.Load(out warning);
                Equal(null, warning, "предупреждение");
                Check(File.Exists(Store.FilePath), "каталог не сохранён рядом с exe");
                Check(File.Exists(Store.LegacyFilePath), "старый каталог удалён");
                Equal(5, Model.All(loaded).Count(n => n != loaded), "узлов");
            }
            finally
            {
                Directory.Delete(dir, true);
                Store.FilePath = original;
                Store.LegacyFilePath = originalLegacy;
            }
        }

        static void CloneNewIds()
        {
            Node root = SampleCatalog();
            Node prod = root.Children[0];
            Node copy = Model.Clone(prod);
            Check(copy.Id != prod.Id, "Id папки не изменился");
            Check(copy.Children[0].Id != prod.Children[0].Id, "Id подключения не изменился");
            Equal(copy, copy.Children[0].Parent, "родитель копии");
            Equal(prod.Children.Count, copy.Children.Count, "детей");
        }

        static void RdpFile()
        {
            Node root = SampleCatalog();
            Effective e = Model.Resolve(Model.All(root).First(n => n.Name == "1C-APP"));
            string rdp = Launcher.BuildRdp(e, new Rectangle(1920, 0, 2560, 1440), new Rectangle(1920, 0, 2560, 1400));
            foreach (string line in new[]
            {
                "full address:s:app01.corp.local", "username:s:CORP\\admin", "screen mode id:i:2",
                "desktopwidth:i:2560", "desktopheight:i:1440", "winposstr:s:0,1,1920,0,4480,1440",
                "drivestoredirect:s:*", "redirectclipboard:i:1", "redirectprinters:i:0", "disable wallpaper:i:0"
            })
                Check(rdp.Contains(line + "\r\n"), "нет строки «" + line + "»");
            Check(!rdp.Contains("pw1"), "пароль попал в .rdp");

            Effective x = Model.Resolve(Model.All(root).First(n => n.Name == "TEST01"));
            string windowed = Launcher.BuildRdp(x, new Rectangle(0, 0, 1920, 1080), new Rectangle(0, 0, 1920, 1040));
            Check(windowed.Contains("full address:s:10.0.1.20:3390\r\n"), "порт не добавлен к адресу");
            Check(windowed.Contains("screen mode id:i:1\r\n"), "не оконный режим");
            Check(windowed.Contains("winposstr:s:0,3,0,0,1920,1040\r\n"), "окно не развёрнуто на рабочую область");
        }

        static void SameServer()
        {
            Node root = SampleCatalog();
            Effective app = Model.Resolve(Model.All(root).First(n => n.Name == "1C-APP"));
            Effective test01 = Model.Resolve(Model.All(root).First(n => n.Name == "TEST01"));
            Check(Launcher.SameServer("app01.corp.local", app), "не узнан сервер по адресу");
            Check(Launcher.SameServer("APP01.corp.local:3389", app), "не узнан адрес с портом 3389 и другим регистром");
            Check(Launcher.SameServer("10.0.1.20:3390", test01), "не узнан адрес с портом");
            Check(!Launcher.SameServer("10.0.1.20", test01), "адрес без порта принят за сервер с портом 3390");
            Check(!Launcher.SameServer("app02.corp.local", app), "чужой сервер принят за свой");
            Check(!Launcher.SameServer("", app), "пустой заголовок принят за сервер");
        }

        // ---------- скриншоты ----------

        class FakeHost : ICatalogHost
        {
            readonly Node root;
            public FakeHost(Node root) { this.root = root; }
            public Node Root { get { return root; } }
            public void Changed() { }
            public void Connect(Node n) { }
            public void ShowCatalog() { }
            public void NotifyHidden() { }
            public void Exit() { }
            public bool Autostart { get { return false; } set { } }
        }

        static void Screenshots(string dir)
        {
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            var host = new FakeHost(SampleCatalog());
            using (var form = new MainForm(host))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-3000, -3000);
                form.ShowInTaskbar = false;
                form.Show();
                form.RebuildTree(Model.All(host.Root).First(n => n.Name == "SQL01"));
                Application.DoEvents();
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                    bmp.Save(Path.Combine(dir, "catalog.png"), ImageFormat.Png);
                }
                form.ReallyClose = true;
                form.Close();
            }
        }
    }
}
