using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace decent_tallysafe_csharp
{
    public enum TallySafeTransportMode
    {
        HidAuto = 0,
        SerialCom = 1
    }

    public sealed class TallySafeHidDeviceInfo
    {
        public string DevicePath { get; init; } = "";
        public ushort VendorId { get; init; }
        public ushort ProductId { get; init; }
        public string ProductLabel { get; init; } = "";
        public override string ToString() => $"{ProductLabel} (VID:0x{VendorId:X4}, PID:0x{ProductId:X4})";
    }

    public sealed class TallySafeSerialClient : IDisposable
    {
        private readonly SerialPort _port = new();
        private readonly StringBuilder _rxBuffer = new();
        private TaskCompletionSource<string>? _pendingFrame;
        private readonly object _lock = new();

        // Native Windows HID state
        private SafeFileHandle? _hidHandle;
        private FileStream? _hidStream;
        private CancellationTokenSource? _hidReadCts;
        private Task? _hidReadTask;

        public event Action<string>? FrameReceived;
        public event Action<string>? RawLog;
        public event Action<string>? DeviceHandshakeReceived;

        public TallySafeTransportMode ActiveTransport { get; private set; } = TallySafeTransportMode.HidAuto;
        public string ConnectedLabel { get; private set; } = "";

        public bool IsOpen => ActiveTransport == TallySafeTransportMode.SerialCom
            ? _port.IsOpen
            : (_hidHandle != null && !_hidHandle.IsInvalid && !_hidHandle.IsClosed && _hidStream != null);

        public void Open(string portName, int baudRate = 115200)
        {
            Close();
            ActiveTransport = TallySafeTransportMode.SerialCom;

            _port.PortName = portName;
            _port.BaudRate = baudRate;
            _port.DataBits = 8;
            _port.Parity = Parity.None;
            _port.StopBits = StopBits.One;
            _port.NewLine = "\r\n";
            _port.DataReceived -= OnSerialDataReceived;
            _port.DataReceived += OnSerialDataReceived;
            _port.Open();
            ConnectedLabel = $"{portName} @ {baudRate} bps";
        }

        public void OpenHid(TallySafeHidDeviceInfo? target = null)
        {
            Close();
            ActiveTransport = TallySafeTransportMode.HidAuto;

            var dev = target ?? FindFirstTallySafeHidDevice()
                ?? throw new InvalidOperationException("No TallySafe (0x5741) or TallyGate (0x5740) Custom HID interface found.");

            SafeFileHandle handle = CreateFile(
                dev.DevicePath,
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"Failed to open HID device (Win32 Error {err}).");
            }

            _hidHandle = handle;
            _hidStream = new FileStream(_hidHandle, FileAccess.ReadWrite, 65, isAsync: true);
            _hidReadCts = new CancellationTokenSource();
            _hidReadTask = Task.Run(() => HidReadLoopAsync(_hidStream, _hidReadCts.Token));
            ConnectedLabel = dev.ToString();
        }

        public void Close()
        {
            if (_port.IsOpen) _port.Close();

            try { _hidReadCts?.Cancel(); } catch { }
            try { _hidStream?.Dispose(); } catch { }
            try { _hidHandle?.Dispose(); } catch { }
            _hidStream = null;
            _hidHandle = null;
            _hidReadCts = null;
            _hidReadTask = null;
            ConnectedLabel = "";

            lock (_lock)
            {
                _rxBuffer.Clear();
            }
        }

        public void SendRaw(string frame)
        {
            if (!IsOpen) throw new InvalidOperationException("Device connection is closed.");
            if (!frame.EndsWith('#')) frame += "#";

            if (ActiveTransport == TallySafeTransportMode.SerialCom)
            {
                RawLog?.Invoke($"TX [COM] >> {frame}");
                _port.Write(frame);
            }
            else
            {
                byte[] ascii = Encoding.ASCII.GetBytes(frame);
                int totalPkts = (ascii.Length + 63) / 64;
                RawLog?.Invoke($"TX [HID {totalPkts} pkt, {ascii.Length}B] >> {frame}");

                for (int off = 0; off < ascii.Length; off += 64)
                {
                    // Report ID 0x00 + 64-byte payload (zero-padded)
                    byte[] report = new byte[65];
                    int chunk = Math.Min(64, ascii.Length - off);
                    Buffer.BlockCopy(ascii, off, report, 1, chunk);
                    _hidStream!.Write(report, 0, 65);
                }
                _hidStream!.Flush();
            }
        }

        public async Task<string> SendAndWaitAsync(string frame, int timeoutMs = 5000)
        {
            TaskCompletionSource<string> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                _pendingFrame = tcs;
            }

            SendRaw(frame);
            return await WaitNextFrameAsync(tcs, timeoutMs);
        }

        public async Task<string> WaitForUserApprovalAsync(int timeoutMs = 60000)
        {
            TaskCompletionSource<string> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                _pendingFrame = tcs;
            }
            return await WaitNextFrameAsync(tcs, timeoutMs);
        }

        private static async Task<string> WaitNextFrameAsync(TaskCompletionSource<string> tcs, int timeoutMs)
        {
            using CancellationTokenSource cts = new(timeoutMs);
            await using (cts.Token.Register(() => tcs.TrySetCanceled()))
            {
                return await tcs.Task;
            }
        }

        private void OnSerialDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            string chunk = _port.ReadExisting();
            if (string.IsNullOrEmpty(chunk)) return;

            RawLog?.Invoke($"RX [COM] << {chunk.Replace("\r", "\\r").Replace("\n", "\\n")}");
            ProcessIncomingChars(chunk);
        }

        private async Task HidReadLoopAsync(FileStream stream, CancellationToken token)
        {
            byte[] buf = new byte[65];
            while (!token.IsCancellationRequested)
            {
                try
                {
                    int n = await stream.ReadAsync(buf.AsMemory(0, 65), token);
                    if (n <= 1) continue;

                    int end = 1;
                    while (end < n && buf[end] != 0) end++;
                    if (end <= 1) continue;

                    string chunk = Encoding.ASCII.GetString(buf, 1, end - 1);
                    RawLog?.Invoke($"RX [HID] << {chunk.Replace("\r", "\\r").Replace("\n", "\\n")}");
                    ProcessIncomingChars(chunk);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested)
                        RawLog?.Invoke($"[HID READ ERR] {ex.Message}");
                    break;
                }
            }
        }

        private void ProcessIncomingChars(string chunk)
        {
            lock (_lock)
            {
                foreach (char ch in chunk)
                {
                    if (ch == '\r' || ch == '\n') continue;

                    if (ch == '#')
                    {
                        string complete = _rxBuffer.ToString();
                        _rxBuffer.Clear();

                        if (complete.Length > 0)
                        {
                            FrameReceived?.Invoke(complete);
                            _pendingFrame?.TrySetResult(complete);
                        }
                    }
                    else
                    {
                        _rxBuffer.Append(ch);

                        if (_rxBuffer.Length >= 8)
                        {
                            string cur = _rxBuffer.ToString();
                            int idx = cur.IndexOf("MixofTix", StringComparison.Ordinal);
                            if (idx >= 0)
                            {
                                _rxBuffer.Clear();
                                DeviceHandshakeReceived?.Invoke("MixofTix");
                            }
                        }
                    }
                }
            }
        }

        public static (string Cmd, string Tag, string Payload) ParseFrame(string frame)
        {
            string clean = frame.TrimEnd('#');
            string[] parts = clean.Split('~', 3);
            return (
                parts.Length > 0 ? parts[0] : "",
                parts.Length > 1 ? parts[1] : "",
                parts.Length > 2 ? parts[2] : ""
            );
        }
        // =====================================================================
        // --- NATIVE WINDOWS HID ENUMERATION (VID_0483 PID_5740 / PID_5741) ---
        // =====================================================================
        public static List<TallySafeHidDeviceInfo> EnumerateTallySafeHidDevices()
        {
            List<TallySafeHidDeviceInfo> found = new();
            HidD_GetHidGuid(out Guid hidGuid);

            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1)) return found;

            try
            {
                SP_DEVICE_INTERFACE_DATA ifData = new() { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                uint idx = 0;

                while (SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx++, ref ifData))
                {
                    SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, IntPtr.Zero, 0, out uint reqSize, IntPtr.Zero);
                    if (reqSize == 0) continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                    try
                    {
                        Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, detailBuf, reqSize, out _, IntPtr.Zero))
                            continue;

                        string path = Marshal.PtrToStringAuto(IntPtr.Add(detailBuf, 4)) ?? "";
                        if (!path.Contains("vid_0483", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!path.Contains("pid_5740", StringComparison.OrdinalIgnoreCase) &&
                            !path.Contains("pid_5741", StringComparison.OrdinalIgnoreCase)) continue;

                        using SafeFileHandle h = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h.IsInvalid) continue;

                        HIDD_ATTRIBUTES attr = new() { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(h, ref attr)) continue;
                        if (attr.VendorID != 0x0483 || (attr.ProductID != 0x5740 && attr.ProductID != 0x5741)) continue;

                        // Filter strictly to Custom HID Vendor UsagePage 0xFF00 (64B report)
                        if (HidD_GetPreparsedData(h, out IntPtr preparsed))
                        {
                            try
                            {
                                if (HidP_GetCaps(preparsed, out HIDP_CAPS caps) == HIDP_STATUS_SUCCESS)
                                {
                                    if (caps.UsagePage == 0xFF00 && caps.OutputReportByteLength >= 65)
                                    {
                                        found.Add(new TallySafeHidDeviceInfo
                                        {
                                            DevicePath = path,
                                            VendorId = attr.VendorID,
                                            ProductId = attr.ProductID,
                                            ProductLabel = attr.ProductID == 0x5740 ? "TallyGate" : "TallySafe Direct"
                                        });
                                    }
                                }
                            }
                            finally
                            {
                                HidD_FreePreparsedData(preparsed);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }

            return found;
        }

        public static TallySafeHidDeviceInfo? FindFirstTallySafeHidDevice()
        {
            var list = EnumerateTallySafeHidDevices();
            return list.Count > 0 ? list[0] : null;
        }

        public void Dispose()
        {
            _port.DataReceived -= OnSerialDataReceived;
            Close();
            _port.Dispose();
        }

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
        private const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll")]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
    }
}
