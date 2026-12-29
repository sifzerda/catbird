using Catbird.Models.Audio;
using NAudio.Wave;

namespace Catbird.Services.Audio.Devices;

public static class AsioInputs
{
    public static IReadOnlyList<AudioDeviceInfo> Enumerate() =>
        AsioDevice.GetDriverNames().Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new AudioDeviceInfo
            {
                Id = name, Name = name, Host = AudioHostType.Asio, DeviceType = AudioDeviceType.Input
            }).ToArray();

    public static IReadOnlyList<RecordingFormat> Formats(AudioDeviceInfo input)
    {
        try
        {
            using var driver = AsioDevice.Open(input.Id);
            return Options(driver.Capabilities.NbInputChannels, driver.CurrentSampleRate);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Cannot open {input.Name}. Check the interface and close other apps using its ASIO driver. {ex.Message}", ex);
        }
    }

    public static IReadOnlyList<RecordingFormat> Options(int count, int rate)
    {
        if (count <= 0) throw new InvalidOperationException("This ASIO driver has no recording inputs.");
        if (rate <= 0) throw new InvalidOperationException("Set a sample rate in the ASIO driver panel and refresh.");
        var formats = new List<RecordingFormat>();
        for (int i = 0; i < count; i++)
        {
            formats.Add(new RecordingFormat(rate, 1, 32, true) { AsioFirstInput = i });
            if (i + 1 < count)
                formats.Add(new RecordingFormat(rate, 2, 32, true) { AsioFirstInput = i });
        }
        return formats;
    }

    public static int[] Map(RecordingFormat format, int count, int rate)
    {
        if (format.SampleRate != rate || rate <= 0 || format.Channels is not (1 or 2) ||
            format.AsioFirstInput is not int first || first < 0 || count < format.Channels ||
            first > count - format.Channels || format.BitsPerSample != 32 || !format.IsFloat)
            throw new InvalidOperationException("ASIO input configuration changed. Refresh audio devices and select the inputs again.");
        return format.Channels == 1 ? [first] : [first, first + 1];
    }
}
