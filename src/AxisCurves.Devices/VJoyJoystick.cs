using System.Reflection;
using System.Runtime.InteropServices;
using AxisCurves.Core;

namespace AxisCurves.Devices;

/// <summary>
/// Virtual joystick through the vJoy driver (vJoyInterface.dll). Nothing is bundled: the driver
/// has to be installed separately, and this class reports its absence instead of failing.
/// </summary>
public sealed class VJoyJoystick : IVirtualJoystick
{
    private uint _deviceId;
    private bool _owned;

    public bool IsDriverAvailable()
    {
        try
        {
            return VJoyNative.vJoyEnabled();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    public VirtualJoystickState Acquire(int deviceId)
    {
        if (!IsDriverAvailable()) return VirtualJoystickState.DriverNotInstalled;
        if (deviceId < 1 || deviceId > 16) return VirtualJoystickState.DeviceNotConfigured;
        if (_owned && _deviceId == (uint)deviceId) return VirtualJoystickState.Ok;
        if (_owned) Release();

        try
        {
            switch (VJoyNative.GetVJDStatus((uint)deviceId))
            {
                case VJoyNative.VjdStat.Own:
                case VJoyNative.VjdStat.Free:
                    break;
                case VJoyNative.VjdStat.Busy:
                    return VirtualJoystickState.DeviceBusy;
                case VJoyNative.VjdStat.Missing:
                    return VirtualJoystickState.DeviceNotConfigured;
                default:
                    return VirtualJoystickState.Failed;
            }

            if (!VJoyNative.AcquireVJD((uint)deviceId)) return VirtualJoystickState.DeviceBusy;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return VirtualJoystickState.DriverNotInstalled;
        }

        _deviceId = (uint)deviceId;
        _owned = true;
        return VirtualJoystickState.Ok;
    }

    public bool HasAxis(VJoyAxis axis) => _owned && VJoyNative.GetVJDAxisExist(_deviceId, (uint)axis);

    public void SetAxis(VJoyAxis axis, int value)
    {
        if (!_owned) return;
        VJoyNative.SetAxis(Math.Clamp(value, 0, IVirtualJoystick.AxisMax), _deviceId, (uint)axis);
    }

    public void Release()
    {
        if (!_owned) return;
        _owned = false;
        try
        {
            VJoyNative.RelinquishVJD(_deviceId);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Driver removed while running: nothing left to release.
        }
    }

    public void Dispose() => Release();
}

internal static class VJoyNative
{
    private const string Library = "vJoyInterface";

    static VJoyNative()
    {
        try
        {
            NativeLibrary.SetDllImportResolver(typeof(VJoyNative).Assembly, Resolve);
        }
        catch (InvalidOperationException)
        {
            // A resolver is already registered for this assembly.
        }
    }

    internal enum VjdStat
    {
        Own = 0,
        Free = 1,
        Busy = 2,
        Missing = 3,
        Unknown = 4,
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool vJoyEnabled();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern VjdStat GetVJDStatus(uint rID);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AcquireVJD(uint rID);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void RelinquishVJD(uint rID);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetVJDAxisExist(uint rID, uint axis);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetAxis(int value, uint rID, uint axis);

    /// <summary>The vJoy installer puts the DLL in its own folder; look there if the normal search fails.</summary>
    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != Library) return IntPtr.Zero;
        if (NativeLibrary.TryLoad(libraryName, assembly, searchPath, out IntPtr handle)) return handle;

        foreach (string? root in new string?[]
                 {
                     Environment.GetEnvironmentVariable("ProgramW6432"),
                     Environment.GetEnvironmentVariable("ProgramFiles"),
                     Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                 })
        {
            if (string.IsNullOrEmpty(root)) continue;
            foreach (string sub in new[] { "x64", "x86" })
            {
                string candidate = Path.Combine(root, "vJoy", sub, "vJoyInterface.dll");
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out handle)) return handle;
            }
        }

        return IntPtr.Zero;
    }
}
