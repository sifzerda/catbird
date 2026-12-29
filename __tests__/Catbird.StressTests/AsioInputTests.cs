using System.IO;
using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;
using Catbird.Services.Audio.Recording;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunAsioInputTests()
    {
        Run("ASIO factory and mono interface", () =>
        {
            var device = new AudioDeviceInfo { Id = "test", Name = "Test", Host = AudioHostType.Asio,
                DeviceType = AudioDeviceType.Input };
            var format = AsioInputs.Options(1, 44100).Single();
            Check(format.Channels == 1 && format.ChannelText == "In 1", "Mono input");
            Check(RecordingServiceFactory.IsSupported(device.Host) &&
                RecordingServiceFactory.Create(device, format) is AsioRecordingService, "ASIO factory");
        });
        Run("ASIO adjacent pairs and physical input indices", () =>
        {
            var formats = AsioInputs.Options(8, 48000);
            Check(formats.Count == 15, "Missing routes");
            var pair = formats.Single(f => f.ChannelText == "In 7+8");
            Check(AsioInputs.Map(pair, 8, 48000).SequenceEqual(new[] { 6, 7 }), "Incorrect pair");
            Check(AsioInputs.Map(formats.Last(), 8, 48000).Single() == 7, "Last input");
        });
        Run("ASIO rejects changed input count or rate", () =>
        {
            var pair = AsioInputs.Options(2, 48000).Single(f => f.Channels == 2);
            int rejected = 0;
            try { AsioInputs.Map(pair, 1, 48000); } catch (InvalidOperationException) { rejected++; }
            try { AsioInputs.Map(pair, 2, 44100); } catch (InvalidOperationException) { rejected++; }
            Check(rejected == 2, "Stale route accepted");
        });
        Run("ASIO stereo ordering and headroom", () =>
        {
            float[] result = new float[6];
            AsioRecordingService.Interleave([1.25f, 0, -.5f], [-1.5f, 1, .5f], result);
            Check(result.SequenceEqual(new float[] { 1.25f, -1.5f, 0, 1, -.5f, .5f }), "Incorrect stereo samples");
            try { AsioRecordingService.Interleave([1f], [2f, 3f], result); }
            catch (InvalidDataException) { return; }
            throw new Exception("Mismatched buffers accepted.");
        });
    }
}
