using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace RalseiPet;

internal sealed partial class PetView
{
    ObsServer obs;
    string obsFailure;
    Dictionary<string, Screen> displays;

    Dictionary<string, Screen> Displays()
    {
        if (displays != null) return displays;
        displays = new();
        int i = 0;
        foreach (var screen in Screens.All)
        {
            var number = OperatingSystem.IsWindows() && TryGetPlatformHandle()?.HandleDescriptor == "HWND"
                ? WindowsInput.DisplayNumber(screen.Bounds) : null;
            i++;
            displays[number ?? i.ToString(CultureInfo.InvariantCulture)] = screen;
        }
        return displays;
    }

    internal IEnumerable<(string Id, string Label)> ObsDisplays()
    {
        yield return (null, "使用系统主屏");
        foreach (var (id, screen) in Displays())
        {
            var bounds = screen.Bounds;
            string primary = screen.IsPrimary ? "  ·  主屏" : "";
            yield return (id, $"显示器 {id}  ·  {bounds.Width} × {bounds.Height}{primary}");
        }
        if (!string.IsNullOrEmpty(State.obsDisplayName) && !Displays().ContainsKey(State.obsDisplayName))
            yield return (State.obsDisplayName, $"显示器 {State.obsDisplayName}  ·  未连接");
    }

    internal void SelectObsDisplay(string id)
    {
        State.obsDisplayName = id;
        Save();
    }

    internal void EnableObs()
    {
        if (obs == null && !group.Closing) ToggleObs();
    }

    // A command-line request does not change the persistent setting.
    internal void ToggleObs()
    {
        obsFailure = null;
        if (obs != null)
        {
            obs.Dispose();
            obs = null;
            return;
        }
        try
        {
            obs = new ObsServer((display, known, reset) => Dispatcher.UIThread.Invoke(
                () => obs == null ? null : CaptureObs(display, known, reset)));
        }
        catch (SocketException e)
        {
            obsFailure = "无法启动，请检查本机 17645 端口";
            Console.Error.WriteLine(obsFailure + Environment.NewLine + e.Message);
        }
    }

    MenuItem ObsMenu()
    {
        var group = Group("OBS 浏览器源");
        var choices = new List<Control> {
            Item("本次运行启用", ToggleObs, obs != null),
            new MenuItem { Header = ObsServer.Url, IsEnabled = false }
        };
        if (obsFailure != null) choices.Add(new MenuItem { Header = obsFailure, IsEnabled = false });
        choices.Add(new Separator());
        foreach (var (id, label) in ObsDisplays())
            choices.Add(Item(label, () => SelectObsDisplay(id), (State.obsDisplayName ?? "") == (id ?? "")));
        group.ItemsSource = choices;
        return group;
    }

    internal string CaptureObs(string display, HashSet<int> known, bool reset)
    {
        if (string.IsNullOrEmpty(display)) display = State.obsDisplayName;
        var screen = Screens.Primary;
        if (!string.IsNullOrEmpty(display))
            Displays().TryGetValue(display, out screen);
        var bounds = screen?.Bounds ?? default;
        var images = new Dictionary<string, string>();
        var visible = new List<object>(1);
        foreach (var member in group.Windows)
            member.AddObsFrame(bounds, known, visible, images);
        return Json.Encode(new { reset, width = bounds.Width, height = bounds.Height, sprites = visible, images });
    }

    void AddObsFrame(Avalonia.PixelRect bounds, HashSet<int> known, List<object> visible, Dictionary<string, string> images)
    {
        var frame = image.Frame;
        if (frame != null && IsVisible && WindowState != WindowState.Minimized)
        {
            var pos = Position;
            int x = pos.X - image.Crop.Left * artScale - bounds.X;
            int y = pos.Y - image.Crop.Top * artScale - bounds.Y;
            int w = frame.Width * artScale, h = frame.Height * artScale;
            if (bounds.Width > 0 && bounds.Height > 0 && x + w > 0 && y + h > 0 && x < bounds.Width && y < bounds.Height)
            {
                int id = frame.Id;
                if (known.Add(id)) images.Add(id.ToString(CultureInfo.InvariantCulture), frame.ObsPng());
                visible.Add(new { id, x, y, w, h, alpha = (int)Math.Round(image.Opacity * 255) });
            }
        }
    }
}
