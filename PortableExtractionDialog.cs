using System.Diagnostics;
using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit;

internal sealed class PortableExtractionDialog : Form
{
    private readonly PortablePackage package;
    private readonly Action<string> open;
    private readonly Action? afterPublish;
    private readonly ProgressBar bar = new() { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee };
    private readonly Label status = new() { AutoSize = true, Text = "正在准备…" };
    private bool running;

    internal PortableExtractionDialog(PortablePackage package, Action<string>? open = null, Action? afterPublish = null)
    {
        this.package = package;
        this.open = open ?? OpenDirectory;
        this.afterPublish = afterPublish;
        Text = "PhoenixToolkit · 设计器绿色版";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(18), Dock = DockStyle.Fill };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 470));
        layout.Controls.Add(new Label { AutoSize = true, Text = $"{package.Channel.ToUpperInvariant()}  ·  {package.Version}" });
        layout.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(460, 0), Text = package.Archive, Margin = new Padding(3, 8, 3, 10) });
        layout.Controls.Add(bar);
        layout.Controls.Add(status);
        Controls.Add(layout);
        FormClosing += (_, e) => e.Cancel = running && e.CloseReason == CloseReason.UserClosing;
        Shown += Run;
    }

    private async void Run(object? sender, EventArgs args)
    {
        running = true;
        var context = SynchronizationContext.Current!;
        var progress = new Progress<PortableProgress>(ShowProgress);
        void BringForward() => context.Post(_ =>
        {
            if (IsDisposed || !Visible) return;
            WindowState = FormWindowState.Normal;
            Activate();
        }, null);
        while (true)
        {
            try
            {
                var warnings = new List<string>();
                await Task.Run(() =>
                {
                    var config = ConfigService.Load();
                    PortableActivationService.Execute(config, package, path =>
                    {
                        open(path);
                        // Keep Application.Run alive for the capacity check, not the progress window.
                        context.Post(_ => Hide(), null);
                    }, ((IProgress<PortableProgress>)progress).Report, BringForward,
                        () => ConfigService.CheckPortableSettings(config), warnings.Add, afterPublish);
                });
                if (warnings.Count > 0) MessageBox.Show(Visible ? this : null, string.Join("\n", warnings), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                break;
            }
            catch (Exception ex)
            {
                if (MessageBox.Show(this, ex.Message, "无法解压或打开绿色版", MessageBoxButtons.RetryCancel,
                        MessageBoxIcon.Error) != DialogResult.Retry) break;
            }
        }
        running = false;
        Close();
    }

    private static void OpenDirectory(string path)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
        {
            UseShellExecute = false
        };
        start.ArgumentList.Add(path);
        using var process = Process.Start(start);
    }

    private void ShowProgress(PortableProgress value)
    {
        if (IsDisposed) return;
        status.Text = value.Stage;
        bar.Style = value.Total == 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        if (value.Total == 0) return;
        bar.Value = value.Stage == "解压完成" ? 100 : Math.Min(99, (int)(value.Done * 100d / value.Total));
        status.Text += $"   {bar.Value}%   ·   {value.Done / 1048576d:N1} / {value.Total / 1048576d:N1} MB";
    }
}
