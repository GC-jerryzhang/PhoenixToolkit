using System.IO.Compression;
using PhoenixToolkit.Models;
using PhoenixToolkit.Services;

namespace PhoenixToolkit.Tests;

internal static partial class Program
{
    private static PortablePackage Package(string stamp = "202611191726", string channel = "develop", string version = "1.0.10") =>
        PortablePackage.Parse(channel, $"织启-{stamp}-{version}-x64-Portable.zip")!;

    private static void MakeZip(string path, params string[] names)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Delete(path);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            using var stream = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
            stream.Write("payload"u8);
        }
    }

    private static string Publish(AppConfig config, PortablePackage package)
    {
        MakeZip(package.Zip(config), "sub/test.txt", "app.exe");
        PortableExtractionService.Extract(package.Zip(config), config.PortableExtractRoot, package, _ => { }, () => { });
        return package.Target(config.PortableExtractRoot);
    }

    private static void PortableIdentityAndProtocol()
    {
        var config = new AppConfig();
        foreach (var prefix in new[] { "织启-", "织启-Windows-", "Phoenix-Windows-" })
        {
            var name = prefix + "202611191726-1.0.10-x64-Portable.zip";
            var p = PortablePackage.Parse("release", name)!;
            Assert.Equal(Path.Combine(config.ReleaseDir, @"v1.0.10\designer\portable", name), p.Zip(config), "Product version path");
            Assert.Equal(Path.Combine(config.PortableExtractRoot, "release", name[..^4]), p.Target(config.PortableExtractRoot), "Flat version");
            var uri = ProtocolActivationService.BuildPortableUri(p);
            Assert.Equal(p, ProtocolActivationService.ParsePortableUri(uri)!, "URI round-trip");
            foreach (var invalid in new[] { "bad&archive=" + name, "develop&archive=..%2F" + name,
                         "release&archive=%252f" + name, "release&archive=" + name + "&other=1",
                         "release&archive=" + name + "&channel=develop", "release&archive=" + name.Replace("1119", "1131") })
                Assert.Null(ProtocolActivationService.ParsePortableUri(new Uri("phoenixtoolkit://portable?channel=" + invalid)), invalid);
        }
        Assert.Equal("install", ProtocolActivationService.BuildInstallUri("id").Host, "Keep installer");
    }

    private static void PortableActivationAndRecovery() => RunIsolated(config =>
    {
        var p = Package();
        var target = p.Target(config.PortableExtractRoot);
        var zip = p.Zip(config);
        var published = 0;
        var opened = 0;
        var progress = new List<PortableProgress>();
        void Run(bool failOpen = false) => PortableActivationService.Execute(config, p, path =>
        {
            Assert.Equal(target, path, "Only open version folder");
            if (failOpen) throw new IOException();
            opened++;
        }, progress.Add, () => { }, () => { }, msg => throw new Exception(msg), () => published++);
        Assert.Throws<FileNotFoundException>(() => Run(), "Missing source");
        MakeZip(zip, "test/a", "test/b");
        Assert.Throws<IOException>(() => Run(true), "Explorer failure");
        Assert.True(File.Exists(zip) && File.Exists(Path.Combine(target, "test/a")), "Retain ZIP and output");
        Assert.Equal(14L, progress.Last().Done, "Report byte progress");
        File.Delete(zip);
        Run();
        Assert.Equal(1, published, "Check capacity once, even when opening failed");
        Assert.Equal(1, opened, "Reopen without ZIP");
        File.Delete(Path.Combine(target, PortableStorage.Marker));
        Assert.Throws<IOException>(() => Run(), "Unmanaged directory");
        Assert.True(File.Exists(Path.Combine(target, "test/a")), "Never overwrite");
    });

    private static void PortableProgressHidesBeforeCleanupFinishes() => RunInDevelopmentMode(_ =>
    {
        RuntimeModeService.Initialize(["--dev"]);
        var config = ConfigService.Load();
        var package = Package();
        MakeZip(package.Zip(config), "app.exe");
        using var hidden = new ManualResetEventSlim();
        string? opened = null;
        bool hiddenDuringCleanup = false;
        using var dialog = new PortableExtractionDialog(package, path => opened = path,
            () => hiddenDuringCleanup = hidden.Wait(TimeSpan.FromSeconds(5)));
        dialog.VisibleChanged += (_, _) =>
        {
            if (!dialog.Visible && opened != null) hidden.Set();
        };
        Application.Run(dialog);
        Assert.Equal(package.Target(config.PortableExtractRoot), opened!, "Open the published directory");
        Assert.True(hiddenDuringCleanup, "Dismiss progress without waiting for the capacity check");
        Assert.True(dialog.IsDisposed, "Close the activation window after cleanup");
    });

    private static void PortableInvalidArchives() => RunIsolated(config =>
    {
        var p = Package();
        var zip = p.Zip(config);
        var root = config.PortableExtractRoot;
        void Extract(long? free = null) => PortableExtractionService.Extract(zip, root, p, _ => { }, () => { }, free);
        foreach (string[] entries in new string[][] { [], ["../outside"], ["A", "a"], ["x:stream"], ["CON.txt"],
                     [PortableStorage.Marker], ["/rooted"], ["folder/../evil"] })
        {
            MakeZip(zip, entries);
            Assert.Throws<InvalidDataException>(() => Extract(), string.Join(',', entries));
        }
        MakeZip(zip, "normal");
        Assert.Throws<IOException>(() => Extract(1), "Space preflight");
        var bytes = File.ReadAllBytes(zip);
        bytes[bytes.AsSpan().IndexOf("payload"u8)] ^= 1;
        File.WriteAllBytes(zip, bytes);
        Assert.Throws<InvalidDataException>(() => Extract(), "Verify CRC");
        Assert.False(Directory.Exists(p.Target(root)), "Never publish corruption");
        MakeZip(zip, "normal");
        FileStream? locked = null;
        Assert.Throws<IOException>(() => PortableExtractionService.Extract(zip, root, p, step =>
        {
            if (step.Stage != "正在完成解压") return;
            var work = Directory.GetDirectories(Path.Combine(root, p.Channel)).Single();
            locked = File.OpenRead(Path.Combine(work, "normal"));
            throw new IOException("interrupted");
        }, () => { }), "Interrupted cleanup");
        locked!.Dispose();
        PortableStorage.Recover(root, p.Channel, msg => throw new Exception(msg));
        Assert.False(Directory.EnumerateDirectories(Path.Combine(root, p.Channel)).Any(), "Recovered partial");
        Extract();
        Assert.True(Directory.Exists(p.Target(root)), "Retry");
    });

    private static void PortableOwnershipAndConcurrency() => RunIsolated(config =>
    {
        var root = config.PortableExtractRoot;
        var path = Publish(config, Package());
        using var shown = new ManualResetEventSlim();
        using (var first = PortableLease.TryAcquire(path, shown.Set))
        {
            using var second = PortableLease.TryAcquire(path.ToUpperInvariant(), () => { });
            Assert.Null(second, "Only one owner");
            Assert.True(shown.Wait(2000), "Activate existing window");
            using var other = PortableLease.TryAcquire(Publish(config, Package(channel: "release")));
            Assert.NotNull(other, "Same name, different channel");
        }
        using var retry = PortableLease.TryAcquire(path);
        Assert.NotNull(retry, "Reacquire after disposal");
        Assert.Throws<InvalidDataException>(() => PortableStorage.Read(root + "-new", path), "Wrong root");
        var external = Path.Combine(config.LocalBaseDir, "sentinel.txt");
        File.WriteAllText(external, "safe");
        var link = Path.Combine(path, "junction");
        using (var makeLink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            Arguments = $"/d /c mklink /J \"{link}\" \"{config.LocalBaseDir}\"", CreateNoWindow = true,
            RedirectStandardOutput = true, UseShellExecute = false
        })!)
        {
            makeLink.WaitForExit();
            Assert.Equal(0, makeLink.ExitCode, "Create junction");
        }
        try
        {
            Assert.Throws<IOException>(() => PortableStorage.Measure(PortableStorage.Read(root, path)), "Do not traverse junctions");
            Assert.Throws<IOException>(() => PortablePaths.CheckPath(Path.Combine(link, "sentinel.txt")), "Reject indirect junction");
            Assert.True(File.Exists(external), "Preserve external file");
        }
        finally { Directory.Delete(link); }
        var moved = path + "-other";
        Directory.Move(path, moved);
        Assert.Throws<InvalidDataException>(() => PortableStorage.Read(root, moved), "Wrong directory");
    });
}
