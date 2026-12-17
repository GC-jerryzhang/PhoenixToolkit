using System.Text.Json;
using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit.Tests;

internal static partial class Program
{
    private static void PortableSettingsRoundTrip()
    {
        const string old = "{\"fetchIntervalMinutes\":17}";
        var defaults = JsonSerializer.Deserialize(old, AppConfigJsonContext.Default.AppConfig)!;
        Assert.Equal(@"D:\Program Files\PhoenixPortable", defaults.PortableExtractRoot, "Upgrade path");
        Assert.Equal(30, defaults.PortableMaxSizeGb, "Upgrade limit");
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
