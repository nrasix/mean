using System.Numerics;
using System.Reflection;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Rendering;
using Aprillz.MewUI.Text;

namespace Mean;

public static class Palette
{
    public static readonly Color Canvas = Color.FromRgb(5, 5, 6);
    public static readonly Color Surface = Color.FromRgb(8, 8, 10);
    public static readonly Color Raised = Color.FromRgb(14, 14, 17);
    public static readonly Color Modal = Color.FromRgb(11, 11, 13);
    public static readonly Color Ink = Color.FromRgb(245, 245, 247);
    public static readonly Color Muted = Color.FromRgb(184, 184, 190);
    public static readonly Color Faint = Color.FromRgb(139, 139, 147);
    public static readonly Color Line = White(0.10);
    public static readonly Color LineStrong = White(0.18);

    public static readonly Color Zinc100 = Color.FromRgb(244, 244, 245);
    public static readonly Color Zinc200 = Color.FromRgb(228, 228, 231);
    public static readonly Color Zinc300 = Color.FromRgb(212, 212, 216);
    public static readonly Color Zinc400 = Color.FromRgb(161, 161, 170);
    public static readonly Color Zinc500 = Color.FromRgb(113, 113, 122);
    public static readonly Color Zinc600 = Color.FromRgb(82, 82, 91);
    public static readonly Color Zinc700 = Color.FromRgb(63, 63, 70);

    public static readonly Color ErrorBg = Color.FromArgb(15, 239, 68, 68);
    public static readonly Color ErrorBorder = Color.FromArgb(51, 239, 68, 68);
    public static readonly Color ErrorText = Color.FromArgb(230, 254, 202, 202);
    public static readonly Color ErrorTextHover = Color.FromRgb(254, 226, 226);
    public static readonly Color ErrorTextMuted = Color.FromArgb(179, 254, 202, 202);

    public static Color White(double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), 255, 255, 255);

    public static Color Black(double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), 0, 0, 0);

    public static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B);
}

public static class Colors
{
    public static readonly Color White = Color.FromRgb(255, 255, 255);
    public static readonly Color Black = Color.FromRgb(0, 0, 0);
}

public static class Fonts
{
    private static readonly List<FontResource> Resources = [];

    public static string Sans { get; private set; } = "Inter";
    public static string Mono { get; private set; } = "Geist Mono";

    public static void Register()
    {
        if (Resources.Count > 0)
        {
            return;
        }

        RegisterResource("Mean.Assets.Fonts.Inter.ttf", "Inter", value => Sans = value);
        RegisterResource("Mean.Assets.Fonts.Inter-Medium.ttf", "Inter", _ => { });
        RegisterResource("Mean.Assets.Fonts.Inter-SemiBold.ttf", "Inter", _ => { });
        RegisterResource("Mean.Assets.Fonts.GeistMono.ttf", "Geist Mono", value => Mono = value);
    }

    private static void RegisterResource(string resourceName, string fallback, Action<string> assign)
    {
        using var stream = typeof(Fonts).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            assign(fallback);
            return;
        }

        var resource = FontResources.Register(stream, ".ttf", fallback);
        Resources.Add(resource);
        assign(string.IsNullOrWhiteSpace(resource.FontFamily) ? fallback : resource.FontFamily);
    }
}

public static class Icons
{
    public const string ArrowLeftRight = "M8 3 4 7l4 4 M4 7h16 M16 21l4-4-4-4 M20 17H4";
    public const string Globe = "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20z M2 12h20 M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z";
    public const string Loader = "M21 12a9 9 0 1 1-6.219-8.56";
    public const string Settings = "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z M15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0z";
    public const string X = "M18 6 6 18 M6 6l12 12";
    public const string Copy = "M8 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V10a2 2 0 0 1 2-2z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2";
    public const string Volume2 = "M11 5 6 9H2v6h4l5 4V5z M15.54 8.46a5 5 0 0 1 0 7.07 M19.07 4.93a10 10 0 0 1 0 14.14";
    public const string Square = "M5 5h14v14H5z";
    public const string RotateCcw = "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5";
    public const string Languages = "m5 8 6 6 M4 14l6-6 2-3 M2 5h12 M7 2h1 M22 22l-5-10-5 10 M14 18h6";
    public const string ChevronDown = "m6 9 6 6 6-6";
    public const string Check = "M20 6 9 17l-5-5";
    public const string Keyboard = "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M6 8h.01 M10 8h.01 M14 8h.01 M18 8h.01 M8 12h.01 M12 12h.01 M16 12h.01 M7 16h10";
    public const string Scissors = "M6 9a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M6 21a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M20 4 8.12 15.88 M14.47 14.48 20 20 M8.12 8.12 12 12";
    public const string ClipboardPaste = "M15 2H9a1 1 0 0 0-1 1v2a1 1 0 0 0 1 1h6a1 1 0 0 0 1-1V3a1 1 0 0 0-1-1z M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-2 M16 4h2a2 2 0 0 1 2 2v4 M9 14h6 M12 11v6";
    public const string TextSelect = "M5 3a2 2 0 0 0-2 2 M19 3a2 2 0 0 1 2 2 M21 19a2 2 0 0 1-2 2 M5 21a2 2 0 0 1-2-2 M9 3h1 M9 21h1 M14 3h1 M14 21h1 M19 9v1 M19 14v1 M3 9v1 M3 14v1 M7 12h10 M12 7v10";
}

public static class Draw
{
    private static readonly Dictionary<string, PathGeometry> SvgCache = [];
    private static readonly StrokeStyle RoundStroke = new()
    {
        LineCap = StrokeLineCap.Round,
        LineJoin = StrokeLineJoin.Round,
        MiterLimit = 10,
    };

    public static ITextLayout Layout(
        string text,
        double size,
        FontWeight weight,
        bool mono,
        double letterSpacing,
        double maxWidth,
        TextWrapping wrapping,
        TextAlignment alignment,
        uint dpi,
        TextTrimming trimming,
        double? lineHeight)
    {
        var style = new TextRunStyle(mono ? Fonts.Mono : Fonts.Sans, size, weight);
        var request = new TextLayoutRequest
        {
            Text = (text ?? string.Empty).AsMemory(),
            Dpi = dpi,
            DefaultStyle = style,
            Paragraph = new TextParagraphStyle
            {
                MaxWidth = double.IsFinite(maxWidth) ? Math.Max(0, maxWidth) : double.PositiveInfinity,
                MaxHeight = double.PositiveInfinity,
                Wrapping = wrapping,
                Alignment = alignment,
                Trimming = trimming,
                LetterSpacing = letterSpacing,
                LineHeight = lineHeight,
            },
        };
        return Application.Current.GraphicsFactory.TextEngine.GetOrCreateLayout(
            request,
            TextLayoutCachePolicy.Content);
    }

    public static Size Measure(
        string text,
        double size,
        FontWeight weight = FontWeight.Normal,
        bool mono = false,
        double letterSpacing = 0,
        double maxWidth = double.PositiveInfinity,
        TextWrapping wrapping = TextWrapping.NoWrap,
        TextTrimming trimming = TextTrimming.None,
        uint dpi = 96,
        double? lineHeight = null)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Size.Empty;
        }

        return Layout(text, size, weight, mono, letterSpacing, maxWidth, wrapping,
            TextAlignment.Left, dpi, trimming, lineHeight).MeasuredSize;
    }

    public static void Text(
        IGraphicsContext context,
        string text,
        Rect rect,
        double size,
        Color color,
        FontWeight weight = FontWeight.Normal,
        bool mono = false,
        TextAlignment horizontal = TextAlignment.Left,
        TextAlignment vertical = TextAlignment.Center,
        double letterSpacing = 0,
        TextWrapping wrapping = TextWrapping.NoWrap,
        TextTrimming trimming = TextTrimming.None,
        uint dpi = 96,
        double? lineHeight = null)
    {
        if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        double maxWidth = wrapping == TextWrapping.NoWrap ? double.PositiveInfinity : rect.Width;
        var layout = Layout(text, size, weight, mono, letterSpacing, maxWidth, wrapping,
            horizontal, dpi, trimming, lineHeight);
        var measured = layout.MeasuredSize;

        double x = rect.X;
        if (wrapping == TextWrapping.NoWrap)
        {
            x += horizontal switch
            {
                TextAlignment.Center => Math.Max(0, (rect.Width - measured.Width) / 2),
                TextAlignment.Right => Math.Max(0, rect.Width - measured.Width),
                _ => 0,
            };
        }

        double y = rect.Y + vertical switch
        {
            TextAlignment.Center => Math.Max(0, (rect.Height - layout.ContentHeight) / 2),
            TextAlignment.Bottom => Math.Max(0, rect.Height - layout.ContentHeight),
            _ => 0,
        };

        var options = new TextDrawOptions(color);
        bool needsClip = measured.Width > rect.Width + 0.5 || layout.ContentHeight > rect.Height + 0.5;
        if (needsClip)
        {
            context.Save();
            context.SetClip(rect);
            context.Text.Draw(layout, new Point(x, y), in options);
            context.Restore();
        }
        else
        {
            context.Text.Draw(layout, new Point(x, y), in options);
        }
    }

    public static void RoundedBorder(
        IGraphicsContext context,
        Rect rect,
        double radius,
        Color color,
        double thickness = 1)
    {
        double inset = thickness / 2;
        var inner = new Rect(
            rect.X + inset,
            rect.Y + inset,
            Math.Max(0, rect.Width - thickness),
            Math.Max(0, rect.Height - thickness));
        context.DrawRoundedRectangle(
            inner,
            Math.Max(0, radius - inset),
            Math.Max(0, radius - inset),
            color,
            thickness);
    }

    public static void Icon(
        IGraphicsContext context,
        string pathData,
        Rect box,
        Color color,
        double strokeWidth = 1.8,
        bool fill = false)
    {
        if (!SvgCache.TryGetValue(pathData, out var geometry))
        {
            geometry = PathGeometry.Parse(pathData);
            SvgCache[pathData] = geometry;
        }

        double scale = Math.Min(box.Width, box.Height) / 24.0;
        var matrix = Matrix3x2.CreateScale((float)scale)
            * Matrix3x2.CreateTranslation((float)box.X, (float)box.Y);
        var transformed = geometry.Transform(matrix);

        if (fill)
        {
            context.FillPath(transformed, color);
        }

        double thickness = Math.Max(0.8, strokeWidth * scale);
        var pen = new Pen(new SolidColorBrush(color), thickness, RoundStroke);
        context.DrawPath(transformed, pen);
    }

    public static void IconCentered(
        IGraphicsContext context,
        string pathData,
        Rect area,
        double iconSize,
        Color color,
        double strokeWidth = 1.8,
        bool fill = false)
    {
        var box = new Rect(
            area.X + (area.Width - iconSize) / 2,
            area.Y + (area.Height - iconSize) / 2,
            iconSize,
            iconSize);
        Icon(context, pathData, box, color, strokeWidth, fill);
    }
}

public static class Ui
{
    public static TextBlock Text(
        string text,
        double size,
        Color color,
        bool mono = false,
        FontWeight weight = FontWeight.Normal,
        TextWrapping wrap = TextWrapping.NoWrap,
        TextTrimming trimming = TextTrimming.None,
        TextAlignment alignment = TextAlignment.Left,
        double letterSpacing = 0,
        double lineHeight = 0)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = mono ? Fonts.Mono : Fonts.Sans,
            FontSize = size,
            FontWeight = weight,
            Foreground = color,
            TextWrapping = wrap,
            TextTrimming = trimming,
            TextAlignment = alignment,
            LetterSpacing = letterSpacing,
        };
        if (lineHeight > 0)
        {
            block.LineHeight = TextLineHeight.Relative(lineHeight);
        }

        return block;
    }

    public static void SetText(TextBlock block, string text)
    {
        block.Text = text;
    }
}
