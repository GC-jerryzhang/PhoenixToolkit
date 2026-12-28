#nullable enable
using System.ComponentModel;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

partial class MainForm
{
    private readonly IContainer components = new Container();
    private readonly Panel contentPanel = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16) };
    private readonly TableLayoutPanel rootLayout = Ui.Grid(4, 100);
    private readonly RoundPanel pathsCard = new();
    private readonly TableLayoutPanel pathsFieldsLayout = Ui.Grid(3, 0, 100, 0, 0, 0, 0);
    private readonly TextBox txtSourceDir = new();
    private readonly TextBox txtLocalBaseDir = new();
    private readonly TextBox txtPortableRoot = new() { Name = "portableRoot" };
    private readonly TextBox txtPortableLimit = new() { Name = "portableLimit", Width = 58 };
    private readonly Label lblStatus = Ui.Label("正在检查计划任务…", font: Ui.Title);
    private readonly Label lblSubtitle = Ui.Label("", Tone.Muted);
    private readonly Label statusDot = Ui.Label("●", Tone.Muted, Ui.Heading);
    private readonly CheckBox chkFetchDevelop = new() { Name = "chkFetchDevelop", Text = "develop", AutoSize = true };
    private readonly CheckBox chkFetchRelease = new() { Name = "chkFetchRelease", Text = "release", AutoSize = true };
    private readonly NumericUpDown numFetchInterval = Number(1440);
    private readonly NumericUpDown numKeepAll = Number(52);
    private readonly NumericUpDown numKeepDaily = Number(52);
    private readonly NumericUpDown numDeleteAfter = Number(52);
    private readonly MaskedTextBox timeCleanup = new(@"00\:00") { Name = "cleanupTime", BorderStyle = BorderStyle.None, Width = Ui.Body.Height * 3 };
    private readonly ActionButton btnFetchNow = new("立即拉取", "\uE896", ButtonStyle.Primary);
    private readonly ActionButton btnCleanupNow = new("立即清理", "\uE74D");
    private readonly ContextMenuStrip serviceMenu = new();

    protected override void Dispose(bool disposing)
    {
        if (disposing) components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        Font = Ui.Body;
        AutoScaleMode = AutoScaleMode.None;
        Icon = Ui.Logo;
        Text = "Phoenix 测试辅助工具" + RuntimeModeService.DisplaySuffix;
        StartPosition = FormStartPosition.CenterScreen;
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var scale = DeviceDpi / 96f;
        var minWidth = (int)(850 * scale);
        rootLayout.MinimumSize = new Size(minWidth, 0);
        contentPanel.AutoScrollMinSize = new Size(minWidth + contentPanel.Padding.Horizontal, 0);
        MinimumSize = new Size(Math.Min(work.Width, minWidth + 80), Math.Min(work.Height, 460));
        rootLayout.Controls.Add(BuildBanner(), 0, 0);
        rootLayout.Controls.Add(BuildPaths(), 0, 1);
        var strategy = Ui.Grid(1, 36, 64);
        strategy.Margin = new Padding(0, 0, 0, 12);
        var fetch = BuildFetch();
        var cleanup = BuildCleanup();
        fetch.Margin = new Padding(0, 0, 6, 0);
        cleanup.Margin = new Padding(6, 0, 0, 0);
        fetch.Dock = cleanup.Dock = DockStyle.Fill;
        strategy.Controls.Add(fetch, 0, 0);
        strategy.Controls.Add(cleanup, 1, 0);
        rootLayout.Controls.Add(strategy, 0, 2);
        rootLayout.Controls.Add(BuildLogs(), 0, 3);
        contentPanel.Controls.Add(rootLayout);
        Controls.Add(contentPanel);
        ClientSize = new Size((int)(1000 * scale), (int)(580 * scale));
        ResumeLayout(true);
        Size = new Size(Math.Min(Width, work.Width), Math.Min(work.Height, Height - ClientSize.Height +
            rootLayout.PreferredSize.Height + contentPanel.Padding.Vertical));
    }

    private RoundPanel BuildBanner()
    {
        var banner = new RoundPanel(Surface.Banner) { Margin = new Padding(0, 0, 0, 12) };
        var bar = Ui.Grid(1, 0, 100, 0, 0, 0, 0);
        var status = Ui.Grid(2, 0, 100);
        status.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        statusDot.Margin = new Padding(0, 0, 9, 0);
        lblSubtitle.Margin = new Padding(0, 4, 0, 0);
        status.Controls.Add(statusDot, 0, 0);
        status.Controls.Add(lblStatus, 1, 0);
        status.Controls.Add(lblSubtitle, 1, 1);
        bar.Controls.Add(status, 0, 0);
        bar.Controls.Add(new WaveAccent(), 1, 0);
        btnFetchNow.Click += BtnFetchNow_Click;
        btnCleanupNow.Click += BtnCleanupNow_Click;
        btnCleanupNow.Margin = new Padding(8, 0, 4, 0);
        bar.Controls.Add(btnFetchNow, 2, 0);
        bar.Controls.Add(btnCleanupNow, 3, 0);

        components.Add(serviceMenu);
        serviceMenu.Items.Add("安装服务", null, BtnInstall_Click);
        serviceMenu.Items.Add("卸载服务", null, BtnUninstall_Click);
        var manage = new ActionButton("服务管理", "\uE70D", ButtonStyle.Plain);
        manage.Click += (_, _) => serviceMenu.Show(manage, new Point(manage.Width, manage.Height), ToolStripDropDownDirection.BelowLeft);
        bar.Controls.Add(manage, 4, 0);
        var settings = new ActionButton("", "\uE713", ButtonStyle.Plain) { AccessibleName = "软件设置" };
        settings.Click += (_, _) => OpenSettingsDialog();
        new ToolTip(components).SetToolTip(settings, "软件设置 · 主题与关闭行为");
        bar.Controls.Add(settings, 5, 0);
        banner.Controls.Add(bar);
        return banner;
    }

    private RoundPanel BuildPaths()
    {
        pathsCard.Margin = new Padding(0, 0, 0, 12);
        var layout = Ui.Grid(3, 100);
        var save = new ActionButton("保存设置", "\uE74E", ButtonStyle.Soft);
        save.Click += (_, _) =>
        {
            if (TrySaveConfig(out _)) lblSubtitle.Text = "已保存。若更改了计划时间，请重新安装服务。";
        };
        layout.Controls.Add(SectionHeader("\uE90F", "基础配置", save), 0, 0);
        AddPathRow(0, "共享源目录", txtSourceDir, BtnBrowseSource_Click);
        AddPathRow(1, "本地保存目录", txtLocalBaseDir, BtnBrowseLocal_Click);
        AddPathRow(2, "绿色版解压目录", txtPortableRoot, BrowsePortableRoot);
        var limit = Ui.Label("共享占用上限");
        limit.Margin = new Padding(14, 8, 10, 0);
        pathsFieldsLayout.Controls.Add(limit, 3, 2);
        txtPortableLimit.AccessibleName = "共享占用上限（GB）";
        var capacity = Input(txtPortableLimit, "GB");
        capacity.Margin = new Padding(0, 8, 0, 0);
        pathsFieldsLayout.Controls.Add(capacity, 4, 2);
        pathsFieldsLayout.SetColumnSpan(capacity, 2);
        layout.Controls.Add(pathsFieldsLayout, 0, 1);
        var help = Ui.Label("共享源请选择 Installers 根目录。绿色版两渠道共享容量上限，清理会删除整个版本目录，请另存个人文件。", Tone.Muted);
        help.Margin = new Padding(0, 10, 0, 0);
        layout.Controls.Add(help, 0, 2);
        pathsCard.Controls.Add(layout);
        return pathsCard;
    }

    private void AddPathRow(int row, string text, TextBox editor, EventHandler click)
    {
        var label = Ui.Label(text);
        editor.AccessibleName = text;
        var box = Input(editor);
        box.Dock = DockStyle.Fill;
        box.MinimumSize = new Size(0, Ui.Body.Height + box.Padding.Vertical + 6);
        var browse = new ActionButton("", ActionButton.Folder) { AccessibleName = "浏览" + text, Dock = DockStyle.Fill };
        browse.Click += click;
        pathsFieldsLayout.Controls.Add(label, 0, row);
        pathsFieldsLayout.Controls.Add(box, 1, row);
        pathsFieldsLayout.Controls.Add(browse, row == 2 ? 2 : 5, row);
        if (row < 2) pathsFieldsLayout.SetColumnSpan(box, 4);
        label.Margin = new Padding(0, 8, 14, 0);
        box.Margin = new Padding(0, 8, 0, 0);
        browse.Margin = new Padding(6, 8, 0, 0);
    }

    private static RoundPanel Input(Control editor, string? suffix = null)
    {
        var frame = new RoundPanel(Surface.Input) { Anchor = AnchorStyles.Left | AnchorStyles.Right };
        editor.Margin = Padding.Empty;
        if (editor is TextBox text) text.BorderStyle = BorderStyle.None;
        if (suffix == null)
        {
            editor.Dock = DockStyle.Top;
            frame.Controls.Add(editor);
        }
        else
        {
            var fields = Ui.Grid(1, 0, 0);
            fields.Dock = DockStyle.None;
            fields.Location = new Point(frame.Padding.Left, frame.Padding.Top);
            editor.Anchor = AnchorStyles.Left;
            var unit = Ui.Label(suffix, Tone.Muted, editor is MaskedTextBox ? Ui.Icons : Ui.Body);
            unit.Margin = new Padding(6, 0, 0, 0);
            fields.Controls.Add(editor, 0, 0);
            fields.Controls.Add(unit, 1, 0);
            frame.Controls.Add(fields);
        }
        frame.Click += (_, _) => editor.Focus();
        return frame;
    }

    private static NumericUpDown Number(int maximum) => new()
    {
        Minimum = 1, Maximum = maximum, Width = Ui.Body.Height * (maximum > 100 ? 4 : 3), BorderStyle = BorderStyle.None
    };

    private static TableLayoutPanel SectionHeader(string glyph, string text, Button action)
    {
        var row = Ui.Grid(1, 100, 0);
        row.Controls.Add(Ui.HeadingRow(glyph, text), 0, 0);
        row.Controls.Add(action, 1, 0);
        return row;
    }

    private Control Setting(string name, Control editor, string unit)
    {
        var row = Ui.Grid(1, 100, 0);
        row.Margin = new Padding(0, 10, 0, 0);
        editor.AccessibleName = editor is MaskedTextBox ? "清理时间（24 小时制）" : name + unit;
        row.Controls.Add(Ui.Label(name), 0, 0);
        var field = Input(editor, unit);
        if (editor != numFetchInterval) field.MinimumSize = new Size(Ui.Body.Height * 6 + 4, 0);
        field.Anchor = AnchorStyles.Right;
        field.Margin = new Padding(8, 0, 0, 0);
        row.Controls.Add(field, 1, 0);
        return row;
    }

    private RoundPanel BuildFetch()
    {
        var card = new RoundPanel();
        var layout = Ui.Grid(3, 100);
        layout.Controls.Add(Ui.HeadingRow("\uE896", "拉取策略"), 0, 0);
        var channels = Ui.Grid(1, 0, 100);
        channels.Margin = new Padding(0, 10, 0, 0);
        chkFetchDevelop.Margin = new Padding(0, 5, 24, 5);
        chkFetchRelease.Margin = new Padding(0, 5, 0, 5);
        channels.Controls.Add(chkFetchDevelop, 0, 0);
        channels.Controls.Add(chkFetchRelease, 1, 0);
        layout.Controls.Add(channels, 0, 1);
        layout.Controls.Add(Setting("拉取间隔", numFetchInterval, "分钟"), 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private RoundPanel BuildCleanup()
    {
        var card = new RoundPanel();
        var layout = Ui.Grid(3, 50, 50);
        var heading = Ui.HeadingRow("\uE823", "清理策略");
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);
        var keep = Setting("保留全部", numKeepAll, "周内");
        var delete = Setting("超过后删除", numDeleteAfter, "周");
        keep.Margin = delete.Margin = new Padding(0, 10, 24, 0);
        layout.Controls.Add(keep, 0, 1);
        layout.Controls.Add(Setting("每天保留一个", numKeepDaily, "周内"), 1, 1);
        layout.Controls.Add(delete, 0, 2);
        layout.Controls.Add(Setting("清理时间", timeCleanup, "\uE823"), 1, 2);
        card.Controls.Add(layout);
        return card;
    }

    private RoundPanel BuildLogs()
    {
        var card = new RoundPanel();
        var layout = Ui.Grid(2, 100);
        var root = new ActionButton("日志根目录", "\uE8A7", ButtonStyle.Plain);
        root.Click += BtnLogRoot_Click;
        layout.Controls.Add(SectionHeader("\uE8FD", "产品日志", root), 0, 0);
        var links = Ui.Grid(1, 25, 25, 25, 25);
        links.Margin = new Padding(0, 8, 0, 0);
        void Link(int column, string text, EventHandler action)
        {
            var button = new ActionButton(text, ActionButton.Folder) { Dock = DockStyle.Fill, Margin = new Padding(column == 0 ? 0 : 8, 0, 0, 0) };
            button.Click += action;
            links.Controls.Add(button, column, 0);
        }
        Link(0, "Designer Java", BtnLogDesignerJava_Click);
        Link(1, "Designer Node", BtnLogDesignerNode_Click);
        Link(2, "Runtime Java", BtnLogRuntimeJava_Click);
        Link(3, "Server Java", BtnLogServerJava_Click);
        layout.Controls.Add(links, 0, 1);
        card.Controls.Add(layout);
        return card;
    }
}
