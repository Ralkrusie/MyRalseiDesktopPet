using System;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace RalseiPet;

internal static class Program
{
    internal static EventWaitHandle ObsRequest { get; private set; }

    internal static string DataPath(string name)
    {
        // Never write inside a read-only or signed app bundle.
        string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(baseDir)) throw new IOException("找不到当前用户的数据目录。");
        return Path.Combine(baseDir, "RalseiDesktopPet", name);
    }

    internal static void ImportLegacy(string root, string target, int defaultScale)
    {
        string old = Path.Combine(root, "data", "state.json");
        if (File.Exists(target) || File.Exists(target + ".bak") ||
            (!File.Exists(old) && !File.Exists(old + ".bak"))) return;
        var state = PetState.Load(old, defaultScale);
        const string prefix = @"\\.\DISPLAY";
        if (state.obsDisplayName?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
            state.obsDisplayName = state.obsDisplayName.Substring(prefix.Length);
        var companions = Path.Combine(Path.GetDirectoryName(target), "companions.json");
        if (!File.Exists(companions))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            foreach (string suffix in new[] { "", ".bak" })
            {
                string file = Path.Combine(root, "data", "companions.json" + suffix);
                if (File.Exists(file) && !File.Exists(companions + suffix)) File.Copy(file, companions + suffix);
            }
        }
        Json.WriteAtomic(target, state);
    }

    internal static bool UseSoftware(string[] args, bool multiplayer) =>
        Array.IndexOf(args, "--default-renderer") < 0 &&
        (!multiplayer || Array.IndexOf(args, "--software-renderer") >= 0);

    internal static AppBuilder ConfigurePlatform<T>(string[] args, bool multiplayer = false,
        Func<T> create = null) where T : Application, new()
    {
        var app = AppBuilder.Configure<T>(create ?? (() => new T())).UsePlatformDetect();
        // Renderer selection is process-wide. Favor memory with one pet and
        // CPU time with multiple transparent windows. Keep both overrides.
        if (OperatingSystem.IsWindows() && UseSoftware(args, multiplayer))
            app.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] });
        return app;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (Array.IndexOf(args, "--self-test") >= 0)
            {
                string root = AppContext.BaseDirectory;
                var config = PetConfig.Load(root);
                using var bank = new SpriteBank(root, config);
                Console.WriteLine($"Verified {config.animations.Count} clips, {bank.Validate()} frames");
                return 0;
            }
            if (OperatingSystem.IsLinux() && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY")))
                throw new InvalidOperationException("需要 X11 显示服务。使用 Wayland 时请确认 XWayland 已安装并启用。");
            bool smoke = Array.IndexOf(args, "--smoke-test") >= 0;
            string name = "RalseiDesktopPet.Cross." + Environment.UserName;
            // Preserve the Windows --obs shortcut even if the pet is already running.
            using var request = !smoke && OperatingSystem.IsWindows() ?
                new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Obs") : null;
            using var mutex = new Mutex(true, smoke ? null : name, out bool first);
            if (!first)
            {
                if (Array.IndexOf(args, "--obs") >= 0) request?.Set();
                return 0;
            }
            ObsRequest = request;
            var profile = SettingsProfile.Load(AppContext.BaseDirectory, smoke ? null : DataPath("pet.config.json"));
            if (smoke) profile.multiplayerEnabled = false;
            return ConfigurePlatform(args, profile.multiplayerEnabled, () => new DesktopApp { StartupProfile = profile })
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            try
            {
                string log = DataPath("last-error.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(log));
                File.WriteAllText(log, error.ToString());
            }
            catch (Exception logError) { Console.Error.WriteLine(logError.Message); }
            return 1;
        }
    }
}

internal sealed class DesktopApp : Application
{
    internal PetConfig StartupProfile { private get; init; }
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string root = AppContext.BaseDirectory;
            bool probe = Array.IndexOf(desktop.Args ?? [], "--smoke-test") >= 0;
            string path = probe ? null : Program.DataPath("state.json");
            var config = StartupProfile;
            if (!probe && OperatingSystem.IsWindows()) Program.ImportLegacy(root, path, config.defaultScale);
            var pet = new PetView(root, config, path);
            if (probe)
                pet.Opened += (_, _) => DispatcherTimer.RunOnce(() =>
                {
                    pet.CheckPlatform();
                    pet.Close();
                }, TimeSpan.FromSeconds(1));
            else
            {
                if (config.obsEnabled || Array.IndexOf(desktop.Args ?? [], "--obs") >= 0)
                    pet.Opened += (_, _) => pet.EnableObs();
                if (Program.ObsRequest != null)
                {
                    var wait = ThreadPool.RegisterWaitForSingleObject(Program.ObsRequest, (_, _) =>
                        Dispatcher.UIThread.Post(pet.EnableObs), null, Timeout.Infinite, false);
                    desktop.Exit += (_, _) => wait.Unregister(null);
                }
            }
            desktop.MainWindow = pet;
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var tray = new TrayIcon
            {
                Icon = new WindowIcon(Path.Combine(root, "assets", "spr_headralsei_00.png")),
                ToolTipText = "Ralsei 桌宠",
                IsVisible = true
            };
            pet.ConnectTray(menu => tray.Menu = menu);
            tray.Clicked += (_, _) => pet.ShowAccessMenu();
            TrayIcon.SetIcons(this, new TrayIcons { tray });
            desktop.Exit += (_, _) => tray.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
