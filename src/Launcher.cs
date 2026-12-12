using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RdpSwitcher
{
    class SessionInfo
    {
        public IntPtr Handle;
        public string Title;
        public ColorTag Color;
        public Node Node;
    }

    // Открытые окна mstsc. Окна, запущенные из каталога, узнаём по PID процесса, остальные
    // (открытые до перезапуска программы или вручную) — по адресу в заголовке окна.
    static class Sessions
    {
        const string MstscClass = "TscShellContainerClass";
        const int StartTimeoutSec = 60;
        static readonly List<IntPtr> order = new List<IntPtr>();
        static readonly Dictionary<int, string> launched = new Dictionary<int, string>();
        // Подключения, у которых ещё нет окна сеанса (идёт подключение, вопрос о сертификате и т.п.).
        static readonly Dictionary<string, Process> starting = new Dictionary<string, Process>();
        public static Func<string, Node> FindNode = delegate { return null; };
        public static Func<IEnumerable<Node>> AllNodes = delegate { return new Node[0]; };

        public static void Register(Process p, Node n)
        {
            launched[p.Id] = n.Id;
            starting[n.Id] = p;
        }

        public static bool IsSession(IntPtr h)
        {
            return h != IntPtr.Zero && Native.ClassOf(h) == MstscClass;
        }

        public static List<SessionInfo> List()
        {
            var found = new List<IntPtr>();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (Native.IsWindowVisible(h) && IsSession(h)) found.Add(h);
                return true;
            }, IntPtr.Zero);
            // Сохраняем порядок обнаружения, чтобы вкладки не прыгали.
            order.RemoveAll(h => !found.Contains(h));
            foreach (IntPtr h in found) if (!order.Contains(h)) order.Add(h);

            var result = new List<SessionInfo>();
            foreach (IntPtr h in order)
            {
                string id;
                int pid = Native.ProcessIdOf(h);
                Node node = launched.TryGetValue(pid, out id) ? FindNode(id) : null;
                if (node == null)
                {
                    node = NodeForAddress(AddressOf(h));
                    if (node != null) launched[pid] = node.Id;
                }
                result.Add(new SessionInfo
                {
                    Handle = h,
                    Node = node,
                    Title = node != null ? node.Name : ShortTitle(Native.TextOf(h)),
                    Color = node != null ? Model.Resolve(node).Color : ColorTag.None
                });
            }
            return result;
        }

        // Окно уже открытого сеанса этого подключения или любого сеанса к тому же серверу:
        // второе подключение тем же пользователем выбило бы первый сеанс.
        public static IntPtr WindowFor(Node n)
        {
            List<SessionInfo> sessions = List();
            foreach (SessionInfo s in sessions) if (s.Node == n) return s.Handle;
            Effective e = Model.Resolve(n);
            foreach (SessionInfo s in sessions)
                if (Launcher.SameServer(AddressOf(s.Handle), e)) return s.Handle;
            return IntPtr.Zero;
        }

        // Подключение запущено, но окна сеанса ещё нет. Возвращает окно процесса (диалог
        // подключения или ошибки), если оно есть; null — подключение не запускалось или завершилось.
        public static IntPtr? StartingWindow(Node n)
        {
            Process p;
            if (!starting.TryGetValue(n.Id, out p)) return null;
            bool alive;
            try { p.Refresh(); alive = !p.HasExited && (DateTime.Now - p.StartTime).TotalSeconds < StartTimeoutSec; }
            catch { alive = false; }
            if (!alive)
            {
                starting.Remove(n.Id);
                return null;
            }
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (Native.IsWindowVisible(h) && Native.ProcessIdOf(h) == p.Id) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static Node NodeForAddress(string address)
        {
            if (address.Length == 0) return null;
            foreach (Node n in AllNodes())
                if (!n.IsFolder && Launcher.SameServer(address, Model.Resolve(n))) return n;
            return null;
        }

        // "10.0.0.5:3390 - Подключение к удаленному рабочему столу" -> "10.0.0.5:3390"
        static string AddressOf(IntPtr h)
        {
            string title = Native.TextOf(h);
            int i = title.LastIndexOf(" - ");
            return (i > 0 ? title.Substring(0, i) : title).Trim();
        }

        // "PROD - 10.0.0.5 - Подключение к удаленному рабочему столу" -> "PROD - 10.0.0.5"
        static string ShortTitle(string title)
        {
            int i = title.LastIndexOf(" - ");
            string t = i > 0 ? title.Substring(0, i) : title;
            return t.Length == 0 ? "(без имени)" : t;
        }

        public static void MinimizeAll()
        {
            foreach (SessionInfo s in List())
                if (!Native.IsIconic(s.Handle)) Native.ShowWindow(s.Handle, Native.SW_MINIMIZE);
        }

        public static void Activate(IntPtr h)
        {
            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
            if (!Native.SetForegroundWindow(h))
            {
                // Нажатие Alt снимает запрет Windows на смену активного окна.
                Native.keybd_event(0x12, 0, 0, UIntPtr.Zero);
                Native.keybd_event(0x12, 0, 2, UIntPtr.Zero);
                Native.SetForegroundWindow(h);
            }
        }
    }

    static class Launcher
    {
        // Начиная с обновлений Windows апреля 2026 г. открытие неподписанного .rdp-файла вызывает
        // предупреждение «Неизвестное удалённое подключение», а перенаправления (буфер обмена и т.п.)
        // в нём по умолчанию выключены. Запуск «mstsc /v:адрес» предупреждения не вызывает и берёт
        // параметры из Default.rdp — поэтому пишем параметры туда прямо перед запуском.
        public static readonly string DefaultRdp = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Default.rdp");
        public static readonly string DefaultRdpBackup = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "Default.rdp.original");

        public static void Connect(Node n)
        {
            IntPtr existing = Sessions.WindowFor(n);
            if (existing != IntPtr.Zero)
            {
                Sessions.Activate(existing);
                return;
            }
            IntPtr? pending = Sessions.StartingWindow(n);
            if (pending.HasValue)
            {
                // Повторный клик, пока сеанс ещё подключается: второй mstsc не запускаем.
                if (pending.Value != IntPtr.Zero) Sessions.Activate(pending.Value);
                return;
            }

            Effective e = Model.Resolve(n);
            if (e.Host.Length == 0)
                throw new InvalidOperationException("У подключения «" + n.Name + "» не указан адрес.");
            if (e.User.Length > 0 && e.Password.Length > 0)
                Secret.SaveRdpCredential(e.Host, e.FullUser, e.Password);

            Screen screen = ScreenFor(e.Monitor);
            WriteDefaultRdp(BuildRdp(e, screen.Bounds, screen.WorkingArea));
            if (e.Drives) AllowDriveRedirection(e);

            Process p = Process.Start("mstsc.exe", "/v:" + Address(e) + (e.Admin ? " /admin" : ""));
            if (p == null) return;
            Sessions.Register(p, n);
            // Даём mstsc прочитать Default.rdp, прежде чем следующее подключение его перезапишет.
            try { p.WaitForInputIdle(5000); } catch { }
        }

        static string Address(Effective e)
        {
            bool hostHasPort = e.Host.IndexOf(':') > 0 && e.Host.IndexOf(':') == e.Host.LastIndexOf(':');
            return e.Host + (e.Port != 3389 && !hostHasPort ? ":" + e.Port : "");
        }

        // Адрес из заголовка окна mstsc указывает на тот же сервер, что и подключение?
        public static bool SameServer(string address, Effective e)
        {
            return e.Host.Length > 0 && address.Length > 0
                && string.Equals(NormalizeAddress(address), NormalizeAddress(Address(e)), StringComparison.OrdinalIgnoreCase);
        }

        static string NormalizeAddress(string address)
        {
            string a = address.Trim();
            return a.EndsWith(":3389") ? a.Substring(0, a.Length - 5) : a;
        }

        // При перенаправлении дисков mstsc спрашивает разрешение для каждого сервера и запоминает
        // ответ «больше не спрашивать» в LocalDevices. Диски включены в настройках подключения —
        // записываем тот же ответ заранее (бит 1 — диски, 4 — буфер обмена).
        static void AllowDriveRedirection(Effective e)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Terminal Server Client\LocalDevices"))
            {
                foreach (string name in new[] { e.Host, Address(e) })
                {
                    object current = key.GetValue(name);
                    int flags = current is int ? (int)current : 0;
                    key.SetValue(name, flags | 0x5, RegistryValueKind.DWord);
                }
            }
        }

        static void WriteDefaultRdp(string content)
        {
            // Один раз сохраняем исходный Default.rdp пользователя.
            if (File.Exists(DefaultRdp) && !File.Exists(DefaultRdpBackup))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DefaultRdpBackup));
                File.Copy(DefaultRdp, DefaultRdpBackup);
            }
            // Default.rdp обычно скрытый, а в скрытый файл File.WriteAllText писать не даёт.
            if (File.Exists(DefaultRdp)) File.SetAttributes(DefaultRdp, FileAttributes.Normal);
            File.WriteAllText(DefaultRdp, content, Encoding.Unicode);
            File.SetAttributes(DefaultRdp, FileAttributes.Hidden);
        }

        // Мониторы нумеруются слева направо.
        public static Screen ScreenFor(MonitorChoice choice)
        {
            int index = (int)choice - (int)MonitorChoice.First;
            if (index < 0) return Screen.PrimaryScreen;
            List<Screen> screens = Screen.AllScreens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ToList();
            return index < screens.Count ? screens[index] : Screen.PrimaryScreen;
        }

        public static string BuildRdp(Effective e, Rectangle monitor, Rectangle workArea)
        {
            var sb = new StringBuilder();
            Action<string> line = s => sb.Append(s).Append("\r\n");

            line("full address:s:" + Address(e));
            if (e.User.Length > 0) line("username:s:" + e.FullUser);
            line("prompt for credentials:i:0");
            line("authentication level:i:2");
            if (e.Admin) line("administrative session:i:1");

            // Окно ставится на нужный монитор через winposstr; во весь экран mstsc разворачивается на нём же.
            Rectangle win = e.Fullscreen ? monitor : workArea;
            line("screen mode id:i:" + (e.Fullscreen ? 2 : 1));
            line("desktopwidth:i:" + win.Width);
            line("desktopheight:i:" + win.Height);
            line("winposstr:s:0," + (e.Fullscreen ? 1 : 3) + "," + win.Left + "," + win.Top + "," + win.Right + "," + win.Bottom);
            line("use multimon:i:0");
            line("dynamic resolution:i:1");
            line("smart sizing:i:0");
            line("session bpp:i:32");
            line("displayconnectionbar:i:1");
            line("pinconnectionbar:i:0");

            line("connection type:i:7");
            line("networkautodetect:i:1");
            line("bandwidthautodetect:i:1");
            line("autoreconnection enabled:i:1");
            line("bitmapcachepersistenable:i:1");
            line("disable wallpaper:i:" + (e.Wallpaper ? 0 : 1));
            line("allow font smoothing:i:1");
            line("allow desktop composition:i:1");
            line("disable themes:i:0");

            line("redirectclipboard:i:" + (e.Clipboard ? 1 : 0));
            line("drivestoredirect:s:" + (e.Drives ? "*" : ""));
            line("redirectprinters:i:" + (e.Printers ? 1 : 0));
            line("redirectcomports:i:0");
            line("redirectsmartcards:i:0");
            line("audiomode:i:" + (e.Sound == SoundMode.Remote ? 1 : e.Sound == SoundMode.None ? 2 : 0));
            line("keyboardhook:i:" + (e.Keys == WinKeys.Local ? 0 : e.Keys == WinKeys.Remote ? 1 : 2));
            return sb.ToString();
        }
    }
}
