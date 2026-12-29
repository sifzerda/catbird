using Catbird.Services.Audio;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Catbird.ViewModels;

public partial class MainViewModel
{
    private const double MeterMinimum = -60;
    private const double MeterDecay = 2.5;
    private const double PeakDecay = 1.0;

    private int leftHoldTicks;
    private int rightHoldTicks;

    [ObservableProperty]
    private double leftRecordingLevel = MeterMinimum;

    [ObservableProperty]
    private double rightRecordingLevel = MeterMinimum;

    [ObservableProperty]
    private double leftRecordingPeak = MeterMinimum;

    [ObservableProperty]
    private double rightRecordingPeak = MeterMinimum;

    [ObservableProperty]
    private bool leftRecordingClipping;

    [ObservableProperty]
    private bool rightRecordingClipping;

    // Update recording meters

    private void UpdateRecordingMeters(AudioLevelMeterService meter)
    {
        var levels = meter.Read();

        double left = AudioLevelMeterService.ToDecibels(levels.Left);
        double right = AudioLevelMeterService.ToDecibels(levels.Right);

        LeftRecordingLevel = Math.Max(
            left, LeftRecordingLevel - MeterDecay);

        RightRecordingLevel = Math.Max(
            right, RightRecordingLevel - MeterDecay);

        LeftRecordingClipping = levels.LeftClip;
        RightRecordingClipping = levels.RightClip;

        // Left peak hold

        if (left >= LeftRecordingPeak)
        {
            LeftRecordingPeak = left;
            leftHoldTicks = 25;
        }
        else if (leftHoldTicks > 0)
        {
            leftHoldTicks--;
        }
        else
        {
            LeftRecordingPeak = Math.Max(
                left, LeftRecordingPeak - PeakDecay);
        }

        // Right peak hold

        if (right >= RightRecordingPeak)
        {
            RightRecordingPeak = right;
            rightHoldTicks = 25;
        }
        else if (rightHoldTicks > 0)
        {
            rightHoldTicks--;
        }
        else
        {
            RightRecordingPeak = Math.Max(
                right, RightRecordingPeak - PeakDecay);
        }
    }

    // Reset levels before recording

    private void ResetRecordingMeters()
    {
        LeftRecordingLevel = MeterMinimum;
        RightRecordingLevel = MeterMinimum;

        LeftRecordingPeak = MeterMinimum;
        RightRecordingPeak = MeterMinimum;

        LeftRecordingClipping = false;
        RightRecordingClipping = false;

        leftHoldTicks = 0;
        rightHoldTicks = 0;
    }

    // Clear moving levels while preserving clipping warnings

    private void StopRecordingMeters()
    {
        LeftRecordingLevel = MeterMinimum;
        RightRecordingLevel = MeterMinimum;

        LeftRecordingPeak = MeterMinimum;
        RightRecordingPeak = MeterMinimum;

        leftHoldTicks = 0;
        rightHoldTicks = 0;
    }
}