using System.IO;

namespace Catbird.Services.Audio.Recording;

public sealed class RecordingDeviceException : IOException
{
    public RecordingDeviceException(string message)
        : base(message)
    {
    }

    public RecordingDeviceException(
        string message, Exception innerException)
        : base(message, innerException)
    {
    }
}