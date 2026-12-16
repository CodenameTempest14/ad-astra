namespace AdAstra.Application;

/// <summary>The folders and files Ad Astra uses on this PC. One place, so no code builds paths on its own.</summary>
public sealed record AppPaths(string DataFolder)
{
    public string LogFolder => Path.Combine(DataFolder, "logs");
    public string SettingsFile => Path.Combine(DataFolder, "settings.json");
    public string DatabaseFile => Path.Combine(DataFolder, "adastra.db");
    /// <summary>Backups (P04-06) and the safety copies a restore makes (P04-07).</summary>
    public string BackupFolder => Path.Combine(DataFolder, "backups");
    /// <summary>The classroom host's certificate and private key, DPAPI-protected (P06-07, D-046). Part of every backup of the data folder: losing it means a new connection code on every lab PC.</summary>
    public string HostCertificateFile => Path.Combine(DataFolder, "host-certificate.dat");
    /// <summary>Where each code run gets its own temporary folder (P03-02, <c>RunWorkspace</c>).</summary>
    public string RunsFolder => Path.Combine(DataFolder, "runs");
    /// <summary>A lab PC's encrypted drafts (P06-13, <c>LabDraftStore</c>; SECURITY.md §13). Swept at a lab PC's start-up.</summary>
    public string DraftsFolder => Path.Combine(DataFolder, "drafts");

    /// <summary>Environment variable that moves all app data elsewhere (tests, and breaking the path on purpose in P02-21).</summary>
    public const string DataFolderVariable = "ADASTRA_DATA_FOLDER";

    /// <summary>The normal location: %LOCALAPPDATA%\AdAstra of the current Windows user, unless the variable above is set.</summary>
    public static AppPaths ForCurrentUser()
    {
        var overridden = Environment.GetEnvironmentVariable(DataFolderVariable);
        return new(!string.IsNullOrWhiteSpace(overridden)
            ? overridden
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdAstra"));
    }
}
