using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Input;
using Aprillz.MewUI.Rendering;
using Aprillz.MewUI.Text;

namespace Mean;

public enum SelectKind
{
    None,
    SourceLang,
    TargetLang,
    SettingsProvider,
    SettingsNative,
    SettingsSecond,
}

public sealed partial class AppView
{
    private static readonly IReadOnlyList<(string Value, string Label)> ProviderOptions =
    [
        ("google", "Google"),
        ("bing", "Bing"),
    ];

    private IReadOnlyList<(string Value, string Label)> SelectOptions(SelectKind kind)
    {
        var options = new List<(string Value, string Label)>();
        switch (kind)
        {
            case SelectKind.SourceLang:
                options.Add((TextUtil.Auto, "Auto"));
                foreach (var language in Languages.All)
                {
                    options.Add((language.Code, Languages.ShortLabel(language.Code)));
                }

                break;
            case SelectKind.TargetLang:
                var settings = EffectiveSettings;
                options.Add((TextUtil.Auto,
                    $"Auto ({Languages.ShortLabel(settings.NativeLang)}/{Languages.ShortLabel(settings.SecondLang)})"));
                foreach (var language in Languages.All)
                {
                    options.Add((language.Code, Languages.ShortLabel(language.Code)));
                }

                break;
            case SelectKind.SettingsProvider:
                options.AddRange(ProviderOptions);
                break;
            case SelectKind.SettingsNative:
            case SelectKind.SettingsSecond:
                foreach (var language in Languages.All)
                {
                    options.Add((language.Code, language.Label));
                }

                break;
        }

        return options;
    }

    private AppSettings EffectiveSettings => _draft ?? _settings;

    private string CurrentSelectValue(SelectKind kind) => kind switch
    {
        SelectKind.SourceLang => _sourceLang,
        SelectKind.TargetLang => _targetLang,
        SelectKind.SettingsProvider => _draft?.Provider ?? _settings.Provider,
        SelectKind.SettingsNative => _draft?.NativeLang ?? _settings.NativeLang,
        SelectKind.SettingsSecond => _draft?.SecondLang ?? _settings.SecondLang,
        _ => string.Empty,
    };

    private void OpenSelect(SelectKind kind, Rect anchor)
    {
        _openSelect = kind;
        _selectAnchor = anchor;
        var options = SelectOptions(kind);
        var current = CurrentSelectValue(kind);
        _selectActiveIndex = 0;
        for (var i = 0; i < options.Count; i++)
        {
            if (options[i].Value == current)
            {
                _selectActiveIndex = i;
                break;
            }
        }

        _selectScroll = 0;
        _selectCount = options.Count;
        _ctxOpen = false;
        HideTooltip(false);
        FocusView();
        InvalidateVisual();
    }

    private void CloseSelect(bool restoreFocus)
    {
        if (_openSelect == SelectKind.None)
        {
            return;
        }

        _openSelect = SelectKind.None;
        _selectScroll = 0;
        _selectMaxScroll = 0;
        if (restoreFocus)
        {
            if (_isSettingsOpen)
            {
                FocusView();
            }
            else
            {
                FocusInput(false);
            }
        }

        InvalidateVisual();
    }

    private void CloseOverlays()
    {
        _openSelect = SelectKind.None;
        _ctxOpen = false;
        _sliderDragging = false;
        _hoverId = string.Empty;
        _pressedId = null;
        HideTooltip(false);
    }

    private void ApplySelectValue(SelectKind kind, string value)
    {
        switch (kind)
        {
            case SelectKind.SourceLang:
                SetSourceLang(value);
                break;
            case SelectKind.TargetLang:
                SetTargetLang(value);
                break;
            case SelectKind.SettingsProvider:
                if (_draft is not null)
                {
                    _draft.Provider = value;
                }

                break;
            case SelectKind.SettingsNative:
                if (_draft is not null)
                {
                    _draft.NativeLang = value;
                }

                break;
            case SelectKind.SettingsSecond:
                if (_draft is not null)
                {
                    _draft.SecondLang = value;
                }

                break;
        }

        InvalidateVisual();
    }

    private void ChooseSelect(int index)
    {
        var kind = _openSelect;
        if (kind == SelectKind.None)
        {
            return;
        }

        var options = SelectOptions(kind);
        if (index < 0 || index >= options.Count)
        {
            CloseSelect(true);
            return;
        }

        var value = options[index].Value;
        CloseSelect(restoreFocus: false);
        ApplySelectValue(kind, value);
        if (_isSettingsOpen)
        {
            FocusView();
        }
        else
        {
            FocusInput(false);
        }
    }

    private void SetSelectScroll(double value)
    {
        var clamped = Math.Clamp(value, 0, _selectMaxScroll);
        if (Math.Abs(clamped - _selectScroll) < 0.01)
        {
            return;
        }

        _selectScroll = clamped;
        InvalidateVisual();
    }

    private void ScrollSelect(double delta)
    {
        SetSelectScroll(_selectScroll + delta);
    }

    private void EnsureSelectVisible(int index)
    {
        const double rowH = 36;
        const double padding = 4;
        var viewport = _selectMenuRect.Height - padding * 2;
        var top = index * rowH;
        var bottom = top + rowH;
        if (top < _selectScroll)
        {
            SetSelectScroll(top);
        }
        else if (bottom > _selectScroll + viewport)
        {
            SetSelectScroll(bottom - viewport);
        }
    }

    private void HandleSelectKey(KeyEventArgs e)
    {
        var options = SelectOptions(_openSelect);
        if (options.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                CloseSelect(true);
                e.Handled = true;
                break;
            case Key.Down:
                _selectActiveIndex = (_selectActiveIndex + 1) % options.Count;
                EnsureSelectVisible(_selectActiveIndex);
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.Up:
                _selectActiveIndex = (_selectActiveIndex - 1 + options.Count) % options.Count;
                EnsureSelectVisible(_selectActiveIndex);
                InvalidateVisual();
                e.Handled = true;
                break;
            case Key.Enter:
            case Key.Space:
                ChooseSelect(_selectActiveIndex);
                e.Handled = true;
                break;
        }
    }

    private void DrawSelectOverlay(IGraphicsContext context)
    {
        if (_openSelect == SelectKind.None)
        {
            return;
        }

        var dpi = Dpi;
        var options = SelectOptions(_openSelect);
        if (options.Count == 0)
        {
            CloseSelect(false);
            return;
        }

        const double rowH = 36;
        const double padding = 4;
        const double maxHeight = 280;
        _selectCount = options.Count;
        var contentH = options.Count * rowH + padding * 2;
        var menuH = Math.Min(contentH, maxHeight);
        var width = Math.Max(160, _selectAnchor.Width);
        var openUp = WindowHeight - _selectAnchor.Bottom < menuH + 8 && _selectAnchor.Top > menuH + 8;
        var top = openUp ? _selectAnchor.Top - menuH - 4 : _selectAnchor.Bottom + 4;
        top = Math.Clamp(top, 8, Math.Max(8, WindowHeight - menuH - 8));
        var left = Math.Max(8, Math.Min(_selectAnchor.X, WindowWidth - width - 8));
        var menuRect = new Rect(left, top, width, menuH);
        _selectMenuRect = menuRect;
        _selectMaxScroll = Math.Max(0, contentH - menuH);
        if (_selectScroll > _selectMaxScroll)
        {
            _selectScroll = _selectMaxScroll;
        }

        AddRegion("select-backdrop", new Rect(0, 0, WindowWidth, WindowHeight),
            click: () => CloseSelect(true), cursor: CursorType.Arrow);
        AddRegion("select-menu-block", menuRect, cursor: CursorType.Arrow);

        for (var i = 3; i >= 1; i--)
        {
            context.FillRoundedRectangle(new Rect(left - i, top - i + 3, width + i * 2, menuH + i * 2),
                8 + i, 8 + i, Palette.Black(0.08));
        }

        context.FillRoundedRectangle(menuRect, 8, 8, Palette.Raised);

        context.Save();
        context.SetClip(new Rect(left + 1, top + 1, width - 2, menuH - 2));

        for (var i = 0; i < options.Count; i++)
        {
            var rowY = top + padding + i * rowH - _selectScroll;
            if (rowY + rowH <= top + 2 || rowY >= top + menuH - 2)
            {
                continue;
            }

            var optionRect = new Rect(left + padding, rowY + 1, width - padding * 2, rowH - 2);
            var selected = options[i].Value == CurrentSelectValue(_openSelect);
            var active = i == _selectActiveIndex;
            var id = $"select-{_openSelect}-{i}";
            if (active || IsHovered(id))
            {
                active = true;
            }

            if (active || selected)
            {
                context.FillRoundedRectangle(optionRect, 6, 6, Palette.White(0.08));
            }

            var textColor = active || selected ? Colors.White : Palette.Zinc200;
            var textW = optionRect.Width - 10 - (selected ? 24 : 6);
            Draw.Text(context, options[i].Label, new Rect(optionRect.X + 10, optionRect.Y, textW, optionRect.Height),
                12, textColor, trimming: TextTrimming.CharacterEllipsis, dpi: dpi);

            if (selected)
            {
                Draw.IconCentered(context, Icons.Check,
                    new Rect(optionRect.Right - 10 - 14, optionRect.Y, 14, optionRect.Height),
                    14, Colors.White, 2);
            }

            var visible = optionRect.Intersect(new Rect(left + 1, top + 1, width - 2, menuH - 2));
            if (visible.Width > 0 && visible.Height > 0)
            {
                var index = i;
                AddRegion(id, visible,
                    click: () => ChooseSelect(index),
                    enter: () =>
                    {
                        if (_selectActiveIndex != index)
                        {
                            _selectActiveIndex = index;
                            InvalidateVisual();
                        }
                    });
            }
        }

        context.Restore();
        Draw.RoundedBorder(context, menuRect, 8, Palette.LineStrong, 1);

        if (_selectMaxScroll > 0.5)
        {
            var trackH = menuH - 10;
            var thumbH = Math.Max(20, trackH * menuH / contentH);
            var thumbY = top + 5 + (_selectMaxScroll <= 0 ? 0 : _selectScroll / _selectMaxScroll * (trackH - thumbH));
            context.FillRoundedRectangle(new Rect(left + width - 5, thumbY, 3, thumbH), 1.5, 1.5, Palette.White(0.16));
        }
    }

    // ── Настройки ─────────────────────────────────────────────────────────

    public void OpenSettingsPublic() => OpenSettings();

    private void OpenSettings()
    {
        _draft = _settings.Clone();
        _isSettingsOpen = true;
        _recordingShortcut = false;
        _settingsScroll = 0;
        _settingsMaxScroll = 0;
        _settingsError = null;
        _sliderDragging = false;
        _ctxOpen = false;
        CloseSelect(false);
        HideTooltip(false);
        FocusView();
        InvalidateVisual();
    }

    private void CloseSettings()
    {
        _isSettingsOpen = false;
        _recordingShortcut = false;
        _draft = null;
        _settingsError = null;
        _sliderDragging = false;
        FocusInput(false);
        InvalidateVisual();
    }

    private void SaveSettings()
    {
        if (_draft is null)
        {
            return;
        }

        var next = _draft.Sanitized();
        if (next.Autostart != _settings.Autostart)
        {
            if (!AutostartService.TrySet(next.Autostart, out var autostartError))
            {
                _settingsError = autostartError ?? "Не удалось изменить автозапуск";
                InvalidateVisual();
                return;
            }
        }

        try
        {
            SettingsStore.Save(next);
        }
        catch (Exception ex)
        {
            _settingsError = $"Не удалось сохранить настройки: {ex.Message}";
            InvalidateVisual();
            return;
        }

        _settings = next;
        _provider = next.ProviderType;
        _window.ApplyShortcut(next.MainShortcut);
        _isSettingsOpen = false;
        _draft = null;
        _recordingShortcut = false;
        _settingsError = null;
        FocusInput(false);
        ShowToast("Настройки сохранены");
        _ = TranslateAsync(_text);
        InvalidateVisual();
    }

    private void SetSettingsScroll(double value)
    {
        var clamped = Math.Clamp(value, 0, _settingsMaxScroll);
        if (Math.Abs(clamped - _settingsScroll) < 0.01)
        {
            return;
        }

        _settingsScroll = clamped;
        InvalidateVisual();
    }

    private void UpdateSliderFromX(double x)
    {
        if (_draft is null || _sliderTrackW <= 0)
        {
            return;
        }

        var t = Math.Clamp((x - _sliderTrackX) / _sliderTrackW, 0, 1);
        var value = 150 + t * (800 - 150);
        var snapped = (int)Math.Clamp(Math.Round(value / 50.0) * 50.0, 150, 800);
        if (_draft.DebounceMs == snapped)
        {
            return;
        }

        _draft.DebounceMs = snapped;
        InvalidateVisual();
    }

    private void DrawSettingsOverlay(IGraphicsContext context)
    {
        if (_draft is null)
        {
            return;
        }

        var dpi = Dpi;
        const double panelW = 560;
        const double headerH = 44;
        const double footerH = 52;
        var panelX = (WindowWidth - panelW) / 2;

        LayoutSettingsBody(null, false, panelX, 0, out var contentHeight);
        var maxPanelH = WindowHeight - 32;
        var panelH = Math.Min(maxPanelH, headerH + footerH + contentHeight);
        var panelY = (WindowHeight - panelH) / 2;
        var bodyH = panelH - headerH - footerH;
        _settingsMaxScroll = Math.Max(0, contentHeight - bodyH);
        if (_settingsScroll > _settingsMaxScroll)
        {
            _settingsScroll = _settingsMaxScroll;
        }

        var panelRect = new Rect(panelX, panelY, panelW, panelH);
        var bodyTop = panelY + headerH;
        _settingsBodyRect = new Rect(panelX + 1, bodyTop, panelW - 2, Math.Max(0, bodyH));

        // Затемнение и перехват кликов
        context.FillRectangle(new Rect(0, 0, WindowWidth, WindowHeight), Palette.Black(0.70));
        AddRegion("modal-backdrop", new Rect(0, 0, WindowWidth, WindowHeight),
            click: CloseSettings, cursor: CursorType.Arrow);
        AddRegion("settings-panel", panelRect, cursor: CursorType.Arrow);

        for (var i = 4; i >= 1; i--)
        {
            context.FillRoundedRectangle(new Rect(panelX - i, panelY - i + 6, panelW + i * 2, panelH + i * 2),
                12 + i, 12 + i, Palette.Black(0.07));
        }

        context.FillRoundedRectangle(panelRect, 12, 12, Palette.Modal);

        // Заголовок
        Draw.IconCentered(context, Icons.Settings, new Rect(panelX + 16, panelY, 16, headerH), 16, Palette.Zinc500, 1.8);
        Draw.Text(context, "Настройки", new Rect(panelX + 40, panelY, 200, headerH), 13, Palette.Ink,
            weight: FontWeight.Medium, dpi: dpi);
        var closeRect = new Rect(panelX + panelW - 16 - 28, panelY + (headerH - 28) / 2, 28, 28);
        if (IsHovered("settings-close"))
        {
            context.FillRoundedRectangle(closeRect, 6, 6, Palette.White(0.06));
        }

        Draw.IconCentered(context, Icons.X, closeRect, 16,
            IsHovered("settings-close") ? Colors.White : Palette.Zinc500, 1.8);
        AddRegion("settings-close", closeRect, click: CloseSettings, tip: "Закрыть настройки");
        context.FillRoundedRectangle(new Rect(panelX + 1, panelY + headerH, panelW - 2, 1), 0.5, 0.5, Palette.Line);

        // Тело
        context.Save();
        context.SetClip(_settingsBodyRect);
        LayoutSettingsBody(context, true, panelX, bodyTop - _settingsScroll, out _);
        context.Restore();

        if (_settingsMaxScroll > 0.5)
        {
            var trackH = bodyH - 8;
            var thumbH = Math.Max(24, trackH * bodyH / Math.Max(1, contentHeight));
            var thumbY = bodyTop + 4 + (_settingsMaxScroll <= 0 ? 0 : _settingsScroll / _settingsMaxScroll * (trackH - thumbH));
            context.FillRoundedRectangle(new Rect(panelX + panelW - 8, thumbY, 3, thumbH), 1.5, 1.5, Palette.White(0.14));
        }

        // Подвал
        var footerTop = panelY + panelH - footerH;
        context.FillRoundedRectangle(new Rect(panelX + 1, footerTop, panelW - 2, 1), 0.5, 0.5, Palette.Line);

        var saveLabel = "Сохранить";
        var saveTextW = Draw.Measure(saveLabel, 12, FontWeight.SemiBold, dpi: dpi).Width;
        var saveW = saveTextW + 28;
        var saveRect = new Rect(panelX + panelW - 16 - saveW, footerTop + (footerH - 28) / 2, saveW, 28);
        if (IsHovered("settings-save"))
        {
            context.FillRoundedRectangle(saveRect, 6, 6, Palette.Zinc200);
        }
        else
        {
            context.FillRoundedRectangle(saveRect, 6, 6, Colors.White);
        }

        Draw.Text(context, saveLabel, saveRect, 12, Colors.Black, weight: FontWeight.SemiBold,
            horizontal: TextAlignment.Center, dpi: dpi);
        AddRegion("settings-save", saveRect, click: SaveSettings);

        var cancelLabel = "Отмена";
        var cancelTextW = Draw.Measure(cancelLabel, 12, FontWeight.Normal, dpi: dpi).Width;
        var cancelW = cancelTextW + 24;
        var cancelRect = new Rect(saveRect.X - 8 - cancelW, footerTop + (footerH - 28) / 2, cancelW, 28);
        if (IsHovered("settings-cancel"))
        {
            context.FillRoundedRectangle(cancelRect, 6, 6, Palette.White(0.05));
        }

        Draw.Text(context, cancelLabel, cancelRect, 12,
            IsHovered("settings-cancel") ? Palette.Zinc100 : Palette.Zinc400,
            horizontal: TextAlignment.Center, dpi: dpi);
        AddRegion("settings-cancel", cancelRect, click: CloseSettings);

        Draw.RoundedBorder(context, panelRect, 12, Palette.LineStrong, 1);
    }

    private void LayoutSettingsBody(IGraphicsContext? ctx, bool draw, double panelX, double originY, out double contentHeight)
    {
        var draft = _draft ?? _settings;
        var dpi = Dpi;
        const double gap = 20;
        var x = panelX + 16;
        const double w = 520;
        var y = 16.0;

        double Cy(double localY) => originY + localY;

        void Card(Rect rect)
        {
            ctx!.FillRoundedRectangle(rect, 8, 8, Palette.White(0.015));
            Draw.RoundedBorder(ctx, rect, 8, Palette.Line, 1);
        }

        void Reg(string id, Rect rect, Action? click = null, string? tip = null)
        {
            if (!draw)
            {
                return;
            }

            var inter = rect.Intersect(_settingsBodyRect);
            if (inter.Width > 0.5 && inter.Height > 0.5)
            {
                AddRegion(id, inter, click, tip);
            }
        }

        double MeasureWrap(string text, double size, double width, double lineHeightDip)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            return Draw.Measure(text, size, FontWeight.Normal, maxWidth: width,
                wrapping: TextWrapping.Wrap, lineHeight: lineHeightDip, dpi: dpi).Height;
        }

        void Note(string text)
        {
            const double lineH = 11 * 1.625;
            var h = Math.Max(lineH, MeasureWrap(text, 11, w - 8, lineH));
            if (draw)
            {
                Draw.Text(ctx!, text, new Rect(x + 4, Cy(y), w - 8, h), 11, Palette.Zinc500,
                    wrapping: TextWrapping.Wrap, vertical: TextAlignment.Top, lineHeight: lineH, dpi: dpi);
            }

            y += h + gap;
        }

        void SectionTitle(string title)
        {
            if (draw)
            {
                Draw.Text(ctx!, title, new Rect(x, Cy(y), w, 12), 10, Palette.Zinc400,
                    weight: FontWeight.Medium, mono: true, letterSpacing: 1.6, dpi: dpi);
            }

            y += 20;
        }

        // 1. Глобальные шорткаты
        SectionTitle("ГЛОБАЛЬНЫЕ ШОРТКАТЫ");
        {
            const double btnH = 29;
            const double btnW = 165;
            var rowH = btnH + 20;
            var cardH = rowH + 2;
            var cardRect = new Rect(x, Cy(y), w, cardH);
            if (draw)
            {
                Card(cardRect);
                Draw.Text(ctx!, "Открыть переводчик",
                    new Rect(x + 15, Cy(y) + 1, w - 30 - btnW - 12, cardH - 2),
                    12, Palette.Zinc300, dpi: dpi);

                var btnRect = new Rect(x + w - 15 - btnW, Cy(y) + (cardH - btnH) / 2, btnW, btnH);
                var rec = _recordingShortcut;
                var hov = IsHovered("shortcut-btn");
                ctx!.FillRoundedRectangle(btnRect, 6, 6,
                    rec ? Palette.White(0.08) : hov ? Palette.White(0.06) : Palette.White(0.03));
                Draw.RoundedBorder(ctx, btnRect, 6,
                    rec ? Palette.White(0.40) : hov ? Palette.LineStrong : Palette.Line, 1);

                var label = rec ? "Нажмите сочетание…" : ShortcutFormat.Format(draft.MainShortcut);
                var textW = Draw.Measure(label, 11, FontWeight.Normal, mono: !rec, dpi: dpi).Width;
                var total = 14 + 6 + textW;
                var startX = btnRect.X + (btnRect.Width - total) / 2;
                var color = rec ? Colors.White : Palette.Zinc300;
                Draw.IconCentered(ctx, Icons.Keyboard, new Rect(startX, btnRect.Y, 14, btnRect.Height),
                    14, Palette.WithAlpha(color, 0.6), 1.8);
                Draw.Text(ctx, label, new Rect(startX + 20, btnRect.Y, textW + 4, btnRect.Height),
                    11, color, mono: !rec, dpi: dpi);
                Reg("shortcut-btn", btnRect, () =>
                {
                    _recordingShortcut = true;
                    InvalidateVisual();
                });
            }

            y += cardH + gap;
        }

        Note($"Новое сочетание применяется после сохранения. Если оно занято, используется {ShortcutFormat.Format(GlobalHotkey.FallbackShortcut)}.");

        // 2. Горячие клавиши
        SectionTitle("ГОРЯЧИЕ КЛАВИШИ");
        {
            (string Keys, string Label)[] rows =
            [
                ("Enter", "Скопировать и закрыть"),
                ("Ctrl+C", "Скопировать без закрытия"),
                ("Ctrl+A", "Выделить весь перевод"),
                ("Ctrl+Enter", "Озвучить / остановить"),
                ("Tab", "Сменить провайдера"),
                ("↑ / ↓", "Выбрать слово"),
                ("Ctrl+U", "Очистить ввод"),
                ("Esc", "Скрыть окно"),
            ];
            const double rowH = 32;
            var cardH = rows.Length * rowH + 2;
            if (draw)
            {
                Card(new Rect(x, Cy(y), w, cardH));
                for (var i = 0; i < rows.Length; i++)
                {
                    var rowTop = Cy(y) + 1 + i * rowH;
                    if (i > 0)
                    {
                        ctx!.FillRoundedRectangle(new Rect(x + 1, rowTop, w - 2, 1), 0.5, 0.5, Palette.Line);
                    }

                    Draw.Text(ctx!, rows[i].Label, new Rect(x + 15, rowTop, w - 30 - 100, rowH),
                        12, Palette.Zinc300, dpi: dpi);

                    var kw = Draw.Measure(rows[i].Keys, 10, FontWeight.Normal, mono: true,
                        letterSpacing: -0.2, dpi: dpi).Width;
                    var kbdW = kw + 12;
                    const double kbdH = 19;
                    var kbdRect = new Rect(x + w - 15 - kbdW, rowTop + (rowH - kbdH) / 2, kbdW, kbdH);
                    ctx!.FillRoundedRectangle(kbdRect, 4, 4, Palette.White(0.03));
                    Draw.RoundedBorder(ctx, kbdRect, 4, Palette.Line, 1);
                    Draw.Text(ctx!, rows[i].Keys, kbdRect, 10, Palette.Zinc100, mono: true,
                        letterSpacing: -0.2, horizontal: TextAlignment.Center, dpi: dpi);
                }
            }

            y += cardH + gap;
        }

        // 3. Перевод
        SectionTitle("ПЕРЕВОД");
        {
            const double rowH = 50;
            var cardH = rowH * 3 + 2;
            if (draw)
            {
                Card(new Rect(x, Cy(y), w, cardH));
                var rows = new (string Label, SelectKind Kind, string Value)[]
                {
                    ("Провайдер", SelectKind.SettingsProvider, draft.Provider),
                    ("Родной язык", SelectKind.SettingsNative, draft.NativeLang),
                    ("Второй язык", SelectKind.SettingsSecond, draft.SecondLang),
                };

                for (var i = 0; i < rows.Length; i++)
                {
                    var rowTop = Cy(y) + 1 + i * rowH;
                    if (i > 0)
                    {
                        ctx!.FillRoundedRectangle(new Rect(x + 1, rowTop, w - 2, 1), 0.5, 0.5, Palette.Line);
                    }

                    Draw.Text(ctx!, rows[i].Label, new Rect(x + 15, rowTop, w - 30 - 170, rowH),
                        12, Palette.Zinc300, dpi: dpi);

                    var label = rows[i].Kind == SelectKind.SettingsProvider
                        ? (rows[i].Value == "bing" ? "Bing" : "Google")
                        : Languages.Label(rows[i].Value);
                    var textW = Draw.Measure(label, 12, FontWeight.Normal, dpi: dpi).Width;
                    var selW = Math.Max(84, textW + 10 + 8 + 12 + 10 + 2);
                    const double selH = 30;
                    var selRect = new Rect(x + w - 15 - selW, rowTop + (rowH - selH) / 2, selW, selH);
                    var id = rows[i].Kind switch
                    {
                        SelectKind.SettingsProvider => "settings-provider",
                        SelectKind.SettingsNative => "settings-native",
                        _ => "settings-second",
                    };
                    var hov = IsHovered(id);
                    ctx!.FillRoundedRectangle(selRect, 8, 8, hov ? Palette.White(0.05) : Palette.White(0.03));
                    Draw.RoundedBorder(ctx, selRect, 8, hov ? Palette.LineStrong : Palette.Line, 1);
                    Draw.Text(ctx!, label, new Rect(selRect.X + 10, selRect.Y, textW + 2, selRect.Height),
                        12, Palette.Zinc200, dpi: dpi);
                    Draw.IconCentered(ctx, Icons.ChevronDown,
                        new Rect(selRect.Right - 10 - 12, selRect.Y, 12, selRect.Height), 12, Palette.Zinc500, 2);

                    var kind = rows[i].Kind;
                    var anchor = selRect;
                    Reg(id, selRect, () => OpenSelect(kind, anchor));
                }
            }

            y += cardH + gap;
        }

        // 4. Система
        SectionTitle("СИСТЕМА");
        {
            const double rowH = 40;
            var cardH = rowH + 2;
            if (draw)
            {
                Card(new Rect(x, Cy(y), w, cardH));
                var rowTop = Cy(y) + 1;
                Draw.Text(ctx!, "Запускать при старте системы",
                    new Rect(x + 15, rowTop, w - 30 - 60, rowH), 12, Palette.Zinc300, dpi: dpi);

                var track = new Rect(x + w - 15 - 36, rowTop + (rowH - 20) / 2, 36, 20);
                var checkedState = draft.Autostart;
                var hov = IsHovered("autostart-toggle");
                ctx!.FillRoundedRectangle(track, 10, 10,
                    checkedState ? Colors.White : hov ? Palette.White(0.09) : Palette.White(0.06));
                Draw.RoundedBorder(ctx, track, 10,
                    checkedState ? Palette.White(0.60) : Palette.Line, 1);
                var knob = new Rect(track.X + 2 + (checkedState ? 18 : 0), track.Y + 3, 14, 14);
                ctx.FillRoundedRectangle(knob, 7, 7, checkedState ? Colors.Black : Palette.Zinc400);
                Reg("autostart-toggle", track, () =>
                {
                    _draft!.Autostart = !_draft.Autostart;
                    InvalidateVisual();
                });
            }

            y += cardH + gap;
        }

        Note("При автозапуске приложение стартует скрытым в трее.");

        // Задержка ввода
        {
            if (draw)
            {
                Draw.Text(ctx!, "ЗАДЕРЖКА ВВОДА", new Rect(x, Cy(y), 200, 15), 10, Palette.Zinc400,
                    weight: FontWeight.Medium, mono: true, letterSpacing: 1.6, dpi: dpi);
                var valueLabel = $"{draft.DebounceMs} мс";
                var vw = Draw.Measure(valueLabel, 10, FontWeight.Normal, mono: true, letterSpacing: 0.8, dpi: dpi).Width;
                Draw.Text(ctx!, valueLabel, new Rect(x + w - vw, Cy(y), vw, 15), 10, Palette.Zinc300,
                    mono: true, letterSpacing: 0.8, dpi: dpi);
            }

            y += 15 + 8;
            const double cardH = 42;
            if (draw)
            {
                Card(new Rect(x, Cy(y), w, cardH));
                var padX = x + 1 + 14;
                var trackW = w - 2 - 28;
                var trackCy = Cy(y) + cardH / 2.0;
                _sliderTrackX = padX;
                _sliderTrackW = trackW;

                ctx!.FillRoundedRectangle(new Rect(padX, trackCy - 1, trackW, 2), 1, 1, Palette.White(0.12));
                var fraction = Math.Clamp((draft.DebounceMs - 150) / 650.0, 0, 1);
                var thumbCx = padX + fraction * trackW;
                var active = _sliderDragging || IsHovered("debounce-slider");
                ctx.FillEllipse(new Rect(thumbCx - 6, trackCy - 6, 12, 12), active ? Colors.White : Palette.Ink);

                var hit = new Rect(padX - 6, Cy(y), trackW + 12, cardH);
                Reg("debounce-slider", hit);
            }

            y += cardH + gap;
        }

        if (!string.IsNullOrEmpty(_settingsError))
        {
            const double lineH = 11 * 1.625;
            var textH = Math.Max(lineH, MeasureWrap(_settingsError, 11, w - 24, lineH));
            var boxH = textH + 16;
            if (draw)
            {
                var box = new Rect(x, Cy(y), w, boxH);
                ctx!.FillRoundedRectangle(box, 6, 6, Palette.ErrorBg);
                Draw.RoundedBorder(ctx, box, 6, Palette.ErrorBorder, 1);
                Draw.Text(ctx!, _settingsError, new Rect(x + 12, Cy(y) + 8, w - 24, textH), 11,
                    Palette.ErrorText, wrapping: TextWrapping.Wrap, vertical: TextAlignment.Top,
                    lineHeight: lineH, dpi: dpi);
            }

            y += boxH + gap;
        }

        contentHeight = y - gap + 16;
    }

    // ── Контекстное меню ──────────────────────────────────────────────────

    private void DrawContextMenu(IGraphicsContext context)
    {
        if (!_ctxOpen)
        {
            return;
        }

        var dpi = Dpi;
        const double width = 188;
        const double itemH = 28;
        const double pad = 4;
        const double dividerH = 9;

        var entries = new List<(string Key, string Label, string Shortcut, string Icon, Action? Action, bool Disabled)>();
        if (_ctxEditable)
        {
            entries.Add(("cut", "Вырезать", "Ctrl+X", Icons.Scissors,
                () => RunInputAction(() => _input.Cut(), "Вырезано"), !_ctxHasSelection));
            entries.Add(("copy", "Копировать", "Ctrl+C", Icons.Copy,
                () => RunInputAction(() => _input.Copy(), "Скопировано"), !_ctxHasSelection));
            entries.Add(("paste", "Вставить", "Ctrl+V", Icons.ClipboardPaste,
                () => RunInputAction(() => _input.Paste(), null), false));
            entries.Add(("divider", "", "", "", null, false));
            entries.Add(("selectall", "Выделить всё", "Ctrl+A", Icons.TextSelect,
                () => RunInputAction(() => _input.SelectAll(), null), false));
        }
        else
        {
            entries.Add(("copy", "Копировать", "Ctrl+C", Icons.Copy,
                () => CopyTranslation(hideAfter: false), !_ctxHasSelection));
            entries.Add(("selectall", "Выделить всё", "Ctrl+A", Icons.TextSelect,
                SelectAllTranslation, false));
        }

        var menuH = pad * 2 + entries.Count * itemH + entries.Count(e => e.Key == "divider") * dividerH;
        var left = Math.Clamp(_ctxAnchor.X, 8, WindowWidth - width - 8);
        var top = Math.Clamp(_ctxAnchor.Y, 8, WindowHeight - menuH - 8);
        var menuRect = new Rect(left, top, width, menuH);
        _ctxMenuRect = menuRect;

        AddRegion("ctx-backdrop", new Rect(0, 0, WindowWidth, WindowHeight), click: () =>
        {
            _ctxOpen = false;
            InvalidateVisual();
        }, cursor: CursorType.Arrow);
        AddRegion("ctx-menu-block", menuRect, cursor: CursorType.Arrow);

        for (var i = 4; i >= 1; i--)
        {
            context.FillRoundedRectangle(new Rect(left - i + 2, top - i + 4, width + i * 2, menuH + i * 2),
                8 + i, 8 + i, Palette.Black(0.10));
        }

        context.FillRoundedRectangle(menuRect, 8, 8, Palette.Raised);
        Draw.RoundedBorder(context, menuRect, 8, Palette.LineStrong, 1);

        var y = top + pad;
        foreach (var entry in entries)
        {
            if (entry.Key == "divider")
            {
                context.FillRoundedRectangle(new Rect(left + pad, y + 4, width - pad * 2, 1), 0.5, 0.5, Palette.Line);
                y += dividerH;
                continue;
            }

            var itemRect = new Rect(left + pad, y, width - pad * 2, itemH);
            var id = $"ctx-{entry.Key}";
            var hov = !entry.Disabled && IsHovered(id);
            if (hov)
            {
                context.FillRoundedRectangle(itemRect, 6, 6, Palette.White(0.08));
            }

            var fg = entry.Disabled ? Palette.Zinc600 : hov ? Colors.White : Palette.Zinc200;
            Draw.IconCentered(context, entry.Icon, new Rect(itemRect.X + 8, itemRect.Y, 14, itemRect.Height),
                14, entry.Disabled ? Palette.Zinc600 : Palette.Zinc500, 1.8);
            Draw.Text(context, entry.Label, new Rect(itemRect.X + 8 + 14 + 8, itemRect.Y,
                    itemRect.Width - 30 - 14 - 8 - 52, itemRect.Height),
                12, fg, dpi: dpi);

            var sw = Draw.Measure(entry.Shortcut, 9, FontWeight.Normal, mono: true,
                letterSpacing: 0.9, dpi: dpi).Width;
            Draw.Text(context, entry.Shortcut,
                new Rect(itemRect.Right - 10 - sw, itemRect.Y, sw + 2, itemRect.Height),
                9, Palette.Zinc500, mono: true, letterSpacing: 0.9, dpi: dpi);

            if (!entry.Disabled)
            {
                var action = entry.Action;
                AddRegion(id, itemRect, click: () =>
                {
                    _ctxOpen = false;
                    action?.Invoke();
                });
            }

            y += itemH;
        }
    }

    private void RunInputAction(Action action, string? notification)
    {
        try
        {
            action();
            FocusInput(false);
            if (notification is not null)
            {
                ShowToast(notification);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[context-menu] {ex.Message}");
        }

        InvalidateVisual();
    }

    // ── Тост и подсказка ──────────────────────────────────────────────────

    private void DrawToast(IGraphicsContext context)
    {
        if (string.IsNullOrEmpty(_toast))
        {
            return;
        }

        var dpi = Dpi;
        var textW = Draw.Measure(_toast, 11, FontWeight.Normal, dpi: dpi).Width;
        var boxW = textW + 24;
        const double boxH = 27;
        var x = (WindowWidth - boxW) / 2;
        var y = WindowHeight - 40 - boxH;

        for (var i = 3; i >= 1; i--)
        {
            context.FillRoundedRectangle(new Rect(x - i, y - i + 3, boxW + i * 2, boxH + i * 2),
                6 + i, 6 + i, Palette.Black(0.05));
        }

        var box = new Rect(x, y, boxW, boxH);
        context.FillRoundedRectangle(box, 6, 6, Palette.WithAlpha(Palette.Raised, 0.95));
        Draw.RoundedBorder(context, box, 6, Palette.LineStrong, 1);
        Draw.Text(context, _toast, box, 11, Palette.Zinc100, horizontal: TextAlignment.Center, dpi: dpi);
    }

    private void DrawTooltip(IGraphicsContext context)
    {
        if (!_tipVisible || string.IsNullOrEmpty(_tipLabel))
        {
            return;
        }

        var dpi = Dpi;
        var label = _tipLabel;
        var labelW = Draw.Measure(label, 11, FontWeight.Normal, dpi: dpi).Width;
        var keys = _tipKeys;
        var keysW = 0.0;
        if (!string.IsNullOrEmpty(keys))
        {
            keysW = Draw.Measure(keys, 9, FontWeight.Normal, mono: true, letterSpacing: 0.9, dpi: dpi).Width + 12 + 2;
        }

        var contentW = 20 + labelW + (keysW > 0 ? 8 + keysW : 0);
        const double boxH = 29;
        var below = _tipAnchor.Bottom + 8;
        var above = _tipAnchor.Top - boxH - 8;
        var top = below + boxH <= WindowHeight - 6 ? below : Math.Max(6, above);
        var left = Math.Clamp(_tipAnchor.X + _tipAnchor.Width / 2 - contentW / 2, 6, WindowWidth - contentW - 6);
        var box = new Rect(left, top, contentW, boxH);

        for (var i = 3; i >= 1; i--)
        {
            context.FillRoundedRectangle(new Rect(box.X - i, box.Y - i + 3, box.Width + i * 2, box.Height + i * 2),
                6 + i, 6 + i, Palette.Black(0.08));
        }

        context.FillRoundedRectangle(box, 6, 6, Palette.Raised);
        Draw.RoundedBorder(context, box, 6, Palette.LineStrong, 1);
        Draw.Text(context, label, new Rect(box.X + 10, box.Y, labelW + 2, box.Height),
            11, Palette.Zinc100, dpi: dpi);

        if (keysW > 0)
        {
            var kbdRect = new Rect(box.Right - 10 - keysW, box.Y + (box.Height - 19) / 2, keysW, 19);
            context.FillRoundedRectangle(kbdRect, 4, 4, Palette.White(0.05));
            Draw.RoundedBorder(context, kbdRect, 4, Palette.Line, 1);
            Draw.Text(context, keys!, kbdRect, 9, Palette.Zinc300, mono: true,
                letterSpacing: 0.9, horizontal: TextAlignment.Center, dpi: dpi);
        }
    }
}
