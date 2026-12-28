using System.Runtime.InteropServices;
using Catbird.Models.Audio;

namespace Catbird.Services.Audio.Devices;

internal static class DirectSoundInput
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Visitor(IntPtr guid, IntPtr description, IntPtr module, IntPtr state);

    [DllImport("dsound.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DirectSoundCaptureEnumerateW(Visitor visitor, IntPtr context);

    [DllImport("dsound.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DirectSoundCaptureCreate8(ref Guid id, out ICapture capture, IntPtr outer);

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct Pcm
    {
        public ushort Tag, Channels;
        public int Rate, BytesPerSecond;
        public ushort Alignment, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Description
    {
        public int Size, Flags, Bytes, Reserved;
        public IntPtr Format;
        public int Effects;
        public IntPtr EffectList;
    }

    [ComImport, Guid("B0210781-89CD-11D0-AF08-00A0C925CD16"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICapture
    {
        void CreateCaptureBuffer(ref Description description, out IRing ring, IntPtr outer);
    }

    [ComImport, Guid("B0210782-89CD-11D0-AF08-00A0C925CD16"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRing
    {
        void GetCaps(IntPtr caps);
        void GetCurrentPosition(out int capture, out int read);
        void GetFormat(IntPtr format, int bytes, IntPtr written);
        void GetStatus(out int status);
        void Initialize(IntPtr capture, IntPtr description);
        void Lock(int offset, int count, out IntPtr first, out int a, out IntPtr second, out int b, int flags);
        void Start(int flags);
        void Stop();
        void Unlock(IntPtr first, int a, IntPtr second, int b);
    }

    internal static List<AudioDeviceInfo> Enumerate()
    {
        var inputs = new List<AudioDeviceInfo>();
        int result = DirectSoundCaptureEnumerateW((guid, name, _, _) =>
        {
            // The null GUID represents the default alias, not an additional input.
            if (guid != IntPtr.Zero)
                inputs.Add(new AudioDeviceInfo
                {
                    Id = Marshal.PtrToStructure<Guid>(guid).ToString("D"),
                    Name = Marshal.PtrToStringUni(name) ?? "DirectSound input",
                    Host = AudioHostType.DirectSound, DeviceType = AudioDeviceType.Input
                });
            return 1;
        }, IntPtr.Zero);
        Marshal.ThrowExceptionForHR(result);
        return inputs;
    }

    internal static List<RecordingFormat> Formats(AudioDeviceInfo device)
    {
        var formats = new List<RecordingFormat>();
        foreach (int rate in new[] { 48000, 44100 })
        foreach (int channels in new[] { 2, 1 })
        {
            var format = new RecordingFormat(rate, channels, 16, false);
            try
            {
                WithBuffer(device, format, (_, _) => { });
                formats.Add(format);
            }
            catch (COMException) { }
        }
        return formats;
    }

    internal static void WithBuffer(AudioDeviceInfo device, RecordingFormat format, Action<IRing, int> use)
    {
        if (device.Host != AudioHostType.DirectSound || !device.IsInput ||
            !Guid.TryParse(device.Id, out var id) || id == Guid.Empty)
            throw new InvalidOperationException("Select a DirectSound input and refresh audio devices.");
        if (format.IsFloat || format.BitsPerSample != 16 || format.Channels is not (1 or 2) ||
            format.SampleRate is not (44100 or 48000))
            throw new NotSupportedException("Choose 16-bit mono or stereo at 44.1 or 48 kHz.");
        int stride = format.Channels * 2;
        var pcm = new Pcm { Tag = 1, Channels = (ushort)format.Channels, Rate = format.SampleRate,
            BytesPerSecond = format.SampleRate * stride, Alignment = (ushort)stride, Bits = 16 };
        Marshal.ThrowExceptionForHR(DirectSoundCaptureCreate8(ref id, out var capture, IntPtr.Zero));
        try
        {
            IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf<Pcm>());
            try
            {
                Marshal.StructureToPtr(pcm, ptr, false);
                var desc = new Description { Size = Marshal.SizeOf<Description>(), Bytes = pcm.BytesPerSecond * 2, Format = ptr };
                capture.CreateCaptureBuffer(ref desc, out var ring, IntPtr.Zero);
                try { use(ring, desc.Bytes); }
                finally { Marshal.ReleaseComObject(ring); }
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        finally { Marshal.ReleaseComObject(capture); }
    }
}
