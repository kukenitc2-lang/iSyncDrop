using System.Text.Json;
using System.Security.Cryptography;
using iSyncDrop.Services;

namespace iSyncDrop.Models;

public sealed record AppConfig
{
    // Settings live with the app data so a portable EXE works from any folder (even read-only ones).
    public static string DataRoot { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iSyncDrop");
    static string Default(string name) => Path.Combine(DataRoot, name);
    static readonly string FilePath = Default("config.json");
    static readonly string LegacyPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public int Port { get; init; } = 5050;
    public string SecretKey { get; init; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    public string Outbox { get; init; } = Default("Outbox");
    public string Done { get; init; } = Default("Done");
    public string Inbox { get; init; } = Default("Inbox");
    public string HotFolder { get; init; } = Default("HotFolder");
    public bool Watch { get; init; }
    public bool Startup { get; init; }
    public bool SendTo { get; init; }
    public string Language { get; init; } = Loc.DefaultLanguage;
    public string ReceiveMode { get; init; } = "ask";
    public string ReceivePin { get; init; } = "";

    public static bool ValidReceiveMode(string? mode) => mode is "ask" or "trusted" or "auto" or "off";

    public static AppConfig Load()
    {
        var path = File.Exists(FilePath) ? FilePath : File.Exists(LegacyPath) ? LegacyPath : null;
        if (path == null) return new();
        var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Json) ?? throw new InvalidDataException(Loc.T("be.configEmpty"));
        // Older configs have no language/receive fields; unknown values fall back safely.
        return config with
        {
            Language = Loc.Supported(config.Language) ? config.Language : Loc.DefaultLanguage,
            ReceiveMode = ValidReceiveMode(config.ReceiveMode) ? config.ReceiveMode : "ask",
            ReceivePin = config.ReceivePin ?? ""
        };
    }
    public void Validate()
    {
        if (Port is < 1 or > 65535 || string.IsNullOrEmpty(SecretKey) || SecretKey.Any(c => c < 33 || c > 126))
            throw new ArgumentException(Loc.T("be.configKeyPort"));
        var paths = new[] { Outbox, Done, Inbox, HotFolder };
        if (paths.Any(p => !Path.IsPathFullyQualified(p) || p.StartsWith(@"\\"))
            || paths.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4)
            throw new ArgumentException(Loc.T("be.configFolders"));
        if (!Loc.Supported(Language)) throw new ArgumentException(Loc.T("be.configLanguage"));
        if (!ValidReceiveMode(ReceiveMode)) throw new ArgumentException(Loc.T("be.invalidReceiveMode"));
        if (ReceivePin.Length > 12 || ReceivePin.Any(c => c < 33 || c > 126))
            throw new ArgumentException(Loc.T("be.invalidReceivePin"));
        foreach (var p in paths) Directory.CreateDirectory(p);
    }
    public void Save()
    {
        Directory.CreateDirectory(DataRoot);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, Json));
        File.Move(FilePath + ".tmp", FilePath, true);
    }
}
