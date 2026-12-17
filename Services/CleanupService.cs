using System.Text.RegularExpressions;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

public static class CleanupService
{
    public static string Execute(AppConfig config) => Run(config, "统一清理", null, () => { });

    internal static string RunConfigured(AppConfig config, string source, PortablePackage? published = null) =>
        Run(config, source, published, () => ConfigService.CheckPortableSettings(config));

    private static string Run(AppConfig config, string source, PortablePackage? published, Action checkSettings)
    {
        var logFile = Path.Combine(config.LogDir, $"cleanup-phoenix_{DateTime.Now:yyyyMMdd}.log");
        var log = new List<string>();

        void Log(string message, string level = "INFO")
        {
            var entry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
            log.Add(entry);
        }

        void Stage(string name, Action action)
        {
            try { action(); }
            catch (Exception ex) { Log($"{name}: {ex.Message}", "ERROR"); }
        }

        Log($"=== Cleanup started: {source} ===");
        if (published == null) Stage("安装包清理", () =>
        {

            TieredCleanup(config.DesignerDir, "Designer", config.CleanupWeeks, Log);
            TieredCleanup(config.ServerDir, "Server", config.CleanupWeeks, Log);
            foreach (var kind in new[] { PackageKind.Designer, PackageKind.Server })
            {
                var legacyDirectory = PackageCacheMigrationService.GetLegacyDirectory(config, kind);
                if (Directory.Exists(legacyDirectory))
                    TieredCleanup(legacyDirectory, $"Legacy develop/{kind}", config.CleanupWeeks, Log);
            }
            CleanupVersionedDevelopPackages(config, Log);
            if (Directory.Exists(config.ReleaseDir))
            {
                foreach (var versionDir in Directory.EnumerateDirectories(config.ReleaseDir))
                {
                    var label = $"release/{Path.GetFileName(versionDir)}";
                    foreach (var kind in new[] { "designer", "server" })
                        TieredCleanup(Path.Combine(versionDir, kind),
                            $"{label}/{kind}", config.CleanupWeeks, Log, keepLatest: true);
                    CleanupDesignerPortablePackages(versionDir, label, config.CleanupWeeks, Log, keepLatest: true);
                }
            }
        });
        Stage("绿色版清理", () => PortableCleanupService.Execute(config, Log, checkSettings, published, source));
        if (published == null)
        {
            Stage("安装计划清理", () => InstallPlanService.CleanupExpiredPlans(config, Log));
            Stage("日志清理", () => CleanupLogs(config.LogDir, 30, Log));
        }
        Log("=== Cleanup completed ===");

        Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
        PortableLease.WithRoot(logFile, () => File.AppendAllLines(logFile, log));
        return string.Join(Environment.NewLine, log);
    }

    private static void CleanupVersionedDevelopPackages(AppConfig config, Action<string, string> log)
    {
        if (!Directory.Exists(config.DevelopDir))
            return;

        foreach (var versionDir in Directory.EnumerateDirectories(config.DevelopDir))
        {
            var versionName = Path.GetFileName(versionDir);
            if (string.Equals(versionName, "designer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(versionName, "server", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var kind in new[] { "designer", "server" })
                TieredCleanup(Path.Combine(versionDir, kind),
                    $"develop/{versionName}/{kind}", config.CleanupWeeks, log);
            CleanupDesignerPortablePackages(versionDir, $"develop/{versionName}", config.CleanupWeeks, log);
        }
    }

    private static void CleanupDesignerPortablePackages(
        string versionDir, string label, CleanupWeeks weeks, Action<string, string> log, bool keepLatest = false)
    {
        var folder = Path.Combine(versionDir, "designer", FetchService.DesignerPortableFolder);
        if (Directory.Exists(folder))
            TieredCleanup(folder, $"{label}/designer/{FetchService.DesignerPortableFolder}", weeks, log,
                keepLatest, isDesignerPortable: true);
    }

    private static void TieredCleanup(
        string folder, string label, CleanupWeeks weeks, Action<string, string> log,
        bool keepLatest = false, bool isDesignerPortable = false)
    {
        if (!Directory.Exists(folder))
        {
            log($"{label} folder not found: {folder}", "WARNING");
            return;
        }

        var allFiles = new DirectoryInfo(folder).EnumerateFiles(isDesignerPortable ? "*.zip" : "*.exe")
            .Where(file => !isDesignerPortable || FetchService.GetDesignerPortableArchiveVersion(file.Name) is not null)
            .ToList();

        if (allFiles.Count == 0)
        {
            log($"{label}: no files to process.", "INFO");
            return;
        }

        log($"--- {label} cleanup: {allFiles.Count} files ---", "INFO");

        var now = DateTime.Now;
        var cutoffKeepAll = now.AddDays(-weeks.KeepAllWeeks * 7);
        var cutoffKeepDaily = now.AddDays(-weeks.KeepDailyWeeks * 7);
        var cutoffDelete = now.AddDays(-weeks.DeleteAfterWeeks * 7);

        int deleted = 0, kept = 0;
        var latest = keepLatest ? allFiles
            .Where(file => !Regex.IsMatch(file.Name, @"Setu\.exe$|Setup \.exe$"))
            .OrderByDescending(file => file.LastWriteTime)
            .ThenByDescending(GetSortKey)
            .FirstOrDefault() : null;

        void Delete(FileInfo file, string reason)
        {
            try
            {
                file.Delete();
                log($"{reason}: {file.Name}", "WARNING");
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                kept++;
                log($"Skip {file.Name}: {ex.Message}", "WARNING");
            }
        }

        foreach (var file in allFiles)
        {
            // Bad filename check
            if (Regex.IsMatch(file.Name, @"Setu\.exe$|Setup \.exe$"))
            {
                Delete(file, "Delete (bad name)");
                continue;
            }

            bool keep;

            if (file == latest || file.LastWriteTime > cutoffKeepAll)
            {
                // Within keepAllWeeks: keep all
                keep = true;
            }
            else if (file.LastWriteTime > cutoffDelete)
            {
                // Between keepAllWeeks and deleteAfterWeeks: keep first build per day
                keep = IsFirstBuildOfDay(file, allFiles);
            }
            else
            {
                // Older than deleteAfterWeeks: delete
                keep = false;
            }

            if (keep)
            {
                log($"Keep: {file.Name}", "INFO");
                kept++;
            }
            else
            {
                Delete(file, "Delete");
            }
        }

        log($"{label} summary: kept={kept}, deleted={deleted}", "INFO");
    }

    private static bool IsFirstBuildOfDay(FileInfo file, List<FileInfo> allFiles)
    {
        var day = file.LastWriteTime.Date;
        var firstOfDay = allFiles
            .Where(f => f.LastWriteTime.Date == day)
            .Where(f => !Regex.IsMatch(f.Name, @"Setu\.exe$|Setup \.exe$"))
            .OrderBy(GetSortKey)
            .FirstOrDefault();

        return firstOfDay != null &&
               string.Equals(file.Name, firstOfDay.Name, StringComparison.OrdinalIgnoreCase);
    }

    private static long GetSortKey(FileInfo file)
    {
        if (string.Equals(file.Extension, ".zip", StringComparison.OrdinalIgnoreCase))
            return file.LastWriteTimeUtc.Ticks;

        var match = Regex.Match(file.Name, @"^(\d+)");
        return match.Success ? long.Parse(match.Groups[1].Value) : 0;
    }

    private static void CleanupLogs(string logDir, int retainDays, Action<string, string> log)
    {
        if (!Directory.Exists(logDir))
            return;

        var cutoff = DateTime.Now.AddDays(-retainDays);
        var logFiles = Directory.GetFiles(logDir, "*.log")
            .Select(f => new FileInfo(f))
            .Where(f => f.LastWriteTime < cutoff)
            .ToList();

        if (logFiles.Count == 0)
        {
            log($"Logs: nothing to clean (retaining {retainDays} days).", "INFO");
            return;
        }

        log($"--- Log cleanup: {logFiles.Count} files older than {retainDays} days ---", "INFO");

        foreach (var file in logFiles)
        {
            log($"Delete log: {file.Name}", "INFO");
            file.Delete();
        }
    }
}
