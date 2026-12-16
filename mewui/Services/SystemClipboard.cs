using System.Runtime.InteropServices;
using System.Text;
using Aprillz.MewUI;

namespace Mean;

/// <summary>Запасная запись в системный буфер X11, когда MewUI не находит xclip/xsel.</summary>
internal static class SystemClipboard
{
    private const int SelectionRequest = 30;
    private const int SelectionNotify = 31;
    private const int PropModeReplace = 0;
    private const int XaAtom = 4;

    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct XEvent
    {
        [FieldOffset(0)] public int Type;
        [FieldOffset(16)] public int SendEvent;
        [FieldOffset(24)] public IntPtr Display;
        [FieldOffset(32)] public IntPtr Owner;
        [FieldOffset(40)] public IntPtr Requestor;
        [FieldOffset(48)] public IntPtr Selection;
        [FieldOffset(56)] public IntPtr Target;
        [FieldOffset(64)] public IntPtr Property;
        [FieldOffset(72)] public IntPtr Time;
    }

    private static IntPtr _display;
    private static IntPtr _window;
    private static IntPtr _clipboardAtom;
    private static IntPtr _utf8Atom;
    private static IntPtr _textAtom;
    private static IntPtr _targetsAtom;
    private static IntPtr _stringAtom;
    private static string _text = string.Empty;
    private static DispatcherTimer? _pump;

    public static bool TrySetText(string text)
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        try
        {
            if (!EnsureX11())
            {
                return false;
            }

            _text = text ?? string.Empty;
            var owned = XSetSelectionOwner(_display, _clipboardAtom, _window, IntPtr.Zero);
            XFlush(_display);
            return owned != 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool EnsureX11()
    {
        if (_display != IntPtr.Zero)
        {
            return true;
        }

        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return false;
        }

        var root = XDefaultRootWindow(display);
        _window = XCreateSimpleWindow(display, root, 0, 0, 1, 1, 0, IntPtr.Zero, IntPtr.Zero);
        if (_window == IntPtr.Zero)
        {
            XCloseDisplay(display);
            return false;
        }

        _clipboardAtom = XInternAtom(display, "CLIPBOARD", 0);
        _utf8Atom = XInternAtom(display, "UTF8_STRING", 0);
        _textAtom = XInternAtom(display, "TEXT", 0);
        _targetsAtom = XInternAtom(display, "TARGETS", 0);
        _stringAtom = XInternAtom(display, "STRING", 0);
        _display = display;

        _pump = new DispatcherTimer(TimeSpan.FromMilliseconds(10));
        _pump.Tick += Pump;
        _pump.Start();
        return true;
    }

    private static void Pump()
    {
        while (_display != IntPtr.Zero && XPending(_display) > 0)
        {
            if (XNextEvent(_display, out var ev) == 0 && ev.Type == SelectionRequest)
            {
                HandleRequest(ref ev);
            }
        }
    }

    private static void HandleRequest(ref XEvent ev)
    {
        var requestor = ev.Requestor;
        var property = ev.Property != IntPtr.Zero ? ev.Property : ev.Target;
        var served = false;

        if (ev.Target == _targetsAtom)
        {
            IntPtr[] atoms = [_targetsAtom, _utf8Atom, _textAtom, _stringAtom];
            var ptr = Marshal.AllocHGlobal(atoms.Length * IntPtr.Size);
            try
            {
                for (var i = 0; i < atoms.Length; i++)
                {
                    Marshal.WriteIntPtr(ptr, i * IntPtr.Size, atoms[i]);
                }

                XChangeProperty(_display, requestor, property, XaAtom, 32, PropModeReplace, ptr, atoms.Length);
                served = true;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        else if (ev.Target == _utf8Atom || ev.Target == _textAtom || ev.Target == _stringAtom)
        {
            var utf8 = ev.Target != _stringAtom;
            var bytes = utf8 ? Encoding.UTF8.GetBytes(_text) : Encoding.Latin1.GetBytes(_text);
            var type = utf8 ? _utf8Atom : _stringAtom;
            var ptr = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
            try
            {
                if (bytes.Length > 0)
                {
                    Marshal.Copy(bytes, 0, ptr, bytes.Length);
                }

                XChangeProperty(_display, requestor, property, type, 8, PropModeReplace, ptr, bytes.Length);
                served = true;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        var notify = new XEvent
        {
            Type = SelectionNotify,
            Display = _display,
            Requestor = requestor,
            Selection = ev.Selection,
            Target = ev.Target,
            Property = served ? property : IntPtr.Zero,
            Time = ev.Time,
        };
        XSendEvent(_display, requestor, 0, IntPtr.Zero, ref notify);
        XFlush(_display);
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XCreateSimpleWindow(
        IntPtr display,
        IntPtr parent,
        int x,
        int y,
        uint width,
        uint height,
        uint borderWidth,
        IntPtr border,
        IntPtr background);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XInternAtom(IntPtr display, string name, int onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern int XSetSelectionOwner(IntPtr display, IntPtr selection, IntPtr owner, IntPtr time);

    [DllImport("libX11.so.6")]
    private static extern int XPending(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XNextEvent(IntPtr display, out XEvent ev);

    [DllImport("libX11.so.6")]
    private static extern int XChangeProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        IntPtr type,
        int format,
        int mode,
        IntPtr data,
        int elements);

    [DllImport("libX11.so.6")]
    private static extern int XSendEvent(IntPtr display, IntPtr window, int propagate, IntPtr eventMask, ref XEvent ev);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(IntPtr display);
}
