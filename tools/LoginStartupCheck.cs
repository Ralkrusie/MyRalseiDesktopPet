using System;
using System.Collections.Generic;
using RalseiPet;

// Compile with src/LoginStartup.cs. All operations use a private in-memory store.
internal static class LoginStartupCheck
{
    const string Entry = "RalseiDesktopPet";
    const string Current = @"D:\我的桌宠 新版\Ralsei.exe";
    const string Previous = @"C:\旧目录\Ralsei.exe";
    static readonly Dictionary<string, object> entries = new Dictionary<string, object>();
    static int writes, checks;

    static object Read(string name)
    {
        object value;
        return entries.TryGetValue(name, out value) ? value : null;
    }

    static void Write(string name, string command)
    {
        writes++;
        if (command == null) entries.Remove(name);
        else entries[name] = command;
    }

    static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("Failed: " + description);
        checks++;
    }

    static void ExpectFailure(LoginStartup startup, bool enabled, string message)
    {
        try { startup.Save(enabled); }
        catch (InvalidOperationException ex)
        {
            Check(ex.Message.Contains(message), "Unexpected failure: " + ex.Message);
            return;
        }
        throw new Exception("Expected failure: " + message);
    }

    static void Main()
    {
        entries["OtherApp"] = "unrelated";
        var startup = new LoginStartup(Current, Read, Write);
        startup.Refresh();
        startup.Save(false);
        Check(!startup.Enabled && startup.Error == null && writes == 0, "Opening or saving unchanged settings must not register anything");
        startup.Save(true);
        Check(startup.Enabled && startup.OtherPath == null && (string)entries[Entry] == "\"" + Current + "\"",
            "Enable quotes the complete executable path, including spaces and Chinese characters");
        startup.Save(true);
        new LoginStartup(Current.ToLowerInvariant(), Read, Write).Save(true);
        Check(writes == 1, "Repeated saves, including drive and filename case changes, are idempotent");
        startup.Save(false);
        Check(!startup.Enabled && entries.Count == 1 && (string)entries["OtherApp"] == "unrelated", "Disable removes only this entry");

        entries[Entry] = "\"" + Previous + "\"";
        startup = new LoginStartup(Current, Read, Write);
        Check(startup.Enabled && startup.OtherPath == Previous && writes == 2, "A moved installation is reported without repair");
        startup.Save(true);
        Check(startup.Enabled && startup.OtherPath == null && writes == 3 && entries.Count == 2, "Confirmed repair replaces the old entry in place");
        entries[Entry] = "\"" + Previous + "\"";
        ExpectFailure(startup, false, "变化");
        Check(startup.OtherPath == Previous && writes == 3, "Changes made outside the settings dialog require review");
        startup.Save(false);
        Check(!entries.ContainsKey(Entry) && writes == 4, "Disable after review also removes a stale path");

        foreach (object foreign in new object[] { 123, @"C:\Other.exe", "Ralsei.exe", "\"" + Current + "\" --other" })
        {
            entries[Entry] = foreign;
            startup.Refresh();
            Check(startup.Error != null && !startup.Enabled, "Unrecognized data is reported");
            ExpectFailure(startup, false, "同名");
            ExpectFailure(startup, true, "同名");
            Check(entries[Entry] == foreign && writes == 4, "Unrecognized data is preserved");
        }

        entries[Entry] = "\"" + Current + "\"";
        object approval = BitConverter.GetBytes(3);
        startup = new LoginStartup(Current, Read, Write, name => approval);
        Check(!startup.Enabled && startup.DisabledByWindows && startup.Error == null,
            "A disabled entry remains available for a manual retry");
        Check(!startup.Save(true) && !startup.Enabled && startup.DisabledByWindows &&
              (string)entries[Entry] == "\"" + Current + "\"" && writes == 5 && entries.Count == 2,
            "An explicit retry uses the same entry exactly once and reports a persistent denial");
        approval = new byte[] { 99 };
        ExpectFailure(startup, true, "无法确认");
        approval = BitConverter.GetBytes(2);
        startup.Refresh();
        Check(startup.Enabled && startup.Error == null && writes == 5, "Re-enabling in Task Manager is reflected without writes");

        startup = new LoginStartup(Current, name => { throw new UnauthorizedAccessException("read denied"); }, Write);
        Check(startup.Error.Contains("read denied"), "Read failures do not prevent opening settings");
        ExpectFailure(startup, true, "read denied");
        startup = new LoginStartup(Current, Read, (name, command) => { throw new UnauthorizedAccessException("write denied"); });
        ExpectFailure(startup, false, "write denied");
        Check(startup.Enabled && startup.Error == null, "Failed deletion reflects the actual existing state");
        startup = new LoginStartup(Current, Read, (name, command) => { });
        ExpectFailure(startup, false, "未生效");
        Check(startup.Enabled && writes == 5, "A silently ignored write cannot report success");

        entries.Remove(Entry);
        approval = null;
        startup = new LoginStartup(Current, Read, (name, command) => {
            Check(name == Entry, "Only the original entry is used");
            Write(name, command);
            approval = BitConverter.GetBytes(writes == 6 ? 3 : 2);
        }, name => approval);
        Check(!startup.Save(true) && startup.DisabledByWindows && !startup.Enabled && writes == 6,
            "An immediate denial of the first request is reported without another attempt");
        Check(startup.Save(true) && startup.Enabled && !startup.DisabledByWindows && writes == 7,
            "Approval after a manual retry is reported as enabled");
        Check(startup.Save(true) && writes == 7, "Saving again does not re-register an approved request");
        approval = BitConverter.GetBytes(7);
        entries[Entry] = "\"" + Previous + "\"";
        startup = new LoginStartup(Current, Read, Write, name => approval);
        Check(startup.DisabledByWindows && startup.OtherPath == Previous && !startup.Enabled,
            "A blocked startup path still identifies an old installation");
        entries[Entry] = "\"" + Current + "\"";
        ExpectFailure(startup, true, "变化");
        Check(writes == 7, "An external path change is not overwritten during a retry");
        approval = BitConverter.GetBytes(6);
        Check(startup.Save(true) && startup.Enabled && writes == 7,
            "Approval received just before a retry avoids an unnecessary write");
        Console.WriteLine("Login startup checks passed: " + checks + " (in-memory only)");
    }
}
