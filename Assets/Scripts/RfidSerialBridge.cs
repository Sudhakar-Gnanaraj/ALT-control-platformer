using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// <summary>
/// Reads the two-reader and joystick protocol from Hardware/RfidTwoAndJoystick/RfidTwoAndJoystick.ino.
/// Uses the Windows serial API so Unity does not need System.IO.Ports.
/// </summary>
public sealed class RfidSerialBridge : MonoBehaviour
{
    [Serializable]
    public sealed class TagBlockMapping
    {
        [Tooltip("Tag UID printed by the ESP32, for example B62D9826.")]
        public string tagUid;
        [Tooltip("Numbered block shape: 1 = I, 2 = O, 3 = T, 4 = J, 5 = L, 6 = S, 7 = Z.")]
        [Range(1, 7)] public int blockNumber = 1;
    }

    [Tooltip("Windows COM port, for example COM6. Close Arduino Serial Monitor first.")]
    public string portName = "COM6";
    public int baudRate = 115200;
    [Tooltip("Assign each scanned tag UID to a numbered block shape.")]
    public TagBlockMapping[] tagMappings =
    {
        new TagBlockMapping { tagUid = "B62D9826", blockNumber = 1 }
    };
    [Tooltip("ADC center reading for joystick X at rest (ESP32-S3 12-bit range is 0–4095).")]
    [Range(0, 4095)] public int joystickCenterX = 2048;
    [Tooltip("ADC center reading for joystick Y at rest (ESP32-S3 12-bit range is 0–4095).")]
    [Range(0, 4095)] public int joystickCenterY = 2048;
    [Tooltip("Enable if pushing the stick forward moves the block down instead of up.")]
    public bool invertJoystickY = true;
    public AlternativeControllerPrototype controller;

    private WindowsSerialPort serial;
    private readonly StringBuilder receiveBuffer = new StringBuilder(256);
    private readonly byte[] readBuffer = new byte[512];
    private bool joystickOutputEnabled;
    private float nextJoystickHandshakeAt;

    private void Awake()
    {
        if (controller == null) controller = GetComponent<AlternativeControllerPrototype>();
        if (tagMappings == null || tagMappings.Length == 0)
        {
            tagMappings = new[]
            {
                new TagBlockMapping { tagUid = "B62D9826", blockNumber = 1 }
            };
        }
    }

    private void OnEnable()
    {
        try
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            serial = new WindowsSerialPort(portName, baudRate);
            joystickOutputEnabled = false;
            nextJoystickHandshakeAt = 0f;
            Debug.Log($"RFID bridge connected to {portName} at {baudRate} baud.", this);
#else
            throw new PlatformNotSupportedException("The RFID serial bridge currently supports Windows only.");
#endif
        }
        catch (Exception e)
        {
            Debug.LogError($"Could not open RFID serial port {portName}: {e.Message}. Check the COM port and close Arduino Serial Monitor.", this);
            ClosePort();
        }
    }

    private void Update()
    {
        if (serial == null || controller == null) return;
        try
        {
            if (!joystickOutputEnabled && Time.unscaledTime >= nextJoystickHandshakeAt)
            {
                serial.Write("JOY,ON\n");
                nextJoystickHandshakeAt = Time.unscaledTime + 0.5f;
            }

            int count = serial.Read(readBuffer);
            for (int i = 0; i < count; i++)
            {
                char c = (char)readBuffer[i];
                if (c == '\n')
                {
                    HandleLine(receiveBuffer.ToString().Trim());
                    receiveBuffer.Length = 0;
                }
                else if (c != '\r' && receiveBuffer.Length < 256)
                {
                    receiveBuffer.Append(c);
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"RFID serial read stopped: {e.Message}", this);
            ClosePort();
        }
    }

    private void HandleLine(string line)
    {
        if (line == "CTRL,READY")
        {
            joystickOutputEnabled = true;
            return;
        }

        if (line.StartsWith("J,", StringComparison.Ordinal))
        {
            HandleJoystickLine(line);
            return;
        }

        int readerIndex = GetReaderIndex(line);
        if (readerIndex < 0) return;

        string readerPrefix = "R" + (readerIndex + 1) + ",";
        if (line.StartsWith(readerPrefix + "READY", StringComparison.Ordinal))
        {
            Debug.Log($"RFID reader R{readerIndex + 1} is ready.", this);
            return;
        }

        if (line.StartsWith(readerPrefix + "EMPTY", StringComparison.Ordinal))
        {
            // Removing a tag from scanner 1 does not remove its Unity block.
            return;
        }

        if (!line.StartsWith(readerPrefix + "UID,", StringComparison.Ordinal)) return;
        string uid = line.Substring((readerPrefix + "UID,").Length).Trim();
        if (uid.Length == 0) return;

        string normalizedUid = NormalizeUid(uid);
        if (tagMappings != null)
        {
            for (int i = 0; i < tagMappings.Length; i++)
            {
                TagBlockMapping mapping = tagMappings[i];
                if (mapping == null || NormalizeUid(mapping.tagUid) != normalizedUid) continue;

                int shapeIndex = Mathf.Clamp(mapping.blockNumber, 1, 7) - 1;
                if (readerIndex == 0)
                {
                    Debug.Log($"Add scanner saw tag {uid}; requesting block {shapeIndex + 1}.", this);
                    controller.AddBlockFromHardware(shapeIndex);
                }
                else
                {
                    Debug.Log($"Remove scanner saw tag {uid}; requesting removal of block {shapeIndex + 1}.", this);
                    controller.RemoveBlockFromHardware(shapeIndex);
                }
                return;
            }
        }

        Debug.LogWarning($"RFID R{readerIndex + 1} saw unmapped tag {uid}. Add this UID to Tag Mappings on RfidSerialBridge.", this);
    }

    private static int GetReaderIndex(string line)
    {
        if (line.Length < 3 || line[0] != 'R' || line[2] != ',') return -1;
        char id = line[1];
        return id >= '1' && id <= '2' ? id - '1' : -1;
    }

    private void HandleJoystickLine(string line)
    {
        string[] values = line.Split(',');
        int rawX;
        int rawY;
        int pressed;
        if (values.Length != 4 || !int.TryParse(values[1], out rawX) ||
            !int.TryParse(values[2], out rawY) || !int.TryParse(values[3], out pressed)) return;

        float x = Mathf.Clamp((rawX - joystickCenterX) / 2048f, -1f, 1f);
        float y = Mathf.Clamp((rawY - joystickCenterY) / 2048f, -1f, 1f);
        if (invertJoystickY) y = -y;
        controller.SetJoystickInput(new Vector2(x, y), pressed != 0);
    }

    private static string NormalizeUid(string uid)
    {
        if (string.IsNullOrEmpty(uid)) return string.Empty;
        StringBuilder normalized = new StringBuilder(uid.Length);
        for (int i = 0; i < uid.Length; i++)
        {
            char c = char.ToUpperInvariant(uid[i]);
            if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')) normalized.Append(c);
        }
        return normalized.ToString();
    }

    private void OnDisable() => ClosePort();
    private void OnDestroy() => ClosePort();

    private void ClosePort()
    {
        if (serial == null) return;
        serial.Dispose();
        serial = null;
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private sealed class WindowsSerialPort : IDisposable
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint OpenExisting = 3;
        private const uint FileAttributeNormal = 0x80;
        private const uint PurgeRxClear = 0x08;
        private const uint PurgeTxClear = 0x04;
        private const int ErrorInvalidHandle = -1;
        private IntPtr handle;

        [StructLayout(LayoutKind.Sequential)]
        private struct Dcb
        {
            public uint Length;
            public uint BaudRate;
            public uint Flags;
            public ushort Reserved;
            public ushort XonLimit;
            public ushort XoffLimit;
            public byte ByteSize;
            public byte Parity;
            public byte StopBits;
            public sbyte XonChar;
            public sbyte XoffChar;
            public sbyte ErrorChar;
            public sbyte EofChar;
            public sbyte EvtChar;
            public ushort Reserved1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CommTimeouts
        {
            public uint ReadIntervalTimeout;
            public uint ReadTotalTimeoutMultiplier;
            public uint ReadTotalTimeoutConstant;
            public uint WriteTotalTimeoutMultiplier;
            public uint WriteTotalTimeoutConstant;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode,
            IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCommState(IntPtr file, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCommState(IntPtr file, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCommTimeouts(IntPtr file, ref CommTimeouts timeouts);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PurgeComm(IntPtr file, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ReadFile(IntPtr file, byte[] buffer, uint bytesToRead,
            out uint bytesRead, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool WriteFile(IntPtr file, byte[] buffer, uint bytesToWrite,
            out uint bytesWritten, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr file);

        public WindowsSerialPort(string portName, int baudRate)
        {
            string path = portName.StartsWith("\\\\.\\", StringComparison.Ordinal)
                ? portName
                : "\\\\.\\" + portName;
            handle = CreateFile(path, GenericRead | GenericWrite, 0, IntPtr.Zero,
                OpenExisting, FileAttributeNormal, IntPtr.Zero);
            if (handle == new IntPtr(ErrorInvalidHandle))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                Dcb dcb = new Dcb { Length = (uint)Marshal.SizeOf(typeof(Dcb)) };
                if (!GetCommState(handle, ref dcb)) throw new Win32Exception(Marshal.GetLastWin32Error());
                dcb.BaudRate = (uint)baudRate;
                dcb.Flags = 1u | (1u << 4) | (1u << 12); // Binary, DTR enabled, RTS enabled.
                dcb.ByteSize = 8;
                dcb.Parity = 0;
                dcb.StopBits = 0;
                if (!SetCommState(handle, ref dcb)) throw new Win32Exception(Marshal.GetLastWin32Error());

                CommTimeouts timeouts = new CommTimeouts { ReadTotalTimeoutConstant = 1 };
                if (!SetCommTimeouts(handle, ref timeouts)) throw new Win32Exception(Marshal.GetLastWin32Error());
                PurgeComm(handle, PurgeRxClear | PurgeTxClear);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public int Read(byte[] buffer)
        {
            if (handle == IntPtr.Zero) return 0;
            uint bytesRead;
            if (!ReadFile(handle, buffer, (uint)buffer.Length, out bytesRead, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return (int)bytesRead;
        }

        public void Write(string text)
        {
            if (handle == IntPtr.Zero) return;
            byte[] bytes = Encoding.ASCII.GetBytes(text);
            uint bytesWritten;
            if (!WriteFile(handle, bytes, (uint)bytes.Length, out bytesWritten, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        public void Dispose()
        {
            if (handle == IntPtr.Zero || handle == new IntPtr(ErrorInvalidHandle)) return;
            CloseHandle(handle);
            handle = IntPtr.Zero;
        }
    }
#endif
}
