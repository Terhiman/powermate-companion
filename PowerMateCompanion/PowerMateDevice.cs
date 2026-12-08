using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PowerMateCompanion;

public enum DeviceStatus { NotFound, NeedsDriver, Connected }

/// <summary>
/// Talks to a Griffin PowerMate (USB VID 077D, PID 0410) through the libusbK driver (preferred:
/// full light control) or Microsoft's WinUSB driver (knob works, light can't be set).
/// Reads knob reports on a background thread and sends light commands as vendor control requests.
/// </summary>
public sealed class PowerMateDevice : IDisposable
{
    const int Vid = 0x077D, Pid = 0x0410;
    const string HardwareMatch = "vid_077d&pid_0410";
    static readonly Guid GuidUsbDevice = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");
    static readonly Guid GuidHid = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    /// <summary>Raised on the reader thread: (buttonDown, rotationDelta).</summary>
    public event Action<bool, int>? Report;
    public event Action<DeviceStatus>? StatusChanged;
    public DeviceStatus Status { get; private set; } = DeviceStatus.NotFound;
    /// <summary>Name of the driver in use while connected ("libusbK" or "WinUSB").</summary>
    public string DriverName => _usb?.Name ?? "";
    /// <summary>False under WinUSB, which garbles the light commands.</summary>
    public bool LightSupported => _usb?.LightSupported ?? false;
    /// <summary>Log every raw USB packet and light command (troubleshooting).</summary>
    public static volatile bool LogRaw;

    readonly Thread _thread;
    readonly object _lock = new();
    volatile bool _stop;
    IUsb? _usb;
    byte _inPipe;
    int _packetSize = 8;

    // Light state cache so we only send changes.
    int _ledBrightness = -1, _ledPulseSpeed = -1, _ledPulse = -1;

    public PowerMateDevice()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "PowerMate reader" };
    }

    public void Start() => _thread.Start();

    void SetStatus(DeviceStatus s)
    {
        if (Status == s) return;
        Status = s;
        Log.Write("Device status: " + s);
        StatusChanged?.Invoke(s);
    }

    void Run()
    {
        while (!_stop)
        {
            if (!TryOpen())
            {
                SetStatus(FindPath(GuidHid) != null ? DeviceStatus.NeedsDriver : DeviceStatus.NotFound);
                for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(100);
                continue;
            }
            Log.Write($"PowerMate connected via {_usb!.Name}");
            SetStatus(DeviceStatus.Connected);
            ReadLoop();
            Close();
            if (!_stop) { Log.Write("PowerMate disconnected"); SetStatus(DeviceStatus.NotFound); }
        }
    }

    bool TryOpen()
    {
        var usb = LibUsbK.TryOpen() ?? WinUsb.TryOpen();
        if (usb == null) return false;

        byte inPipe = 0; int size = 0;
        if (usb.QueryInterface(out var iface))
        {
            for (byte i = 0; i < iface.bNumEndpoints; i++)
            {
                if (usb.QueryPipe(i, out var pipe) && pipe.PipeType == 3 && (pipe.PipeId & 0x80) != 0)
                {
                    Log.Write($"Interrupt IN pipe 0x{pipe.PipeId:X2}, max packet {pipe.MaximumPacketSize}, interval {pipe.Interval}");
                    // Read exactly one packet at a time: each packet is one complete report
                    // (3 bytes on this model, up to 6 on others). A larger buffer would make
                    // the driver wait for the next packet and glue two reports together.
                    inPipe = pipe.PipeId; size = pipe.MaximumPacketSize; break;
                }
            }
        }
        if (inPipe == 0 || size < 2) { usb.Dispose(); return false; }
        lock (_lock)
        {
            _usb = usb; _inPipe = inPipe; _packetSize = size;
            _ledBrightness = _ledPulseSpeed = _ledPulse = -1;
        }
        return true;
    }

    void ReadLoop()
    {
        var usb = _usb!;
        var buf = new byte[_packetSize];
        bool lastButton = false;
        while (!_stop)
        {
            if (!usb.Read(_inPipe, buf, out int n))
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 121 /* timeout */) continue;
                if (!_stop) Log.Write($"Read failed: {new Win32Exception(err).Message} ({err})");
                return;
            }
            if (LogRaw) Log.Write($"raw n={n}: {Convert.ToHexString(buf, 0, n)}");
            if (n < 2) continue;
            bool button = (buf[0] & 1) != 0;
            int delta = (sbyte)buf[1];
            if (button != lastButton || delta != 0)
            {
                lastButton = button;
                Report?.Invoke(button, delta);
            }
        }
    }

    void Close()
    {
        lock (_lock)
        {
            _usb?.Dispose();
            _usb = null;
        }
    }

    // ---- light --------------------------------------------------------------------------
    // Vendor request 0x01 to the interface (the knob rejects any other recipient);
    // wValue selects the setting, wIndex carries the value.
    bool Control(ushort command, ushort value)
    {
        lock (_lock)
        {
            if (_usb == null || !_usb.LightSupported) return false;
            var setup = new SetupPacket { RequestType = 0x41, Request = 0x01, Value = command, Index = value, Length = 0 };
            bool ok = _usb.Control(setup);
            if (LogRaw || !ok) Log.Write($"Light command 0x{command:X2} value {value}: {(ok ? "ok" : "failed " + Marshal.GetLastWin32Error())}");
            return ok;
        }
    }

    /// <summary>Steady light at 0-255.</summary>
    public void SetLedStatic(int brightness)
    {
        brightness = Math.Clamp(brightness, 0, 255);
        if (_ledPulse != 0) { if (Control(0x03, 0)) _ledPulse = 0; }
        if (_ledBrightness != brightness) { if (Control(0x01, (ushort)brightness)) _ledBrightness = brightness; }
    }

    /// <summary>Pulsing light. speed 0 (slowest) to 510 (fastest), 255 is normal.</summary>
    public void SetLedPulse(int speed)
    {
        speed = Math.Clamp(speed, 0, 510);
        if (_ledPulseSpeed != speed)
        {
            int op, arg;
            if (speed < 255) { op = 0; arg = 255 - speed; }
            else if (speed > 255) { op = 2; arg = speed - 255; }
            else { op = 1; arg = 0; }
            if (Control(0x04, (ushort)((op << 8) | arg))) _ledPulseSpeed = speed;
        }
        if (_ledPulse != 1) { if (Control(0x03, 1)) _ledPulse = 1; }
        _ledBrightness = -1;
    }

    public void Dispose()
    {
        _stop = true;
        lock (_lock) { _usb?.Abort(_inPipe); }
        _thread.Join(1000);
        Close();
    }

    // ---- device discovery (WinUSB path, and detecting the HID mouse driver) ------------
    static string? FindPath(Guid guid)
    {
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) return null;
        try
        {
            var did = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out int req, IntPtr.Zero);
                var buf = Marshal.AllocHGlobal(req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref did, buf, req, out _, IntPtr.Zero)) continue;
                    var path = Marshal.PtrToStringUni(buf + 4)!;
                    if (path.Contains(HardwareMatch, StringComparison.OrdinalIgnoreCase)) return path;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return null;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    // ---- driver back ends ---------------------------------------------------------------
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct UsbInterfaceDescriptor
    {
        public byte bLength, bDescriptorType, bInterfaceNumber, bAlternateSetting, bNumEndpoints,
            bInterfaceClass, bInterfaceSubClass, bInterfaceProtocol, iInterface;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PipeInformation { public int PipeType; public byte PipeId; public ushort MaximumPacketSize; public byte Interval; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct SetupPacket { public byte RequestType, Request; public ushort Value, Index, Length; }

    interface IUsb : IDisposable
    {
        string Name { get; }
        bool LightSupported { get; }
        bool QueryInterface(out UsbInterfaceDescriptor d);
        bool QueryPipe(byte index, out PipeInformation p);
        bool Read(byte pipe, byte[] buf, out int transferred);
        bool Control(SetupPacket setup);
        void Abort(byte pipe);
    }

    /// <summary>libusbK.dll (installed with the libusbK driver). Passes control requests through untouched.</summary>
    sealed class LibUsbK : IUsb
    {
        IntPtr _list, _h;
        public string Name => "libusbK";
        public bool LightSupported => true;
        static string? _lastNote;
        static void Once(string note) { if (note != _lastNote) { _lastNote = note; Log.Write(note); } }

        public static IUsb? TryOpen()
        {
            try
            {
                if (!LstK_Init(out var list, 0)) { Once("libusbK: list failed " + Marshal.GetLastWin32Error()); return null; }
                if (!LstK_FindByVidPid(list, Vid, Pid, out var info)) { Once("libusbK: PowerMate not on a libusbK-compatible driver"); LstK_Free(list); return null; }
                if (!UsbK_Init(out var h, info)) { Once("libusbK: open failed " + Marshal.GetLastWin32Error()); LstK_Free(list); return null; }
                _lastNote = null;
                return new LibUsbK { _list = list, _h = h };
            }
            catch (DllNotFoundException) { Once("libusbK: libusbK.dll not installed"); return null; }
            catch (EntryPointNotFoundException) { Once("libusbK: libusbK.dll is an unexpected version"); return null; }
        }

        public bool QueryInterface(out UsbInterfaceDescriptor d) => UsbK_QueryInterfaceSettings(_h, 0, out d);
        public bool QueryPipe(byte index, out PipeInformation p) => UsbK_QueryPipe(_h, 0, index, out p);
        public bool Read(byte pipe, byte[] buf, out int n) { bool ok = UsbK_ReadPipe(_h, pipe, buf, (uint)buf.Length, out uint t, IntPtr.Zero); n = (int)t; return ok; }
        public bool Control(SetupPacket s) => UsbK_ControlTransfer(_h, s, null, 0, out _, IntPtr.Zero);
        public void Abort(byte pipe) { if (_h != IntPtr.Zero) UsbK_AbortPipe(_h, pipe); }

        public void Dispose()
        {
            if (_h != IntPtr.Zero) { UsbK_Free(_h); _h = IntPtr.Zero; }
            if (_list != IntPtr.Zero) { LstK_Free(_list); _list = IntPtr.Zero; }
        }

        [DllImport("libusbK.dll", SetLastError = true)] static extern bool LstK_Init(out IntPtr list, int flags);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool LstK_FindByVidPid(IntPtr list, int vid, int pid, out IntPtr devInfo);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool LstK_Free(IntPtr list);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_Init(out IntPtr handle, IntPtr devInfo);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_Free(IntPtr handle);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_QueryInterfaceSettings(IntPtr h, byte alt, out UsbInterfaceDescriptor d);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_QueryPipe(IntPtr h, byte alt, byte index, out PipeInformation p);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_ReadPipe(IntPtr h, byte pipe, byte[] buf, uint len, out uint transferred, IntPtr overlapped);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_AbortPipe(IntPtr h, byte pipe);
        [DllImport("libusbK.dll", SetLastError = true)] static extern bool UsbK_ControlTransfer(IntPtr h, SetupPacket setup, byte[]? buf, uint len, out uint transferred, IntPtr overlapped);
    }

    /// <summary>Microsoft WinUSB. Knob works; light commands get their value overwritten by the driver.</summary>
    sealed class WinUsb : IUsb
    {
        SafeFileHandle? _file;
        IntPtr _h;
        public string Name => "WinUSB";
        public bool LightSupported => false;

        public static IUsb? TryOpen()
        {
            var path = FindPath(GuidUsbDevice);
            if (path == null) return null;
            var file = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000080, IntPtr.Zero);
            if (file.IsInvalid) return null;
            if (!WinUsb_Initialize(file, out var h)) { file.Dispose(); return null; }
            return new WinUsb { _file = file, _h = h };
        }

        public bool QueryInterface(out UsbInterfaceDescriptor d) => WinUsb_QueryInterfaceSettings(_h, 0, out d);
        public bool QueryPipe(byte index, out PipeInformation p) => WinUsb_QueryPipe(_h, 0, index, out p);
        public bool Read(byte pipe, byte[] buf, out int n) => WinUsb_ReadPipe(_h, pipe, buf, buf.Length, out n, IntPtr.Zero);
        public bool Control(SetupPacket s) => WinUsb_ControlTransfer(_h, s, null, 0, out _, IntPtr.Zero);
        public void Abort(byte pipe) { if (_h != IntPtr.Zero) WinUsb_AbortPipe(_h, pipe); }

        public void Dispose()
        {
            if (_h != IntPtr.Zero) { WinUsb_Free(_h); _h = IntPtr.Zero; }
            _file?.Dispose(); _file = null;
        }

        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr handle);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Free(IntPtr handle);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_QueryInterfaceSettings(IntPtr h, byte alt, out UsbInterfaceDescriptor d);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_QueryPipe(IntPtr h, byte alt, byte index, out PipeInformation p);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ReadPipe(IntPtr h, byte pipe, byte[] buf, int len, out int transferred, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_AbortPipe(IntPtr h, byte pipe);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ControlTransfer(IntPtr h, SetupPacket setup, byte[]? buf, int len, out int transferred, IntPtr overlapped);
    }

    // ---- Win32 ----------------------------------------------------------------------------
    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid g; public int flags; public IntPtr reserved; }

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwnd, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, int index, ref SP_DEVICE_INTERFACE_DATA did);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA did, IntPtr detail, int size, out int required, IntPtr devInfo);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
}
