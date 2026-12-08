namespace GameLauncher;

/// <summary>نافذة إضافة / تعديل لعبة.</summary>
public class GameDialog : Form
{
    readonly Game game;
    readonly TextBox name, target, args, workdir, cover;
    readonly ComboBox category;
    readonly CheckBox fav;

    public GameDialog(Game g, List<string> categories, string title)
    {
        game = g;
        Theme.StyleForm(this);
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(14);

        var t = new TableLayoutPanel
        {
            ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(14, 14),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380 * DeviceDpi / 96f));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(t);

        TextBox Row(string label, string value, bool ltr, Action<TextBox>? browse)
        {
            var tb = Theme.Box(ltr);
            tb.Text = value;
            tb.Dock = DockStyle.Fill;
            tb.Margin = new Padding(4, 6, 4, 6);
            AddRow(label, tb, browse == null ? null : () => browse(tb));
            return tb;
        }

        void AddRow(string label, Control c, Action? browse)
        {
            int r = t.RowCount++;
            t.Controls.Add(new Label { Text = label, ForeColor = Theme.Muted, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(8, 8, 4, 4) }, 0, r);
            t.Controls.Add(c, 1, r);
            if (browse != null)
            {
                var b = Theme.Btn("استعراض…");
                b.Click += (_, _) => browse();
                t.Controls.Add(b, 2, r);
            }
        }

        name = Row("اسم اللعبة", g.Name, false, null);
        target = Row("ملف التشغيل / الرابط", g.Target, true, tb =>
        {
            using var d = new OpenFileDialog
            {
                Title = "اختر ملف اللعبة",
                Filter = "برامج واختصارات|*.exe;*.lnk;*.url;*.bat|كل الملفات|*.*",
            };
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                tb.Text = d.FileName;
                if (string.IsNullOrWhiteSpace(name.Text))
                    name.Text = Util.CleanName(Path.GetFileNameWithoutExtension(d.FileName));
            }
        });
        args = Row("وسائط التشغيل (اختياري)", g.Args, true, null);
        workdir = Row("مجلد العمل (اختياري)", g.WorkDir, true, tb =>
        {
            using var d = new FolderBrowserDialog { Description = "اختر مجلد العمل", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.SelectedPath;
        });

        category = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.Card, ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, Margin = new Padding(4, 6, 4, 6), Text = g.Category,
        };
        category.Items.AddRange(categories.Cast<object>().ToArray());
        category.Text = g.Category;
        AddRow("التصنيف", category, null);

        cover = Row("صورة الغلاف (اختياري)", g.Cover, true, tb =>
        {
            using var d = new OpenFileDialog
            {
                Title = "اختر صورة الغلاف",
                Filter = "صور|*.png;*.jpg;*.jpeg;*.bmp;*.gif|كل الملفات|*.*",
            };
            if (d.ShowDialog(this) == DialogResult.OK) tb.Text = d.FileName;
        });

        fav = new CheckBox { Text = "مفضّلة ★", Checked = g.Favorite, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(4, 8, 4, 4) };
        t.Controls.Add(fav, 1, t.RowCount++);

        var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0), FlowDirection = FlowDirection.LeftToRight };
        var ok = Theme.Btn("حفظ", accent: true);
        var cancel = Theme.Btn("إلغاء");
        ok.Click += (_, _) => Commit();
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; };
        btns.Controls.Add(ok);
        btns.Controls.Add(cancel);
        int br = t.RowCount++;
        t.Controls.Add(btns, 0, br);
        t.SetColumnSpan(btns, 3);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    void Commit()
    {
        var n = name.Text.Trim();
        var tg = target.Text.Trim().Trim('"');
        if (n == "" || tg == "")
        {
            Ui.Info("الاسم وملف التشغيل مطلوبان.", this);
            return;
        }
        game.Name = n;
        game.Target = tg;
        game.Args = args.Text.Trim();
        game.WorkDir = workdir.Text.Trim().Trim('"');
        game.Category = category.Text.Trim();
        game.Cover = cover.Text.Trim().Trim('"');
        game.Favorite = fav.Checked;
        DialogResult = DialogResult.OK;
    }
}

/// <summary>اختيار الألعاب المكتشفة قبل إضافتها.</summary>
public class PickDialog : Form
{
    readonly List<Game> games;
    readonly ListView list;
    readonly ComboBox category;
    public List<Game> Result { get; } = new();

    public PickDialog(List<Game> found, List<string> categories, string title)
    {
        games = found;
        Theme.StyleForm(this);
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        float s = DeviceDpi / 96f;
        Size = new Size((int)(780 * s), (int)(540 * s));
        Padding = new Padding(12);

        var head = new Label
        {
            Text = $"تم العثور على {found.Count} لعبة — حدّد ما تريد إضافته (نقرتان على الاسم لتعديله):",
            Dock = DockStyle.Top, Height = (int)(30 * s), Font = Theme.F(10.5f, FontStyle.Bold), ForeColor = Theme.Text,
        };

        var catRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(40 * s), FlowDirection = FlowDirection.RightToLeft };
        catRow.RightToLeft = RightToLeft.No;
        catRow.Controls.Add(new Label { Text = "التصنيف:", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 9, 6, 0), RightToLeft = RightToLeft.Yes });
        category = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.Card, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat,
            Width = (int)(200 * s), RightToLeft = RightToLeft.Yes, Margin = new Padding(4, 6, 4, 0),
        };
        category.Items.AddRange(categories.Cast<object>().ToArray());
        category.Text = found.FirstOrDefault()?.Category ?? "";
        catRow.Controls.Add(category);

        list = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, LabelEdit = true,
            BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, HeaderStyle = ColumnHeaderStyle.Nonclickable,
            RightToLeft = RightToLeft.No, OwnerDraw = true, Font = Theme.F(10),
        };
        list.Columns.Add("الاسم", (int)(230 * s));
        list.Columns.Add("المسار / الرابط", (int)(480 * s));
        list.DrawColumnHeader += (_, e) =>
        {
            using var b = new SolidBrush(Theme.Side);
            e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text, Theme.F(9), Rectangle.Inflate(e.Bounds, -6, 0), Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        list.DrawItem += (_, e) => e.DrawDefault = true;
        list.DrawSubItem += (_, e) => e.DrawDefault = true;
        list.AfterLabelEdit += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Label)) games[e.Item].Name = e.Label.Trim();
            else e.CancelEdit = true;
        };
        foreach (var g in found)
        {
            var it = new ListViewItem(g.Name) { Checked = true };
            it.SubItems.Add(g.Target);
            list.Items.Add(it);
        }

        var btns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = (int)(48 * s), Padding = new Padding(0, 6, 0, 0) };
        var add = Theme.Btn("إضافة المحدد", accent: true);
        var all = Theme.Btn("تحديد الكل");
        var none = Theme.Btn("إلغاء التحديد");
        var cancel = Theme.Btn("إلغاء");
        add.Click += (_, _) => Commit();
        all.Click += (_, _) => { foreach (ListViewItem i in list.Items) i.Checked = true; };
        none.Click += (_, _) => { foreach (ListViewItem i in list.Items) i.Checked = false; };
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange(new Control[] { add, all, none, cancel });

        Controls.Add(list);
        Controls.Add(catRow);
        Controls.Add(head);
        Controls.Add(btns);
        CancelButton = cancel;
    }

    void Commit()
    {
        var cat = category.Text.Trim();
        for (int i = 0; i < list.Items.Count; i++)
        {
            if (!list.Items[i].Checked) continue;
            if (cat != "") games[i].Category = cat;
            Result.Add(games[i]);
        }
        DialogResult = DialogResult.OK;
    }
}

public class InputBox : Form
{
    readonly TextBox box;
    public string Value => box.Text.Trim();

    InputBox(string title, string prompt)
    {
        Theme.StyleForm(this);
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Location = new Point(16, 16) };
        f.Controls.Add(new Label { Text = prompt, AutoSize = true, ForeColor = Theme.Text });
        box = Theme.Box();
        box.Width = (int)(320 * DeviceDpi / 96f);
        box.Margin = new Padding(0, 8, 0, 8);
        f.Controls.Add(box);
        var row = new FlowLayoutPanel { AutoSize = true };
        var ok = Theme.Btn("موافق", accent: true);
        var cancel = Theme.Btn("إلغاء");
        ok.Click += (_, _) => DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        row.Controls.Add(ok);
        row.Controls.Add(cancel);
        f.Controls.Add(row);
        Controls.Add(f);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    public static string? Ask(IWin32Window owner, string title, string prompt)
    {
        using var d = new InputBox(title, prompt);
        return d.ShowDialog(owner) == DialogResult.OK && d.Value != "" ? d.Value : null;
    }
}
