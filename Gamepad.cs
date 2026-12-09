using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GameLauncher;

/// <summary>
/// دعم يد التحكم:
/// • Xbox (وأي يد XInput)
/// • PlayStation DualSense (PS5) و DualShock 4 (PS4) مباشرة عبر USB أو بلوتوث — بدون برامج إضافية.
/// </summary>
public class Gamepad : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct XInputGamepad { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)]
    struct XInputState { public uint Packet; public XInputGamepad Pad; }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int Get14(int i, out XInputState s);
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")] static extern int Get910(int i, out XInputState s);
    // نسخة مخفية من XInputGetState تقرأ زر Xbox (Guide) كمان
    [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern int GetEx(int i, out XInputState s);
    [StructLayout(LayoutKind.Sequential)] struct BatteryInfo { public byte Type, Level; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int i, byte devType, out BatteryInfo b);
    bool noEx;
    DateTime nextBattery;
    string xBattery = "";

    public const ushort Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, Start = 0x10, Back = 0x20,
        LB = 0x100, RB = 0x200, Guide = 0x400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    public event Action<ushort>? Pressed;
    /// <summary>زر PS أو زر Xbox: يشتغل حتى لو البرنامج بالخلفية.</summary>
    public event Action? GuidePressed;
    public string Connected => xConnected >= 0 ? "Xbox" : PsPad.Name ?? "";

    /// <summary>نص البطارية مثل "80%" أو "⚡ 60%" (فاضي إذا ما نعرف).</summary>
    public string Battery
    {
        get
        {
            if (xConnected >= 0) return xBattery;
            if (PsPad.Name == null || PsPad.Battery < 0) return "";
            return (PsPad.Charging ? "⚡ " : "") + PsPad.Battery + "%";
        }
    }

    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    ushort prev;
    DateTime repeatAt, nextScan;
    bool use910, xDead;
    int xConnected = -1;

    public Gamepad()
    {
        PsPad.Start();
        timer.Tick += (_, _) => Poll();
        timer.Start();
    }

    bool XRead(int i, out XInputState s)
    {
        s = default;
        if (xDead) return false;
        try
        {
            if (!use910 && !noEx)
            {
                try { return GetEx(i, out s) == 0; }
                catch (EntryPointNotFoundException) { noEx = true; }
            }
            return (use910 ? Get910(i, out s) : Get14(i, out s)) == 0;
        }
        catch (DllNotFoundException)
        {
            if (use910) { xDead = true; return false; }
            use910 = true;
            return XRead(i, out s);
        }
        catch { xDead = true; return false; }
    }

    ushort XButtons()
    {
        if (xConnected < 0)
        {
            if (DateTime.Now < nextScan) return 0;
            nextScan = DateTime.Now.AddSeconds(2);
            for (int i = 0; i < 4; i++) if (XRead(i, out _)) { xConnected = i; break; }
            if (xConnected < 0) return 0;
        }
        if (!XRead(xConnected, out var st)) { xConnected = -1; xBattery = ""; return 0; }
        ushort b = st.Pad.Buttons;
        if (DateTime.Now >= nextBattery && !use910)
        {
            nextBattery = DateTime.Now.AddSeconds(10);
            try
            {
                if (XInputGetBatteryInformation(xConnected, 0, out var bi) == 0)
                    xBattery = bi.Type switch
                    {
                        1 => "",                                  // سلك
                        2 or 3 => new[] { "فاضية", "منخفضة", "متوسطة", "ممتلئة" }[Math.Min(3, (int)bi.Level)],
                        _ => "",
                    };
            }
            catch { xBattery = ""; }
        }
        const short dz = 16000;
        if (st.Pad.LX < -dz) b |= Left;
        if (st.Pad.LX > dz) b |= Right;
        if (st.Pad.LY > dz) b |= Up;
        if (st.Pad.LY < -dz) b |= Down;
        return b;
    }

    void Poll()
    {
        ushort b = (ushort)(XButtons() | PsPad.Buttons);
        ushort newly = (ushort)(b & ~prev);
        if ((newly & Guide) != 0) GuidePressed?.Invoke();

        if (Form.ActiveForm is not MainForm) { prev = b; return; }

        const ushort dirs = Up | Down | Left | Right;
        foreach (ushort bit in new ushort[] { Up, Down, Left, Right, Start, Back, LB, RB, A, B, X, Y })
            if ((newly & bit) != 0) Pressed?.Invoke(bit);

        if ((newly & dirs) != 0) repeatAt = DateTime.Now.AddMilliseconds(380);
        else if ((b & dirs) != 0 && DateTime.Now >= repeatAt)
        {
            repeatAt = DateTime.Now.AddMilliseconds(110);
            foreach (ushort bit in new ushort[] { Up, Down, Left, Right })
                if ((b & bit) != 0) Pressed?.Invoke(bit);
        }
        prev = b;
    }

    public void Dispose() => timer.Dispose();
}

/// <summary>قراءة يد PlayStation مباشرة عبر HID.</summary>
static class PsPad
{
    static volatile int buttons;
    public static ushort Buttons => (ushort)buttons;
    public static volatile string? Name;
    public static volatile int Battery = -1;
    public static volatile bool Charging;

    static readonly HashSet<ushort> Ds4 = new() { 0x05C4, 0x09CC, 0x0BA0 };
    static readonly HashSet<ushort> Ds5 = new() { 0x0CE6, 0x0DF2 };

    public static void Start()
    {
        var t = new Thread(Loop) { IsBackground = true, Name = "PsPad" };
        t.Start();
    }

    static void Loop()
    {
        while (true)
        {
            try
            {
                var dev = Find();
                if (dev != null) Read(dev.Value);
            }
            catch { }
            buttons = 0;
            Name = null;
            Battery = -1;
            Thread.Sleep(2000);
        }
    }

    static void Read((string path, bool ds5, int len) dev)
    {
        using var h = Open(dev.path);
        if (h == null) return;
        using var fs = new FileStream(h, FileAccess.Read, 1, false);
        Name = dev.ds5 ? "DualSense" : "DualShock 4";
        var buf = new byte[Math.Max(dev.len, 64)];
        bool bt = dev.ds5 && dev.len != 64;
        while (true)
        {
            int n = fs.Read(buf, 0, dev.len);
            if (n <= 0) return;
            buttons = Parse(buf, n, dev.ds5, bt);
        }
    }

    static int Parse(byte[] b, int n, bool ds5, bool bt)
    {
        int lx, ly, bb;   // مواقع: العصا اليسرى والأزرار
        byte id = b[0];
        if (ds5)
        {
            if (id == 0x31) { lx = 2; ly = 3; bb = 9; }       // بلوتوث (كامل)
            else if (id == 0x01 && !bt) { lx = 1; ly = 2; bb = 8; } // USB
            else if (id == 0x01) { lx = 1; ly = 2; bb = 5; }  // بلوتوث (مختصر)
            else return buttons;
        }
        else
        {
            if (id == 0x11) { lx = 3; ly = 4; bb = 7; }       // بلوتوث (كامل)
            else if (id == 0x01) { lx = 1; ly = 2; bb = 5; }
            else return buttons;
        }
        if (bb + 1 >= n) return buttons;

        int r = 0;
        int hat = b[bb] & 0x0F;
        if (hat is 0 or 1 or 7) r |= Gamepad.Up;
        if (hat is 1 or 2 or 3) r |= Gamepad.Right;
        if (hat is 3 or 4 or 5) r |= Gamepad.Down;
        if (hat is 5 or 6 or 7) r |= Gamepad.Left;
        if ((b[bb] & 0x10) != 0) r |= Gamepad.X;  // □
        if ((b[bb] & 0x20) != 0) r |= Gamepad.A;  // ✕
        if ((b[bb] & 0x40) != 0) r |= Gamepad.B;  // ○
        if ((b[bb] & 0x80) != 0) r |= Gamepad.Y;  // △
        byte b2 = b[bb + 1];
        if ((b2 & 0x01) != 0) r |= Gamepad.LB;    // L1
        if ((b2 & 0x02) != 0) r |= Gamepad.RB;    // R1
        if ((b2 & 0x10) != 0) r |= Gamepad.Back;  // Share / Create
        if ((b2 & 0x20) != 0) r |= Gamepad.Start; // Options
        if (bb + 2 < n && (b[bb + 2] & 0x01) != 0) r |= Gamepad.Guide;   // زر PS

        // البطارية: DualSense بعد الأزرار بـ 45 بايت، و DualShock 4 بـ 25 (تقرير كامل فقط)
        bool full = !ds5 || id == 0x31 || !bt;
        int bi = bb + (ds5 ? 45 : 25);
        if (full && bi < n)
        {
            int v = b[bi], lvl = v & 0x0F;
            if (ds5) { Battery = Math.Min(100, lvl * 10 + 5); Charging = (v >> 4) == 1; }
            else { bool cable = (v & 0x10) != 0; Battery = Math.Min(100, lvl * 10); Charging = cable && lvl < 11; }
        }
        if (b[lx] < 50) r |= Gamepad.Left;
        if (b[lx] > 205) r |= Gamepad.Right;
        if (b[ly] < 50) r |= Gamepad.Up;
        if (b[ly] > 205) r |= Gamepad.Down;
        return r;
    }

    // ------------------------------------------------------------------ Win32 HID
    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid ClassGuid; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, Version; }
    [StructLayout(LayoutKind.Sequential)]
    struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
    }

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS caps);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwnd, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid g, int idx, ref SP_DEVICE_INTERFACE_DATA d);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int required, IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

    static SafeFileHandle? Open(string path)
    {
        foreach (var access in new uint[] { 0xC0000000, 0x80000000 })
        {
            var h = CreateFile(path, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (!h.IsInvalid) return h;
            h.Dispose();
        }
        return null;
    }

    static (string path, bool ds5, int len)? Find()
    {
        HidD_GetHidGuid(out var guid);
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, 0x12); // PRESENT | DEVICEINTERFACE
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return null;
        try
        {
            for (int i = 0; ; i++)
            {
                var d = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref d)) break;
                SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out int req, IntPtr.Zero);
                if (req <= 0) continue;
                var mem = Marshal.AllocHGlobal(req);
                string path;
                try
                {
                    Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref d, mem, req, out _, IntPtr.Zero)) continue;
                    path = Marshal.PtrToStringUni(mem + 4) ?? "";
                }
                finally { Marshal.FreeHGlobal(mem); }
                if (!path.Contains("vid_054c", StringComparison.OrdinalIgnoreCase)) continue;

                using var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); // استعلام فقط
                if (h.IsInvalid) continue;
                var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                if (!HidD_GetAttributes(h, ref attr) || attr.VendorID != 0x054C) continue;
                bool ds5 = Ds5.Contains(attr.ProductID);
                if (!ds5 && !Ds4.Contains(attr.ProductID)) continue;
                int len = 64;
                if (HidD_GetPreparsedData(h, out var pp))
                {
                    var caps = new HIDP_CAPS { Rest = new ushort[27] };
                    if (HidP_GetCaps(pp, ref caps) == 0x00110000) len = caps.InputReportByteLength; // HIDP_STATUS_SUCCESS
                    HidD_FreePreparsedData(pp);
                }
                if (len < 10) continue;
                return (path, ds5, len);
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return null;
    }
}
