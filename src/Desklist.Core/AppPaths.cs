namespace Desklist.Core;

/// <summary>Where Recapper keeps its data. Everything stays on this computer.</summary>
public static class AppPaths
{
    /// <summary>%LOCALAPPDATA%\Desklist on Windows, ~/Library/Application Support/Desklist on macOS, ~/.local/share/Desklist on Linux.</summary>
    public static string DataDir =>
        Environment.GetEnvironmentVariable("DESKLIST_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Desklist");

    public static string DatabasePath => Path.Combine(DataDir, "desklist.db");
    public static string SessionsDir => Path.Combine(DataDir, "sessions");
    public static string ModelsDir => Path.Combine(DataDir, "models");

    public static string SessionDir(string sessionKey) => Path.Combine(SessionsDir, sessionKey);
}
