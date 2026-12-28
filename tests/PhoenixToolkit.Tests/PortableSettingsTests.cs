using System.Text.Json;
using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit.Tests;

internal static partial class Program
{
    private static void PathAndCloseControlsFitTheirLayouts() => RunInDevelopmentMode(_ =>
    {
        RuntimeModeService.Initialize(["--dev"]);
        using var form = new MainForm();
        using var dialog = new CloseChoiceDialog();
        form.Show();
        dialog.Show(form);
        var paths = GetPrivateField<Panel>(form, "pathsCard");

        static void CheckLayout(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                Assert.True(parent.ClientRectangle.Contains(child.Bounds), $"Clipped {child.Text}: {child.Bounds} in {parent.ClientSize}");
                if (child is Label or Button)
                {
                    var preferred = child.PreferredSize;
                    Assert.True(child.Width >= preferred.Width && child.Height >= preferred.Height,
                        $"{child.Text} needs {preferred}, got {child.Size}");
                }
                CheckLayout(child);
            }
        }

        CheckLayout(paths);
        CheckLayout(dialog);
        using var largeFont = new Font(form.Font.FontFamily, 13F);
        foreach (var control in GetPrivateField<TableLayoutPanel>(form, "pathsFieldsLayout").Controls.Cast<Control>())
            control.Font = largeFont;
        foreach (var control in dialog.Controls[0].Controls.Cast<Control>())
        {
            if (control is Label) control.Font = largeFont;
            if (control is FlowLayoutPanel row)
                foreach (var button in row.Controls.OfType<Button>()) button.Font = largeFont;
        }
        CheckLayout(paths);
        CheckLayout(dialog);
    });

    private static void PortableSettingsRoundTrip()
    {
        const string old = "{\"fetchIntervalMinutes\":17}";
        var defaults = JsonSerializer.Deserialize(old, AppConfigJsonContext.Default.AppConfig)!;
        Assert.Equal(@"D:\Program Files\PhoenixPortable", defaults.PortableExtractRoot, "Upgrade path");
        Assert.Equal(30, defaults.PortableMaxSizeGb, "Upgrade limit");
        Assert.Equal(ThemePreference.System, defaults.Theme, "Older configs follow the system theme.");
        RunInDevelopmentMode(root =>
        {
            RuntimeModeService.Initialize(["--dev"]);
            File.WriteAllText(ConfigService.ConfigPath, old);
            var config = ConfigService.Load();
            Assert.Equal(Path.Combine(root, "PhoenixPortable"), config.PortableExtractRoot, "Isolated upgrade");
            Assert.Equal(17, config.FetchIntervalMinutes, "Preserve settings");
            foreach (var invalid in new[] { "", "relative", @"C:\", config.LocalBaseDir })
                Assert.Throws<ArgumentException>(() => PortablePaths.Root(config with { PortableExtractRoot = invalid }), invalid);
            Assert.Throws<ArgumentException>(() => PortablePaths.Root(config with { PortableMaxSizeGb = 0 }), "Zero limit");
            using var form = new MainForm();
            form.Show();
            var target = Path.Combine(root, "绿色版");
            FindRequiredControl<TextBox>(form, "portableRoot").Text = target;
            FindRequiredControl<TextBox>(form, "portableLimit").Text = "42";
            FindButtonByText(form, "保存设置")!.PerformClick();
            Assert.Equal(target, ConfigService.Load().PortableExtractRoot, "Saved root");
            using var reopened = new MainForm();
            Assert.Equal("42", FindRequiredControl<TextBox>(reopened, "portableLimit").Text, "Saved limit");
            form.Scale(new SizeF(1.5f, 1.5f));
            Assert.True(FindButtonByText(form, "保存设置")!.Visible && GetPrivateField<Panel>(form, "contentPanel").AutoScroll, "Scaled layout accessible");
        });
    }
}
