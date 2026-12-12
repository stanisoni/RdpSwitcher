using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RdpSwitcher
{
    // Окно-каталог: дерево папок и подключений слева, свойства справа.
    class MainForm : Form
    {
        readonly ICatalogHost host;
        readonly TreeView tree = new TreeView();
        readonly PropertyGrid grid = new PropertyGrid();
        readonly TextBox search = new TextBox();
        readonly SplitContainer split = new SplitContainer();
        readonly ToolStripStatusLabel statusLabel = new ToolStripStatusLabel();
        readonly Timer statusTimer = new Timer { Interval = 1000 };
        readonly float scale;
        readonly int iconSize;
        bool building;
        public bool ReallyClose;

        public MainForm(ICatalogHost host)
        {
            this.host = host;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            iconSize = (int)Math.Round(16 * scale);

            Text = "RdpSwitcher — подключения";
            Icon = Icons.AppIcon(0);
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(S(1000), S(640));
            MinimumSize = new Size(S(600), S(400));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildLayout();
            RebuildTree(null);

            statusTimer.Tick += delegate { UpdateStatus(); };
            statusTimer.Start();
            UpdateStatus();
        }

        int S(int px) { return (int)Math.Round(px * scale); }

        Node SelectedNode
        {
            get { return tree.SelectedNode != null ? (Node)tree.SelectedNode.Tag : null; }
        }

        void BuildLayout()
        {
            var toolbar = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Hidden,
                ImageScalingSize = new Size(iconSize, iconSize),
                Padding = new Padding(S(4), S(2), S(4), S(2))
            };
            toolbar.Items.Add(Button("▶  Подключить", null, delegate { ConnectSelected(); }));
            toolbar.Items.Add(new ToolStripSeparator());
            toolbar.Items.Add(Button("Подключение", Icons.Get("server:None", iconSize), delegate { AddNode(false); }));
            toolbar.Items.Add(Button("Папка", Icons.Get("folder:None", iconSize), delegate { AddNode(true); }));
            toolbar.Items.Add(Button("Дублировать", null, delegate { DuplicateSelected(); }));
            toolbar.Items.Add(Button("Удалить", null, delegate { DeleteSelected(); }));
            toolbar.Items.Add(new ToolStripSeparator());

            var more = new ToolStripDropDownButton("Ещё");
            more.DropDownItems.Add("Открыть папку с данными", null, delegate
            {
                Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Store.FilePath) + "\"");
            });
            var autostart = new ToolStripMenuItem("Запускать вместе с Windows");
            autostart.Click += delegate { host.Autostart = !host.Autostart; };
            more.DropDownOpening += delegate { autostart.Checked = host.Autostart; };
            more.DropDownItems.Add(autostart);
            more.DropDownItems.Add(new ToolStripSeparator());
            more.DropDownItems.Add("Выход", null, delegate { host.Exit(); });
            toolbar.Items.Add(more);

            search.Dock = DockStyle.Top;
            search.BorderStyle = BorderStyle.FixedSingle;
            search.TextChanged += delegate { RebuildTree(SelectedNode); };
            search.KeyDown += OnSearchKeyDown;
            search.HandleCreated += delegate { Native.SetCueBanner(search, "Поиск по имени или адресу (Ctrl+F)"); };
            var searchPanel = new Panel { Dock = DockStyle.Top, Height = search.PreferredHeight + S(8), Padding = new Padding(S(4)) };
            searchPanel.Controls.Add(search);

            tree.Dock = DockStyle.Fill;
            tree.BorderStyle = BorderStyle.None;
            tree.HideSelection = false;
            tree.LabelEdit = true;
            tree.AllowDrop = true;
            tree.ShowNodeToolTips = true;
            tree.ImageList = Icons.BuildImageList(iconSize);
            tree.ItemHeight = iconSize + S(6);
            tree.ContextMenuStrip = BuildTreeMenu();
            tree.AfterSelect += delegate { ShowProperties(); };
            tree.NodeMouseClick += delegate(object s, TreeNodeMouseClickEventArgs e) { if (e.Button == MouseButtons.Right) tree.SelectedNode = e.Node; };
            tree.NodeMouseDoubleClick += delegate(object s, TreeNodeMouseClickEventArgs e)
            {
                var n = (Node)e.Node.Tag;
                if (!n.IsFolder) host.Connect(n);
            };
            tree.KeyDown += OnTreeKeyDown;
            tree.BeforeLabelEdit += delegate(object s, NodeLabelEditEventArgs e) { if (((Node)e.Node.Tag).Parent == null) e.CancelEdit = true; };
            tree.AfterLabelEdit += OnAfterLabelEdit;
            tree.AfterExpand += delegate(object s, TreeViewEventArgs e) { RememberExpanded(e.Node, true); };
            tree.AfterCollapse += delegate(object s, TreeViewEventArgs e) { RememberExpanded(e.Node, false); };
            tree.ItemDrag += delegate(object s, ItemDragEventArgs e)
            {
                var item = (TreeNode)e.Item;
                if (((Node)item.Tag).Parent != null) DoDragDrop(item, DragDropEffects.Move);
            };
            tree.DragOver += OnDragOver;
            tree.DragDrop += OnDragDrop;

            grid.Dock = DockStyle.Fill;
            grid.ToolbarVisible = false;
            grid.PropertySort = PropertySort.Categorized;
            grid.PropertyValueChanged += OnPropertyValueChanged;

            split.Dock = DockStyle.Fill;
            split.FixedPanel = FixedPanel.Panel1;
            split.Panel1.Controls.Add(tree);
            split.Panel1.Controls.Add(searchPanel);
            split.Panel2.Controls.Add(grid);

            var status = new StatusStrip();
            status.Items.Add(statusLabel);

            Controls.Add(split);
            Controls.Add(toolbar);
            Controls.Add(status);
            Load += delegate { split.SplitterDistance = S(340); };
        }

        ToolStripButton Button(string text, Image image, EventHandler onClick)
        {
            var b = new ToolStripButton(text, image, onClick);
            b.DisplayStyle = image != null ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Text;
            return b;
        }

        ContextMenuStrip BuildTreeMenu()
        {
            var menu = new ContextMenuStrip();
            var connect = new ToolStripMenuItem("Подключить", null, delegate { ConnectSelected(); }) { ShortcutKeyDisplayString = "Enter" };
            connect.Font = new Font(connect.Font, FontStyle.Bold);
            menu.Items.Add(connect);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Новое подключение", Icons.Get("server:None", 16), delegate { AddNode(false); });
            menu.Items.Add("Новая папка", Icons.Get("folder:None", 16), delegate { AddNode(true); });
            menu.Items.Add(new ToolStripMenuItem("Дублировать", null, delegate { DuplicateSelected(); }) { ShortcutKeyDisplayString = "Ctrl+D" });
            menu.Items.Add(new ToolStripMenuItem("Переименовать", null, delegate { RenameSelected(); }) { ShortcutKeyDisplayString = "F2" });
            menu.Items.Add(new ToolStripMenuItem("Удалить", null, delegate { DeleteSelected(); }) { ShortcutKeyDisplayString = "Del" });
            menu.Opening += delegate
            {
                Node n = SelectedNode;
                connect.Visible = n != null && !n.IsFolder;
                menu.Items[1].Visible = connect.Visible;
            };
            return menu;
        }

        // ---------- дерево ----------

        public void RebuildTree(Node select)
        {
            building = true;
            tree.BeginUpdate();
            tree.Nodes.Clear();
            TreeNode root = MakeItem(host.Root, search.Text.Trim());
            if (root != null) tree.Nodes.Add(root);
            tree.EndUpdate();
            building = false;

            TreeNode item = select != null ? FindItem(tree.Nodes, select) : null;
            if (item == null && tree.Nodes.Count > 0) item = tree.Nodes[0];
            tree.SelectedNode = item;
            ShowProperties();
        }

        TreeNode MakeItem(Node n, string filter)
        {
            bool filtering = filter.Length > 0;
            bool matches = filtering && n.Parent != null && Matches(n, filter);
            var item = new TreeNode(n.Name) { Tag = n, ToolTipText = n.IsFolder ? n.Description : n.Host };
            SetImage(item);
            // Если совпала папка — показываем её целиком.
            foreach (Node c in n.Children)
            {
                TreeNode ci = MakeItem(c, matches ? "" : filter);
                if (ci != null) item.Nodes.Add(ci);
            }
            if (filtering && !matches && item.Nodes.Count == 0 && n.Parent != null) return null;
            if (filtering || n.Expanded || n.Parent == null) item.Expand();
            return item;
        }

        static bool Matches(Node n, string filter)
        {
            StringComparison ic = StringComparison.OrdinalIgnoreCase;
            return n.Name.IndexOf(filter, ic) >= 0
                || (!n.IsFolder && n.Host.IndexOf(filter, ic) >= 0)
                || n.Description.IndexOf(filter, ic) >= 0;
        }

        static void SetImage(TreeNode item)
        {
            string key = Icons.Key((Node)item.Tag);
            item.ImageKey = key;
            item.SelectedImageKey = key;
        }

        static void RefreshItems(TreeNode item)
        {
            var n = (Node)item.Tag;
            item.Text = n.Name;
            item.ToolTipText = n.IsFolder ? n.Description : n.Host;
            SetImage(item);
            foreach (TreeNode c in item.Nodes) RefreshItems(c);
        }

        static TreeNode FindItem(TreeNodeCollection items, Node n)
        {
            foreach (TreeNode item in items)
            {
                if (item.Tag == n) return item;
                TreeNode found = FindItem(item.Nodes, n);
                if (found != null) return found;
            }
            return null;
        }

        static TreeNode FirstConnection(TreeNodeCollection items)
        {
            foreach (TreeNode item in items)
            {
                if (!((Node)item.Tag).IsFolder) return item;
                TreeNode found = FirstConnection(item.Nodes);
                if (found != null) return found;
            }
            return null;
        }

        void RememberExpanded(TreeNode item, bool expanded)
        {
            if (building || search.Text.Trim().Length > 0) return;
            var n = (Node)item.Tag;
            if (n.Expanded == expanded) return;
            n.Expanded = expanded;
            host.Changed();
        }

        void ShowProperties()
        {
            Node n = SelectedNode;
            if (n == null) grid.SelectedObject = null;
            else grid.SelectedObject = n.IsFolder ? new FolderProps(n) : new ConnectionProps(n);
        }

        // ---------- действия ----------

        void ConnectSelected()
        {
            Node n = SelectedNode;
            if (n == null) return;
            if (n.IsFolder) tree.SelectedNode.Toggle();
            else host.Connect(n);
        }

        void AddNode(bool folder)
        {
            Node selected = SelectedNode ?? host.Root;
            Node parent = selected.IsFolder ? selected : selected.Parent;
            int index = selected.IsFolder ? parent.Children.Count : parent.Children.IndexOf(selected) + 1;
            var n = new Node { IsFolder = folder, Name = folder ? "Новая папка" : "Новое подключение", Expanded = true };
            Model.Move(n, parent, index);
            parent.Expanded = true;
            if (search.Text.Length > 0) search.Text = "";
            RebuildTree(n);
            host.Changed();
            if (tree.SelectedNode != null) tree.SelectedNode.BeginEdit();
        }

        void DuplicateSelected()
        {
            Node n = SelectedNode;
            if (n == null || n.Parent == null) return;
            Node copy = Model.Clone(n);
            copy.Name = n.Name + " (копия)";
            Model.Move(copy, n.Parent, n.Parent.Children.IndexOf(n) + 1);
            RebuildTree(copy);
            host.Changed();
        }

        void RenameSelected()
        {
            if (tree.SelectedNode != null) tree.SelectedNode.BeginEdit();
        }

        void DeleteSelected()
        {
            Node n = SelectedNode;
            if (n == null || n.Parent == null) return;
            int inside = 0;
            foreach (Node x in Model.All(n)) if (!x.IsFolder) inside++;
            string question = n.IsFolder
                ? "Удалить папку «" + n.Name + "»" + (n.Children.Count > 0 ? " вместе со всем содержимым (подключений: " + inside + ")" : "") + "?"
                : "Удалить подключение «" + n.Name + "»?";
            if (MessageBox.Show(this, question, "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            Node parent = n.Parent;
            int index = parent.Children.IndexOf(n);
            parent.Children.Remove(n);
            Node next = index < parent.Children.Count ? parent.Children[index] : index > 0 ? parent.Children[index - 1] : parent;
            RebuildTree(next);
            host.Changed();
        }

        // ---------- события ----------

        void OnPropertyValueChanged(object sender, PropertyValueChangedEventArgs e)
        {
            if (tree.SelectedNode != null) RefreshItems(tree.SelectedNode);
            grid.Refresh();
            host.Changed();
        }

        void OnAfterLabelEdit(object sender, NodeLabelEditEventArgs e)
        {
            if (e.Label == null) return;
            string name = e.Label.Trim();
            if (name.Length == 0)
            {
                e.CancelEdit = true;
                return;
            }
            ((Node)e.Node.Tag).Name = name;
            grid.Refresh();
            host.Changed();
        }

        void OnTreeKeyDown(object sender, KeyEventArgs e)
        {
            if (tree.SelectedNode != null && tree.SelectedNode.IsEditing) return;
            bool handled = true;
            if (e.KeyCode == Keys.Enter) ConnectSelected();
            else if (e.KeyCode == Keys.Delete) DeleteSelected();
            else if (e.KeyCode == Keys.F2) RenameSelected();
            else if (e.KeyCode == Keys.D && e.Control) DuplicateSelected();
            else handled = false;
            if (handled)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                TreeNode first = FirstConnection(tree.Nodes);
                if (first != null)
                {
                    tree.SelectedNode = first;
                    host.Connect((Node)first.Tag);
                }
            }
            else if (e.KeyCode == Keys.Down) tree.Focus();
            else if (e.KeyCode == Keys.Escape) search.Text = "";
            else return;
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F))
            {
                search.Focus();
                search.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool TryGetDrop(DragEventArgs e, out Node source, out Node parent, out int index)
        {
            source = parent = null;
            index = -1;
            var dragged = e.Data.GetData(typeof(TreeNode)) as TreeNode;
            TreeNode target = tree.GetNodeAt(tree.PointToClient(new Point(e.X, e.Y)));
            if (dragged == null || target == null) return false;
            source = (Node)dragged.Tag;
            var over = (Node)target.Tag;
            // На папку — внутрь неё, на подключение — перед ним.
            parent = over.IsFolder ? over : over.Parent;
            index = over.IsFolder ? parent.Children.Count : parent.Children.IndexOf(over);
            return source != over && !source.IsAncestorOf(parent);
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            Node source, parent;
            int index;
            e.Effect = TryGetDrop(e, out source, out parent, out index) ? DragDropEffects.Move : DragDropEffects.None;
        }

        void OnDragDrop(object sender, DragEventArgs e)
        {
            Node source, parent;
            int index;
            if (!TryGetDrop(e, out source, out parent, out index)) return;
            if (source.Parent == parent && parent.Children.IndexOf(source) < index) index--;
            Model.Move(source, parent, index);
            parent.Expanded = true;
            RebuildTree(source);
            host.Changed();
        }

        void UpdateStatus()
        {
            if (!Visible) return;
            statusLabel.Text = "Открыто сеансов: " + Sessions.List().Count + "     Каталог: " + Store.FilePath;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Закрытие окна прячет его в трей: панель вкладок должна продолжать работать.
            if (!ReallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                host.NotifyHidden();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
