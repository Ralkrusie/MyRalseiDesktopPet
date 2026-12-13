using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace RalseiPet;

// Each pet keeps its own timeline. All views run on the same UI thread and
// share one sound channel, so an interrupted scene can't stop another pet's cue.
internal sealed class SceneAudio : IDisposable
{
    static SceneAudio owner;
    static long lastCueAt;
    readonly string directory;
    readonly Func<string, bool> play;
    Process player;
    string action;
    double startedAt;
    int lastStage = -1;

    internal SceneAudio(string root, Func<string, bool> output = null)
    {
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
        if (!config.sceneSoundsEnabled || (ghost && config.muteGhostSounds))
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
        if (cue == null) return;
        string path = Path.Combine(directory, cue + ".wav");
        if (!File.Exists(path)) return;
        long now = Environment.TickCount64;
        if (owner != null && owner != this && now - lastCueAt < 40) return;
        owner?.Stop();
        if (play(path)) { owner = this; lastCueAt = now; }
    }

    void Stop()
    {
        if (owner != this) return;
        owner = null;
        play(null);
    }

    public void Dispose() => Stop();

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern bool PlaySound(string path, IntPtr module, uint flags);

    bool Play(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                const uint asyncFileNoDefault = 0x20000 | 1 | 2;
                return PlaySound(path, IntPtr.Zero, path == null ? 0 : asyncFileNoDefault);
            }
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
