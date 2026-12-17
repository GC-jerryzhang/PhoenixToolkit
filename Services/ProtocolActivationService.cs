using System.Diagnostics;
using Microsoft.Win32;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

public static class ProtocolActivationService
{
    public const string Scheme = "phoenixtoolkit";
    private const string InstallHost = "install";

    public static void EnsureRegistered()
    {
        if (RuntimeModeService.IsDevelopment)
            return;

        var exePath = Environment.ProcessPath
            ?? Process.GetCurrentProcess().MainModule?.FileName
            ?? throw new InvalidOperationException("Cannot determine exe path.");

        using var rootKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Scheme}");
        rootKey?.SetValue(string.Empty, "URL:PhoenixToolkit Protocol");
        rootKey?.SetValue("URL Protocol", string.Empty);

        using var iconKey = rootKey?.CreateSubKey("DefaultIcon");
        iconKey?.SetValue(string.Empty, $"\"{exePath}\",0");

        using var commandKey = rootKey?.CreateSubKey(@"shell\open\command");
        commandKey?.SetValue(string.Empty, $"\"{exePath}\" \"%1\"");
    }

    public static bool TryHandleLaunchArgs(string[] args)
    {
        var protocolArg = args.FirstOrDefault(arg =>
            arg.StartsWith($"{Scheme}:", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(protocolArg))
            return false;

        if (!Uri.TryCreate(protocolArg, UriKind.Absolute, out var activationUri) ||
            !string.Equals(activationUri.Scheme, Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (activationUri.Host == "portable")
        {
            if (ParsePortableUri(activationUri) is { } package)
            {
                using var dialog = new PortableExtractionDialog(package);
                Application.Run(dialog);
            }
            else MessageBox.Show("绿色版通知参数无效，无法解压。", "设计器绿色版", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        if (!string.Equals(activationUri.Host, InstallHost, StringComparison.OrdinalIgnoreCase))
        {
            NotificationService.ShowInstallFailure($"不支持的通知操作: {activationUri.Host}");
            return true;
        }

        if (!TryGetQueryValue(activationUri, "planId", out var planId) ||
            string.IsNullOrWhiteSpace(planId))
        {
            NotificationService.ShowInstallFailure("通知缺少安装任务编号，无法执行安装。");
            return true;
        }

        InstallActivationService.ExecuteInstallPlan(planId);
        return true;
    }

    internal static Uri BuildPortableUri(PortablePackage package) =>
        new($"{Scheme}://portable?channel={package.Channel}&archive={Uri.EscapeDataString(package.Archive)}");

    internal static PortablePackage? ParsePortableUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != Scheme || uri.Host != "portable" ||
            !(uri.OriginalString.StartsWith($"{Scheme}://portable?", StringComparison.OrdinalIgnoreCase) ||
              uri.OriginalString.StartsWith($"{Scheme}://portable/?", StringComparison.OrdinalIgnoreCase)) ||
            uri.Fragment.Length != 0) return null;
        var parameters = new Dictionary<string, string>();
        foreach (var pair in uri.Query[1..].Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length != 2 || !parameters.TryAdd(parts[0], Uri.UnescapeDataString(parts[1]))) return null;
        }
        return parameters.Count == 2 && parameters.TryGetValue("channel", out var channel) &&
            parameters.TryGetValue("archive", out var archive) ? PortablePackage.Parse(channel, archive) : null;
    }

    public static Uri BuildInstallUri(string planId)
    {
        return new Uri($"{Scheme}://{InstallHost}?planId={Uri.EscapeDataString(planId)}");
    }

    private static bool TryGetQueryValue(Uri uri, string key, out string value)
    {
        value = string.Empty;

        var query = uri.Query;
        if (string.IsNullOrEmpty(query))
            return false;

        foreach (var segment in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = segment.Split('=', 2);
            var currentKey = Uri.UnescapeDataString(parts[0]);
            if (!string.Equals(currentKey, key, StringComparison.OrdinalIgnoreCase))
                continue;

            value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
            return true;
        }

        return false;
    }
}
