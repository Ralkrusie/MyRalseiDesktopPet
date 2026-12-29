using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;

namespace RalseiPet;

internal sealed partial class PetView
{
    SettingsWindow editor;
    string shortcutWarning;
    internal void EditSettings() => EditSettings(null);

    void EditSettings(string page)
    {
        if (slot != 0) { Main.EditSettings(page); return; }
        if (stateFile == null || group.Closing) return;
        if (editor == null)
        {
            string file = Path.Combine(Path.GetDirectoryName(stateFile), "pet.config.json");
            editor = new SettingsWindow(root, file, ApplyConfig, this, page);
            editor.Closed += (_, _) => editor = null;
            editor.Show();
        }
        else if (page != null) editor.OpenPage(page);
        if (editor.WindowState == WindowState.Minimized) editor.WindowState = WindowState.Normal;
        editor.Activate();
    }

    internal void ApplyConfig(PetConfig next, Action persist)
    {
        var bank = new SpriteBank(root, next);
        bool startingObs = next.obsEnabled && !config.obsEnabled && obs == null;
        bool stopObs = !next.obsEnabled && config.obsEnabled;
        try
        {
            // A hand-edited profile must not leave the running renderer half updated.
            bank.Validate();
            if (startingObs)
            {
                ToggleObs();
                if (obs == null) throw new InvalidOperationException(obsFailure);
            }
            if (next.menuHotkey != config.menuHotkey || next.fleetHotkey != config.fleetHotkey ||
                next.menuHotkeyAllModes != config.menuHotkeyAllModes)
            {
                var error = RegisterKeys(next, true);
                if (error != null) throw new InvalidOperationException(error);
            }
            persist();
        }
        catch
        {
            bank.Dispose();
            if (startingObs && obs != null) ToggleObs();
            UpdateKeys();
            throw;
        }

        if (stopObs && obs != null) ToggleObs();
        var old = sprites;
        group.Save();
        foreach (var v in group.Windows)
        {
            v.gallery?.Close();
            v.CancelGesture();
            v.pet.RecordPosition();
            if (next.desktopOnly && group.Edges.CanLayer) v.ResetWindowPose();
            v.windowSound.Stop();
            v.config = next;
            v.ApplyLayer();
            v.sprites = bank;
            v.pet = new PetSession(next, v.State, v.Primary, v.WorkAt, new Random(), v == this ? null : pet.Weather);
            v.pet.OnManualScene = v.RememberScene;
            v.pet.RefreshFavorites(Now);
            if (!v.AdvanceWindow(Now, null)) v.Draw(v.pet.Tick(Now, null));
        }
        group.Restore();
        old.Dispose();
        Refresh();
        Save();
    }

    string RegisterKeys(PetConfig profile, bool preflight)
    {
        if (stateFile == null || injected) return null;
        string menu = preflight || profile.menuHotkeyAllModes || group.Windows.Exists(v => v.Ghost)
            ? profile.menuHotkey : null;
        string follow = preflight || !profile.multiplayerEnabled || group.Fleet.Count > 0 ? profile.fleetHotkey : null;
        return pointer.SetHotkeys(menu, follow, ShowAccessMenu, group.Toggle);
    }

    void UpdateKeys()
    {
        shortcutWarning = RegisterKeys(config, false);
        if (shortcutWarning == null && pointer.ActiveMenu is string actual && actual != config.menuHotkey)
            shortcutWarning = $"菜单快捷键被占用，当前使用 {actual}。";
    }

    internal void ShowAccessMenu() =>
        (group.Windows.FirstOrDefault(v => v.Ghost) ?? group.Fleet.FirstOrDefault() ?? Main).OpenMenu();

    bool openingFromCommand;

    void PrepareMenu()
    {
        Drop();
        SetThrough(PassingGame);
        foreach (var v in group.Windows)
        {
            if (!v.rightMenu) continue;
            v.pointer.SetRightMenu(false);
            v.rightMenu = false;
        }
        BuildMenu();
    }

    internal void OpenMenu()
    {
        if (!IsVisible || group.Closing || clicks.Pressed || pet.Switching || positionOnlyPress) return;
        foreach (var v in group.Windows)
            if (v.ContextMenu.IsOpen) v.ContextMenu.Close();
        PrepareMenu();
        Activate();
        if (pointer.TryGetPosition(out int x, out int y))
        {
            ContextMenu.Placement = PlacementMode.Bottom;
            ContextMenu.PlacementRect = new Avalonia.Rect((x - Position.X) / DesktopScaling,
                (y - Position.Y) / DesktopScaling, 1, 1);
        }
        openingFromCommand = true;
        try { ContextMenu.Open(this); }
        finally { openingFromCommand = false; }
    }

    void ToggleFavorite(string id)
    {
        Main.pet.ToggleFavorite(id, Now);
        foreach (var v in group.Windows) if (v != Main) v.pet.RefreshFavorites(Now);
        Save();
    }

    void SetPersonalGhost(bool enabled)
    {
        State.ghostMode = enabled;
        Main.UpdateKeys();
        Save();
    }

    void SetFleetGhost(bool enabled)
    {
        if (group.Fleet.Count == 0) return;
        Main.State.fleetGhostMode = enabled;
        Main.UpdateKeys();
        Save();
    }

    void SelectActivity(string mode)
    {
        ResetWindowPose();
        if (!config.multiplayerEnabled && !Main.State.syncMouse) group.Stop(false);
        pet.SelectActivity(mode, Now);
        Save();
    }

    void FlyHome()
    {
        ResetWindowPose();
        if (!State.hasHome) return;
        if (Joined && pet.Following) group.Leave(this);
        if (!config.multiplayerEnabled) group.Stop(false);
        pet.FlyHome(Now);
        Save();
    }
}
