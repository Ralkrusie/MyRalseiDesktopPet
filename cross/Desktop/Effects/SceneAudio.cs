using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace RalseiPet;

// Each pet keeps its own timeline. All views run on the same UI thread and
// share one sound channel, so an interrupted scene can't stop another pet's cue.
internal sealed class SceneAudio : IDisposable
{
    static SceneAudio owner;
    static long lastCueAt;
    readonly string directory, root;
    readonly bool native;
    SceneSounds windows;
    string temporary;
    readonly Func<string, bool> play;
    Process player;
    string action;
    double startedAt;
    int lastStage = -1;

    internal SceneAudio(string root, Func<string, bool> output = null)
    {
        this.root = root;
        native = output == null && OperatingSystem.IsWindows();
        directory = Path.Combine(root, "assets", "sounds");
        play = output ?? Play;
    }

    public void Update(PetConfig config, Pose pose, bool ghost)
    {
        if (pose.Action != action || pose.StartedAt != startedAt)
        {
            Stop();
            action = pose.Action;
            startedAt = pose.StartedAt;
            lastStage = -1;
        }
        if (action == null) return;
        if (!config.sceneSoundsEnabled || config.sceneVolumePercent == 0 || (ghost && config.muteGhostSounds))
        {
            Stop();
            lastStage = pose.Stage;
            return;
        }
        if (pose.Stage <= lastStage || !config.actions.TryGetValue(action, out var clips)) return;
        // A slow paint can span multiple short stages. Play just the newest
        // cue reached, even if the sampled stage itself is silent.
        string cue = null;
        for (int i = lastStage + 1; i <= pose.Stage && i < clips.Length; ++i)
            cue = config.animations[clips[i]].sound ?? cue;
        lastStage = pose.Stage;
        if (cue != null) PlayCue(cue, config.sceneVolumePercent);
    }

    internal bool PlayCue(string cue, int percent, bool priority = false)
    {
        if (percent <= 0 || percent > 100 || string.IsNullOrEmpty(cue) || Path.GetFileName(cue) != cue) return false;
        string path = Path.Combine(directory, cue + ".wav");
        if (!File.Exists(path)) return false;
        long now = Environment.TickCount64;
        if (!priority && owner != null && owner != this && now - lastCueAt < 40) return false;
        owner?.Stop();
        try
        {
            if (native)
            {
                windows = new SceneSounds(root, percent);
                windows.Load(cue);
                if (!windows.Play(cue)) return false;
            }
            else
            {
                // afplay, pw-play, paplay and aplay have different gain support.
                // Only the active voice needs a temporary, attenuated PCM copy.
                if (percent != 100)
                {
                    byte[] wave = File.ReadAllBytes(path);
                    if (!SceneSounds.ScalePcm16(wave, percent)) return false;
                    path = Path.Combine(Path.GetTempPath(), $"ralsei-{Guid.NewGuid():N}.wav");
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        temporary = path;
                        file.Write(wave);
                    }
                }
                if (!play(path)) return false;
            }
            owner = this;
            lastCueAt = now;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
            DllNotFoundException or EntryPointNotFoundException) { return false; }
        finally { if (owner != this) ClearTemporary(); }
    }

    void ClearTemporary()
    {
        if (temporary == null) return;
        try { File.Delete(temporary); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        temporary = null;
    }

    internal void Stop()
    {
        if (owner != this) return;
        owner = null;
        if (native) { windows.Stop(); windows = null; }
        else play(null);
        ClearTemporary();
    }

    public void Dispose() => Stop();

    bool Play(string path)
    {
        try
        {
            if (path == null)
            {
                using var previous = player;
                player = null;
                if (previous is { HasExited: false }) previous.Kill();
                return true;
            }
            // Fixed system paths and separate argv entries keep asset names out of a shell.
            string command = OperatingSystem.IsMacOS() ? "/usr/bin/afplay" :
                Array.Find<string>(["/usr/bin/pw-play", "/usr/bin/paplay", "/usr/bin/aplay"], File.Exists);
            if (!File.Exists(command)) return false;
            player = Process.Start(new ProcessStartInfo(command)
            {
                UseShellExecute = false,
                ArgumentList = { path }
            });
            return player != null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or
            DllNotFoundException or EntryPointNotFoundException or NotSupportedException or IOException)
        {
            // Optional audio output must not interrupt animation or shutdown.
            return false;
        }
    }
}
