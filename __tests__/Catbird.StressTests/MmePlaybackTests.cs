using System.IO;
using System.Runtime.InteropServices;
using Catbird.Models;
using Catbird.Models.Audio;
using Catbird.Services.Audio;
using Catbird.Services.Audio.Playback;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunMmePlaybackTests()
    {
        Run("MME playback output routing", () =>
        {
            static AudioDeviceInfo Device(AudioHostType host, int? index, AudioDeviceType type = AudioDeviceType.Output) =>
                new() { Id = "test", Name = "test", Host = host, DeviceType = type, DeviceNumber = index };
            Check(MmePcmProvider.Supports(Device(AudioHostType.MME, 0)), "First MME output rejected.");
            Check(MmePcmProvider.Supports(Device(AudioHostType.Wasapi, null)), "WASAPI rejected.");
            Check(!MmePcmProvider.Supports(Device(AudioHostType.MME, null)), "Missing index accepted.");
            Check(!MmePcmProvider.Supports(Device(AudioHostType.MME, 0, AudioDeviceType.Input)), "Input accepted.");
        });
        Run("MME stereo order, saturation and frame alignment", () =>
        {
            var meta = new RecordingSessionMetadata { Channels = 2, SampleRate = 48000, FrameCount = 2 };
            string dir = Directory.CreateDirectory(Path.Combine(TestDirectory, meta.Id.ToString("N"))).FullName;
            var s = new RecordingSession(meta, dir);
            using (var writer = new AudioFileWriter(s.AudioPath, new AudioFormat(48000, 2)))
                writer.Write(new float[] { -1.25f, 1.25f, .5f, -.5f });
            using var source = new SessionWaveProvider(s);
            var pcm = new MmePcmProvider(source);
            byte[] data = new byte[9];
            data[8] = 77;
            Check(pcm.Read(data) == 8 && data[8] == 77, "Misaligned write.");
            var samples = MemoryMarshal.Cast<byte, short>(data.AsSpan(0, 8));
            Check(samples[0] == short.MinValue && samples[1] == short.MaxValue, "Clipping wrapped.");
            Check(samples[2] == 16384 && samples[3] == -16384, "Stereo order.");
            Check(pcm.Read(data) == 0, "Missing end of stream.");
        });
        Run("MME selection looping, volume and meters", () =>
        {
            using var source = new SessionWaveProvider(CreatePlaybackTestSession()) { Volume = .5f, LoopEnabled = true };
            source.SetPlaybackRange(0, 2);
            var pcm = new MmePcmProvider(source);
            byte[] data = new byte[20000];
            Check(pcm.Read(data) == data.Length, "Incomplete looping read.");
            Check(BitConverter.ToInt16(data, 0) == 1638 && BitConverter.ToInt16(data, 19998) == 3277, "Volume or loop mismatch.");
            Check(Math.Abs(source.OutputMeter.Read().Left - .1f) < .00001f, "Meter mismatch.");
            source.Volume = 0;
            Check(pcm.Read(data) == data.Length && data.All(b => b == 0), "Mute failed.");
        });
    }
}
