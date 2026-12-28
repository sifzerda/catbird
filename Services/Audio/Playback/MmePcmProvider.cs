using System.Runtime.InteropServices;
using Catbird.Models.Audio;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

// The playback service owns the source. Convert only the device stream.
public sealed class MmePcmProvider : IWaveProvider
{
    private readonly SessionWaveProvider source;
    private readonly float[] scratch = new float[8192];

    public WaveFormat WaveFormat { get; }

    public MmePcmProvider(SessionWaveProvider source)
    {
        this.source = source;
        WaveFormat = new WaveFormat(source.SampleRate, 16, source.Channels);
    }

    public static bool Supports(AudioDeviceInfo device) =>
        device.IsOutput && (device.Host == AudioHostType.Wasapi ||
            (device.Host == AudioHostType.MME && device.DeviceNumber is >= 0));

    public int Read(Span<byte> buffer)
    {
        int alignment = WaveFormat.BlockAlign;
        var output = MemoryMarshal.Cast<byte, short>(buffer[..(buffer.Length / alignment * alignment)]);
        int written = 0;
        while (written < output.Length)
        {
            int request = Math.Min(scratch.Length, output.Length - written);
            int count = source.Read(MemoryMarshal.AsBytes(scratch.AsSpan(0, request))) / sizeof(float);
            if (count == 0) break;
            for (int i = 0; i < count; i++)
            {
                float value = scratch[i];
                output[written++] = float.IsFinite(value)
                    ? (short)Math.Clamp(MathF.Round(value * 32768f), -32768f, 32767f)
                    : (short)0;
            }
            if (count < request) break;
        }
        return written * sizeof(short);
    }
}
