using PhoenixToolkit.Models;
using PhoenixToolkit.Services;
using static PhoenixToolkit.Services.PortableCleanupService;

namespace PhoenixToolkit.Tests;

internal static partial class Program
{
    private static Product Item(string stamp, string channel = "develop", string version = "1.0.10") =>
        new(new PortableManifest(1, false, Guid.NewGuid(), "", Package(stamp, channel, version), DateTime.UtcNow, []), 5 * GB);

    private static void PortableRetentionBoundaries()
    {
        var now = new DateTime(2026, 12, 1, 12, 0, 0);
        var expired = Item("202609291200");
        var morning = Item("202611100800");
        var boundary = Item("202611101200");
        var recent = Item("202611101201");
        var latest = Item("202611101201", version: "2.0.0");
        var release = Item("202501010000", "release");
        Product[] items = [latest, release, morning, boundary, expired, recent];
        Assert.True(Candidates(items, new(), now).SequenceEqual([expired, boundary]), "3 and 9 week boundaries, first daily build");
        Assert.True(Candidates(items, new(1, 2, 4), now).SequenceEqual([expired, boundary, recent]), "Custom weeks");
        Assert.True(Candidates(items, null, now, expired.Package).SequenceEqual([morning, boundary, recent]), "Protect current, latest across versions, and release");
    }

    private static void PortableCapacityBoundaries()
    {
        var products = Enumerable.Range(10, 8).Select(n => Item($"202611{n}1100", n % 2 == 0 ? "develop" : "release")).ToArray();
        var candidates = Candidates(products.Reverse(), null, DateTime.Now);
        var deleted = new List<Product>();
        long Remove(Product p) { deleted.Add(p); return p.Bytes; }
        Assert.Equal(30 * GB, Trim(40 * GB, 30 * GB, candidates, Remove), "Stop at 30");
        Assert.True(deleted.SequenceEqual(products.Take(2)), "Oldest across channels");
        Assert.Equal(30 * GB, Trim(30 * GB, 30 * GB, candidates, Remove), "Equal");
        Assert.Equal(25 * GB + 1, Trim(30 * GB + 1, 30 * GB, candidates, Remove), "Single byte over");
        Assert.Equal(28 * GB, Trim(32 * GB, 30 * GB, candidates, item => item == products[0] ? 0 : 4 * GB), "Skip busy");
        Assert.Equal(32 * GB, Trim(32 * GB, 30 * GB, Candidates(products[..2], null, DateTime.Now), Remove), "Preserve both latest");
    }

    private static void PortableCleanupSkipsBusyAndUnmanaged() => RunIsolated(config =>
    {
        config = config with { FetchRelease = false };
        var expired = Package("202001011200");
        var busy = Publish(config, expired);
        var stale = Publish(config, Package("202101011200"));
        var newest = Publish(config, Package("202201011200"));
        var release = Publish(config, Package("202001011200", "release"));
        MakeZip(Package("202301011200").Zip(config), "newer");
        var custom = Path.Combine(config.PortableExtractRoot, "develop", "personal");
        Directory.CreateDirectory(custom);
        var damaged = Publish(config, Package("202401011200"));
        File.WriteAllText(Path.Combine(damaged, PortableStorage.Marker), "bad");
        var extra = Path.Combine(newest, "extra.txt");
        var manifest = PortableStorage.Read(config.PortableExtractRoot, newest);
        var size = PortableStorage.Measure(manifest);
        File.WriteAllBytes(extra, new byte[321]);
        Assert.Equal(size + 321, PortableStorage.Measure(manifest), "Include new files");
        File.SetLastWriteTime(expired.Zip(config), DateTime.Now.AddYears(-2));
        using (File.OpenRead(expired.Zip(config)))
        using (File.OpenRead(Path.Combine(busy, "sub/test.txt")))
        {
            var result = CleanupService.Execute(config);
            Assert.Contains(result, "Skip " + expired.Archive, "ZIP locked");
            Assert.Contains(result, "统计不完整", "Report invalid marker");
            Assert.Contains(result, "按时间删除 1 个", "Continue past blocked product");
            Assert.False(Directory.Exists(stale), "Safe old candidate removed");
            Assert.True(File.Exists(Path.Combine(busy, "app.exe")), "No partial deletion");
            foreach (var path in new[] { newest, release, damaged, custom, busy }) Assert.True(Directory.Exists(path), path);
        }
        CleanupService.Execute(config);
        Assert.False(Directory.Exists(busy), "Retry busy version");
    });

    private static void PortablePostPublishOnlyChecksCapacity() => RunInDevelopmentMode(root =>
    {
        RuntimeModeService.Initialize(["--dev"]);
        var config = ConfigService.Load();
        var old = Publish(config, Package("202001011200"));
        var p = Package();
        MakeZip(p.Zip(config), "file.txt");
        PortableActivationService.Execute(config, p, _ => { }, _ => { }, () => { }, () => ConfigService.CheckPortableSettings(config),
            message => throw new Exception(message));
        Assert.True(Directory.Exists(old) && File.Exists(p.Zip(config)), "No age cleanup at activation");
        var logs = File.ReadAllText(Directory.GetFiles(config.LogDir, "cleanup-*").Single());
        Assert.Contains(logs, "解压后容量检查", "Logged trigger");
        Assert.Contains(logs, "容量已达标", "Capacity measured");
        ConfigService.Save(config with { PortableExtractRoot = Path.Combine(root, "renamed") });
        var output = CleanupService.RunConfigured(config, "旧设置");
        Assert.Contains(output, "设置已更改", "Detect changed settings");
        Assert.True(Directory.Exists(old), "Never clean old root");
    });
}
