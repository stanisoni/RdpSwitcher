using System.ComponentModel;

namespace RdpSwitcher
{
    // Обёртки узла каталога для PropertyGrid: русские подписи, категории, маскировка пароля.
    public class FolderProps
    {
        const string General = "1. Общее";
        const string Credentials = "2. Учётные данные";
        const string Connection = "3. Подключение";
        const string Display = "4. Экран";
        const string Resources = "5. Локальные ресурсы";
        const string Result = "6. Итог";
        const string InheritHint = " Пусто или «(как в папке)» — взять значение из папки выше.";
        const string Mask = "••••••••";

        protected readonly Node N;

        public FolderProps(Node n) { N = n; }

        [Category(General), DisplayName("Имя")]
        [Description("Название в дереве и на вкладке.")]
        public string Name { get { return N.Name; } set { N.Name = (value ?? "").Trim(); } }

        [Category(General), DisplayName("Цветная метка")]
        [Description("Цвет значка в дереве и точки на вкладке — например, прод красным, тест зелёным." + InheritHint)]
        [DefaultValue(ColorTag.Inherit)]
        public ColorTag Color { get { return N.Color; } set { N.Color = value; } }

        [Category(General), DisplayName("Описание")]
        [DefaultValue("")]
        public string Note { get { return N.Description; } set { N.Description = value ?? ""; } }

        [Category(Credentials), DisplayName("Пользователь")]
        [Description("Имя пользователя без домена." + InheritHint)]
        [DefaultValue("")]
        public string User { get { return N.User; } set { N.User = (value ?? "").Trim(); } }

        [Category(Credentials), DisplayName("Домен")]
        [Description("Домен или имя компьютера для локальной учётной записи." + InheritHint)]
        [DefaultValue("")]
        public string Domain { get { return N.Domain; } set { N.Domain = (value ?? "").Trim(); } }

        [Category(Credentials), DisplayName("Пароль"), PasswordPropertyText(true)]
        [Description("Хранится зашифрованным средствами Windows (DPAPI). Очистите поле, чтобы взять пароль из папки выше.")]
        [DefaultValue("")]
        public string Password
        {
            get { return N.Password.Length == 0 ? "" : Mask; }
            set
            {
                if (value == Mask) return;
                N.Password = Secret.Protect(value ?? "");
            }
        }

        [Category(Connection), DisplayName("Порт")]
        [Description("По умолчанию 3389." + InheritHint)]
        [DefaultValue("")]
        public string Port
        {
            get { return N.Port > 0 ? N.Port.ToString() : ""; }
            set
            {
                int p;
                N.Port = int.TryParse(value, out p) && p > 0 && p < 65536 ? p : 0;
            }
        }

        [Category(Connection), DisplayName("Административный сеанс")]
        [Description("Подключение к консоли сервера (/admin)." + InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Admin { get { return N.Admin; } set { N.Admin = value; } }

        [Category(Display), DisplayName("Монитор")]
        [Description("На каком мониторе открывать сеанс. Мониторы нумеруются слева направо." + InheritHint)]
        [DefaultValue(MonitorChoice.Inherit)]
        public MonitorChoice Monitor { get { return N.Monitor; } set { N.Monitor = value; } }

        [Category(Display), DisplayName("Во весь экран")]
        [Description("«Нет» — развернутое окно на выбранном мониторе." + InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Fullscreen { get { return N.Fullscreen; } set { N.Fullscreen = value; } }

        [Category(Display), DisplayName("Фон рабочего стола")]
        [Description("Показывать обои удалённого рабочего стола." + InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Wallpaper { get { return N.Wallpaper; } set { N.Wallpaper = value; } }

        [Category(Resources), DisplayName("Буфер обмена")]
        [Description(InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Clipboard { get { return N.Clipboard; } set { N.Clipboard = value; } }

        [Category(Resources), DisplayName("Локальные диски")]
        [Description("Диски этого компьютера будут видны на сервере как \\\\tsclient\\C." + InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Drives { get { return N.Drives; } set { N.Drives = value; } }

        [Category(Resources), DisplayName("Принтеры")]
        [Description("Перенаправление принтеров замедляет вход." + InheritHint)]
        [DefaultValue(YesNo.Inherit)]
        public YesNo Printers { get { return N.Printers; } set { N.Printers = value; } }

        [Category(Resources), DisplayName("Звук")]
        [Description(InheritHint)]
        [DefaultValue(SoundMode.Inherit)]
        public SoundMode Sound { get { return N.Sound; } set { N.Sound = value; } }

        [Category(Resources), DisplayName("Сочетания клавиш Windows")]
        [Description("Куда отправлять Win, Alt+Tab и т.п." + InheritHint)]
        [DefaultValue(WinKeys.Inherit)]
        public WinKeys Keys { get { return N.Keys; } set { N.Keys = value; } }

        [Category(Result), DisplayName("Будет использовано"), ReadOnly(true)]
        [Description("Итоговые параметры с учётом папок выше.")]
        public string Summary { get { return Model.Summary(N); } }
    }

    public class ConnectionProps : FolderProps
    {
        public ConnectionProps(Node n) : base(n) { }

        [Category("1. Общее"), DisplayName("Адрес")]
        [Description("Имя сервера или IP-адрес, можно с портом: server:3390.")]
        public string Host { get { return N.Host; } set { N.Host = (value ?? "").Trim(); } }
    }
}
