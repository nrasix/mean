using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Input;
using Aprillz.MewUI.Rendering;
using Aprillz.MewUI.Text;

namespace Mean;

public sealed partial class AppView
{
    private Rect[] _chipRects = [];
    private int[] _chipIndices = [];

    private ITextLayout? _translationLayout;
    private Point _translationOrigin;
    private Rect _translationTextRect = Rect.Empty;
    private int _translationSelectionAnchor = -1;
    private int _translationSelectionStart = -1;
    private int _translationSelectionEnd = -1;
    private bool _translationSelecting;

    private bool HasTranslationSelection =>
        _translationSelectionStart >= 0 && _translationSelectionEnd > _translationSelectionStart;

    private (int Start, int Length) TranslationSelection
    {
        get
        {
            if (!HasTranslationSelection || _result is null)
            {
                return (0, 0);
            }

            var end = Math.Min(_translationSelectionEnd, _result.TranslatedText.Length);
            var start = Math.Clamp(_translationSelectionStart, 0, end);
            return (start, Math.Max(0, end - start));
        }
    }

    private string GetSelectedTranslation()
    {
        if (_result is null || !HasTranslationSelection)
        {
            return string.Empty;
        }

        var (start, length) = TranslationSelection;
        return length > 0 ? _result.TranslatedText.Substring(start, length) : string.Empty;
    }

    private void ClearTranslationSelection()
    {
        _translationSelectionAnchor = -1;
        _translationSelectionStart = -1;
        _translationSelectionEnd = -1;
        _translationSelecting = false;
    }

    private void SelectAllTranslation()
    {
        if (_result is null)
        {
            return;
        }

        _translationSelectionAnchor = 0;
        _translationSelectionStart = 0;
        _translationSelectionEnd = _result.TranslatedText.Length;
        _translationSelecting = false;
        InvalidateVisual();
    }

    private int HitTestTranslation(Point p)
    {
        if (_translationLayout is null || _result is null || _translationTextRect.IsEmpty)
        {
            return -1;
        }

        var local = new Point(
            Math.Clamp(p.X - _translationOrigin.X, 0, _translationTextRect.Width),
            Math.Clamp(p.Y - _translationOrigin.Y, 0, _translationTextRect.Height));
        var hit = _translationLayout.HitTestPoint(local);
        return Math.Clamp(hit.InsertionIndex, 0, _result.TranslatedText.Length);
    }

    private void BeginTranslationSelection(Point p)
    {
        var index = HitTestTranslation(p);
        if (index < 0)
        {
            return;
        }

        _translationSelectionAnchor = index;
        _translationSelectionStart = index;
        _translationSelectionEnd = index;
        _translationSelecting = true;
    }

    private void UpdateTranslationSelection(Point p)
    {
        if (!_translationSelecting || _translationSelectionAnchor < 0)
        {
            return;
        }

        var index = HitTestTranslation(p);
        if (index < 0)
        {
            return;
        }

        _translationSelectionStart = Math.Min(_translationSelectionAnchor, index);
        _translationSelectionEnd = Math.Max(_translationSelectionAnchor, index);
        InvalidateVisual();
    }

    private void CopyTranslation(bool hideAfter)
    {
        if (_result is null)
        {
            return;
        }

        var selected = GetSelectedTranslation();
        CopyText(selected.Length > 0 ? selected : _result.TranslatedText, hideAfter);
    }

    private void DrawResultPanel(IGraphicsContext context)
    {
        _translationLayout = null;
        _translationTextRect = Rect.Empty;
        var dpi = Dpi;
        Draw.Text(context, "ПЕРЕВОД", new Rect(ResultContentX, ContentY, 150, HeaderHeight),
            10, Palette.Zinc400, weight: FontWeight.Medium, mono: true, letterSpacing: 1.6, dpi: dpi);

        if (_isLoading)
        {
            DrawSpinner(context, new Point(WindowWidth - 16 - 7, ContentY + HeaderHeight / 2), 14, Palette.Zinc400);
        }

        if (_resultScroll > _resultMaxScroll)
        {
            _resultScroll = _resultMaxScroll;
        }

        var clip = new Rect(LeftWidth, ResultViewportY, WindowWidth - LeftWidth, WindowHeight - ResultViewportY);
        context.Save();
        context.SetClip(clip);

        if (_error is not null)
        {
            DrawErrorState(context, dpi);
        }
        else if (_result is null)
        {
            if (_isLoading)
            {
                DrawSkeleton(context);
            }
            else
            {
                DrawIdleState(context, dpi);
            }
        }
        else
        {
            DrawTranslation(context, dpi);
        }

        context.Restore();

        if (_resultMaxScroll > 0.5)
        {
            var trackY = ResultViewportY + 2;
            var trackH = ResultViewportHeight - 4;
            var total = ResultViewportHeight + _resultMaxScroll;
            var thumbH = Math.Max(24, trackH * ResultViewportHeight / Math.Max(1, total));
            var thumbY = trackY + (_resultMaxScroll <= 0 ? 0 : _resultScroll / _resultMaxScroll * (trackH - thumbH));
            context.FillRoundedRectangle(new Rect(754, thumbY, 4, thumbH), 2, 2, Palette.White(0.12));
        }
    }

    private void SetResultMaxScroll(double contentBottom, double scroll)
    {
        var bottom = contentBottom + scroll + 16;
        _resultMaxScroll = Math.Max(0, bottom - (ResultViewportY + ResultViewportHeight));
        if (_resultScroll > _resultMaxScroll)
        {
            _resultScroll = _resultMaxScroll;
            InvalidateVisual();
        }
    }

    private void DrawErrorState(IGraphicsContext context, uint dpi)
    {
        var x = ResultContentX;
        var width = ResultContentWidth;
        var y = ResultViewportY - _resultScroll;

        var label = "Ещё раз";
        var labelW = Draw.Measure(label, 10, FontWeight.Normal, mono: true, letterSpacing: 0.8, dpi: dpi).Width;
        var btnW = 12 + 12 + 4 + labelW;
        var btnH = 24;
        var textX = x + 12;
        var textW = Math.Max(40, width - 24 - btnW - 12);
        var textH = Math.Max(18, Draw.Measure(_error ?? string.Empty, 13, FontWeight.Normal,
            maxWidth: textW, wrapping: TextWrapping.Wrap, lineHeight: 13 * 1.625, dpi: dpi).Height);
        var panelH = Math.Max(textH, btnH) + 20;
        var panel = new Rect(x, y, width, panelH);

        context.FillRoundedRectangle(panel, 8, 8, Palette.ErrorBg);
        Draw.RoundedBorder(context, panel, 8, Palette.ErrorBorder, 1);

        Draw.Text(context, _error ?? string.Empty, new Rect(textX, y + 10, textW, textH),
            13, Palette.ErrorText, wrapping: TextWrapping.Wrap, vertical: TextAlignment.Top,
            lineHeight: 13 * 1.625, dpi: dpi);

        var btnRect = new Rect(x + width - 12 - btnW, y + 10, btnW, btnH);
        var hover = IsHovered("retry");
        if (hover)
        {
            context.FillRoundedRectangle(btnRect, 6, 6, Color.FromArgb(26, 239, 68, 68));
        }

        var color = hover ? Palette.ErrorTextHover : Palette.ErrorTextMuted;
        Draw.IconCentered(context, Icons.RotateCcw, new Rect(btnRect.X + 6, btnRect.Y, 12, btnRect.Height),
            12, color, 1.8);
        Draw.Text(context, label, new Rect(btnRect.X + 6 + 12 + 4, btnRect.Y, labelW, btnRect.Height),
            10, color, mono: true, letterSpacing: 0.8, dpi: dpi);
        AddRegion("retry", btnRect, click: () => _ = TranslateAsync(_text), tip: null);

        SetResultMaxScroll(y + panelH, _resultScroll);
    }

    private void DrawSkeleton(IGraphicsContext context)
    {
        var width = 300.0;
        var x = LeftWidth + (LeftWidth - width) / 2;
        var centerY = ResultViewportY + ResultViewportHeight / 2;
        var total = 7 + 12 + 4 + 20 + 3;
        var y = centerY - total / 2;

        var pulse = 0.75 + 0.25 * Math.Cos(_animMs / 2000.0 * Math.PI * 2);
        context.FillRoundedRectangle(new Rect(x, y, width * 0.75, 7), 3.5, 3.5, Palette.White(0.05 * pulse));
        y += 7 + 12;
        context.FillRoundedRectangle(new Rect(x, y, width * 0.5, 4), 2, 2, Palette.White(0.035 * pulse));
        y += 4 + 20;
        context.FillRoundedRectangle(new Rect(x, y, width * (2.0 / 3.0), 3), 1.5, 1.5, Palette.White(0.025 * pulse));
        _resultMaxScroll = 0;
    }

    private void DrawIdleState(IGraphicsContext context, uint dpi)
    {
        var centerX = LeftWidth + LeftWidth / 2.0;
        var centerY = ResultViewportY + ResultViewportHeight / 2.0;
        var total = 20 + 8 + 17 + 8 + 13;
        var y = centerY - total / 2;

        Draw.IconCentered(context, Icons.Languages, new Rect(centerX - 10, y, 20, 20), 20, Palette.Zinc500, 1.5);
        y += 20 + 8;
        var text = "Перевод появится автоматически";
        var textW = Draw.Measure(text, 14, FontWeight.Normal, dpi: dpi).Width;
        Draw.Text(context, text, new Rect(centerX - textW / 2, y, textW, 17), 14, Palette.Zinc300, dpi: dpi);
        y += 17 + 8;
        var hint = "ENTER — КОПИРОВАТЬ";
        var hintW = Draw.Measure(hint, 10, FontWeight.Normal, mono: true, letterSpacing: 1.4, dpi: dpi).Width;
        Draw.Text(context, hint, new Rect(centerX - hintW / 2, y, hintW, 13), 10, Palette.Zinc500,
            mono: true, letterSpacing: 1.4, dpi: dpi);
        _resultMaxScroll = 0;
    }

    private void DrawTranslation(IGraphicsContext context, uint dpi)
    {
        var result = _result!;
        var x = ResultContentX;
        var width = ResultContentWidth;
        var y = ResultViewportY - _resultScroll;

        var sourceCode = result.DetectedSourceLang ?? TextUtil.Auto;
        var targetCode = _targetLangUsed ?? TextUtil.Auto;
        var meta = $"{ShortLabel(sourceCode)} → {ShortLabel(targetCode)}";
        var metaW = Draw.Measure(meta, 10, FontWeight.Normal, mono: true, letterSpacing: 1.4, dpi: dpi).Width;
        var metaH = Math.Max(13, Draw.Measure(meta, 10, FontWeight.Normal, mono: true, letterSpacing: 1.4, dpi: dpi).Height);
        Draw.Text(context, meta, new Rect(x, y, metaW, metaH), 10, Palette.Zinc400,
            mono: true, letterSpacing: 1.4, dpi: dpi);

        var slashX = x + metaW + 8;
        var slashW = Draw.Measure("/", 10, FontWeight.Normal, mono: true, dpi: dpi).Width;
        Draw.Text(context, "/", new Rect(slashX, y, slashW, metaH), 10, Palette.Zinc600, mono: true, dpi: dpi);
        var providerX = slashX + slashW + 8;
        Draw.Text(context, result.Provider, new Rect(providerX, y, 100, metaH), 10, Palette.Zinc400,
            mono: true, letterSpacing: 1.4, dpi: dpi);

        y += metaH + 8;

        var actionW = 58.0;
        var transW = width - 8 - actionW;
        var transSize = InputFontSize;
        var transLineHeight = transSize * 1.3;
        var transLetterSpacing = -transSize * 0.01;
        _translationLayout = Draw.Layout(result.TranslatedText, transSize, FontWeight.SemiBold, false,
            transLetterSpacing, transW, TextWrapping.Wrap, TextAlignment.Left, dpi,
            TextTrimming.None, transLineHeight);
        var transH = Math.Max(transLineHeight, _translationLayout.MeasuredSize.Height);
        _translationOrigin = new Point(x, y);
        _translationTextRect = new Rect(x, y, transW, transH);

        if (HasTranslationSelection)
        {
            var (selStart, selLength) = TranslationSelection;
            if (selLength > 0)
            {
                var bounds = new List<Rect>();
                _translationLayout.GetRangeBounds(selStart, selLength, bounds);
                foreach (var bound in bounds)
                {
                    context.FillRectangle(new Rect(x + bound.X, y + bound.Y, bound.Width, bound.Height),
                        Palette.White(0.20));
                }
            }
        }

        var textOptions = new TextDrawOptions(Palette.Ink);
        context.Text.Draw(_translationLayout, new Point(x, y), in textOptions);
        AddRegion("result-text", _translationTextRect, cursor: CursorType.IBeam);

        var ttsRect = new Rect(x + width - actionW, y + 4, 28, 28);
        var copyRect = new Rect(ttsRect.Right + 2, y + 4, 28, 28);

        var ttsHover = IsHovered("tts");
        if (_isTtsPlaying)
        {
            context.FillRoundedRectangle(ttsRect, 6, 6, ttsHover ? Palette.Zinc200 : Colors.White);
            Draw.IconCentered(context, Icons.Square, ttsRect, 14, Colors.Black, 1.8, fill: true);
        }
        else
        {
            if (ttsHover)
            {
                context.FillRoundedRectangle(ttsRect, 6, 6, Palette.White(0.06));
            }

            Draw.IconCentered(context, Icons.Volume2, ttsRect, 16,
                ttsHover ? Colors.White : Palette.Zinc400, 1.8);
        }

        AddRegion("tts", ttsRect, click: ToggleTts,
            tip: _isTtsPlaying ? "Остановить озвучку" : "Озвучить перевод", tipKeys: "Ctrl+Enter");

        var copyHover = IsHovered("copy-result");
        if (copyHover)
        {
            context.FillRoundedRectangle(copyRect, 6, 6, Palette.White(0.06));
        }

        Draw.IconCentered(context, Icons.Copy, copyRect, 16,
            copyHover ? Colors.White : Palette.Zinc400, 1.8);
        AddRegion("copy-result", copyRect, click: () => CopyTranslation(hideAfter: false),
            tip: HasTranslationSelection ? "Копировать выделенное" : "Копировать перевод", tipKeys: "Ctrl+C");

        y += transH;

        if (!string.IsNullOrWhiteSpace(result.Phonetic))
        {
            y += 4;
            var phonH = Draw.Measure(result.Phonetic, 13, FontWeight.Normal,
                maxWidth: width, wrapping: TextWrapping.Wrap, dpi: dpi).Height;
            Draw.Text(context, result.Phonetic, new Rect(x, y, width, phonH), 13, Palette.Zinc400,
                wrapping: TextWrapping.Wrap, vertical: TextAlignment.Top, dpi: dpi);
            y += phonH;
        }

        var chips = new List<Rect>();
        var indices = new List<int>();

        if (result.Dictionary.Count > 0)
        {
            y += 12;
            context.FillRoundedRectangle(new Rect(x, y, width, 1), 0.5, 0.5, Palette.Line);
            y += 13;

            var flatIndex = 0;
            for (var entryIndex = 0; entryIndex < result.Dictionary.Count; entryIndex++)
            {
                var entry = result.Dictionary[entryIndex];
                var pos = entry.PartOfSpeech.ToUpperInvariant();
                Draw.Text(context, pos, new Rect(x, y, width, 12), 10, Palette.Zinc400,
                    mono: true, letterSpacing: 1.6, dpi: dpi);
                y += 12 + 6;

                const double chipH = 27;
                const double chipGapX = 4;
                var cx = x;
                foreach (var term in entry.Terms)
                {
                    var termW = Draw.Measure(term, 14, FontWeight.Normal, dpi: dpi).Width;
                    var chipW = termW + 16;
                    if (cx > x && cx + chipW > x + width)
                    {
                        cx = x;
                        y += chipH + 4;
                    }

                    var chipRect = new Rect(cx, y, chipW, chipH);
                    var id = $"chip-{flatIndex}";
                    var selected = _selectedIndex == flatIndex;
                    if (selected)
                    {
                        context.FillRoundedRectangle(chipRect, 6, 6, Colors.White);
                    }
                    else if (IsHovered(id))
                    {
                        context.FillRoundedRectangle(chipRect, 6, 6, Palette.White(0.06));
                    }

                    var textColor = selected ? Colors.Black : IsHovered(id) ? Colors.White : Palette.Zinc200;
                    Draw.Text(context, term, chipRect, 14, textColor,
                        weight: selected ? FontWeight.Medium : FontWeight.Normal,
                        horizontal: TextAlignment.Center, dpi: dpi);

                    chips.Add(chipRect);
                    indices.Add(flatIndex);
                    var index = flatIndex;
                    AddRegion(id, chipRect, click: () => CopyText(term, hideAfter: true),
                        tip: "Скопировать и закрыть", tipKeys: "Enter",
                        enter: () =>
                        {
                            if (_selectedIndex != index)
                            {
                                _selectedIndex = index;
                                InvalidateVisual();
                            }
                        });

                    cx += chipW + chipGapX;
                    flatIndex++;
                }

                y += chipH;
                if (entryIndex < result.Dictionary.Count - 1)
                {
                    y += 14;
                }
            }
        }

        _chipRects = chips.ToArray();
        _chipIndices = indices.ToArray();

        if (_selectedIndex >= 0 && _selectedIndex < _flatItems.Count)
        {
            var selectedItem = _flatItems[_selectedIndex];
            if (selectedItem.ReverseTranslations.Count > 0)
            {
                y += 12;
                const string label = "обратный перевод";
                var labelW = Draw.Measure(label, 11, FontWeight.Normal, dpi: dpi).Width;
                var valueX = x + labelW + 6;
                var valueW = Math.Max(40, width - labelW - 6);
                var value = string.Join(" · ", selectedItem.ReverseTranslations);
                var lineH = 11 * 1.625;
                var valueH = Math.Max(lineH, Draw.Measure(value, 11, FontWeight.Normal,
                    maxWidth: valueW, wrapping: TextWrapping.Wrap, lineHeight: lineH, dpi: dpi).Height);
                Draw.Text(context, label, new Rect(x, y, labelW, valueH), 11, Palette.Zinc400,
                    vertical: TextAlignment.Top, lineHeight: lineH, dpi: dpi);
                Draw.Text(context, value, new Rect(valueX, y, valueW, valueH), 11, Palette.Zinc300,
                    wrapping: TextWrapping.Wrap, vertical: TextAlignment.Top, lineHeight: lineH, dpi: dpi);
                y += valueH;
            }
        }

        SetResultMaxScroll(y, _resultScroll);
    }
}
