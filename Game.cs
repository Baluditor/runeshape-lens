using System.Runtime.InteropServices;
using System.Text;

namespace RuneshapeLens;

internal readonly record struct Game(nint Window, Rectangle Bounds)
{
    internal static Game? Foreground() => FromWindow(Native.GetForegroundWindow());

    internal static Game? FromWindow(nint window)
    {
        var title = new StringBuilder(160);
        if (window == 0 || Native.GetWindowTextW(window, title, title.Capacity) == 0 ||
            !title.ToString().Trim().Equals("Path of Exile 2", StringComparison.OrdinalIgnoreCase)) return null;
        Point origin = default;
        if (!Native.GetClientRect(window, out var rect) || !Native.ClientToScreen(window, ref origin)
            || rect.Width < 600 || rect.Height < 400) return null;
        return new(window, new Rectangle(origin, rect.Size));
    }

    internal Bitmap Capture()
    {
        if (Foreground() != this) throw new InvalidOperationException("The game moved or lost focus.");
        var image = new Bitmap(Bounds.Width, Bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        try
        {
            using var g = Graphics.FromImage(image);
            g.CopyFromScreen(Bounds.Location, Point.Empty, Bounds.Size, CopyPixelOperation.SourceCopy);
            if (Foreground() != this)
                throw new InvalidOperationException("The game moved or lost focus.");
            return image;
        }
        catch { image.Dispose(); throw; }
    }
}

internal static class Native
{
    internal const int HotkeyId = 831, SingleId = 832, WM_HOTKEY = 0x312, WM_INPUT = 0xff;
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int GetWindowTextW(nint window, [Out] StringBuilder text, int length);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(nint window, out Rectangle rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(nint window, ref Point point);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(Keys key);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, Keys key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(nint window, int index);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();

    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        internal ushort Page, Usage;
        internal uint Flags;
        internal nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        internal uint Type, Size;
        internal nint Device, Param;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse
    {
        internal Header Header;
        internal uint Flags;
        internal ushort Buttons, Data;
        internal uint RawButtons;
        internal int X, Y;
        internal uint Extra;
    }

    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);
    [DllImport("user32.dll")] private static extern uint GetRawInputData(nint raw, uint command, out Mouse mouse, ref uint size, uint header);

    // Clicks and scrolling dismiss old results without consuming the input.
    internal static void WatchMouse(nint window)
    {
        var device = new Device { Page = 1, Usage = 2, Flags = window == 0 ? 1u : 0x100u, Target = window };
        RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>());
    }

    internal static bool Dismisses(nint raw)
    {
        uint size = (uint)Marshal.SizeOf<Mouse>();
        return GetRawInputData(raw, 0x10000003, out var mouse, ref size, (uint)Marshal.SizeOf<Header>()) != uint.MaxValue
            && mouse.Header.Type == 0 && (mouse.Buttons & 0x0C05) != 0;
    }
}
