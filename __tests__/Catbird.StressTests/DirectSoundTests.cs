using System.IO;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Recording;
using Catbird.Services.Audio.Devices;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunDirectSoundTests()
    {
        Run("Audio host catalogue is shared and read-only", () =>
        {
            var hosts = new AudioHostService().GetAvailableHosts();
            Check(ReferenceEquals(hosts, new AudioHostService().GetAvailableHosts()), "Host list rebuilt");
            Check(hosts is IList<AudioHostInfo> { IsReadOnly: true }, "Mutable host list");
            Check(hosts.All(h => h.IsAvailable) && hosts.Select(h => h.Type).SequenceEqual(
                new[] { AudioHostType.Wasapi, AudioHostType.MME, AudioHostType.DirectSound, AudioHostType.Asio }),
                "Unexpected host order or availability");
        });
        Run("DirectSound host and recording factory", () =>
        {
            var device = new AudioDeviceInfo { Id = Guid.NewGuid().ToString(), Name = "Test",
                Host = AudioHostType.DirectSound, DeviceType = AudioDeviceType.Input };
            Check(new AudioHostService().GetAvailableHosts().Any(h => h.Type == device.Host && !h.SupportsLoopback),
                "DirectSound host unavailable.");
            Check(RecordingServiceFactory.IsSupported(device.Host) &&
                RecordingServiceFactory.Create(device, new RecordingFormat(48000, 2, 16, false))
                    is DirectSoundRecordingService, "Incorrect recording engine.");
        });
        Run("DirectSound safe cursor, wrap and partial frames", () =>
        {
            Check(DirectSoundRecordingService.Available(0, 15, 32, 4) == 12, "Partial frame");
            Check(DirectSoundRecordingService.Available(28, 8, 32, 4) == 12, "Wrap");
            Check(DirectSoundRecordingService.Available(2, 2, 32, 2) == 0, "Empty ring");
            try { DirectSoundRecordingService.Available(0, 33, 32, 4); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid cursor accepted");
        });
        Run("DirectSound PCM16 stereo signed endpoints", () =>
        {
            float[] samples = new float[4];
            DirectSoundRecordingService.Decode(new byte[] { 0, 128, 255, 127, 0, 64, 0, 192 }, samples);
            Check(samples[0] == -1f && samples[1] == 32767 / 32768f &&
                samples[2] == .5f && samples[3] == -.5f, "Incorrect conversion");
        });
        Run("DirectSound rejects partial PCM", () =>
        {
            try { DirectSoundRecordingService.Decode(new byte[3], new float[1]); }
            catch (InvalidDataException) { return; }
            throw new Exception("Partial PCM accepted");
        });
    }
}
