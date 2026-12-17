using System.Text.Json;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

internal static class PortableStorage
{
    internal const string Marker = ".phoenix-toolkit.json";
    internal const string WorkPrefix = ".phoenix-work-";

    public static string WorkPath(PortableManifest manifest) =>
        Path.Combine(Path.GetDirectoryName(manifest.Target)!, WorkPrefix + manifest.Id.ToString("N"));

    public static void Write(string directory, PortableManifest manifest)
    {
        var marker = Path.Combine(directory, Marker);
        using (var file = new FileStream(marker + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
            JsonSerializer.Serialize(file, manifest, AppConfigJsonContext.Default.PortableManifest);
        File.Move(marker + ".tmp", marker, overwrite: manifest.CompletedUtc.HasValue);
    }

    public static PortableManifest Read(string root, string directory, bool work = false)
    {
        var marker = Path.Combine(directory, Marker);
        PortablePaths.CheckPath(marker);
        using var file = File.OpenRead(marker);
        var data = JsonSerializer.Deserialize(file, AppConfigJsonContext.Default.PortableManifest);
        if (data is not { Format: 1, Package: { Archive: not null } package, Files: not null } ||
            data.Development != RuntimeModeService.IsDevelopment || data.Id == Guid.Empty ||
            PortablePackage.Parse(package.Channel, package.Archive) != package ||
            !string.Equals(data.Target, package.Target(root), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(directory, work ? WorkPath(data) : data.Target, StringComparison.OrdinalIgnoreCase) ||
            (!work && (data.CompletedUtc == null || data.Files.Count == 0)))
            throw new InvalidDataException($"目录归属不明或未完成：{directory}");
        return data;
    }

    // Only enumerate actual children. Never resolve paths supplied by a manifest for I/O.
    public static IEnumerable<FileInfo> Files(DirectoryInfo directory)
    {
        PortablePaths.RejectLink(directory.Attributes, directory.FullName);
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            PortablePaths.RejectLink(entry.Attributes, entry.FullName);
            if (entry is FileInfo file) yield return file;
            else foreach (var child in Files((DirectoryInfo)entry)) yield return child;
        }
    }

    public static long Measure(PortableManifest manifest, bool exclusive = false)
    {
        long bytes = 0;
        var matched = 0;
        foreach (var file in Files(new DirectoryInfo(manifest.Target)))
        {
            if (exclusive) File.Open(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
            bytes = checked(bytes + file.Length);
            var relative = Path.GetRelativePath(manifest.Target, file.FullName);
            if (manifest.Files.TryGetValue(relative, out var expected) && (file.Length > 0 || expected == 0)) matched++;
        }
        if (matched != manifest.Files.Count)
            throw new InvalidDataException($"解压产物不完整：{manifest.Target}");
        return bytes;
    }

    public static void RemoveWork(string root, string directory, Guid expectedId)
    {
        var manifest = Read(root, directory, work: true);
        if (manifest.Id != expectedId) throw new IOException("临时目录身份已变化。");
        // Preflight the entire tree before removing any file. Keep the recovery marker until last.
        foreach (var file in Files(new DirectoryInfo(directory)))
            File.Open(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
        DeleteContents(new DirectoryInfo(directory), Path.Combine(directory, Marker));
        File.Delete(Path.Combine(directory, Marker));
        Directory.Delete(directory);
    }

    private static void DeleteContents(DirectoryInfo directory, string marker)
    {
        foreach (var item in directory.EnumerateFileSystemInfos())
        {
            PortablePaths.RejectLink(item.Attributes, item.FullName);
            if (string.Equals(item.FullName, marker, StringComparison.OrdinalIgnoreCase)) continue;
            if (item is DirectoryInfo child) DeleteContents(child, marker);
            item.Delete();
        }
    }

    public static void Recover(string root, string channel, Action<string> warn, string? ownedTarget = null)
    {
        var parent = Path.Combine(root, channel);
        PortablePaths.CheckPath(parent);
        if (!Directory.Exists(parent)) return;
        foreach (var dir in Directory.EnumerateDirectories(parent, WorkPrefix + "*"))
        {
            try
            {
                var data = Read(root, dir, work: true);
                if (ownedTarget != null)
                {
                    if (string.Equals(ownedTarget, data.Target, StringComparison.OrdinalIgnoreCase))
                        RemoveWork(root, dir, data.Id);
                    continue;
                }
                using var lease = PortableLease.TryAcquire(data.Target);
                if (lease != null) RemoveWork(root, dir, data.Id);
            }
            catch (Exception ex) { warn($"跳过暂存目录 {dir}：{ex.Message}"); }
        }
    }
}
