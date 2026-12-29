using System;
using System.IO;
using System.Linq;
using System.Text;

namespace RalseiPet;

// Read the actual login registration. Config files never opt a user into startup.
internal sealed class DesktopLogin
{
    readonly LoginStartup windows;
    readonly string file, executable;
    const string Marker = "X-Ralsei-DesktopPet=true";
    string previous;
    internal bool Enabled { get; private set; }
    internal bool Denied { get; private set; }
    internal string OtherPath { get; private set; }
    internal string Error { get; private set; }

    internal static DesktopLogin Open()
    {
        string exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || Path.GetFileNameWithoutExtension(exe) is not ("Ralsei" or "Ralsei.Desktop"))
            return null;
        if (OperatingSystem.IsWindows()) return new DesktopLogin(new LoginStartup());
        if (!OperatingSystem.IsLinux() || exe.Any(char.IsControl)) return null;
        string dir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        return Path.IsPathFullyQualified(dir) ? new DesktopLogin(Path.Combine(dir, "autostart", "ralsei-desktop-pet.desktop"), exe) : null;
    }

    internal DesktopLogin(LoginStartup windows) { this.windows = windows; Refresh(); }
    internal DesktopLogin(string file, string exe) { this.file = file; executable = exe; Refresh(); }

    internal void Refresh()
    {
        Enabled = Denied = false;
        Error = OtherPath = null;
        if (OperatingSystem.IsWindows() && windows != null)
        {
            windows.Refresh();
            Enabled = windows.Enabled;
            OtherPath = windows.OtherPath;
            Denied = windows.DisabledByWindows;
            Error = windows.Error;
            return;
        }
        try
        {
            previous = Read();
            if (previous == null) return;
            string[] lines = previous.Split('\n').Select(s => s.Trim()).ToArray();
            if (!lines.Contains(Marker) || lines.Count(s => s.StartsWith("Exec=", StringComparison.Ordinal)) != 1)
            {
                Error = "同名启动项内容无法识别，已保留原项。";
                return;
            }
            Enabled = !lines.Contains("Hidden=true") && !lines.Contains("X-GNOME-Autostart-enabled=false");
            if (!lines.Contains(Command)) OtherPath = lines.First(s => s.StartsWith("Exec=", StringComparison.Ordinal))[5..];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Error = "无法读取开机自启设置。" + ex.Message; }
    }

    // Escape field codes, quoted arguments, then the desktop entry's string value.
    string Command => "Exec=\"" + executable.Replace("%", "%%").Replace("\\", "\\\\")
        .Replace("\"", "\\\"").Replace("$", "\\$").Replace("\x60", "\\\x60").Replace("\\", "\\\\") + "\"";
    string Read() => File.Exists(file) ? File.ReadAllText(file) : null;

    internal bool Save(bool enable)
    {
        if (Error != null) throw new InvalidOperationException(Error);
        if (OperatingSystem.IsWindows() && windows != null)
        {
            try { return windows.Save(enable); }
            finally { Refresh(); }
        }
        if (previous != Read()) throw new InvalidOperationException("启动项已改变，请重新打开设置后再试。");
        if (!enable)
        {
            if (previous != null) File.Delete(file);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, $"[Desktop Entry]\nType=Application\nName=Ralsei\n{Command}\nTerminal=false\n{Marker}\n", new UTF8Encoding(false));
                if (previous != Read()) throw new IOException("启动项已被修改。");
                File.Move(tmp, file, previous != null);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        Refresh();
        return Error == null && Enabled == enable;
    }
}
