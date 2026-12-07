// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Runtime.InteropServices;
using OpenNotch.Core;

namespace OpenNotch.Windows;

/// <summary>
/// 100% offline, zero-dependency calm harmonic chime synthesizer.
/// Generates soft, tranquil sine-harmonic WAV chimes in memory and plays them asynchronously
/// via Win32 PlaySoundW (SND_MEMORY | SND_ASYNC | SND_NODEFAULT).
/// </summary>
internal static partial class GentleSoundSynthesizer
{
    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;
    private const int SampleRate = 22050;

    private static readonly Lock Gate = new();
    private static readonly Dictionary<GentleChimeKind, GCHandle> PinnedBuffers = new();

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = false)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySoundMemory(nint pszSound, nint hmod, uint fdwSound);

    public static void Play(GentleChimeKind kind)
    {
        try
        {
            nint ptr = GetOrBuildPinnedBuffer(kind);
            if (ptr != nint.Zero)
            {
                PlaySoundMemory(ptr, nint.Zero, SndMemory | SndAsync | SndNoDefault);
            }
        }
        catch
        {
            // Never disrupt UX if audio endpoint is unavailable
        }
    }

    private static nint GetOrBuildPinnedBuffer(GentleChimeKind kind)
    {
        lock (Gate)
        {
            if (PinnedBuffers.TryGetValue(kind, out GCHandle handle) && handle.IsAllocated)
            {
                return handle.AddrOfPinnedObject();
            }

            byte[] wav = kind switch
            {
                // Serene warm ascending fifth (C5 -> G5), calm & unobtrusive
                GentleChimeKind.PomodoroComplete => SynthesizeChime(
                    [(523.25, 0.00, 0.72, 0.14), (783.99, 0.22, 0.90, 0.12)],
                    totalSeconds: 1.18),

                // Calm ascending triad (E5 -> G5 -> B5)
                GentleChimeKind.TimerComplete => SynthesizeChime(
                    [(659.25, 0.00, 0.55, 0.13), (783.99, 0.20, 0.60, 0.12), (987.77, 0.40, 0.80, 0.11)],
                    totalSeconds: 1.24),

                // Delicate crystalline droplet pair (A5 -> E6) for hydration / Lumen / notch alerts
                _ => SynthesizeChime(
                    [(880.00, 0.00, 0.42, 0.10), (1318.51, 0.14, 0.54, 0.08)],
                    totalSeconds: 0.72)
            };

            GCHandle pinned = GCHandle.Alloc(wav, GCHandleType.Pinned);
            PinnedBuffers[kind] = pinned;
            return pinned.AddrOfPinnedObject();
        }
    }

    private static byte[] SynthesizeChime(
        ReadOnlySpan<(double FreqHz, double StartSec, double DurationSec, double Amplitude)> notes,
        double totalSeconds)
    {
        int sampleCount = (int)(SampleRate * totalSeconds);
        short[] pcm = new short[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            double t = i / (double)SampleRate;
            double mix = 0.0;

            for (int n = 0; n < notes.Length; n++)
            {
                var (freq, start, dur, amp) = notes[n];
                double localT = t - start;
                if (localT < 0.0 || localT > dur)
                {
                    continue;
                }

                // Soft 18ms attack + smooth exponential decay for a tranquil Zen singing-bowl feel
                double attack = localT < 0.018 ? Math.Sin((localT / 0.018) * (Math.PI * 0.5)) : 1.0;
                double decay = Math.Exp(-4.6 * (localT / dur));
                double env = attack * decay;

                // Pure fundamental + soft 2nd harmonic warmth
                double wave = Math.Sin(2.0 * Math.PI * freq * localT) * 0.84
                            + Math.Sin(2.0 * Math.PI * (freq * 2.0) * localT) * 0.16 * Math.Exp(-6.0 * (localT / dur));
                mix += wave * env * amp;
            }

            mix = Math.Clamp(mix, -0.85, 0.85);
            pcm[i] = (short)(mix * short.MaxValue);
        }

        int dataBytes = sampleCount * sizeof(short);
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);

        for (int i = 0; i < sampleCount; i++)
        {
            bw.Write(pcm[i]);
        }

        return ms.ToArray();
    }
}
