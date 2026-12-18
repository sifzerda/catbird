using System.Runtime.InteropServices;
using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Devices;

public sealed class AudioFormatService
{
    private static readonly int[] SampleRates =
    [
        44100,
        48000,
        88200,
        96000,
        192000
    ];

    private static readonly int[] ChannelCounts =
    [
        1,
        2
    ];

    private static readonly (int Bits, bool IsFloat)[] BitDepths =
    [
        (16, false),
        (24, false),
        (32, true)
    ];

    private static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00AA00389B71");

    private static readonly Guid PcmSubFormat = new("00000001-0000-0010-8000-00AA00389B71");

    private const uint WaveFormatQuery = 0x0001;

    // Retrieve recording formats

    public IReadOnlyList<RecordingFormat> GetSupportedFormats(
        AudioDeviceInfo device)
    {
        return device.Host switch
        {
            AudioHostType.Wasapi => GetWasapiFormats(device),
            AudioHostType.MME => GetMmeFormats(device),

            _ => Array.Empty<RecordingFormat>()
        };
    }

    // Read Windows shared audio mix format

    private static IReadOnlyList<RecordingFormat> GetWasapiFormats(
        AudioDeviceInfo device)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var endpoint = enumerator.GetDevice(device.Id);
        using var client = endpoint.AudioClient;

        var format = client.MixFormat;

        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat;
        bool isPcm = format.Encoding == WaveFormatEncoding.Pcm;

        if (format is WaveFormatExtensible extensible)
        {
            isFloat = extensible.SubFormat == FloatSubFormat;
            isPcm = extensible.SubFormat == PcmSubFormat;
        }

        if (!isFloat && !isPcm)
            throw new NotSupportedException("This device uses an unsupported audio encoding.");

        if (format.Channels is < 1 or > 2)
            throw new NotSupportedException($"This device uses {format.Channels} channels. " + "Multichannel downmixing is not implemented yet.");

        return
        [
            new RecordingFormat(
                format.SampleRate,
                format.Channels,
                format.BitsPerSample,
                isFloat)
        ];
    }

    // Query supported MME capture formats

    private static IReadOnlyList<RecordingFormat> GetMmeFormats(
        AudioDeviceInfo device)
    {
        if (device.DeviceNumber is not int deviceNumber)
            return Array.Empty<RecordingFormat>();

        var formats = new List<RecordingFormat>();

        foreach (int sampleRate in SampleRates)
        {
            foreach (int channels in ChannelCounts)
            {
                foreach (var depth in BitDepths)
                {
                    var format = new RecordingFormat(sampleRate, channels, depth.Bits, depth.IsFloat);

                    if (SupportsMmeFormat(deviceNumber, format))
                        formats.Add(format);
                }
            }
        }

        return formats;
    }

    // Test MME format without starting capture

    private static bool SupportsMmeFormat(int deviceNumber, RecordingFormat format)
    {
        ushort blockAlign = checked(
            (ushort)(format.Channels * format.BitsPerSample / 8));

        var waveFormat = new WaveFormatEx
        {
            FormatTag = format.IsFloat ? (ushort)3 : (ushort)1,

            Channels = (ushort)format.Channels,
            SamplesPerSecond = (uint)format.SampleRate,
            AverageBytesPerSecond = (uint)(format.SampleRate * blockAlign),
            BlockAlign = blockAlign,
            BitsPerSample = (ushort)format.BitsPerSample,
            ExtraSize = 0
        };

        uint result = WaveInOpen(
            IntPtr.Zero,
            (uint)deviceNumber,
            ref waveFormat,
            UIntPtr.Zero,
            UIntPtr.Zero,
            WaveFormatQuery);

        return result == 0;
    }

    // Windows multimedia audio format structure

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort FormatTag;

        public ushort Channels;

        public uint SamplesPerSecond;

        public uint AverageBytesPerSecond;

        public ushort BlockAlign;

        public ushort BitsPerSample;

        public ushort ExtraSize;
    }

    // Windows multimedia API

    [DllImport("winmm.dll", EntryPoint = "waveInOpen")]
    private static extern uint WaveInOpen(
        IntPtr waveInputHandle,
        uint deviceId,
        ref WaveFormatEx format,
        UIntPtr callback,
        UIntPtr instance,
        uint flags);
}