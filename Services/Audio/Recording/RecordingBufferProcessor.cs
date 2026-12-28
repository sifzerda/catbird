using System.IO;

namespace Catbird.Services.Audio.Recording;

public sealed class RecordingBufferProcessor
{
    private readonly RecordingBufferQueue queue = new();

    private readonly TaskCompletionSource<bool> stopRequested =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource<Exception?> deviceStopped =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private Exception? captureError;

    private int acceptingBuffers = 1;

    public RecordingBufferQueue Queue => queue;

    // Receive audio from the recording device

    public void Enqueue(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || Volatile.Read(ref acceptingBuffers) == 0)
            return;

        try
        {
            if (!queue.TryEnqueue(data))
            {
                Fail(new IOException(
                    "Recording buffer overflow. Audio could not be written fast enough."));
            }
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    // Report a capture failure

    public void Fail(Exception exception)
    {
        Interlocked.CompareExchange(
            ref captureError, exception, null);

        Interlocked.Exchange(ref acceptingBuffers, 0);

        stopRequested.TrySetResult(true);
    }

    // Called when the underlying recording device stops

    public void NotifyStopped(Exception? exception)
    {
        Interlocked.Exchange(ref acceptingBuffers, 0);

        queue.Complete();

        deviceStopped.TrySetResult(exception);
    }

    // Manage recording, cancellation and finalisation

    public async Task RunAsync(
        Action startRecording,
        Action stopRecording,
        Action<RecordingBuffer> processBuffer,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        Task writingTask = Task.Run(
            () => ProcessBuffersAsync(processBuffer));

        bool started = false;

        try
        {
            startRecording();

            started = true;

            using var registration = cancellationToken.Register(
                () => stopRequested.TrySetResult(true));

            await Task.WhenAny(
                stopRequested.Task,
                deviceStopped.Task,
                writingTask);

            if (!deviceStopped.Task.IsCompleted)
                stopRecording();

            Exception? deviceError = await deviceStopped.Task.WaitAsync(TimeSpan.FromSeconds(10));

            await writingTask;

            // Buffer and processing failures require separate handling

            if (captureError != null)
                throw captureError;

            // The device stopped after pending audio was written

            if (deviceError != null)
            {
                throw new RecordingDeviceException($"The recording device encountered an error. {deviceError.Message}", deviceError);
            }

            // An unexpected stop without an explicit device error

            if (!cancellationToken.IsCancellationRequested)
            {
                throw new RecordingDeviceException("The recording device stopped unexpectedly.");
            }
        }
        finally
        {
            Interlocked.Exchange(ref acceptingBuffers, 0);

            if (started && !deviceStopped.Task.IsCompleted)
            {
                try
                {
                    stopRecording();
                }
                catch
                {
                    // Preserve the original recording failure.
                }
            }

            queue.Complete();

            try
            {
                await writingTask;
            }
            finally
            {
                queue.ReleaseRemaining();
            }
        }
    }

    // Consume queued audio on a background task

    private async Task ProcessBuffersAsync(
        Action<RecordingBuffer> processBuffer)
    {
        await foreach (var buffer in queue.ReadAllAsync())
        {
            try
            {
                processBuffer(buffer);
            }
            finally
            {
                buffer.Release();
            }
        }
    }
}