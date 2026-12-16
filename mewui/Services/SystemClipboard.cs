using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Aprillz.MewUI;
using Aprillz.MewUI.Platform;

namespace Mean;

/// <summary>Запасная запись и чтение системного буфера X11, когда MewUI не находит xclip/xsel.</summary>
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
        // XSelectionRequestEvent
        [FieldOffset(32)] public IntPtr RequestOwner;
        [FieldOffset(40)] public IntPtr RequestRequestor;
        [FieldOffset(48)] public IntPtr RequestSelection;
        [FieldOffset(56)] public IntPtr RequestTarget;
        [FieldOffset(64)] public IntPtr RequestProperty;
        [FieldOffset(72)] public IntPtr RequestTime;
        // XSelectionEvent (SelectionNotify)
        [FieldOffset(32)] public IntPtr NotifyRequestor;
        [FieldOffset(40)] public IntPtr NotifySelection;
        [FieldOffset(48)] public IntPtr NotifyTarget;
        [FieldOffset(56)] public IntPtr NotifyProperty;
        [FieldOffset(64)] public IntPtr NotifyTime;
    }

    private static IntPtr _display;
    private static IntPtr _window;
    private static IntPtr _clipboardAtom;
    private static IntPtr _utf8Atom;
    private static IntPtr _textAtom;
    private static IntPtr _targetsAtom;
    private static IntPtr _stringAtom;
    private static IntPtr _propertyAtom;
    private static string _text = string.Empty;
    private static DispatcherTimer? _pump;

    public static IClipboardService Service { get; } = new ServiceAdapter();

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

    public static bool TryGetText(out string text)
    {
        text = string.Empty;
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

            var owner = XGetSelectionOwner(_display, _clipboardAtom);
            if (owner == IntPtr.Zero)
            {
                return false;
            }

            if (owner == _window)
            {
                text = _text;
                return text.Length > 0;
            }

            return RequestSelection(_utf8Atom, out text) ||
                RequestSelection(_stringAtom, out text);
        }
        catch
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool RequestSelection(IntPtr target, out string text)
    {
        text = string.Empty;
        XConvertSelection(_display, _clipboardAtom, target, _propertyAtom, _window, IntPtr.Zero);
        XFlush(_display);

        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 500)
        {
            while (XPending(_display) > 0)
            {
                if (XNextEvent(_display, out var ev) != 0)
                {
                    continue;
                }

                if (ev.Type == SelectionRequest)
                {
                    HandleRequest(ref ev);
                }
                else if (ev.Type == SelectionNotify &&
                    ev.NotifyRequestor == _window &&
                    ev.NotifySelection == _clipboardAtom)
                {
                    if (ev.NotifyProperty == IntPtr.Zero)
                    {
                        return false;
                    }

                    if (!ReadProperty(ev.NotifyProperty, out var bytes, out var format) || format != 8)
                    {
                        return false;
                    }

                    text = target == _stringAtom
                        ? Encoding.Latin1.GetString(bytes)
                        : Encoding.UTF8.GetString(bytes);
                    return text.Length > 0;
                }
            }

            Thread.Sleep(1);
        }

        return false;
    }

    private static bool ReadProperty(IntPtr property, out byte[] bytes, out int format)
    {
        bytes = [];
        format = 0;
        var status = XGetWindowProperty(
            _display, _window, property, 0, 1024 * 1024, 1, IntPtr.Zero,
            out _, out format, out var count, out _, out var data);
        if (status != 0 || data == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var length = (int)count;
            if (length <= 0)
            {
                return false;
            }

            bytes = new byte[length];
            Marshal.Copy(data, bytes, 0, length);
            return true;
        }
        finally
        {
            XFree(data);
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
        _window = XCreateSimpleWindow(display, root, 0, 0, 1, 1, 0, 0, 0);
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
        _propertyAtom = XInternAtom(display, "MEAN_CLIPBOARD", 0);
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
        var requestor = ev.RequestRequestor;
        var property = ev.RequestProperty != IntPtr.Zero ? ev.RequestProperty : ev.RequestTarget;
        var served = false;

        if (ev.RequestTarget == _targetsAtom)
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
        else if (ev.RequestTarget == _utf8Atom || ev.RequestTarget == _textAtom || ev.RequestTarget == _stringAtom)
        {
            var utf8 = ev.RequestTarget != _stringAtom;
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
            NotifyRequestor = requestor,
            NotifySelection = ev.RequestSelection,
            NotifyTarget = ev.RequestTarget,
            NotifyProperty = served ? property : IntPtr.Zero,
            NotifyTime = ev.RequestTime,
        };
        XSendEvent(_display, requestor, 0, IntPtr.Zero, ref notify);
        XFlush(_display);
    }

    private sealed class ServiceAdapter : IClipboardService
    {
        private static IClipboardService? Inner =>
            Application.IsRunning ? Application.Current.PlatformServices.Clipboard : null;

        public bool TrySetText(string text)
        {
            var written = Inner?.TrySetText(text) == true;
            return written || SystemClipboard.TrySetText(text);
        }

        public bool TryGetText(out string text)
        {
            if (SystemClipboard.TryGetText(out text))
            {
                return true;
            }

            return Inner?.TryGetText(out text) == true;
        }

        public bool HasText() => TryGetText(out _);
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
    private static extern IntPtr XGetSelectionOwner(IntPtr display, IntPtr selection);

    [DllImport("libX11.so.6")]
    private static extern int XSetSelectionOwner(IntPtr display, IntPtr selection, IntPtr owner, IntPtr time);

    [DllImport("libX11.so.6")]
    private static extern int XConvertSelection(
        IntPtr display,
        IntPtr selection,
        IntPtr target,
        IntPtr property,
        IntPtr requestor,
        IntPtr time);

    [DllImport("libX11.so.6")]
    private static extern int XGetWindowProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        long longOffset,
        long longLength,
        int delete,
        IntPtr requiredType,
        out IntPtr actualType,
        out int actualFormat,
        out IntPtr elements,
        out IntPtr bytesAfter,
        out IntPtr data);

    [DllImport("libX11.so.6")]
    private static extern int XFree(IntPtr data);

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
