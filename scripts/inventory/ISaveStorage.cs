using System;
using System.Text.Json;
using Godot;

namespace LetTheDeadManTalk.Inventory;

// Abstraction boundary for profile persistence.
// Allows swapping plain JSON for AES + HMAC-SHA256 signed storage or server-validated sync without gameplay refactors.
public interface ISaveStorage
{
    bool HasProfile();
    PlayerProfile? LoadProfile();
    bool SaveProfile(PlayerProfile profile);
    void DeleteProfile();
}

public sealed class SaveEnvelope
{
    public int FormatVersion { get; set; } = 1;
    public string SavedAtUtc { get; set; } = string.Empty;
    public string IntegrityTag { get; set; } = string.Empty;
    public PlayerProfile Profile { get; set; } = new();
}

public sealed class JsonFileSaveStorage : ISaveStorage
{
    private const int CurrentFormatVersion = 4;
    private const string DefaultPath = "user://player_profile_v1.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _savePath;

    public JsonFileSaveStorage(string savePath = DefaultPath)
    {
        _savePath = savePath;
    }

    public bool HasProfile()
    {
        return FileAccess.FileExists(_savePath);
    }

    public PlayerProfile? LoadProfile()
    {
        if (!FileAccess.FileExists(_savePath))
        {
            return null;
        }

        using FileAccess? file = FileAccess.Open(_savePath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushWarning($"JsonFileSaveStorage: failed to open '{_savePath}'.");
            return null;
        }

        try
        {
            SaveEnvelope? envelope = JsonSerializer.Deserialize<SaveEnvelope>(file.GetAsText(), SerializerOptions);
            if (envelope?.Profile == null || envelope.FormatVersion < CurrentFormatVersion)
            {
                return null;
            }

            envelope.Profile.EnsureInitialized();
            return envelope.Profile;
        }
        catch (Exception ex)
        {
            GD.PushError($"JsonFileSaveStorage: failed to parse '{_savePath}': {ex.Message}");
            return null;
        }
    }

    public bool SaveProfile(PlayerProfile profile)
    {
        profile.EnsureInitialized();
        var envelope = new SaveEnvelope
        {
            FormatVersion = CurrentFormatVersion,
            SavedAtUtc = DateTime.UtcNow.ToString("O"),
            IntegrityTag = "plain-v4",
            Profile = profile
        };

        try
        {
            string json = JsonSerializer.Serialize(envelope, SerializerOptions);
            using FileAccess? file = FileAccess.Open(_savePath, FileAccess.ModeFlags.Write);
            if (file == null)
            {
                GD.PushError($"JsonFileSaveStorage: failed to open '{_savePath}' for write.");
                return false;
            }

            file.StoreString(json);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError($"JsonFileSaveStorage: failed to save '{_savePath}': {ex.Message}");
            return false;
        }
    }

    public void DeleteProfile()
    {
        if (FileAccess.FileExists(_savePath))
        {
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(_savePath));
        }
    }
}
