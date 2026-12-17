using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

internal static class PortablePaths
{
    public static string Root(AppConfig config)
    {
        if (config.PortableMaxSizeGb <= 0)
            throw new ArgumentException("绿色版共享占用上限必须为正整数（GB）。");
        var path = config.PortableExtractRoot;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path[1] != ':' ||
            path[2..].Split('\\', '/').Any(InvalidComponent))
            throw new ArgumentException("请选择有效的本地绿色版解压目录，例如 D:\\Program Files\\PhoenixPortable。");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Path.GetPathRoot(root) == root || File.Exists(root))
            throw new ArgumentException("绿色版不能解压到盘符根目录或文件。");
        foreach (var other in new[] { config.LocalBaseDir, config.SourceDir })
        {
            if (string.IsNullOrWhiteSpace(other)) continue;
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(other));
            if (Contains(full, root) || Contains(root, full))
                throw new ArgumentException("绿色版解压目录不能与安装包缓存或源目录重叠。");
        }
        CheckPath(root);
        return root;
    }

    public static bool Contains(string parent, string path) =>
        path.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + '\\', StringComparison.OrdinalIgnoreCase);

    public static bool InvalidComponent(string part) => part.EndsWith('.') || part.EndsWith(' ') ||
        part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0;

    // Check ancestors as well: a junction above the target would defeat textual containment checks.
    public static void CheckPath(string path)
    {
        for (string? current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
        {
            try { RejectLink(File.GetAttributes(current), current); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    public static void RejectLink(FileAttributes attributes, string path)
    {
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"不处理链接或目录联接：{path}");
    }
}
