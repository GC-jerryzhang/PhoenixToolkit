using System.Text.Json;
using System.Text.Json.Serialization;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(CloseBehaviorPreference))]
[JsonSerializable(typeof(FetchedPackageInfo))]
[JsonSerializable(typeof(InstallPlan))]
[JsonSerializable(typeof(PortableManifest))]
[JsonSerializable(typeof(PhoenixServerMigrationJournal))]
[JsonSerializable(typeof(Uri))]
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal partial class AppConfigJsonContext : JsonSerializerContext;

public static class ConfigService
{
    public static string ConfigPath
    {
        get
        {
            return Path.Combine(RuntimeModeService.StorageRoot, "config.json");
        }
    }

    public static AppConfig Load()
    {
        var path = ConfigPath;
        if (!File.Exists(path))
        {
            var defaults = CreateDefaultConfig();
            Save(defaults);
            return defaults;
        }

        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize(json, AppConfigJsonContext.Default.AppConfig) ?? CreateDefaultConfig();
        var migrated = NormalizeSourceDirectory(config);
        if (RuntimeModeService.IsDevelopment)
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("portableExtractRoot", out _))
                migrated = migrated with { PortableExtractRoot = CreateDefaultConfig().PortableExtractRoot };
        }
        if (migrated != config)
            Save(migrated);
        return migrated;
    }

    public static void Save(AppConfig config)
    {
        config = NormalizeSourceDirectory(config);
        var configDirectory = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrWhiteSpace(configDirectory))
            Directory.CreateDirectory(configDirectory);

        var json = JsonSerializer.Serialize(config, AppConfigJsonContext.Default.AppConfig);
        File.WriteAllText(ConfigPath, json);
    }

    internal static void CheckPortableSettings(AppConfig snapshot)
    {
        var saved = Load();
        if (!string.Equals(PortablePaths.Root(saved), PortablePaths.Root(snapshot), StringComparison.OrdinalIgnoreCase) ||
            saved.PortableMaxSizeGb != snapshot.PortableMaxSizeGb || saved.CleanupWeeks != snapshot.CleanupWeeks ||
            saved.LocalBaseDir != snapshot.LocalBaseDir)
            throw new InvalidOperationException("绿色版设置已更改，请重新操作。");
    }

    internal static AppConfig NormalizeSourceDirectory(AppConfig config)
    {
        var source = Path.TrimEndingDirectorySeparator(config.SourceDir.Trim());
        if (source.Equals(@"\\xafile\ToolsFile1\Projects\Phoenix\Installers\develop", StringComparison.OrdinalIgnoreCase) ||
            source.Equals(@"\\xafile\ToolsFile1\Projects\Phoenix\Installers", StringComparison.OrdinalIgnoreCase))
        {
            source = new AppConfig().SourceDir;
        }
        else if (Path.GetFileName(source).Equals("develop", StringComparison.OrdinalIgnoreCase))
        {
            source = Path.GetDirectoryName(source) ?? source;
        }

        return config with { SourceDir = source };
    }

    private static AppConfig CreateDefaultConfig()
    {
        if (!RuntimeModeService.IsDevelopment)
            return new AppConfig();

        return new AppConfig(
            LocalBaseDir: Path.Combine(RuntimeModeService.StorageRoot, "historyPackage"),
            PortableExtractRoot: Path.Combine(RuntimeModeService.StorageRoot, "PhoenixPortable"));
    }
}
