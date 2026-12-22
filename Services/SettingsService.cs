using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Catbird.Models;

namespace Catbird.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,

        PropertyNameCaseInsensitive = true,

        IgnoreReadOnlyProperties = true,

        Converters =
        {
            new JsonStringEnumConverter()
        }
    };

    public string SettingsDirectory { get; }

    public string SettingsPath { get; }

    public string? LoadWarning { get; private set; }

    private bool canSave = true;

    public SettingsService()
    {
        string appData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        SettingsDirectory = Path.Combine(appData, "Catbird");

        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
    }

    // Load application settings

    public ApplicationSettings Load()
    {
        LoadWarning = null;

        if (!File.Exists(SettingsPath))
            return new ApplicationSettings();

        try
        {
            string json = File.ReadAllText(SettingsPath);

            var settings = JsonSerializer.Deserialize<ApplicationSettings>(
                json, JsonOptions);

            if (settings == null)
                throw new JsonException("Settings file is empty.");

            if (settings.Version != 1)
            {
                canSave = false;

                LoadWarning =
                    "This settings file uses an unsupported version.";

                return new ApplicationSettings();
            }

            settings.AudioPreferences ??= new();

            settings.PlaybackVolume =
                double.IsFinite(settings.PlaybackVolume)
                    ? Math.Clamp(settings.PlaybackVolume, 0, 1)
                    : 1.0;

            return settings;
        }
        catch (JsonException ex)
        {
            BackupInvalidSettings();

            LoadWarning =
                $"Invalid preferences. Default settings loaded. {ex.Message}";

            return new ApplicationSettings();
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            canSave = false;

            LoadWarning = $"Unable to read preferences: {ex.Message}";

            return new ApplicationSettings();
        }
    }

    // Save application settings

    public void Save(ApplicationSettings settings)
    {
        if (!canSave)
            throw new IOException(
                "Settings could not be saved safely during this session.");

        Directory.CreateDirectory(SettingsDirectory);

        string temporaryPath = Path.Combine(
            SettingsDirectory,
            $"settings-{Guid.NewGuid():N}.tmp");

        try
        {
            string json = JsonSerializer.Serialize(settings, JsonOptions);

            File.WriteAllText(temporaryPath, json);

            File.Move(temporaryPath, SettingsPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    // Preserve malformed settings

    private void BackupInvalidSettings()
    {
        try
        {
            string backupPath = Path.Combine(
                SettingsDirectory,
                $"settings-invalid-{Guid.NewGuid():N}.json");

            File.Copy(SettingsPath, backupPath);
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException)
        {
            canSave = false;
        }
    }
}