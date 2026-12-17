using System.Diagnostics;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

internal static class PortableCleanupService
{
    internal const long GB = 1024L * 1024 * 1024;
    private static readonly string[] Channels = ["develop", "release"];
    internal sealed record Product(PortableManifest Manifest, long Bytes)
    {
        public PortablePackage Package => Manifest.Package;
    }

    // Return oldest first. A missing or unverified package must not displace a usable build.
    internal static List<Product> Candidates(IEnumerable<Product> products, CleanupWeeks? weeks, DateTime now,
        PortablePackage? current = null)
    {
        var ordered = products.OrderBy(x => x.Package.Build)
            .ThenBy(x => x.Package.Archive, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Package.Channel).ToList();
        var latest = ordered.GroupBy(x => x.Package.Channel).Select(group => group.Last()).ToHashSet();
        var days = new HashSet<(string, DateTime)>();
        var keepAll = now.AddDays(-7d * (weeks?.KeepAllWeeks ?? 0));
        var delete = now.AddDays(-7d * (weeks?.DeleteAfterWeeks ?? 0));
        return ordered.Where(item =>
        {
            var p = item.Package;
            var first = days.Add((p.Channel, p.Build.Date));
            if (latest.Contains(item) || p == current) return false;
            return weeks == null || p.Build <= delete || (p.Build <= keepAll && !first);
        }).ToList();
    }

    internal static long Trim(long bytes, long limit, IEnumerable<Product> candidates, Func<Product, long> remove)
    {
        foreach (var item in candidates)
        {
            if (bytes <= limit) break;
            bytes -= remove(item);
        }
        return bytes;
    }

    public static void Execute(AppConfig config, Action<string, string> log, Action checkSettings,
        PortablePackage? justPublished = null, string source = "统一清理")
    {
        var root = PortablePaths.Root(config);
        var limit = config.PortableMaxSizeGb * GB;
        void Info(string text) => log(text, "INFO");
        void Warn(string text) => log(text, "WARNING");
        Info($"绿色版解压产物 [{source}] 目录：{root}，共享上限：{config.PortableMaxSizeGb} GB");
        PortableLease.WithRoot(root, () =>
        {
            checkSettings();
            var incomplete = false;
            var attempted = new HashSet<Guid>();
            var now = DateTime.Now;
            var weeks = config.CleanupWeeks;
            var products = Scan(root, message => { incomplete = true; Warn(message); }, Warn);
            Summary("清理前", products, Info);
            var processes = RunningImages();
            long ageBytes = 0, sizeBytes = 0;
            int ageCount = 0, sizeCount = 0;

            long Remove(Product item, string reason)
            {
                var data = item.Manifest;
                if (!attempted.Add(data.Id)) return 0;
                checkSettings();
                try
                {
                    using var lease = PortableLease.TryAcquire(data.Target);
                    if (lease == null || processes.Any(path => PortablePaths.Contains(data.Target, path)))
                        throw new IOException("版本正在使用");
                    var verified = PortableStorage.Read(root, data.Target);
                    if (verified.Id != data.Id || PortableStorage.Measure(verified, exclusive: true) != item.Bytes)
                        throw new IOException("版本在扫描后发生变化");
                    var work = PortableStorage.WorkPath(verified);
                    checkSettings();
                    Directory.Move(data.Target, work);
                    try { PortableStorage.RemoveWork(root, work, data.Id); }
                    catch
                    {
                        incomplete = true;
                        throw;
                    }
                    Info($"按{reason}删除 {data.Target}，释放 {Size(item.Bytes)}");
                    return item.Bytes;
                }
                catch (Exception ex)
                {
                    Warn($"跳过 {data.Target}：{ex.Message}");
                    return 0;
                }
            }

            if (justPublished == null)
            {
                if (weeks.KeepAllWeeks < 0 || weeks.DeleteAfterWeeks < weeks.KeepAllWeeks || weeks.DeleteAfterWeeks > 10000)
                    Warn("时间配置无效，跳过按时间清理。");
                else foreach (var item in Candidates(products, weeks, now))
                {
                    var freed = Remove(item, "时间");
                    if (freed <= 0) continue;
                    ageCount++;
                    ageBytes += freed;
                }
                if (attempted.Count > 0) products = Scan(root, message => { incomplete = true; Warn(message); }, Warn, false);
            }
            var total = products.Sum(p => p.Bytes);
            if (total > limit)
            {
                Trim(total, limit, Candidates(products, null, now, justPublished), item =>
                {
                    var freed = Remove(item, "容量");
                    if (freed > 0) sizeCount++;
                    sizeBytes += freed;
                    return freed;
                });
                products = Scan(root, message => { incomplete = true; Warn(message); }, Warn, false);
            }
            Info($"按时间删除 {ageCount} 个，释放 {Size(ageBytes)}；按容量删除 {sizeCount} 个，释放 {Size(sizeBytes)}");
            Summary("清理后", products, Info);
            var excess = products.Sum(p => p.Bytes) - limit;
            if (incomplete) Warn("统计不完整，无法确认容量是否达标。请检查跳过项。");
            if (excess > 0) Warn($"仍超出 {Size(excess)}，保留各渠道最新可用版本、本次解压及占用或无法安全删除的版本。");
            else if (!incomplete) Info("绿色版容量已达标。");
        });
    }

    private static List<Product> Scan(string root, Action<string> incomplete, Action<string> warn, bool recover = true)
    {
        var products = new List<Product>();
        foreach (var channel in Channels)
        {
            var parent = Path.Combine(root, channel);
            try
            {
                PortablePaths.CheckPath(parent);
                if (!Directory.Exists(parent)) continue;
                if (recover) PortableStorage.Recover(root, channel, incomplete);
                foreach (var dir in Directory.EnumerateDirectories(parent))
                {
                    if (Path.GetFileName(dir).StartsWith(PortableStorage.WorkPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        PortablePaths.CheckPath(dir);
                        if (!File.Exists(Path.Combine(dir, PortableStorage.Marker)))
                        {
                            warn($"跳过非受管目录：{dir}");
                            continue;
                        }
                        var data = PortableStorage.Read(root, dir);
                        products.Add(new(data, PortableStorage.Measure(data)));
                    }
                    catch (Exception ex) { incomplete($"跳过 {dir}：{ex.Message}"); }
                }
            }
            catch (Exception ex) { incomplete($"无法扫描 {parent}：{ex.Message}"); }
        }
        return products;
    }

    private static List<string> RunningImages()
    {
        var images = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { if (process.MainModule?.FileName is { } path) images.Add(path); }
                catch (System.ComponentModel.Win32Exception) { /* Protected system processes. */ }
                catch (InvalidOperationException) { /* Process has exited. */ }
            }
        }
        return images;
    }

    private static string Size(long bytes) => $"{bytes / (double)GB:N2} GB ({bytes:N0} B)";

    private static void Summary(string label, List<Product> products, Action<string> log)
    {
        log($"{label}合计：{products.Count} 个，{Size(products.Sum(x => x.Bytes))}");
        foreach (var channel in Channels)
        {
            var items = products.Where(x => x.Package.Channel == channel).ToList();
            log($"  {channel}：{items.Count} 个，{Size(items.Sum(x => x.Bytes))}");
        }
    }
}
