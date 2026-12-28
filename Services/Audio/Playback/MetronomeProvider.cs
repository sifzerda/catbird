using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

public sealed class MetronomeProvider : IWaveProvider
{
    private const int Rate = 48000;
    private const int Period = Rate * 60;
    private static readonly float[] Downbeat = Click(1750);
    private static readonly float[] Regular = Click(1050);
    private int tempo = 100, beats = 4, volume = 20, accent = 1;
    private int phase = Period, nextBeat, sample;
    private float[] sound = Regular;
    private long pulses, frames;
    public long Frames => Interlocked.Read(ref frames);

    public static long CountInFrames(int bpm, int beatsPerBar, int bars)
    {
        if (bpm is < 30 or > 300 || beatsPerBar is < 1 or > 12 || bars is not (0 or 1 or 2 or 4))
            throw new ArgumentException("Invalid count-in settings.");
        return ((long)Period * beatsPerBar * bars + bpm - 1) / bpm;
    }

    public long Pulses => Interlocked.Read(ref pulses);
    public WaveFormat WaveFormat { get; } = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

    public void Configure(int bpm, int beatsPerBar, int percent, bool accentFirst)
    {
        Volatile.Write(ref tempo, Math.Clamp(bpm, 30, 300));
        Volatile.Write(ref beats, Math.Clamp(beatsPerBar, 1, 12));
        Volatile.Write(ref volume, Math.Clamp(percent, 0, 100));
        Volatile.Write(ref accent, accentFirst ? 1 : 0);
    }

    private static float[] Click(int hz)
    {
        var data = new float[Rate / 40];
        for (int i = 0; i < data.Length; i++)
            data[i] = (float)(.65 * Math.Sin(2 * Math.PI * hz * i / Rate) *
                Math.Exp(-7.0 * i / data.Length) * Math.Min(1, i / 32.0));
        return data;
    }

    public int Read(Span<byte> buffer)
    {
        int bytes = buffer.Length / 8 * 8;
        var output = MemoryMarshal.Cast<byte, float>(buffer[..bytes]);
        int bpm = Volatile.Read(ref tempo), count = Volatile.Read(ref beats);
        float gain = Volatile.Read(ref volume) / 100f;
        for (int i = 0; i < output.Length; i += 2)
        {
            if (phase >= Period)
            {
                phase -= Period;
                if (nextBeat >= count) nextBeat = 0;
                sound = nextBeat == 0 && Volatile.Read(ref accent) != 0 ? Downbeat : Regular;
                nextBeat = (nextBeat + 1) % count;
                sample = 0;
                Interlocked.Increment(ref pulses);
            }
            // Keep the click envelope advancing during mute and always emit positive zero.
            float value = sample < sound.Length ? sound[sample++] : 0f;
            output[i] = output[i + 1] = gain == 0f ? 0f : value * gain;
            phase += bpm;
        }
        Interlocked.Add(ref frames, bytes / 8);
        return bytes;
    }
}
