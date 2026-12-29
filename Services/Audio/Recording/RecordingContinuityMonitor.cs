namespace Catbird.Services.Audio.Recording;

public sealed class RecordingContinuityMonitor
{
    private long expectedPosition = -1;

    private long discontinuities;

    private long estimatedMissingFrames;

    private long timestampErrors;

    private long positionResets;

    public long Discontinuities =>
        Interlocked.Read(ref discontinuities);

    public long EstimatedMissingFrames =>
        Interlocked.Read(ref estimatedMissingFrames);

    public long TimestampErrors =>
        Interlocked.Read(ref timestampErrors);

    public long PositionResets =>
        Interlocked.Read(ref positionResets);

    // Inspect WASAPI packet timing

    public void Inspect(
        long devicePosition,
        int frameCount,
        bool discontinuity,
        bool timestampError)
    {
        if (frameCount <= 0)
            return;

        if (timestampError)
        {
            Interlocked.Increment(ref timestampErrors);

            expectedPosition = -1;

            return;
        }

        if (expectedPosition >= 0)
        {
            long difference = devicePosition - expectedPosition;

            if (difference > 0)
            {
                Interlocked.Add(
                    ref estimatedMissingFrames, difference);
            }
            else if (difference < 0)
            {
                Interlocked.Increment(ref positionResets);
            }

            if (discontinuity || difference != 0)
                Interlocked.Increment(ref discontinuities);
        }

        expectedPosition = devicePosition + frameCount;
    }

    // Ignore intentional gaps caused by pausing

    public void ResetPosition()
    {
        expectedPosition = -1;
    }
}