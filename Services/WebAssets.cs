using System.Reflection;
using System.Security.Cryptography;

namespace iSyncDrop.Services;

// wwwroot is embedded in iSyncDrop.dll so a single portable EXE needs no files beside it.
// Assets are written once per content hash to %LOCALAPPDATA%\iSyncDrop\WebUI\<hash>.
public static class WebAssets
{
    static readonly Lazy<(string Root, string Version)> extracted = new(Extract, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string Root => extracted.Value.Root;
    public static string Version => extracted.Value.Version;
    public static string PhonePage => Path.Combine(Root, "phone.html");

    static (string Root, string Version) Extract()
    {
        var assembly = typeof(WebAssets).Assembly;
        var names = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("wwwroot/", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        if (names.Length == 0)
        {
            var local = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (File.Exists(Path.Combine(local, "index.html"))) return (local, "dev");
            throw new InvalidOperationException(Loc.T("be.missingAssets"));
        }
        var files = new List<(string Name, byte[] Data)>(names.Length);
        using var digest = new MemoryStream();
        foreach (var name in names)
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var data = buffer.ToArray();
            var relative = name["wwwroot/".Length..];
            files.Add((relative, data));
            digest.Write(System.Text.Encoding.UTF8.GetBytes(relative));
            digest.Write(data);
        }
        var version = Convert.ToHexString(SHA256.HashData(digest.ToArray()))[..12].ToLowerInvariant();
        var webUiBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iSyncDrop", "WebUI");
        var root = Path.Combine(webUiBase, version);
        foreach (var (name, data) in files)
        {
            var path = Path.Combine(root, name);
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length == data.Length) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temp = path + "." + Environment.ProcessId + ".tmp";
                File.WriteAllBytes(temp, data);
                File.Move(temp, path, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        try
        {
            foreach (var old in Directory.EnumerateDirectories(webUiBase))
            {
                if (string.Equals(Path.GetFileName(old), version, StringComparison.OrdinalIgnoreCase)) continue;
                try { Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return (root, version);
    }
}
