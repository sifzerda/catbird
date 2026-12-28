using Catbird.Models.Audio;

namespace Catbird.Services.Audio.Recording;

public sealed class RecordingStopState
{
    private readonly object sync = new();

    private RecordingStopReason reason;

    private string message = string.Empty;

    public RecordingStopReason Reason
    {
        get
        {
            lock (sync)
                return reason;
        }
    }

    public string Message
    {
        get
        {
            lock (sync)
                return message;
        }
    }

    public bool IsDeviceInterruption =>
        Reason is RecordingStopReason.DeviceDisconnected
            or RecordingStopReason.DeviceDisabled
            or RecordingStopReason.DeviceUnavailable
            or RecordingStopReason.DeviceError;

    public bool TryRequestStop(
        RecordingStopReason stopReason,
        string stopMessage = "")
    {
        lock (sync)
        {
            if (stopReason == RecordingStopReason.None ||
                reason != RecordingStopReason.None)
                return false;

            reason = stopReason;
            message = stopMessage;

            return true;
        }
    }

    public void Reset()
    {
        lock (sync)
        {
            reason = RecordingStopReason.None;
            message = string.Empty;
        }
    }
}