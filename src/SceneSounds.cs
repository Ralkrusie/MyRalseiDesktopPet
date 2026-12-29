using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace RalseiPet
{
    // The entire roster shares one bank and one asynchronous WinMM voice.
    // Scale the sample data once per configured cue, never the Windows mixer.
    internal sealed class SceneSounds
    {
        readonly string directory;
        readonly int volume;
        readonly Dictionary<string, byte[]> waves = new Dictionary<string, byte[]>();
        GCHandle playing;
        bool playingFile;
        bool previewing;

        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true)]
        static extern bool PlaySound(IntPtr data, IntPtr module, uint flags);
        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern bool PlaySoundFile(string path, IntPtr module, uint flags);

        internal SceneSounds(string root, int percent)
        {
            directory = Path.Combine(root, "assets", "sounds");
            volume = percent;
        }

        internal void Load(string cue)
        {
            if (waves.ContainsKey(cue)) return;
            string path = Path.Combine(directory, cue + ".wav");
            PetConfig.Require(File.Exists(path), "缺少音效：" + cue);
            if (volume == 0 || volume == 100) return;
            waves.Add(cue, ReadWave(cue, volume));
        }

        byte[] ReadWave(string cue, int percent)
        {
            byte[] wave = File.ReadAllBytes(Path.Combine(directory, cue + ".wav"));
            if (!ScalePcm16(wave, percent))
                throw new InvalidDataException("调节音量需要 16 位 PCM WAV 音效：" + cue);
            return wave;
        }

        // Scale a fresh copy, never the saved-volume cache. A later scene can
        // take over the voice without being stopped when the dialog closes.
        internal bool Preview(int percent)
        {
            Stop();
            if (percent <= 0) return false;
            previewing = PlayMemory(ReadWave("snd_bell", percent));
            return previewing;
        }

        internal void StopPreview()
        {
            if (previewing) Stop();
        }

        internal bool Play(string cue)
        {
            Stop();
            if (volume == 100)
            {
                const uint fileAsyncNoDefault = 0x20000 | 1 | 2;
                playingFile = PlaySoundFile(Path.Combine(directory, cue + ".wav"), IntPtr.Zero, fileAsyncNoDefault);
                return playingFile;
            }
            byte[] wave;
            return waves.TryGetValue(cue, out wave) && PlayMemory(wave);
        }

        bool PlayMemory(byte[] wave)
        {
            // SND_MEMORY | SND_ASYNC requires a stable buffer until stopped.
            playing = GCHandle.Alloc(wave, GCHandleType.Pinned);
            const uint memoryAsyncNoDefault = 4 | 1 | 2;
            if (PlaySound(playing.AddrOfPinnedObject(), IntPtr.Zero, memoryAsyncNoDefault)) return true;
            playing.Free();
            return false;
        }

        internal void Stop()
        {
            if (!playing.IsAllocated && !playingFile) return;
            PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
            if (playing.IsAllocated) playing.Free();
            playingFile = false;
            previewing = false;
        }

        // RIFF chunks can include labels, padding and other non-audio data.
        internal static bool ScalePcm16(byte[] wave, int percent)
        {
            if (percent < 0 || percent > 100 || wave.Length < 12 || BitConverter.ToUInt32(wave, 0) != 0x46464952 || // RIFF
                BitConverter.ToUInt32(wave, 8) != 0x45564157) return false; // WAVE
            int length = BitConverter.ToInt32(wave, 4);
            if (length < 4 || length > wave.Length - 8) return false;
            int end = length + 8;
            bool pcm = false;
            for (int pos = 12; pos <= end - 8; )
            {
                uint chunk = BitConverter.ToUInt32(wave, pos);
                int size = BitConverter.ToInt32(wave, pos + 4);
                pos += 8;
                if (size < 0 || size > end - pos) return false;
                if (chunk == 0x20746d66) // fmt
                    pcm = size >= 16 && BitConverter.ToUInt16(wave, pos) == 1 &&
                        BitConverter.ToUInt16(wave, pos + 14) == 16;
                if (chunk == 0x61746164) // data
                {
                    if (!pcm || size == 0 || size % 2 != 0) return false;
                    for (int i = pos; i < pos + size; i += 2)
                    {
                        int scaled = BitConverter.ToInt16(wave, i) * percent / 100;
                        wave[i] = (byte)scaled;
                        wave[i + 1] = (byte)(scaled >> 8);
                    }
                    return true;
                }
                pos += size + (size & 1);
            }
            return false;
        }
    }
}
