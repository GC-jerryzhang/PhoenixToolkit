using System.Diagnostics;
using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

public partial class MainForm : Form
{
    private CloseBehaviorPreference closeBehaviorPreference = CloseBehaviorPreference.AskEveryTime;
    private NotifyIcon trayIcon = null!;
    private ContextMenuStrip trayContextMenu = null!;
    private bool isExplicitExit;
    private bool hasShownTrayTip;
    private ThemePreference theme;

    public MainForm()
    {
        InitializeComponent();
        InitializeTrayComponents();
        LoadConfig();
        RefreshStatus();
        ApplyTheme();
    }

    private void LoadConfig()
    {
        var config = ConfigService.Load();
        closeBehaviorPreference = config.CloseBehaviorPreference;
        theme = config.Theme;
        txtSourceDir.Text = config.SourceDir;
        txtLocalBaseDir.Text = config.LocalBaseDir;
        txtPortableRoot.Text = config.PortableExtractRoot;
        txtPortableLimit.Text = config.PortableMaxSizeGb.ToString();
        ResetPathTextScroll(txtPortableRoot);
        numFetchInterval.Value = config.FetchIntervalMinutes;
        chkFetchDevelop.Checked = config.FetchDevelop;
        chkFetchRelease.Checked = config.FetchRelease;
        numKeepAll.Value = config.CleanupWeeks.KeepAllWeeks;
        numKeepDaily.Value = config.CleanupWeeks.KeepDailyWeeks;
        numDeleteAfter.Value = config.CleanupWeeks.DeleteAfterWeeks;
        timeCleanup.Text = ParseCleanupTime(config.CleanupTime).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        ResetPathTextScroll(txtSourceDir);
        ResetPathTextScroll(txtLocalBaseDir);
    }

    private AppConfig BuildConfigFromUI()
    {
        return ConfigService.NormalizeSourceDirectory(new AppConfig(
            SourceDir: txtSourceDir.Text.Trim(),
            LocalBaseDir: txtLocalBaseDir.Text.Trim(),
            FetchIntervalMinutes: (int)numFetchInterval.Value,
            CleanupTime: timeCleanup.Text,
            CleanupWeeks: new CleanupWeeks(
                KeepAllWeeks: (int)numKeepAll.Value,
                KeepDailyWeeks: (int)numKeepDaily.Value,
                DeleteAfterWeeks: (int)numDeleteAfter.Value
            ),
            CloseBehaviorPreference: closeBehaviorPreference,
            FetchDevelop: chkFetchDevelop.Checked,
            FetchRelease: chkFetchRelease.Checked,
            PortableExtractRoot: txtPortableRoot.Text.Trim(),
            PortableMaxSizeGb: int.TryParse(txtPortableLimit.Text, out var gb) ? gb : 0,
            Theme: theme
        ));
    }

    private bool TrySaveConfig(out AppConfig config)
    {
        config = BuildConfigFromUI();
        try
        {
            if (!TimeOnly.TryParseExact(config.CleanupTime, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _))
            {
                timeCleanup.Focus();
                throw new ArgumentException("请输入有效的清理时间（24 小时制，例如 09:30）。");
            }
            config = config with { PortableExtractRoot = PortablePaths.Root(config) };
            ConfigService.Save(config);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "无法保存设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    private void BrowsePortableRoot(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog { Description = "选择绿色版解压目录", UseDescriptionForTitle = true };
        if (Directory.Exists(txtPortableRoot.Text)) dialog.SelectedPath = txtPortableRoot.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) txtPortableRoot.Text = dialog.SelectedPath;
    }

    private void InitializeTrayComponents()
    {
        trayContextMenu = new ContextMenuStrip(components);
        var openMainMenuItem = new ToolStripMenuItem("打开主页面", null, (_, _) => RestoreFromTray());
        var settingsMenuItem = new ToolStripMenuItem("设置", null, (_, _) => OpenSettingsDialog());
        var exitMenuItem = new ToolStripMenuItem("退出", null, (_, _) => ExitFromTray());
        trayContextMenu.Items.AddRange(new ToolStripItem[]
        {
            openMainMenuItem,
            settingsMenuItem,
            new ToolStripSeparator(),
            exitMenuItem
        });

        trayIcon = new NotifyIcon(components)
        {
            ContextMenuStrip = trayContextMenu,
            Icon = Icon ?? SystemIcons.Application,
            Text = "Phoenix 测试辅助工具",
            Visible = false
        };
        trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                RestoreFromTray();
        };

        FormClosing += MainForm_FormClosing;
        FormClosed += (_, _) => trayIcon.Visible = false;
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        var closeAction = CloseBehaviorService.ResolveCloseAction(
            closeBehaviorPreference,
            isExplicitExit,
            e.CloseReason);

        if (closeAction == CloseBehaviorAction.PromptUser)
            closeAction = PromptForCloseAction();

        switch (closeAction)
        {
            case CloseBehaviorAction.MinimizeToTray:
                e.Cancel = true;
                MinimizeToTray();
                break;

            case CloseBehaviorAction.PromptUser:
                e.Cancel = true;
                break;

            default:
                trayIcon.Visible = false;
                break;
        }
    }

    private CloseBehaviorAction PromptForCloseAction()
    {
        using var dialog = new CloseChoiceDialog(theme);
        return dialog.ShowDialog(this) == DialogResult.OK
            ? dialog.SelectedAction
            : CloseBehaviorAction.PromptUser;
    }

    private void MinimizeToTray()
    {
        Hide();
        ShowInTaskbar = false;
        trayIcon.Visible = true;

        if (hasShownTrayTip)
            return;

        hasShownTrayTip = true;
        try
        {
            trayIcon.ShowBalloonTip(
                2500,
                "Phoenix 测试辅助工具",
                "已最小化到系统托盘。右键托盘图标可打开菜单。",
                ToolTipIcon.Info);
        }
        catch (InvalidOperationException)
        {
            // Some Windows shell states reject balloon tips; the tray icon itself is still usable.
        }
    }

    private void RestoreFromTray()
    {
        trayIcon.Visible = false;
        ShowInTaskbar = true;
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;

        Show();
        Activate();
    }

    private void OpenSettingsDialog()
    {
        using var dialog = new ApplicationSettingsDialog();
        if (Visible)
        {
            dialog.ShowDialog(this);
        }
        else
        {
            dialog.StartPosition = FormStartPosition.CenterScreen;
            dialog.ShowDialog();
        }

        if (dialog.DialogResult == DialogResult.OK)
        {
            closeBehaviorPreference = dialog.SelectedCloseBehaviorPreference;
            theme = dialog.SelectedTheme;
            ApplyTheme();
        }
    }

    private void ExitFromTray()
    {
        isExplicitExit = true;
        trayIcon.Visible = false;
        Close();
    }

    private void ApplyTheme()
    {
        Ui.Apply(this, theme);
        var palette = Palette.Resolve(theme);
        foreach (var menu in new[] { trayContextMenu, serviceMenu })
        {
            menu.Renderer = new MenuRenderer(palette);
            menu.ForeColor = palette.Text;
            menu.BackColor = palette.Card;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WmSettingChange = 0x001A;
        if (m.Msg == WmSettingChange && IsHandleCreated && !Disposing && trayContextMenu != null)
            ApplyTheme();
    }

    private void RefreshStatus()
    {
        if (RuntimeModeService.IsDevelopment)
        {
            lblStatus.Text = "开发模式";
            lblSubtitle.Text = "配置与正式版隔离，计划任务仅在正式版可用";
            statusDot.Tag = Tone.Warning;
            return;
        }

        var (fetch, cleanup) = SchedulerService.GetStatus();
        statusDot.Tag = fetch && cleanup ? Tone.Success : fetch || cleanup ? Tone.Warning : Tone.Muted;
        statusDot.ForeColor = Palette.Resolve(theme).Ink((Tone)statusDot.Tag);
        if (fetch && cleanup)
        {
            lblStatus.Text = "计划任务已安装";
            lblSubtitle.Text = $"每 {numFetchInterval.Value} 分钟拉取一次    ·    周一至周五 {timeCleanup.Text} 清理";
        }
        else
        {
            lblStatus.Text = fetch || cleanup ? "计划任务部分安装" : "计划任务未安装";
            lblSubtitle.Text = fetch || cleanup ? $"仅注册了{(fetch ? "拉取" : "清理")}任务" : "在「服务管理」中安装服务，启用自动拉取与清理";
        }
    }

    private void BtnBrowseSource_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择共享源目录",
            UseDescriptionForTitle = true
        };
        // Only pre-select if the path is a local directory that exists.
        // UNC paths cause FolderBrowserDialog to hang while enumerating the network.
        var current = txtSourceDir.Text.Trim();
        if (!current.StartsWith(@"\\") && Directory.Exists(current))
            dialog.SelectedPath = current;

        if (dialog.ShowDialog() == DialogResult.OK)
            txtSourceDir.Text = dialog.SelectedPath;
    }

    private void BtnBrowseLocal_Click(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择本地保存目录",
            UseDescriptionForTitle = true
        };
        var current = txtLocalBaseDir.Text.Trim();
        if (Directory.Exists(current))
            dialog.SelectedPath = current;

        if (dialog.ShowDialog() == DialogResult.OK)
            txtLocalBaseDir.Text = dialog.SelectedPath;
    }

    private void BtnInstall_Click(object? sender, EventArgs e)
    {
        if (!TrySaveConfig(out var config)) return;
        var result = SchedulerService.Install(config);
        MessageBox.Show(result, "安装服务", MessageBoxButtons.OK, MessageBoxIcon.Information);
        RefreshStatus();
    }

    private void BtnUninstall_Click(object? sender, EventArgs e)
    {
        var result = SchedulerService.Uninstall();
        MessageBox.Show(result, "卸载服务", MessageBoxButtons.OK, MessageBoxIcon.Information);
        RefreshStatus();
    }

    private async void BtnFetchNow_Click(object? sender, EventArgs e)
    {
        if (!TrySaveConfig(out var config)) return;
        btnFetchNow.Enabled = false;
        btnFetchNow.Text = "拉取中...";

        try
        {
            var result = await Task.Run(() => FetchService.Execute(config));
            MessageBox.Show(result, "拉取结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"拉取失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            btnFetchNow.Enabled = true;
            btnFetchNow.Text = "立即拉取";
        }
    }

    private async void BtnCleanupNow_Click(object? sender, EventArgs e)
    {
        if (!TrySaveConfig(out var config)) return;
        btnCleanupNow.Enabled = false;
        btnCleanupNow.Text = "清理中...";

        try
        {
            var result = await Task.Run(() => CleanupService.RunConfigured(config, "立即清理"));
            using var dialog = new CleanupResultDialog(result, theme);
            dialog.ShowDialog(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"清理失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            btnCleanupNow.Enabled = true;
            btnCleanupNow.Text = "立即清理";
        }
    }

    private void OpenLogFolder(string subDir)
    {
        var path = ProductLogPathService.Resolve(subDir);

        if (Directory.Exists(path))
            Process.Start("explorer.exe", path);
        else
            MessageBox.Show($"日志目录不存在:\n{path}", "提示",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void BtnLogDesignerJava_Click(object? sender, EventArgs e) =>
        OpenLogFolder(ProductLogPathService.DesignerJavaDirectory);

    private void BtnLogDesignerNode_Click(object? sender, EventArgs e) =>
        OpenLogFolder(ProductLogPathService.DesignerNodeDirectory);

    private void BtnLogRuntimeJava_Click(object? sender, EventArgs e) =>
        OpenLogFolder(ProductLogPathService.RuntimeJavaDirectory);

    private void BtnLogServerJava_Click(object? sender, EventArgs e) =>
        OpenLogFolder(ProductLogPathService.ServerJavaDirectory);

    private void BtnLogRoot_Click(object? sender, EventArgs e) =>
        OpenLogFolder("");

    private static DateTime ParseCleanupTime(string cleanupTime)
    {
        if (TimeOnly.TryParse(cleanupTime, out var parsedTime))
            return DateTime.Today.Add(parsedTime.ToTimeSpan());

        return DateTime.Today.AddHours(9).AddMinutes(30);
    }

    private static void ResetPathTextScroll(TextBox textBox)
    {
        textBox.SelectionStart = 0;
        textBox.SelectionLength = 0;
    }
}
