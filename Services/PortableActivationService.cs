using PhoenixToolkit.Models;

namespace PhoenixToolkit.Services;

internal static class PortableActivationService
{
    internal static void Execute(AppConfig config, PortablePackage package, Action<string> open,
        Action<PortableProgress> progress, Action activate, Action checkSettings, Action<string> warn,
        Action? afterPublish = null)
    {
        var root = PortablePaths.Root(config);
        var target = package.Target(root);
        using var lease = PortableLease.TryAcquire(target, activate);
        if (lease == null) return;
        progress(new("正在检查绿色版"));
        PortableLease.WithRoot(root, () =>
        {
            checkSettings();
            PortableStorage.Recover(root, package.Channel, warn, target);
        });
        PortablePaths.CheckPath(target);
        var published = !Path.Exists(target);
        if (!published)
        {
            try
            {
                var manifest = PortableStorage.Read(root, target);
                if (manifest.Package != package) throw new InvalidDataException("构建不匹配");
                PortableStorage.Measure(manifest);
            }
            catch (Exception ex)
            {
                throw new IOException($"同名目录冲突或产物不完整，请先移走该目录：{target}\n{ex.Message}", ex);
            }
        }
        else PortableExtractionService.Extract(package.Zip(config), root, package, progress, checkSettings);
        try
        {
            checkSettings();
            PortablePaths.CheckPath(target);
            open(target);
        }
        catch (Exception ex) { throw new IOException($"无法打开已解压目录：{target}\n{ex.Message}", ex); }
        finally
        {
            if (published)
            {
                try
                {
                    if (afterPublish != null) afterPublish();
                    else CleanupService.RunConfigured(config, "解压后容量检查", package);
                }
                catch (Exception ex) { warn($"容量检查失败：{ex.Message}"); }
            }
        }
    }
}
