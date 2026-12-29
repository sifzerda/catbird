using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;

namespace Catbird.StressTests;

internal static partial class Program
{
    private static void RunStartupTests()
    {
        static AudioDeviceInfo Endpoint(string id, AudioDeviceType type, bool primary = false) =>
            new() { Id = id, Name = "Realtek", Host = AudioHostType.Wasapi, DeviceType = type, IsDefault = primary };

        Run("WASAPI playback snapshot preserves IDs and default output", () =>
        {
            var speaker = Endpoint("speaker", AudioDeviceType.Loopback);
            var phones = Endpoint("phones", AudioDeviceType.Loopback, true);
            var outputs = AudioDeviceService.PlaybackFromLoopbacks(new[]
            {
                Endpoint("mic", AudioDeviceType.Input, true), speaker, phones
            });
            Check(outputs.Count == 2 && outputs[0].Id == "speaker" && outputs[1].Id == "phones", "Routing");
            Check(!outputs[0].IsDefault && outputs[1].IsDefault, "Default selection");
            Check(outputs.All(d => d.IsOutput && d.DisplayName == "Realtek"), "Output roles");
            Check(speaker.IsLoopback && phones.IsLoopback, "Changed recording endpoints");
        });
        Run("WASAPI refresh discards disconnected outputs", () =>
        {
            var first = AudioDeviceService.PlaybackFromLoopbacks(new[] { Endpoint("usb", AudioDeviceType.Loopback) });
            var second = AudioDeviceService.PlaybackFromLoopbacks(new[] { Endpoint("mic", AudioDeviceType.Input) });
            Check(first.Count == 1 && second.Count == 0, "Stale output");
        });
    }
}
