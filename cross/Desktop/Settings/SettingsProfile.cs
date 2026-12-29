using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RalseiPet;

// Keep the raw profile separate from the expanded chapter and pose catalog.
// Serializing the latter would freeze the bundled scenes in every user's file.
internal sealed class SettingsProfile
{
    static readonly JsonSerializerOptions Format = new(JsonSerializerOptions.Default)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    readonly string root, userPath;
    string original, appliedText;
    public PetConfig Catalog { get; }
    public JsonObject Fields { get; }
    public bool Recovered { get; private set; }

    public static PetConfig Load(string root, string userConfigPath) =>
        new SettingsProfile(root, userConfigPath).Catalog;

    public SettingsProfile(string root, string userConfigPath)
    {
        this.root = root;
        userPath = userConfigPath;
        string shipped = Path.GetFullPath(Path.Combine(root, "pet.config.json"));
        if (userPath != null)
        {
            userPath = Path.GetFullPath(userPath);
            if (string.Equals(shipped, userPath, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("用户设置与程序配置必须分开保存。");
            original = ReadUserFile();
        }

        bool bundled = original == null;
        string text = original ?? File.ReadAllText(shipped);
        try
        {
            Catalog = PetConfig.LoadText(root, text, true);
        }
        catch (Exception ex) when (!bundled && ex is JsonException or InvalidDataException or ArgumentException or OverflowException)
        {
            // Keep the broken original untouched until the user chooses to save.
            Recovered = bundled = true;
            text = File.ReadAllText(shipped);
            Catalog = PetConfig.LoadText(root, text, true);
        }

        Fields = JsonNode.Parse(text, new JsonNodeOptions { PropertyNameCaseInsensitive = true }).AsObject();
        if (Fields.Remove("windowPinEnabled", out var oldPin) && !Fields.ContainsKey("defaultWindowPinEnabled"))
            Fields["defaultWindowPinEnabled"] = oldPin;
        if (bundled && (userPath == null || !OperatingSystem.IsWindows()))
        {
            Fields["obsEnabled"] = false;
            Catalog.obsEnabled = false;
        }
        // LoadText may have migrated an invalid, formerly unused solo shortcut.
        if (Fields["fleetHotkey"]?.GetValue<string>() != Catalog.fleetHotkey)
            Fields["fleetHotkey"] = Catalog.fleetHotkey;
        if (userPath != null) appliedText = Fields.ToJsonString(Format) + Environment.NewLine;
    }

    string ReadUserFile() => File.Exists(userPath) ? File.ReadAllText(userPath) : null;

    // External edits must always target the user's copy, including on first
    // launch. Never write unsaved form fields or replace an existing file.
    internal string EditablePath()
    {
        if (userPath == null) throw new InvalidOperationException("当前会话的设置为只读。");
        if (!File.Exists(userPath))
        {
            if (original != null) throw new IOException("用户配置文件已被移走，请先重新读取配置。");
            WriteUserFile(appliedText);
        }
        return userPath;
    }

    void WriteUserFile(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(userPath));
        string temp = userPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            if (original == null) File.Move(temp, userPath);
            else File.Replace(temp, userPath, userPath + ".bak");
            appliedText = original = text;
            Recovered = false;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal void Apply(JsonObject draft, Action<PetConfig, Action> apply)
    {
        string text = draft.ToJsonString(Format) + Environment.NewLine;
        // Changing only wind, follow or monitor preferences must not reset a
        // running animation, rebuild all sessions, or rewrite the profile.
        if (!Recovered && appliedText == text)
        {
            if (original != ReadUserFile())
                throw new IOException("配置文件已被其他程序修改，请重新读取后再编辑。");
            if (original == null) EditablePath();
            return;
        }
        PetConfig candidate = PetConfig.LoadText(root, text);
        bool persisted = false;
        apply(candidate, () =>
        {
            if (userPath == null) throw new InvalidOperationException("当前会话的设置为只读。");
            if (original != ReadUserFile())
                throw new IOException("配置文件已被其他程序修改，请重新读取后再编辑。");
            if (original != text) WriteUserFile(text);
            persisted = true;
        });
        if (!persisted) throw new InvalidOperationException("程序未接受新设置。");
    }
}
