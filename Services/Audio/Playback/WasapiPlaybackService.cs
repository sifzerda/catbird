using Catbird.Models;
using Catbird.Models.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Catbird.Services.Audio.Playback;

public sealed class WasapiPlaybackService : IDisposable
{
    private readonly MMDeviceEnumerator enumerator = new();

    private MMDevice? endpoint;

    private WasapiPlayer? player;

    private SessionWaveProvider? provider;

    private float volume = 1.0f;

    private bool disposed;

    public AudioPlaybackState State { get; private set; }

    public event EventHandler<StoppedEventArgs>? PlaybackStopped;

    public TimeSpan Duration => provider?.Duration ?? TimeSpan.Zero;

    public TimeSpan RangeStart => provider?.RangeStart ?? TimeSpan.Zero;

    public TimeSpan RangeEnd => provider?.RangeEnd ?? TimeSpan.Zero;

    public TimeSpan RangeDuration => provider?.RangeDuration ?? TimeSpan.Zero;

    public bool HasPlaybackRange => provider != null && (provider.StartFrame > 0 || provider.EndFrame < provider.TotalFrames);

    public TimeSpan SourcePosition => provider?.Position ?? TimeSpan.Zero;

    // Minimum position for the current playback operation

    private TimeSpan playbackStartPosition;

    private TimeSpan pausedPosition;

    // Estimated audio waiting in the playback device

    public TimeSpan PlaybackLatency => player?.CurrentLatency ?? TimeSpan.Zero;

    // Estimated position currently being heard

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

            TimeSpan position = provider.Position - PlaybackLatency;

            if (position < playbackStartPosition)
                return playbackStartPosition;

            if (position > provider.RangeEnd)
                return provider.RangeEnd;

            return position;
        }
    }

    public bool IsLoaded =>
        provider != null && player != null;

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
        AudioDeviceInfo device)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        ArgumentNullException.ThrowIfNull(session);

        ArgumentNullException.ThrowIfNull(device);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException(
                "Stop playback before loading another recording.");

        if (device.Host != AudioHostType.Wasapi ||
            !device.IsOutput)
        {
            throw new InvalidOperationException(
                "Select a Windows WASAPI playback device.");
        }

        ReleasePlaybackResources();

        try
        {
            endpoint = enumerator.GetDevice(device.Id);

            provider = new SessionWaveProvider(session)
            {
                Volume = volume
            };

            player = new WasapiPlayerBuilder()
                .WithDevice(endpoint)
                .Build();

            player.PlaybackStopped += Player_PlaybackStopped;

            player.Init(provider);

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

        if (provider.PositionFrames >= provider.EndFrame &&
            State == AudioPlaybackState.Stopped)
        {
            provider.Rewind();
        }

        var previousState = State;

        if (previousState == AudioPlaybackState.Stopped)
        {
            playbackStartPosition = provider.Position;

            pausedPosition = playbackStartPosition;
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

        if (player == null ||
            State != AudioPlaybackState.Playing)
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

        if (player == null ||
            State is AudioPlaybackState.Stopped
                or AudioPlaybackState.Stopping)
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
            throw new InvalidOperationException(
                "No recording has been loaded.");

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException(
                "Stop playback before changing the playback range.");

        long startFrame = (long)Math.Round(
            start.TotalSeconds * provider.SampleRate);

        long endFrame = (long)Math.Round(
            end.TotalSeconds * provider.SampleRate);

        provider.SetPlaybackRange(startFrame, endFrame);

        playbackStartPosition = provider.RangeStart;

        pausedPosition = playbackStartPosition;
    }

    // Restore playback of the complete recording

    public void ClearPlaybackRange()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException(
                "Stop playback before clearing the playback range.");

        provider?.ClearPlaybackRange();

        playbackStartPosition = TimeSpan.Zero;

        pausedPosition = TimeSpan.Zero;
    }

    // Seek before starting playback

    public void Seek(TimeSpan position)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException(
                "Stop playback before repositioning.");

        provider?.Seek(position);
    }

    // Return to the beginning

    public void Rewind()
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (State != AudioPlaybackState.Stopped)
            throw new InvalidOperationException(
                "Stop playback before rewinding.");

        provider?.Rewind();
    }

    // Handle playback completion

    private void Player_PlaybackStopped(
        object? sender,
        StoppedEventArgs e)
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

        playbackStartPosition = TimeSpan.Zero;
        pausedPosition = TimeSpan.Zero;

        State = AudioPlaybackState.Stopped;
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        ReleasePlaybackResources();

        enumerator.Dispose();
    }
}