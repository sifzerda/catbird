using Catbird.Models;
using Catbird.Models.Editing;
using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

public sealed class WasapiPlaybackService : IDisposable
{
    private MMDeviceEnumerator? enumerator;

    private MMDevice? endpoint;

    private IWavePlayer? player;
    private const int MmeLatencyMs = 120;

    private SessionWaveProvider? provider;

    public AudioLevelMeterService? OutputMeter => provider?.OutputMeter;

    private float volume = 1.0f;

    private bool loopEnabled;

    private bool disposed;

    public AudioPlaybackState State { get; private set; }

    public event EventHandler<StoppedEventArgs>? PlaybackStopped;

    public TimeSpan Duration => provider?.Duration ?? TimeSpan.Zero;

    public TimeSpan RangeStart => provider?.RangeStart ?? TimeSpan.Zero;

    public TimeSpan RangeEnd => provider?.RangeEnd ?? TimeSpan.Zero;

    public TimeSpan RangeDuration => provider?.RangeDuration ?? TimeSpan.Zero;

    public bool HasPlaybackRange => provider != null && (provider.StartFrame > 0 || provider.EndFrame < provider.TotalFrames);

    public TimeSpan SourcePosition => provider?.Position ?? TimeSpan.Zero;

    private TimeSpan pausedPosition;

    // Estimated audio waiting in the playback device

    public TimeSpan PlaybackLatency => player switch
    {
        WasapiPlayer wasapi => wasapi.CurrentLatency,
        WaveOut => TimeSpan.FromMilliseconds(MmeLatencyMs),
        _ => TimeSpan.Zero
    };


    // Estimate the audible position, including loop boundaries

    public TimeSpan PlaybackPosition
    {
        get
        {
            if (provider == null || player == null)
                return TimeSpan.Zero;

            if (State == AudioPlaybackState.Paused)
                return pausedPosition;

            if (State != AudioPlaybackState.Playing)
                return provider.Position;

            long start = provider.StartFrame;
            long end = provider.EndFrame;

            long rangeLength = end - start;

            if (rangeLength <= 0)
                return provider.RangeStart;

            long latencyFrames = (long)Math.Round(
                PlaybackLatency.TotalSeconds * provider.SampleRate);

            long audibleFrames = Math.Max(
                0, provider.SuppliedFrames - latencyFrames);

            long position =
                provider.PlaybackOriginFrame + audibleFrames;

            if (position >= end)
            {
                if (LoopEnabled ||
                    (provider.CompletedLoops > 0 &&
                     position < end + provider.CompletedLoops * rangeLength))
                {
                    position = start +
                        ((position - start) % rangeLength);
                }
                else
                {
                    position = end;
                }
            }

            position = Math.Clamp(position, start, end);

            return TimeSpan.FromSeconds(
                (double)position / provider.SampleRate);
        }
    }

    public bool IsLoaded => provider != null && player != null;

    // Enable or disable looping during playback

    public bool LoopEnabled
    {
        get => loopEnabled;

        set
        {
            loopEnabled = value;

            if (provider != null)
                provider.LoopEnabled = value;
        }
    }

    public long CompletedLoops => provider?.CompletedLoops ?? 0;

    // Playback volume

    public float Volume
    {
        get => volume;

        set
        {
            volume = float.IsFinite(value)
                ? Math.Clamp(value, 0f, 1f)
                : 0f;

            if (provider != null)
                provider.Volume = volume;
        }
    }

    // Load recording and selected playback device

    public void Load(
    RecordingSession session,
    AudioDeviceInfo device,
    AudioTimeline? timeline = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(device);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before loading another recording.");

        if (!MmePcmProvider.Supports(device))
        {
            throw new InvalidOperationException("Select a WASAPI or MME playback device.");
        }

        ReleasePlaybackResources();

        try
        {
            provider = new SessionWaveProvider(session, timeline)
            {
                Volume = volume,
                LoopEnabled = loopEnabled
            };

            IWaveProvider output = provider;
            if (device.Host == AudioHostType.MME)
            {
                int index = device.DeviceNumber.GetValueOrDefault(-1);
                if (index < 0 || index >= WaveOut.DeviceCount ||
                    !string.Equals(WaveOut.GetCapabilities(index).ProductName, device.Name, StringComparison.Ordinal))
                    throw new InvalidOperationException("The MME output changed. Refresh audio devices and select the output again.");

                player = new WaveOut { DeviceNumber = index, BufferMilliseconds = MmeLatencyMs / 3, NumberOfBuffers = 3 };
                output = new MmePcmProvider(provider);
            }
            else
            {
                enumerator = new MMDeviceEnumerator();
                endpoint = enumerator.GetDevice(device.Id);
                player = new WasapiPlayerBuilder().WithDevice(endpoint).Build();
            }

            player.PlaybackStopped += Player_PlaybackStopped;
            try { player.Init(output); }
            catch (Exception ex) when (device.Host == AudioHostType.MME)
            {
                throw new InvalidOperationException(
                    $"Cannot open {device.Name} via MME at {provider.SampleRate:N0} Hz. Try WASAPI. {ex.Message}", ex);
            }

            State = AudioPlaybackState.Stopped;
        }
        catch
        {
            ReleasePlaybackResources();

            throw;
        }
    }

    // Start or resume playback
    public void Play()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (player == null || provider == null)
            throw new InvalidOperationException("No recording has been loaded.");

        if (State is AudioPlaybackState.Playing
            or AudioPlaybackState.Stopping)
        {
            return;
        }

        if (provider.PositionFrames >= provider.EndFrame && State == AudioPlaybackState.Stopped)
        {
            provider.Rewind();
        }

        var previousState = State;

        if (previousState == AudioPlaybackState.Stopped)
        {
            pausedPosition = provider.Position;
        }

        State = AudioPlaybackState.Playing;

        try
        {
            player.Play();
        }
        catch
        {
            State = previousState;

            throw;
        }
    }

    // Pause playback and preserve the displayed position

    public void Pause()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (player == null || State != AudioPlaybackState.Playing)
        {
            return;
        }

        pausedPosition = PlaybackPosition;

        player.Pause();

        State = AudioPlaybackState.Paused;
    }

    // Stop playback

    public void Stop()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (player == null || State is AudioPlaybackState.Stopped or AudioPlaybackState.Stopping)
        {
            return;
        }

        var previousState = State;

        State = AudioPlaybackState.Stopping;

        try
        {
            player.Stop();
        }
        catch
        {
            State = previousState;

            throw;
        }
    }

    // Configure playback boundaries using timestamps

    public void SetPlaybackRange(TimeSpan start, TimeSpan end)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (provider == null)
            throw new InvalidOperationException("No recording has been loaded.");

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before changing the playback range.");

        long startFrame = (long)Math.Round(start.TotalSeconds * provider.SampleRate);
        long endFrame = (long)Math.Round(end.TotalSeconds * provider.SampleRate);

        provider.SetPlaybackRange(startFrame, endFrame);
        pausedPosition = provider.RangeStart;
    }

    // Restore playback of the complete recording

    public void ClearPlaybackRange()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before clearing the playback range.");

        provider?.ClearPlaybackRange();
        pausedPosition = TimeSpan.Zero;
    }

    // Seek before starting playback

    public void Seek(TimeSpan position)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before repositioning.");

        provider?.Seek(position);
    }

    // Return to the beginning

    public void Rewind()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before rewinding.");

        provider?.Rewind();
    }

    // Handle playback completion

    private void Player_PlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (disposed || !ReferenceEquals(sender, player))
            return;

        State = AudioPlaybackState.Stopped;
        PlaybackStopped?.Invoke(this, e);
    }

    // Unload an inactive recording

    public void Unload()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException("Stop playback before unloading.");

        ReleasePlaybackResources();
    }

    // Release playback resources

    private void ReleasePlaybackResources()
    {
        if (player != null)
        {
            player.PlaybackStopped -= Player_PlaybackStopped;

            player.Dispose();

            player = null;
        }

        provider?.Dispose();
        provider = null;

        endpoint?.Dispose();
        endpoint = null;
        enumerator?.Dispose();
        enumerator = null;

        pausedPosition = TimeSpan.Zero;

        State = AudioPlaybackState.Stopped;
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        ReleasePlaybackResources();


    }
}