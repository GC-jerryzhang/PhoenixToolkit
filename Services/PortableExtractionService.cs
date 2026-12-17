using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

internal static class PortableExtractionService
{
    private static readonly Regex Device = new(@"^(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static void Extract(string zip, string root, PortablePackage package, Action<PortableProgress> progress,
        Action checkSettings, long? availableBytes = null)
    {
        PortablePaths.CheckPath(zip);
        if (!File.Exists(zip)) throw new FileNotFoundException("该版本的压缩包和解压目录均不存在，可能已被清理。", zip);
        using var input = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var data = new PortableManifest(1, RuntimeModeService.IsDevelopment, Guid.NewGuid(), package.Target(root),
            package, null, new(StringComparer.OrdinalIgnoreCase));
        var work = PortableStorage.WorkPath(data);
        var entries = Validate(archive, work);
        var total = entries.Sum(x => x.Entry.Length);
        if (total <= 0) throw new InvalidDataException("压缩包没有有效文件。");
        if (total > (availableBytes ?? new DriveInfo(root).AvailableFreeSpace))
            throw new IOException($"磁盘可用空间不足，需要至少 {total / 1048576d:N1} MB。");

        checkSettings();
        PortablePaths.CheckPath(work);
        if (Path.Exists(work)) throw new IOException("暂存目录冲突。");
        Directory.CreateDirectory(work);
        try
        {
            PortableStorage.Write(work, data);
            var buffer = new byte[128 * 1024];
            var timer = Stopwatch.StartNew();
            long done = 0;
            progress(new("正在解压", 0, total));
            foreach (var (entry, path) in entries)
            {
                if (entry.Name.Length == 0)
                {
                    Directory.CreateDirectory(path);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                PortablePaths.CheckPath(path);
                using var source = entry.Open();
                using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                uint crc = uint.MaxValue;
                int count;
                while ((count = source.Read(buffer)) > 0)
                {
                    if (count > entry.Length - target.Position) throw new InvalidDataException("展开数据超出声明长度。");
                    target.Write(buffer, 0, count);
                    for (var i = 0; i < count; i++) crc = CrcTable[(byte)(crc ^ buffer[i])] ^ (crc >> 8);
                    done += count;
                    if (timer.ElapsedMilliseconds >= 100)
                    {
                        progress(new("正在解压", done, total));
                        timer.Restart();
                    }
                }
                if (target.Position != entry.Length || ~crc != entry.Crc32)
                    throw new InvalidDataException($"压缩包文件校验失败：{entry.FullName}");
                data.Files.Add(Path.GetRelativePath(work, path), entry.Length);
            }
            progress(new("正在完成解压", done, total));
            PortableStorage.Write(work, data with { CompletedUtc = DateTime.UtcNow });
            PortableLease.WithRoot(root, () =>
            {
                checkSettings();
                PortablePaths.CheckPath(work);
                Directory.Move(work, data.Target);
            });
        }
        catch (Exception error)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(work).Any()) Directory.Delete(work);
                else PortableStorage.RemoveWork(root, work, data.Id);
            }
            catch (Exception recovery)
            {
                throw new IOException($"{error.Message}\n暂存目录待清理：{work}，{recovery.Message}", error);
            }
            throw;
        }
        progress(new("解压完成", total, total));
    }

    private static List<(ZipArchiveEntry Entry, string Path)> Validate(ZipArchive archive, string work)
    {
        var result = new List<(ZipArchiveEntry, string)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('/', '\\').TrimEnd('\\');
            var parts = name.Split('\\');
            if (parts.Any(p => p.Length == 0 || PortablePaths.InvalidComponent(p) || Device.IsMatch(p)) ||
                parts[0].StartsWith(PortableStorage.Marker, StringComparison.OrdinalIgnoreCase) ||
                (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000 ||
                (entry.Name.Length == 0 && entry.Length != 0))
                throw new InvalidDataException($"压缩包内路径无效：{entry.FullName}");
            var path = Path.GetFullPath(name, work);
            if (!PortablePaths.Contains(work, path) || !names.Add(path.Normalize()))
                throw new InvalidDataException($"压缩包内路径越界或重名：{name}");
            result.Add((entry, path));
        }
        return result;
    }

    // ZIP's IEEE CRC-32. ZipArchiveEntry.Open on .NET 8 doesn't verify it on read.
    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        var crc = (uint)value;
        for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        return crc;
    }).ToArray();
}
