using System.Runtime.InteropServices;

namespace Nova.Engine.Audio;

/// <summary>
/// The full name of the microphone Windows is using as its default, which is the one Nova records
/// from when none has been chosen. The recording interface only offers "the default", and cuts
/// device names short, so this asks Windows' audio system.
/// </summary>
public static class DefaultMicrophone
{
    private const int Capture = 1, Console = 0, ReadOnly = 0;
    private const ushort Text = 31; // VT_LPWSTR

    /// <summary>Null if there is no microphone, or Windows will not say.</summary>
    public static string? Name()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
            if (type is null || Activator.CreateInstance(type) is not IDeviceEnumerator devices) return null;
            if (devices.GetDefaultAudioEndpoint(Capture, Console, out var device) != 0) return null;
            if (device.OpenPropertyStore(ReadOnly, out var store) != 0) return null;

            Marshal.ReleaseComObject(devices);
            Marshal.ReleaseComObject(device);

            var friendlyName = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
            var found = store.GetValue(ref friendlyName, out var value) == 0;
            Marshal.ReleaseComObject(store);
            if (!found) return null;
            try
            {
                return value.Type == Text ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                _ = PropVariantClear(ref value);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropertyValue value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyValue
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public nint Pointer, More;
    }

    // Only the methods up to the one wanted need declaring, in Windows' order.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, nint parameters, out nint result);
        [PreserveSig] int OpenPropertyStore(int access, out IProperties properties);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProperties
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropertyValue value);
    }
}
