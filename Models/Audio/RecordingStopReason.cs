namespace Catbird.Models.Audio;

public enum RecordingStopReason
{
    None,
    UserRequested,
    DeviceDisconnected,
    DeviceDisabled,
    DeviceUnavailable,
    DeviceError,
    BufferOverflow,
    InsufficientStorage,
    StorageError,
    ApplicationShutdown,
    UnexpectedError
}