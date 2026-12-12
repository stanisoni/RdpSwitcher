using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml.Serialization;

namespace RdpSwitcher
{
    // Подписи значений перечислений в PropertyGrid берутся из [Description] у членов.
    public class EnumDisplayConverter : EnumConverter
    {
        public EnumDisplayConverter(Type type) : base(type) { }

        public override object ConvertTo(ITypeDescriptorContext context, CultureInfo culture, object value, Type destinationType)
        {
            if (destinationType == typeof(string) && value != null)
            {
                FieldInfo field = EnumType.GetField(value.ToString());
                if (field != null)
                {
                    var attr = (DescriptionAttribute)Attribute.GetCustomAttribute(field, typeof(DescriptionAttribute));
                    if (attr != null) return attr.Description;
                }
            }
            return base.ConvertTo(context, culture, value, destinationType);
        }

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            var text = value as string;
            if (text != null)
            {
                foreach (FieldInfo field in EnumType.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    var attr = (DescriptionAttribute)Attribute.GetCustomAttribute(field, typeof(DescriptionAttribute));
                    if (attr != null && attr.Description == text) return field.GetValue(null);
                }
            }
            return base.ConvertFrom(context, culture, value);
        }

        public static string Text(object value)
        {
            return (string)new EnumDisplayConverter(value.GetType()).ConvertTo(value, typeof(string));
        }
    }

    // Во всех перечислениях нулевое значение — «наследовать от папки».
    [TypeConverter(typeof(EnumDisplayConverter))]
    public enum YesNo
    {
        [Description("(как в папке)")] Inherit,
        [Description("Да")] Yes,
        [Description("Нет")] No
    }

    [TypeConverter(typeof(EnumDisplayConverter))]
    public enum SoundMode
    {
        [Description("(как в папке)")] Inherit,
        [Description("На этом компьютере")] Local,
        [Description("На удалённом компьютере")] Remote,
        [Description("Не воспроизводить")] None
    }

    [TypeConverter(typeof(EnumDisplayConverter))]
    public enum WinKeys
    {
        [Description("(как в папке)")] Inherit,
        [Description("На этом компьютере")] Local,
        [Description("На удалённом компьютере")] Remote,
        [Description("Только в полноэкранном режиме")] FullscreenOnly
    }

    [TypeConverter(typeof(EnumDisplayConverter))]
    public enum MonitorChoice
    {
        [Description("(как в папке)")] Inherit,
        [Description("Основной")] Primary,
        [Description("Монитор 1 (крайний слева)")] First,
        [Description("Монитор 2")] Second,
        [Description("Монитор 3")] Third,
        [Description("Монитор 4")] Fourth
    }

    [TypeConverter(typeof(EnumDisplayConverter))]
    public enum ColorTag
    {
        [Description("(как в папке)")] Inherit,
        [Description("Без цвета")] None,
        [Description("Красный")] Red,
        [Description("Оранжевый")] Orange,
        [Description("Жёлтый")] Yellow,
        [Description("Зелёный")] Green,
        [Description("Синий")] Blue,
        [Description("Фиолетовый")] Purple,
        [Description("Серый")] Gray
    }

    // Папка или подключение. Пустые/нулевые значения означают «взять из папки выше».
    public class Node
    {
        [XmlAttribute] public string Id = NewId();
        [XmlAttribute] public string Name = "";
        [XmlAttribute] public bool IsFolder;
        [XmlAttribute, DefaultValue(false)] public bool Expanded;

        [DefaultValue("")] public string Host = "";
        [DefaultValue(0)] public int Port;
        [DefaultValue("")] public string User = "";
        [DefaultValue("")] public string Domain = "";
        [DefaultValue("")] public string Password = ""; // зашифрован DPAPI, base64
        [DefaultValue(YesNo.Inherit)] public YesNo Admin;

        [DefaultValue(MonitorChoice.Inherit)] public MonitorChoice Monitor;
        [DefaultValue(YesNo.Inherit)] public YesNo Fullscreen;
        [DefaultValue(YesNo.Inherit)] public YesNo Wallpaper;

        [DefaultValue(YesNo.Inherit)] public YesNo Clipboard;
        [DefaultValue(YesNo.Inherit)] public YesNo Drives;
        [DefaultValue(YesNo.Inherit)] public YesNo Printers;
        [DefaultValue(SoundMode.Inherit)] public SoundMode Sound;
        [DefaultValue(WinKeys.Inherit)] public WinKeys Keys;

        [DefaultValue(ColorTag.Inherit)] public ColorTag Color;
        [DefaultValue("")] public string Description = "";

        [XmlElement("Node")] public List<Node> Children = new List<Node>();
        [XmlIgnore] public Node Parent;

        public static string NewId() { return Guid.NewGuid().ToString("N"); }

        public bool IsAncestorOf(Node other)
        {
            for (Node x = other; x != null; x = x.Parent) if (x == this) return true;
            return false;
        }
    }

    // Итоговые параметры подключения после применения наследования.
    public class Effective
    {
        public string Host = "";
        public int Port;
        public string User = "", Domain = "", Password = "";
        public bool Admin;
        public MonitorChoice Monitor;
        public bool Fullscreen, Wallpaper, Clipboard, Drives, Printers;
        public SoundMode Sound;
        public WinKeys Keys;
        public ColorTag Color;

        public string FullUser
        {
            get { return Domain.Length == 0 ? User : Domain + "\\" + User; }
        }
    }

    public static class Model
    {
        static T Walk<T>(Node n, Func<Node, bool> isSet, Func<Node, T> get, T fallback)
        {
            for (Node x = n; x != null; x = x.Parent) if (isSet(x)) return get(x);
            return fallback;
        }

        static bool Flag(Node n, Func<Node, YesNo> get, bool fallback)
        {
            return Walk(n, x => get(x) != YesNo.Inherit, x => get(x) == YesNo.Yes, fallback);
        }

        public static Effective Resolve(Node n)
        {
            var e = new Effective();
            e.Host = (n.Host ?? "").Trim();
            e.Port = Walk(n, x => x.Port > 0, x => x.Port, 3389);
            e.User = Walk(n, x => !string.IsNullOrEmpty(x.User), x => x.User, "");
            e.Domain = Walk(n, x => !string.IsNullOrEmpty(x.Domain), x => x.Domain, "");
            e.Password = Walk(n, x => !string.IsNullOrEmpty(x.Password), x => Secret.Unprotect(x.Password), "");
            e.Admin = Flag(n, x => x.Admin, false);
            e.Monitor = Walk(n, x => x.Monitor != MonitorChoice.Inherit, x => x.Monitor, MonitorChoice.Primary);
            e.Fullscreen = Flag(n, x => x.Fullscreen, true);
            e.Wallpaper = Flag(n, x => x.Wallpaper, true);
            e.Clipboard = Flag(n, x => x.Clipboard, true);
            e.Drives = Flag(n, x => x.Drives, false);
            e.Printers = Flag(n, x => x.Printers, false);
            e.Sound = Walk(n, x => x.Sound != SoundMode.Inherit, x => x.Sound, SoundMode.Local);
            e.Keys = Walk(n, x => x.Keys != WinKeys.Inherit, x => x.Keys, WinKeys.FullscreenOnly);
            e.Color = Walk(n, x => x.Color != ColorTag.Inherit, x => x.Color, ColorTag.None);
            return e;
        }

        public static string Summary(Node n)
        {
            Effective e = Resolve(n);
            var parts = new List<string>();
            if (!n.IsFolder) parts.Add(e.Host.Length == 0 ? "адрес не указан" : e.Host + (e.Port != 3389 ? ":" + e.Port : ""));
            parts.Add(e.User.Length == 0 ? "пользователь не задан" : e.FullUser);
            parts.Add(e.Password.Length == 0 ? "пароль не задан" : "пароль задан");
            parts.Add(EnumDisplayConverter.Text(e.Monitor) + (e.Fullscreen ? ", во весь экран" : ", в окне"));
            parts.Add("буфер " + (e.Clipboard ? "да" : "нет") + ", диски " + (e.Drives ? "да" : "нет"));
            return string.Join(" · ", parts.ToArray());
        }

        public static void FixParents(Node n)
        {
            foreach (Node c in n.Children)
            {
                c.Parent = n;
                FixParents(c);
            }
        }

        public static Node FindById(Node root, string id)
        {
            if (root.Id == id) return root;
            foreach (Node c in root.Children)
            {
                Node found = FindById(c, id);
                if (found != null) return found;
            }
            return null;
        }

        public static IEnumerable<Node> All(Node root)
        {
            yield return root;
            foreach (Node c in root.Children)
                foreach (Node d in All(c)) yield return d;
        }

        public static Node Clone(Node n)
        {
            var xs = new XmlSerializer(typeof(Node));
            var sw = new StringWriter();
            xs.Serialize(sw, n);
            var copy = (Node)xs.Deserialize(new StringReader(sw.ToString()));
            foreach (Node x in All(copy)) x.Id = Node.NewId();
            FixParents(copy);
            return copy;
        }

        public static void Move(Node n, Node newParent, int index)
        {
            if (n.Parent != null) n.Parent.Children.Remove(n);
            if (index < 0 || index > newParent.Children.Count) index = newParent.Children.Count;
            newParent.Children.Insert(index, n);
            n.Parent = newParent;
        }
    }

    [XmlRoot("RdpSwitcher")]
    public class Catalog
    {
        [XmlAttribute] public int Version = 1;
        public Node Root;
    }

    public static class Store
    {
        // Каталог лежит рядом с RdpSwitcher.exe, чтобы программу можно было носить одной папкой.
        public static string FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.xml");

        // Где каталог хранился в первых версиях; при первом запуске он переносится к exe.
        public static string LegacyFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RdpSwitcher", "catalog.xml");

        public static Node NewRoot()
        {
            return new Node { IsFolder = true, Name = "Подключения", Expanded = true, Monitor = MonitorChoice.Primary };
        }

        // Возвращает каталог; при повреждённом файле — резервную копию, о чём сообщает warning.
        public static Node Load(out string warning)
        {
            warning = null;
            if (!File.Exists(FilePath) && File.Exists(LegacyFilePath))
            {
                try
                {
                    Node migrated = Read(LegacyFilePath);
                    Save(migrated);
                    return migrated;
                }
                catch (Exception ex)
                {
                    warning = "Не удалось перенести каталог из " + LegacyFilePath + ": " + ex.Message;
                }
            }
            if (!File.Exists(FilePath)) return NewRoot();
            try { return Read(FilePath); }
            catch (Exception ex)
            {
                string bak = FilePath + ".bak";
                string broken = FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(FilePath, broken, true);
                warning = "Не удалось прочитать каталог подключений (" + ex.Message + ").\nФайл сохранён как " + broken;
                if (File.Exists(bak))
                {
                    try
                    {
                        Node fromBak = Read(bak);
                        warning += "\nЗагружена резервная копия.";
                        return fromBak;
                    }
                    catch { }
                }
                return NewRoot();
            }
        }

        static Node Read(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var catalog = (Catalog)new XmlSerializer(typeof(Catalog)).Deserialize(stream);
                Node root = catalog.Root ?? NewRoot();
                root.IsFolder = true;
                root.Parent = null;
                Model.FixParents(root);
                return root;
            }
        }

        public static void Save(Node root)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            using (var writer = new StreamWriter(tmp, false, new UTF8Encoding(false)))
                new XmlSerializer(typeof(Catalog)).Serialize(writer, new Catalog { Root = root });
            if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bak", true);
            File.Copy(tmp, FilePath, true);
            File.Delete(tmp);
        }
    }
}
