using System.Runtime.InteropServices;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunMetronomeTests()
    {
        Run("Metronome 137 BPM with uneven buffers", () =>
        {
            var click = new MetronomeProvider();
            click.Configure(137, 4, 20, true);
            byte[] block = new byte[997 * 8];
            int frames = 48000 * 60;
            while (frames > 0)
            {
                int n = Math.Min(frames, 997);
                Check(click.Read(block.AsSpan(0, n * 8)) == n * 8, "Short read");
                frames -= n;
            }
            Check(click.Pulses == 137, "Tempo drift");
        });
        Run("Metronome three-beat accent and stereo alignment", () =>
        {
            var click = new MetronomeProvider();
            click.Configure(120, 3, 40, true);
            byte[] first = new byte[24000 * 8], next = new byte[first.Length];
            click.Read(first);
            click.Read(next);
            Check(!first.SequenceEqual(next), "Missing accent");
            click.Read(next);
            click.Read(next);
            Check(first.SequenceEqual(next), "Wrong bar length");
            var audio = MemoryMarshal.Cast<byte, float>(first.AsSpan());
            for (int i = 0; i < audio.Length; i += 2)
                if (audio[i] != audio[i + 1] || Math.Abs(audio[i]) > .4f) throw new Exception("Stereo or gain error");
        });
        Run("Metronome mute keeps time and leaves partial frames alone", () =>
        {
            var click = new MetronomeProvider();
            click.Configure(300, 6, 0, false);
            byte[] data = new byte[9601 * 8 + 1];
            data[^1] = 45;
            Check(click.Read(data) == data.Length - 1 && data[^1] == 45, "Partial frame");
            Check(click.Pulses == 2 && data.Take(data.Length - 1).All(b => b == 0), "Mute timing");
        });
        Run("Metronome changes tempo without restarting the beat", () =>
        {
            var click = new MetronomeProvider();
            click.Configure(120, 4, 25, false);
            click.Read(new byte[12000 * 8]);
            click.Configure(60, 4, 25, false);
            click.Read(new byte[24000 * 8]);
            Check(click.Pulses == 1, "Early second beat");
            click.Read(new byte[8]);
            Check(click.Pulses == 2, "Late second beat");
        });
        Run("Count-in bars and fractional tempo boundaries", () =>
        {
            Check(MetronomeProvider.CountInFrames(120, 4, 0) == 0, "No count-in");
            Check(MetronomeProvider.CountInFrames(120, 4, 2) == 192000, "Two bars");
            Check(MetronomeProvider.CountInFrames(60, 6, 4) == 1152000, "Four bars");
            var click = new MetronomeProvider();
            click.Configure(137, 3, 20, true);
            int frames = checked((int)MetronomeProvider.CountInFrames(137, 3, 1));
            click.Read(new byte[frames * 8]);
            Check(click.Frames == frames && click.Pulses == 3, "Count-in beat count");
            click.Read(new byte[8]);
            Check(click.Pulses == 4, "Next downbeat");
        });
        Run("Muted envelope advances without stale clicks", () =>
        {
            var click = new MetronomeProvider();
            click.Configure(120, 4, 0, true);
            click.Read(new byte[1600 * 8]);
            click.Configure(120, 4, 50, true);
            var data = new byte[200 * 8];
            click.Read(data);
            Check(data.All(b => b == 0) && click.Frames == 1800, "Stale audio after unmute");
        });
    }
}
