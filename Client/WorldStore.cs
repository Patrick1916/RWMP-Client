using System.IO.Compression;
using System.Text.RegularExpressions;
using Multiplayer.Common;
using Multiplayer.Common.Util;

namespace RwmpClient;

/// <summary>An error whose message is meant for the user.</summary>
public class UserException(string message) : Exception(message);

/// <summary>
/// The worlds this client can run. Each has its own directory with settings, the state of all colonies and backups.
/// </summary>
public class WorldStore(string dataDir)
{
    private const string SettingsFile = "settings.toml";
    private const string SaveFile = "save.zip";
    private const int BackupsToKeep = 5;

    // Only what the players tell each other has changed since
    private const int OldestReadableProtocol = 1058;

    private static readonly Regex NamePattern = new(@"^[\p{L}\p{N}_\- ]{1,40}$");

    // The settings are read and written through static state
    private readonly object settingsLock = new();

    private string WorldsDir => Path.Combine(dataDir, "worlds");

    public static string DefaultDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        "RWMP-Client"
    );

    /// Where the mod puts multiplayer saves
    public static string DefaultSavesDir
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            const string game = "RimWorld by Ludeon Studios";

            if (OperatingSystem.IsWindows())
                return Path.Combine(home, "AppData", "LocalLow", "Ludeon Studios", game, "MpReplays");
            if (OperatingSystem.IsMacOS())
                return Path.Combine(home, "Library", "Application Support", "RimWorld", "MpReplays");
            return Path.Combine(home, ".config", "unity3d", "Ludeon Studios", game, "MpReplays");
        }
    }

    public List<string> List() =>
        !Directory.Exists(WorldsDir)
            ? []
            : Directory.GetDirectories(WorldsDir)
                .Where(d => File.Exists(Path.Combine(d, SettingsFile)))
                .Select(d => Path.GetFileName(d))
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .ToList();

    public string DirOf(string name)
    {
        // Also keeps names from pointing outside the directory
        if (!NamePattern.IsMatch(name) || name != name.Trim())
            throw new UserException("Der Name darf nur Buchstaben, Zahlen, Leerzeichen, - und _ enthalten (höchstens 40 Zeichen).");

        return Path.Combine(WorldsDir, name);
    }

    private string ExistingDirOf(string name)
    {
        var dir = DirOf(name);
        return File.Exists(Path.Combine(dir, SettingsFile))
            ? dir
            : throw new UserException($"Die Welt „{name}“ gibt es nicht.");
    }

    public static void CheckUsername(string username)
    {
        if (username.Length is < MultiplayerServer.MinUsernameLength or > MultiplayerServer.MaxUsernameLength ||
            !MultiplayerServer.UsernamePattern.IsMatch(username))
            throw new UserException("Bitte den Spielernamen genau so angeben, wie er im Multiplayer-Menü steht.");
    }

    public void Create(string name, string savePath, string owner)
    {
        var dir = DirOf(name);
        if (Directory.Exists(dir))
            throw new UserException($"Die Welt „{name}“ gibt es schon.");

        owner = owner.Trim();
        CheckUsername(owner);

        var info = ReadSave(savePath);

        // Prepare everything in a temporary directory, so that a failure doesn't leave half a world behind
        var tmp = dir + ".tmp";
        if (Directory.Exists(tmp))
            Directory.Delete(tmp, true);
        Directory.CreateDirectory(tmp);

        try
        {
            File.Copy(savePath, Path.Combine(tmp, SaveFile));
            WriteSettings(tmp, new ServerSettings
            {
                gameName = name,
                direct = true,
                lan = true,
                multifaction = true,
                separateColonies = true,
                asyncTime = info.asyncTime,
                colonyOwner = owner,
                autosaveUnit = AutosaveUnit.Minutes,
                autosaveInterval = 5
            });
            Directory.Move(tmp, dir);
        }
        catch
        {
            Directory.Delete(tmp, true);
            throw;
        }
    }

    private static ReplayInfo ReadSave(string path)
    {
        if (!File.Exists(path))
            throw new UserException("Der Spielstand wurde nicht gefunden.");

        ReplayInfo info;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            info = ReplayInfo.Read(zip.GetBytes("info"));
            if (zip.GetEntry("world/000_save") == null)
                throw new InvalidDataException("No world");
        }
        catch (Exception e)
        {
            throw new UserException($"Das ist kein lesbarer Multiplayer-Spielstand ({e.Message}).");
        }

        if (info.protocol is < OldestReadableProtocol or > MpVersion.Protocol)
            throw new UserException(
                $"Der Spielstand gehört zu einer anderen Version der Mod (Protokoll {info.protocol}, erwartet {MpVersion.Protocol}).");

        if (!info.multifaction || !info.separateColonies)
            throw new UserException(
                "Der Spielstand wurde nicht mit „Multifaction“ und „Getrennte Kolonien“ gehostet. " +
                "Hoste ihn einmal im Spiel mit beiden Optionen und speichere ihn.");

        return info;
    }

    public ServerSettings LoadSettings(string name)
    {
        ServerSettings settings;
        lock (settingsLock)
            settings = TomlSettings.Load(Path.Combine(ExistingDirOf(name), SettingsFile));

        settings.gameName = name;
        return settings;
    }

    public void SaveSettings(string name, int port, string password, int maxPlayers, bool debugMode, bool waitForEveryone)
    {
        if (port is < 1 or > 65535)
            throw new UserException("Der Port muss zwischen 1 und 65535 liegen.");
        if (maxPlayers is < 1 or > ColonyManager.MaxSlots)
            throw new UserException($"Möglich sind 1 bis {ColonyManager.MaxSlots} Spieler.");
        if (password.Length > 100)
            throw new UserException("Das Passwort ist zu lang.");

        var settings = LoadSettings(name);
        settings.directAddress = $"0.0.0.0:{port}";
        settings.password = password;
        settings.hasPassword = password.Length > 0;
        settings.maxPlayers = maxPlayers;
        settings.debugMode = debugMode;
        settings.waitForEveryone = waitForEveryone;
        // Nobody is the host here
        settings.devModeScope = DevModeScope.Everyone;
        WriteSettings(ExistingDirOf(name), settings);
    }

    public void SaveColonyOwner(string name, string owner)
    {
        var settings = LoadSettings(name);
        if (settings.colonyOwner == owner) return;

        settings.colonyOwner = owner;
        WriteSettings(ExistingDirOf(name), settings);
    }

    private void WriteSettings(string dir, ServerSettings settings)
    {
        lock (settingsLock)
            TomlSettings.Save(settings, Path.Combine(dir, SettingsFile));
    }

    public string SavePathOf(string name) => Path.Combine(ExistingDirOf(name), SaveFile);

    public StandalonePersistence PersistenceOf(string name) => new(ExistingDirOf(name));

    /// Keeps a copy of the current state, in case something goes wrong while playing
    public void Backup(string name)
    {
        var persistence = PersistenceOf(name);
        if (!persistence.HasValidState()) return;

        var backupDir = Path.Combine(ExistingDirOf(name), "Backups");
        Directory.CreateDirectory(backupDir);

        var path = Path.Combine(backupDir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip");
        if (File.Exists(path)) return;
        ZipFile.CreateFromDirectory(persistence.SavedDir, path, CompressionLevel.Fastest, includeBaseDirectory: false);

        foreach (var old in Directory.GetFiles(backupDir, "*.zip").OrderDescending(StringComparer.Ordinal).Skip(BackupsToKeep))
            File.Delete(old);
    }
}
