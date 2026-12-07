// SPDX-License-Identifier: MPL-2.0
namespace OpenNotch.Infrastructure;

/// <summary>
/// Resolves all local data paths under %LocalAppData%\OpenNotch\ with optional override for tests.
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string? baseDirectoryOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(baseDirectoryOverride))
        {
            BaseDirectory = Path.GetFullPath(baseDirectoryOverride);
        }
        else
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }

            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = AppContext.BaseDirectory;
            }

            BaseDirectory = Path.Combine(localAppData, "OpenNotch");
        }

        SettingsFilePath = Path.Combine(BaseDirectory, "settings.json");
        DatabaseFilePath = Path.Combine(BaseDirectory, "data.db");
        SecretsFilePath = Path.Combine(BaseDirectory, "secrets.dpapi");
        TempShelfDirectory = Path.Combine(BaseDirectory, "TempShelf");
        PluginsDirectory = Path.Combine(BaseDirectory, "Plugins");
        LogsDirectory = Path.Combine(BaseDirectory, "Logs");
        LogFilePath = Path.Combine(LogsDirectory, "opennotch.log");

        EnsureDirectoriesExist();
    }

    public string BaseDirectory { get; }
    public string SettingsFilePath { get; }
    public string DatabaseFilePath { get; }
    public string SecretsFilePath { get; }
    public string TempShelfDirectory { get; }
    public string PluginsDirectory { get; }
    public string LogsDirectory { get; }
    public string LogFilePath { get; }

    public void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(TempShelfDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
