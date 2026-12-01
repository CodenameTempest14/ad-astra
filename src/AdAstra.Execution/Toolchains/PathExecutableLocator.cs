namespace AdAstra.Execution.Toolchains;

/// <summary>Searches the folders in the PATH variable, trying the extensions in PATHEXT (.exe, .cmd ...), like the Windows command line does.</summary>
public sealed class PathExecutableLocator : IExecutableLocator
{
    public string? Find(string name)
    {
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var extensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT;.COM").Split(';', StringSplitOptions.RemoveEmptyEntries);
        var hasExtension = Path.HasExtension(name);

        foreach (var folder in folders)
        {
            try
            {
                if (hasExtension && File.Exists(Path.Combine(folder, name))) return Path.Combine(folder, name);
                foreach (var ext in extensions)
                {
                    var candidate = Path.Combine(folder, name + ext);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch (ArgumentException) { /* a malformed PATH entry: skip it */ }
        }
        return null;
    }
}
