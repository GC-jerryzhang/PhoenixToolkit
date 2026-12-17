using System.Globalization;
using System.Text.RegularExpressions;
using PhoenixToolkit.Services;

namespace PhoenixToolkit.Models;

internal sealed record PortablePackage(string Channel, string Archive, string Version, DateTime Build)
{
    private static readonly Regex Pattern = new(
        @"^(?:Phoenix-Windows-|织启(?:-Windows)?-)(?<build>[0-9]{12})-(?<version>[0-9]+(?:\.[0-9]+){2,3})-x64-Portable\.zip\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string? ArchiveVersion(string name) =>
        PackageVersionService.NormalizeArchiveVersion(Pattern.Match(name).Groups["version"].Value);

    public static PortablePackage? Parse(string channel, string name)
    {
        if (channel is not ("develop" or "release") || ArchiveVersion(name) is not { } version ||
            !DateTime.TryParseExact(Pattern.Match(name).Groups["build"].Value, "yyyyMMddHHmm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var build)) return null;
        return new(channel, name, version, build);
    }

    public string Zip(AppConfig config) => Path.Combine(config.LocalBaseDir, Channel, Version, "designer",
        FetchService.DesignerPortableFolder, Archive);
    public string Target(string root) => Path.Combine(root, Channel, Path.GetFileNameWithoutExtension(Archive));
}

internal sealed record PortableManifest(int Format, bool Development, Guid Id, string Target, PortablePackage Package,
    DateTime? CompletedUtc, Dictionary<string, long> Files);

internal readonly record struct PortableProgress(string Stage, long Done = 0, long Total = 0);
