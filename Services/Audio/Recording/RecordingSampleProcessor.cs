namespace Catbird.Services.Audio.Recording;

public sealed class RecordingSampleProcessor
{
    private long framesRecorded;

    public long FramesRecorded =>
        Interlocked.Read(ref framesRecorded);

    public AudioLevelMeterService LevelMeter { get; } = new();

    public LiveWaveformBuffer LiveWaveform { get; } = new();

    // Prepare for a new recording

    public void Reset(int sampleRate)
    {
        Interlocked.Exchange(ref framesRecorded, 0);

        LevelMeter.Reset();

        LiveWaveform.Reset(sampleRate);
    }

    // Write audio and update real-time visual feedback

    public void Process(
        ReadOnlySpan<float> samples,
        AudioFileWriter writer)
    {
        if (samples.IsEmpty)
            return;

        int channels = writer.Format.Channels;

        if (channels is not (1 or 2))
            throw new InvalidOperationException(
                "Unsupported recording channel count.");

        if (samples.Length % channels != 0)
            throw new ArgumentException(
                "Incomplete recording frame.", nameof(samples));

        // Preserve original audio samples

        writer.Write(samples);

        // Generate waveform and meter data in one pass

        var peaks = LiveWaveform.Process(samples, channels);

        LevelMeter.Update(peaks.Left, peaks.Right);

        // Publish completed recording progress

        Interlocked.Exchange(
            ref framesRecorded, writer.FramesWritten);
    }
}