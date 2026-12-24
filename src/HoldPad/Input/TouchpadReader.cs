using System.Buffers.Binary;
using System.Windows.Interop;
using static HoldPad.Native;

namespace HoldPad;

/// <summary>
/// Reads finger positions from every precision touchpad through Raw Input, which Microsoft documents
/// and which keeps working while other apps are in front.
/// </summary>
internal sealed unsafe class TouchpadReader : IDisposable
{
    private const ushort DigitizerPage = 0x0D, DesktopPage = 0x01, TouchpadUsage = 0x05;

    private readonly HwndSource window;
    private readonly Dictionary<nint, Touchpad?> touchpads = [];
    private byte[] buffer = new byte[1024];

    public TouchpadReader()
    {
        // Raw Input needs a window to report to. This one is never shown.
        window = new HwndSource(new HwndSourceParameters("HoldPad touchpad input") { WindowStyle = 0, Width = 0, Height = 0 });
        window.AddHook(OnMessage);
        RawInputDevice[] devices =
            [new() { UsagePage = DigitizerPage, Usage = TouchpadUsage, Flags = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, Window = window.Handle }];
        IsRegistered = RegisterRawInputDevices(devices, 1, sizeof(RawInputDevice));
        CountTouchpads();
    }

    public bool IsRegistered { get; }

    /// <summary>How many precision touchpads are connected.</summary>
    public int Count { get; private set; }

    /// <summary>Every finger on one touchpad, with a number for the touchpad. Empty when they have all lifted.</summary>
    public event Action<IReadOnlyList<PadTouch>, long>? Touched;

    public void Dispose() => window.Dispose();

    private nint OnMessage(nint handle, int message, nint w, nint l, ref bool handled)
    {
        if (message == WM_INPUT_DEVICE_CHANGE)
        {
            touchpads.Remove(l);
            CountTouchpads();
        }
        // Windows still has to see WM_INPUT afterwards to clean up, so it isn't marked as handled.
        if (message == WM_INPUT) Read(l);
        return 0;
    }

    private void CountTouchpads()
    {
        var count = 0;
        GetRawInputDeviceList(null, ref count, sizeof(RawInputDeviceListItem));
        var list = new RawInputDeviceListItem[count];
        count = count == 0 ? 0 : GetRawInputDeviceList(list, ref count, sizeof(RawInputDeviceListItem));
        Count = list.Take(Math.Max(count, 0)).Count(item => item.Type == RIM_TYPEHID && IsTouchpad(item.Device));
    }

    private static bool IsTouchpad(nint device)
    {
        // RID_DEVICE_INFO: size and type, then four numbers for vendor, product and version, then the usage page and usage.
        var info = stackalloc byte[32];
        *(int*)info = 32;
        var size = 32;
        return GetRawInputDeviceInfoW(device, RIDI_DEVICEINFO, info, ref size) > 0
            && *(ushort*)(info + 20) == DigitizerPage && *(ushort*)(info + 22) == TouchpadUsage;
    }

    private void Read(nint input)
    {
        var size = 0;
        GetRawInputData(input, RID_INPUT, null, ref size, sizeof(RawInputHeader));
        if (size <= sizeof(RawInputHeader) + 8) return;
        if (buffer.Length < size) buffer = new byte[size];

        fixed (byte* data = buffer)
        {
            if (GetRawInputData(input, RID_INPUT, data, ref size, sizeof(RawInputHeader)) != size) return;
            var header = (RawInputHeader*)data;
            if (header->Type != RIM_TYPEHID) return;

            if (!touchpads.TryGetValue(header->Device, out var touchpad))
                touchpads[header->Device] = touchpad = Touchpad.Open(ReadLayout(header->Device));
            if (touchpad == null) return;

            // After the header: the size of one report, how many there are, and the reports themselves.
            var reportSize = *(int*)(data + sizeof(RawInputHeader));
            var reports = *(int*)(data + sizeof(RawInputHeader) + 4);
            var report = data + sizeof(RawInputHeader) + 8;
            if (reportSize <= 0 || (long)reportSize * reports > size - sizeof(RawInputHeader) - 8) return;
            for (var i = 0; i < reports; i++, report += reportSize)
                if (touchpad.Read(report, reportSize) is { } touches) Touched?.Invoke(touches, header->Device);
        }
    }

    /// <summary>Asks Windows for its description of a touchpad's reports.</summary>
    private static byte[] ReadLayout(nint device)
    {
        var size = 0;
        GetRawInputDeviceInfoW(device, RIDI_PREPARSEDDATA, null, ref size);
        var layout = new byte[Math.Max(size, 0)];
        fixed (byte* data = layout)
            return size > 0 && GetRawInputDeviceInfoW(device, RIDI_PREPARSEDDATA, data, ref size) > 0 ? layout : [];
    }

    /// <summary>How one touchpad lays out its reports.</summary>
    internal sealed class Touchpad
    {
        private const ushort TipSwitch = 0x42, Confidence = 0x47, ContactId = 0x51, ContactCount = 0x54;
        private const ushort XAxis = 0x30, YAxis = 0x31;
        /// <summary>The size of HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS.</summary>
        private const int CapsSize = 72;

        /// <summary>One finger's place in a report.</summary>
        private sealed record Slot(ushort Link, int MinX, int MaxX, int MinY, int MaxY, bool HasConfidence);

        private readonly byte[] preparsed;
        private readonly List<Slot> slots;
        private readonly TouchFrames frames = new();

        private Touchpad(byte[] preparsed, List<Slot> slots)
        {
            this.preparsed = preparsed;
            this.slots = slots;
        }

        /// <summary>Returns null if this isn't a touchpad HoldPad can read.</summary>
        public static Touchpad? Open(byte[] preparsed)
        {
            if (preparsed.Length == 0) return null;
            fixed (byte* data = preparsed)
            {
                var caps = stackalloc byte[64];
                if (HidP_GetCaps(data, caps) != HIDP_STATUS_SUCCESS) return null;

                var buttons = ReadCaps(data, *(ushort*)(caps + 46), isValue: false);
                var values = ReadCaps(data, *(ushort*)(caps + 48), isValue: true);
                var slots = new List<Slot>();
                foreach (var contact in values.Where(v => v.Is(DigitizerPage, ContactId)).OrderBy(v => v.Link))
                {
                    var x = values.FirstOrDefault(v => v.Link == contact.Link && v.Is(DesktopPage, XAxis));
                    var y = values.FirstOrDefault(v => v.Link == contact.Link && v.Is(DesktopPage, YAxis));
                    if (x.Max <= x.Min || y.Max <= y.Min) continue;
                    var hasConfidence = buttons.Any(b => b.Link == contact.Link && b.Is(DigitizerPage, Confidence));
                    slots.Add(new Slot(contact.Link, x.Min, x.Max, y.Min, y.Max, hasConfidence));
                }
                return slots.Count > 0 ? new Touchpad(preparsed, slots) : null;
            }
        }

        /// <summary>The parts of HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS that matter here.</summary>
        private readonly record struct Field(ushort Page, ushort Link, ushort FirstUsage, ushort LastUsage, int Min, int Max)
        {
            public bool Is(ushort page, ushort usage) => Page == page && usage >= FirstUsage && usage <= LastUsage;
        }

        private static List<Field> ReadCaps(byte* preparsed, ushort count, bool isValue)
        {
            var fields = new List<Field>();
            if (count == 0) return fields;
            var caps = new byte[count * CapsSize];
            fixed (byte* data = caps)
            {
                var status = isValue
                    ? HidP_GetValueCaps(HidInput, data, ref count, preparsed)
                    : HidP_GetButtonCaps(HidInput, data, ref count, preparsed);
                if (status != HIDP_STATUS_SUCCESS) return fields;
            }
            for (var i = 0; i < count; i++)
            {
                var cap = caps.AsSpan(i * CapsSize, CapsSize);
                var isRange = cap[12] != 0;
                var first = BinaryPrimitives.ReadUInt16LittleEndian(cap[56..]);
                fields.Add(new Field(
                    BinaryPrimitives.ReadUInt16LittleEndian(cap),
                    BinaryPrimitives.ReadUInt16LittleEndian(cap[6..]),
                    first,
                    isRange ? BinaryPrimitives.ReadUInt16LittleEndian(cap[58..]) : first,
                    BinaryPrimitives.ReadInt32LittleEndian(cap[40..]),
                    BinaryPrimitives.ReadInt32LittleEndian(cap[44..])));
            }
            return fields;
        }

        /// <summary>Returns every finger once a frame is complete, or null until then.</summary>
        public IReadOnlyList<PadTouch>? Read(byte* report, int length)
        {
            fixed (byte* data = preparsed)
            {
                if (HidP_GetUsageValue(HidInput, DigitizerPage, 0, ContactCount, out var count, data, report, length) != HIDP_STATUS_SUCCESS)
                    return null;

                var contacts = new List<TouchContact>(slots.Count);
                var usages = stackalloc ushort[16];
                foreach (var slot in slots)
                {
                    if (HidP_GetUsageValue(HidInput, DigitizerPage, slot.Link, ContactId, out var id, data, report, length) != HIDP_STATUS_SUCCESS
                        || HidP_GetUsageValue(HidInput, DesktopPage, slot.Link, XAxis, out var x, data, report, length) != HIDP_STATUS_SUCCESS
                        || HidP_GetUsageValue(HidInput, DesktopPage, slot.Link, YAxis, out var y, data, report, length) != HIDP_STATUS_SUCCESS)
                        continue;

                    var pressed = 16;
                    if (HidP_GetUsages(HidInput, DigitizerPage, slot.Link, usages, ref pressed, data, report, length) != HIDP_STATUS_SUCCESS)
                        pressed = 0;
                    var on = new ReadOnlySpan<ushort>(usages, pressed);
                    // A touchpad that rates its contacts leaves this off for a resting palm.
                    var isFinger = !slot.HasConfidence || on.Contains(Confidence);
                    contacts.Add(new TouchContact(id,
                        Math.Clamp((x - slot.MinX) / (double)(slot.MaxX - slot.MinX), 0, 1),
                        Math.Clamp((y - slot.MinY) / (double)(slot.MaxY - slot.MinY), 0, 1),
                        isFinger && on.Contains(TipSwitch)));
                }
                return frames.Add(count, contacts);
            }
        }
    }
}
