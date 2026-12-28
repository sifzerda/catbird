namespace Catbird.Services.Audio.Recording;

public sealed class RecordingPauseController
{
    private int paused;

    public bool IsPaused => Volatile.Read(ref paused) != 0;

    // Pause incoming audio

    public void Pause()
    {
        Interlocked.Exchange(ref paused, 1);
    }

    // Resume incoming audio

    public void Resume()
    {
        Interlocked.Exchange(ref paused, 0);
    }

    // Restore initial state

    public void Reset()
    {
        Interlocked.Exchange(ref paused, 0);
    }
}