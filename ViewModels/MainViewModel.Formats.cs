using Catbird.Models.Audio;
using Catbird.Services.Audio.Devices;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private readonly AudioFormatService audioFormatService = new();

    private IReadOnlyList<RecordingFormat> supportedFormats =
        Array.Empty<RecordingFormat>();

    private bool isUpdatingFormats;

    // Available channels

    [ObservableProperty]
    private IReadOnlyList<string> availableChannels =
        Array.Empty<string>();

    // Available sample rates

    [ObservableProperty]
    private IReadOnlyList<string> availableSampleRates =
        Array.Empty<string>();

    // Available bit depths

    [ObservableProperty]
    private IReadOnlyList<string> availableBitDepths =
        Array.Empty<string>();

    // Selected settings

    [ObservableProperty]
    private string? selectedChannelOption;

    [ObservableProperty]
    private string? selectedSampleRateOption;

    [ObservableProperty]
    private string? selectedBitDepthOption;

    // Final recording configuration

    [ObservableProperty]
    private RecordingFormat? selectedRecordingFormat;

    // Format status

    [ObservableProperty]
    private string formatMessage = string.Empty;

    public bool CanSelectChannels =>
        AvailableChannels.Count > 1;

    public bool CanSelectSampleRate =>
        AvailableSampleRates.Count > 1;

    public bool CanSelectBitDepth =>
        AvailableBitDepths.Count > 1;

    // Load available recording formats

    private void LoadRecordingFormats()
    {
        if (isUpdatingFormats)
            return;

        isUpdatingFormats = true;

        try
        {
            FormatMessage = string.Empty;

            if (SelectedRecordingDevice == null)
            {
                ClearRecordingFormats();
                return;
            }

            formatPreferences.TryGetValue(SelectedRecordingDevice.Host, out var previous);

            supportedFormats = audioFormatService.GetSupportedFormats(SelectedRecordingDevice);

            if (supportedFormats.Count == 0)
            {
                ClearRecordingFormats();

                FormatMessage = "No supported recording formats found.";

                return;
            }

            // Prefer previous settings when supported

            var preferred = supportedFormats.FirstOrDefault(
                format => format == previous);

            // Otherwise prefer 48 kHz stereo

            preferred ??= supportedFormats
                .OrderByDescending(format => format.Channels == 2)
                .ThenByDescending(format => format.SampleRate == 48000)
                .ThenByDescending(format => format.BitsPerSample == 24)
                .ThenByDescending(format => format.BitsPerSample == 16)
                .First();

            ApplyRecordingFormat(preferred);
        }
        catch (Exception ex)
        {
            ClearRecordingFormats();

            FormatMessage = $"Unable to detect audio formats: {ex.Message}";
        }
        finally
        {
            isUpdatingFormats = false;
        }
    }

    // Populate compatible dropdown options

    private void ApplyRecordingFormat(RecordingFormat format)
    {
        AvailableChannels = supportedFormats
            .OrderBy(item => item.Channels)
            .Select(item => item.ChannelText)
            .Distinct()
            .ToArray();

        AvailableSampleRates = supportedFormats
            .Where(item => item.Channels == format.Channels)
            .OrderBy(item => item.SampleRate)
            .Select(item => item.SampleRateText)
            .Distinct()
            .ToArray();

        AvailableBitDepths = supportedFormats
            .Where(item =>
                item.Channels == format.Channels &&
                item.SampleRate == format.SampleRate)
            .OrderBy(item => item.BitsPerSample)
            .Select(item => item.BitDepthText)
            .Distinct()
            .ToArray();

        SelectedChannelOption = format.ChannelText;
        SelectedSampleRateOption = format.SampleRateText;
        SelectedBitDepthOption = format.BitDepthText;

        SelectedRecordingFormat = format;

        if (SelectedRecordingDevice != null)
        {
            formatPreferences[SelectedRecordingDevice.Host] = format;
        }

        NotifyFormatAvailability();
    }

    // Channel selection changed

    partial void OnSelectedChannelOptionChanged(string? value)
    {
        if (isUpdatingFormats || value == null)
            return;

        var format = supportedFormats
            .Where(item => item.ChannelText == value)
            .OrderByDescending(item =>
                item.SampleRateText == SelectedSampleRateOption)
            .ThenByDescending(item =>
                item.BitDepthText == SelectedBitDepthOption)
            .ThenByDescending(item => item.SampleRate == 48000)
            .FirstOrDefault();

        UpdateRecordingFormat(format);
    }

    // Sample rate selection changed

    partial void OnSelectedSampleRateOptionChanged(string? value)
    {
        if (isUpdatingFormats || value == null)
            return;

        var format = supportedFormats
            .Where(item =>
                item.ChannelText == SelectedChannelOption &&
                item.SampleRateText == value)
            .OrderByDescending(item =>
                item.BitDepthText == SelectedBitDepthOption)
            .FirstOrDefault();

        UpdateRecordingFormat(format);
    }

    // Bit depth selection changed

    partial void OnSelectedBitDepthOptionChanged(string? value)
    {
        if (isUpdatingFormats || value == null)
            return;

        var format = supportedFormats.FirstOrDefault(item =>
            item.ChannelText == SelectedChannelOption &&
            item.SampleRateText == SelectedSampleRateOption &&
            item.BitDepthText == value);

        UpdateRecordingFormat(format);
    }

    // Update selected configuration

    private void UpdateRecordingFormat(RecordingFormat? format)
    {
        if (format == null)
            return;

        isUpdatingFormats = true;

        try
        {
            ApplyRecordingFormat(format);
        }
        finally
        {
            isUpdatingFormats = false;
        }
    }

    // Clear unavailable formats

    private void ClearRecordingFormats()
    {
        supportedFormats = Array.Empty<RecordingFormat>();

        AvailableChannels = Array.Empty<string>();
        AvailableSampleRates = Array.Empty<string>();
        AvailableBitDepths = Array.Empty<string>();

        SelectedChannelOption = null;
        SelectedSampleRateOption = null;
        SelectedBitDepthOption = null;

        SelectedRecordingFormat = null;

        NotifyFormatAvailability();
    }

    // Update control availability

    private void NotifyFormatAvailability()
    {
        OnPropertyChanged(nameof(CanSelectChannels));
        OnPropertyChanged(nameof(CanSelectSampleRate));
        OnPropertyChanged(nameof(CanSelectBitDepth));
    }
}