using System;
using System.IO;
using Microsoft.Win32;

namespace RalseiPet
{
    // One entry per Windows user, independent of the portable config and save files.
#if NET
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
    internal sealed class LoginStartup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string EntryName = "RalseiDesktopPet";
        readonly string executable;
        readonly Func<string, object> read, readApproval;
        readonly Action<string, string> write;
        string registeredPath;

#if NET
        internal LoginStartup() : this(Environment.ProcessPath,
#else
        internal LoginStartup() : this(typeof(LoginStartup).Assembly.Location,
#endif
            name => ReadEntry(RunKey, name), WriteEntry, name => ReadEntry(ApprovalKey, name)) { }

        internal LoginStartup(string executable, Func<string, object> read, Action<string, string> write,
            Func<string, object> readApproval = null)
        {
            this.executable = Path.GetFullPath(executable);
            this.read = read;
            this.write = write;
            this.readApproval = readApproval;
            Refresh();
        }

        internal bool Enabled { get { return registeredPath != null && !DisabledByWindows; } }
        internal string OtherPath
        {
            get { return SamePath(registeredPath, executable) ? null : registeredPath; }
        }
        internal string Error { get; private set; }
        internal bool DisabledByWindows { get; private set; }

        static bool SamePath(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal void Refresh()
        {
            registeredPath = null;
            Error = null;
            DisabledByWindows = false;
            try
            {
                object value = read(EntryName);
                if (value == null) return;
                // Only accept a single absolute executable path. Never replace a
                // different program or a command with arguments under the same name.
                string path = (value as string ?? "").Trim();
                bool quoted = path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"';
                if (quoted) path = path.Substring(1, path.Length - 2);
                if ((!quoted && path.IndexOfAny(new[] { ' ', '\t' }) >= 0) ||
                    path.IndexOf('"') >= 0 || !Path.IsPathRooted(path) || Path.GetPathRoot(path).Length < 3 ||
                    !SamePath(Path.GetFileName(path), Path.GetFileName(executable)))
                {
                    Error = "同名启动项内容无法识别，已保留原项。";
                    return;
                }
                // StartupApproved is maintained by Windows. Respect Task Manager
                // overrides and never write or delete an approval record.
                object approval = readApproval == null ? null : readApproval(EntryName);
                if (approval != null)
                {
                    byte[] data = approval as byte[];
                    uint state = data != null && data.Length >= 4 ? BitConverter.ToUInt32(data, 0) : 0;
                    DisabledByWindows = state == 3 || state == 7;
                    if (!DisabledByWindows && state != 2 && state != 6)
                        Error = "无法确认 Windows 是否允许开机自启，请检查任务管理器的「启动应用」。";
                    if (Error != null) return;
                }
                registeredPath = Path.GetFullPath(path);
            }
            catch (Exception ex) { Error = "无法读取开机自启设置。" + ex.Message; }
        }

        // A user-requested retry updates only our normal Run entry, once. Windows
        // may still disallow it. Never change the approval or register an alias.
        internal bool Save(bool enabled)
        {
            string previous = registeredPath;
            Refresh();
            if (Error != null) throw new InvalidOperationException(Error);
            if (enabled && Enabled && OtherPath == null) return true;
            if (!enabled && registeredPath == null) return true;
            if (!SamePath(previous, registeredPath))
                throw new InvalidOperationException("启动项已发生变化。请核对当前状态后重新保存。");
            string command = enabled ? "\"" + executable + "\"" : null;
            if (command != null && command.Length > 260)
                throw new InvalidOperationException("开机自启命令超过 260 个字符，请把桌宠移到较短的路径后重试。");
            try { write(EntryName, command); }
            catch (Exception ex)
            {
                Refresh();
                throw new InvalidOperationException("无法保存开机自启设置。" + ex.Message, ex);
            }
            Refresh();
            if (Error != null) throw new InvalidOperationException(Error);
            bool registered = registeredPath != null;
            if (registered != enabled || OtherPath != null)
                throw new InvalidOperationException("开机自启设置未生效，请检查 Windows 启动项。");
            return !DisabledByWindows;
        }

        static object ReadEntry(string path, string name)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
                return key == null ? null : key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }

        static void WriteEntry(string name, string command)
        {
            if (command == null)
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(name, false);
                return;
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                key.SetValue(name, command, RegistryValueKind.String);
        }
    }
}
