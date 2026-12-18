using System.Numerics;
using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Input;
using Aprillz.MewUI.Rendering;
using Aprillz.MewUI.Text;

namespace Mean;

/// <summary>Корневое представление переводчика: рисует весь интерфейс и управляет состоянием.</summary>
public sealed partial class AppView : Panel
{
    public const double WindowWidth = 760;
    public const double WindowHeight = 480;
    private const double DragHeight = 16;
    private const double ToolbarY = 16;
    private const double ToolbarHeight = 30;
    private const double DividerY = 56;
    private const double ContentY = 58;
    private const double LeftWidth = 380;
    private const double HeaderHeight = 36;
    private const double InputFontSize = 19;
    private const double InputTop = ContentY + HeaderHeight;
    private const double ResultContentX = LeftWidth + 16;
    private const double ResultContentWidth = WindowWidth - LeftWidth - 32;
    private const double ResultViewportY = ContentY + HeaderHeight;
    private const double ResultViewportHeight = WindowHeight - 16 - ResultViewportY;

    private readonly TranslatorWindow _window;
    private readonly MultiLineTextBox _input;
    private readonly TranslationService _translator = new();
    private readonly TtsPlayer _tts = new();

    private AppSettings _settings;
    private string _text = string.Empty;
    private string _sourceLang = TextUtil.Auto;
    private string _targetLang = TextUtil.Auto;
    private ProviderType _provider = ProviderType.Google;

    private TranslationResponse? _result;
    private IReadOnlyList<FlatDictionaryItem> _flatItems = [];
    private string? _error;
    private bool _isLoading;
    private string? _targetLangUsed;
    private int _selectedIndex = -1;
    private double _resultScroll;
    private double _resultMaxScroll;

    private string? _toast;
    private readonly DispatcherTimer _toastTimer = new(TimeSpan.FromMilliseconds(1800));

    private bool _isTtsPlaying;
    private int _ttsRequestId;

    private readonly DispatcherTimer _debounceTimer = new(TimeSpan.FromMilliseconds(300));
    private int _requestId;
    private bool _suppressInputChange;

    private readonly DispatcherTimer _animTimer = new(TimeSpan.FromMilliseconds(33));
    private double _animMs;
    private bool _animRunning;

    private readonly DispatcherTimer _tipTimer = new(TimeSpan.FromMilliseconds(250));
    private string _tipId = string.Empty;
    private string? _tipLabel;
    private string? _tipKeys;
    private Rect _tipAnchor;
    private bool _tipVisible;
    private double _sliderTrackX;
    private double _sliderTrackW;

    private sealed class Region
    {
        public Rect Rect;
        public string Id = string.Empty;
        public Action? Click;
        public Action? Enter;
        public string? Tip;
        public string? TipKeys;
        public CursorType? Cursor = CursorType.Hand;
    }

    private readonly List<Region> _regions = [];
    private string _hoverId = string.Empty;
    private string? _pressedId;

    // Настройки
    private bool _isSettingsOpen;
    private AppSettings? _draft;
    private bool _recordingShortcut;
    private double _settingsScroll;
    private double _settingsMaxScroll;
    private string? _settingsError;
    private Rect _settingsBodyRect = Rect.Empty;
    private bool _sliderDragging;

    // Выпадающий список
    private SelectKind _openSelect = SelectKind.None;
    private Rect _selectAnchor;
    private int _selectActiveIndex;
    private double _selectScroll;
    private double _selectMaxScroll;
    private Rect _selectMenuRect = Rect.Empty;
    private int _selectCount;

    // Контекстное меню
    private bool _ctxOpen;
    private Point _ctxAnchor;
    private bool _ctxEditable;
    private bool _ctxHasSelection;
    private Rect _ctxMenuRect = Rect.Empty;

    // Перетаскивание окна
    public DateTime LastDragActivityUtc { get; private set; } = DateTime.MinValue;

    public void StopPlayback() => StopTts();

    private uint Dpi => _window.Dpi;

    public AppView(TranslatorWindow window)
    {
        _window = window;
        Focusable = true;
        ClipToBounds = true;

        _settings = SettingsStore.Load();
        _provider = _settings.ProviderType;
        ReconcileAutostart();

        _input = new MultiLineTextBox
        {
            Background = Color.Transparent,
            BorderBrush = Color.Transparent,
            BorderThickness = 0,
            CornerRadius = 0,
            Padding = new Thickness(16, 0, 16, 16),
            FontFamily = Fonts.Sans,
            FontSize = InputFontSize,
            Foreground = Palette.Ink,
            Placeholder = "Введите текст…",
            PlaceholderForeground = Palette.Zinc500,
            CaretBrush = Colors.White,
            SelectionBackground = Palette.White(0.20),
            SelectionForeground = null,
            Wrap = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            AcceptTab = false,
        };
        _input.ClipboardService = SystemClipboard.Service;
        _input.TextChanged += OnInputTextChanged;

        Add(_input);

        _debounceTimer.Tick += OnDebounceTick;
        _animTimer.Tick += OnAnimTick;
        _tipTimer.Tick += OnTipTick;
        _toastTimer.Tick += OnToastTick;
        _tts.PlaybackEnded += OnTtsEnded;
    }

    private void ReconcileAutostart()
    {
        try
        {
            var actual = AutostartService.IsEnabled();
            if (!actual && _settings.Autostart && AutostartService.HasStaleEntry()
                && AutostartService.TrySet(true, out _))
            {
                actual = AutostartService.IsEnabled();
            }

            if (actual != _settings.Autostart)
            {
                _settings.Autostart = actual;
                SettingsStore.Save(_settings);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Не удалось проверить автозагрузку: {ex.Message}");
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _input.Measure(new Size(LeftWidth, Math.Max(0, WindowHeight - InputTop)));
        return new Size(WindowWidth, WindowHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _input.Arrange(new Rect(0, InputTop, LeftWidth, Math.Max(0, finalSize.Height - InputTop)));
        return finalSize;
    }

    public void FocusInput(bool selectAll)
    {
        _input.Focus();
        if (selectAll)
        {
            _input.SelectAll();
        }
    }

    public string MainShortcut => _settings.MainShortcut;

    public void SetEffectiveShortcut(string shortcut)
    {
        if (!string.Equals(_settings.MainShortcut, shortcut, StringComparison.OrdinalIgnoreCase))
        {
            _settings.MainShortcut = shortcut;
        }
    }

    public void FocusView()
    {
        Focus();
    }

    public void OnActivated()
    {
        if (!_isSettingsOpen && _openSelect == SelectKind.None && !_ctxOpen)
        {
            FocusInput(selectAll: true);
        }
    }

    public void OnHidden()
    {
        ResetSession();
        CloseOverlays();
        if (_isSettingsOpen)
        {
            _isSettingsOpen = false;
            _recordingShortcut = false;
            _draft = null;
            _settingsError = null;
        }

        _debounceTimer.Stop();
        _tipTimer.Stop();
        _toastTimer.Stop();
        _toast = null;
        InvalidateVisual();
    }

    public void DisposeView()
    {
        StopTts();
        _debounceTimer.Stop();
        _animTimer.Stop();
        _tipTimer.Stop();
        _toastTimer.Stop();
        _toastTimer.Dispose();
        _debounceTimer.Dispose();
        _animTimer.Dispose();
        _tipTimer.Dispose();
    }

    // ── Ввод и перевод ────────────────────────────────────────────────────

    private void OnInputTextChanged(string value)
    {
        if (_suppressInputChange)
        {
            return;
        }

        _text = value;
        ClearTranslationSelection();
        RestartDebounce();
        InvalidateVisual();
    }

    private void SetInputText(string value, bool debounce)
    {
        if (_input.Text != value)
        {
            _suppressInputChange = true;
            _input.Text = value;
            _suppressInputChange = false;
        }

        _text = value;
        ClearTranslationSelection();
        if (debounce)
        {
            RestartDebounce();
        }
        else
        {
            _debounceTimer.Stop();
        }

        InvalidateVisual();
    }

    private void RestartDebounce()
    {
        _debounceTimer.Stop();
        _debounceTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_settings.DebounceMs, 150, 800));
        _debounceTimer.Start();
    }

    private void OnDebounceTick()
    {
        _debounceTimer.Stop();
        _ = TranslateAsync(_text);
    }

    private async Task TranslateAsync(string rawText)
    {
        var trimmed = rawText.Trim();
        var requestId = ++_requestId;

        if (trimmed.Length == 0)
        {
            _result = null;
            _flatItems = [];
            _error = null;
            _isLoading = false;
            _targetLangUsed = null;
            _selectedIndex = -1;
            _resultScroll = 0;
            ClearTranslationSelection();
            StopAnim();
            InvalidateVisual();
            return;
        }

        var effectiveTarget = TextUtil.ResolveTargetLang(
            trimmed, _targetLang, _settings.NativeLang, _settings.SecondLang);

        _isLoading = true;
        _error = null;
        StartAnim();
        InvalidateVisual();

        try
        {
            var response = await _translator.TranslateAsync(trimmed, _sourceLang, effectiveTarget, _provider);
            if (requestId != _requestId)
            {
                return;
            }

            _result = response;
            _flatItems = DictionaryFlattening.Flatten(response.Dictionary);
            _targetLangUsed = effectiveTarget;
            _selectedIndex = -1;
            _resultScroll = 0;
            ClearTranslationSelection();
        }
        catch (Exception ex)
        {
            if (requestId != _requestId)
            {
                return;
            }

            _error = ex is TranslateException
                ? ex.Message
                : string.IsNullOrWhiteSpace(ex.Message) ? "Неизвестная ошибка перевода" : ex.Message;
            _result = null;
            _flatItems = [];
            _targetLangUsed = null;
            _selectedIndex = -1;
            _resultScroll = 0;
            ClearTranslationSelection();
        }
        finally
        {
            if (requestId == _requestId)
            {
                _isLoading = false;
                StopAnim();
                InvalidateVisual();
            }
        }
    }

    private void ClearTranslationState()
    {
        _requestId++;
        _debounceTimer.Stop();
        _result = null;
        _flatItems = [];
        _error = null;
        _isLoading = false;
        _targetLangUsed = null;
        _selectedIndex = -1;
        _resultScroll = 0;
        _resultMaxScroll = 0;
        ClearTranslationSelection();
        StopAnim();
    }

    public void ResetSession()
    {
        StopTts();
        ClearTranslationState();
        SetInputText(string.Empty, debounce: false);
        _input.Select(0, 0);
        InvalidateVisual();
    }

    // ── Анимация ──────────────────────────────────────────────────────────

    private void StartAnim()
    {
        if (_animRunning)
        {
            return;
        }

        _animRunning = true;
        _animMs = 0;
        _animTimer.Start();
    }

    private void StopAnim()
    {
        _animRunning = false;
        _animTimer.Stop();
    }

    private void OnAnimTick()
    {
        _animMs += 33;
        if (!_isLoading)
        {
            StopAnim();
            return;
        }

        InvalidateVisual();
    }

    // ── TTS ───────────────────────────────────────────────────────────────

    private async Task PlayTtsAsync(string value, string lang)
    {
        if (_isTtsPlaying)
        {
            StopTts();
            return;
        }

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        StopTts();
        var id = ++_ttsRequestId;
        try
        {
            var bytes = await _translator.FetchTtsAudioAsync(trimmed, lang == TextUtil.Auto ? "en" : lang);
            if (id != _ttsRequestId)
            {
                return;
            }

            if (bytes.Length == 0)
            {
                throw new InvalidOperationException("Пустой аудиоответ");
            }

            var dispatcher = Application.Current.Dispatcher;
            if (!_tts.Play(bytes, dispatcher))
            {
                ShowToast("Не удалось воспроизвести озвучку");
                return;
            }

            _isTtsPlaying = true;
            InvalidateVisual();
        }
        catch (Exception ex)
        {
            if (id != _ttsRequestId)
            {
                return;
            }

            Console.Error.WriteLine($"[tts] {ex.Message}");
            StopTts();
            ShowToast("Не удалось воспроизвести озвучку");
        }
    }

    private void StopTts()
    {
        _ttsRequestId++;
        _tts.Stop();
        if (_isTtsPlaying)
        {
            _isTtsPlaying = false;
            InvalidateVisual();
        }
    }

    private void OnTtsEnded()
    {
        if (_isTtsPlaying)
        {
            _isTtsPlaying = false;
            InvalidateVisual();
        }
    }

    private void ToggleTts()
    {
        if (_result is null)
        {
            return;
        }

        var effectiveTarget = _targetLangUsed ?? TextUtil.ResolveTargetLang(
            _text, _targetLang, _settings.NativeLang, _settings.SecondLang);
        _ = PlayTtsAsync(_result.TranslatedText, effectiveTarget);
    }

    // ── Копирование и тосты ───────────────────────────────────────────────

    private void CopyText(string value, bool hideAfter)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        var copied = Application.Current.PlatformServices.Clipboard?.TrySetText(value) == true ||
            SystemClipboard.TrySetText(value);
        if (!copied)
        {
            ShowToast("Не удалось скопировать");
            return;
        }

        if (hideAfter)
        {
            ResetSession();
            _window.HideTranslator();
        }
        else
        {
            ShowToast("Скопировано");
        }
    }

    private void ShowToast(string message)
    {
        _toast = message;
        _toastTimer.Stop();
        _toastTimer.Start();
        InvalidateVisual();
    }

    private void OnToastTick()
    {
        _toastTimer.Stop();
        _toast = null;
        InvalidateVisual();
    }

    // ── Языки и провайдер ─────────────────────────────────────────────────

    private void SetSourceLang(string value)
    {
        _sourceLang = value;
        _ = TranslateAsync(_text);
        InvalidateVisual();
    }

    private void SetTargetLang(string value)
    {
        _targetLang = value;
        _ = TranslateAsync(_text);
        InvalidateVisual();
    }

    private void SwapLanguages()
    {
        if (_sourceLang == TextUtil.Auto)
        {
            var concrete = _targetLang == TextUtil.Auto ? _settings.NativeLang : _targetLang;
            _sourceLang = concrete;
            _targetLang = TextUtil.Auto;
        }
        else
        {
            var previous = _sourceLang;
            _sourceLang = _targetLang == TextUtil.Auto ? TextUtil.Auto : _targetLang;
            _targetLang = previous;
        }

        _ = TranslateAsync(_text);
        InvalidateVisual();
    }

    private void ToggleProvider()
    {
        _provider = _provider == ProviderType.Google ? ProviderType.Bing : ProviderType.Google;
        _ = TranslateAsync(_text);
        InvalidateVisual();
    }

    // ── Клавиатура ────────────────────────────────────────────────────────

    public void HandleKeyDown(KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        if (_openSelect != SelectKind.None)
        {
            HandleSelectKey(e);
            return;
        }

        if (_ctxOpen)
        {
            if (e.Key == Key.Escape)
            {
                _ctxOpen = false;
                InvalidateVisual();
                e.Handled = true;
            }

            return;
        }

        if (_recordingShortcut)
        {
            HandleShortcutRecording(e);
            return;
        }

        if (_isSettingsOpen)
        {
            if (e.Key == Key.Escape)
            {
                CloseSettings();
                e.Handled = true;
            }

            return;
        }

        var ctrl = e.ControlKey || e.MetaKey;

        if (ctrl && e.Key == Key.U)
        {
            SetInputText(string.Empty, debounce: true);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && !e.ShiftKey && !e.ControlKey && !e.AltKey && !e.MetaKey)
        {
            ToggleProvider();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && ctrl)
        {
            ToggleTts();
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.A && !_input.IsFocused && _result is not null)
        {
            SelectAllTranslation();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && !e.ShiftKey && !e.ControlKey && !e.AltKey && !e.MetaKey)
        {
            if (_result is null)
            {
                return;
            }

            e.Handled = true;
            var selectedText = GetSelectedTranslation();
            if (selectedText.Length > 0)
            {
                CopyText(selectedText, hideAfter: true);
                return;
            }

            var item = _selectedIndex >= 0 && _selectedIndex < _flatItems.Count
                ? _flatItems[_selectedIndex]
                : null;
            CopyText(item?.Term ?? _result.TranslatedText, hideAfter: true);
            return;
        }

        if (ctrl && e.Key == Key.C)
        {
            if (_input.SelectionLength > 0 || _result is null)
            {
                return;
            }

            e.Handled = true;
            CopyTranslation(hideAfter: false);
            return;
        }

        if (e.Key is Key.Down or Key.Up)
        {
            if (_flatItems.Count == 0)
            {
                return;
            }

            e.Handled = true;
            var next = e.Key == Key.Down ? _selectedIndex + 1 : _selectedIndex - 1;
            if (next < -1)
            {
                next = _flatItems.Count - 1;
            }
            else if (next >= _flatItems.Count)
            {
                next = 0;
            }

            _selectedIndex = next;
            ClearTranslationSelection();
            EnsureSelectedChipVisible();
            InvalidateVisual();
            return;
        }

        if (e.Key == Key.Escape)
        {
            ResetSession();
            _window.HideTranslator();
            e.Handled = true;
        }
    }

    private void HandleShortcutRecording(KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            _recordingShortcut = false;
            InvalidateVisual();
            return;
        }

        var shortcut = BuildShortcut(e);
        if (shortcut is null)
        {
            return;
        }

        if (_draft is not null)
        {
            _draft.MainShortcut = shortcut;
        }

        _recordingShortcut = false;
        InvalidateVisual();
    }

    private static string? BuildShortcut(KeyEventArgs e)
    {
        if (e.IsRepeat)
        {
            return null;
        }

        string? key = e.Key switch
        {
            Key.A or Key.B or Key.C or Key.D or Key.E or Key.F or Key.G or Key.H or Key.I or Key.J or Key.K
                or Key.L or Key.M or Key.N or Key.O or Key.P or Key.Q or Key.R or Key.S or Key.T or Key.U
                or Key.V or Key.W or Key.X or Key.Y or Key.Z => e.Key.ToString(),
            Key.D0 or Key.D1 or Key.D2 or Key.D3 or Key.D4 or Key.D5 or Key.D6 or Key.D7 or Key.D8 or Key.D9
                => ((int)(e.Key - Key.D0)).ToString(),
            Key.F1 or Key.F2 or Key.F3 or Key.F4 or Key.F5 or Key.F6 or Key.F7 or Key.F8 or Key.F9 or Key.F10
                or Key.F11 or Key.F12 or Key.F13 or Key.F14 or Key.F15 or Key.F16 or Key.F17 or Key.F18
                or Key.F19 or Key.F20 or Key.F21 or Key.F22 or Key.F23 or Key.F24 => e.Key.ToString(),
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Enter => "Enter",
            Key.Backspace => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Up => "ArrowUp",
            Key.Down => "ArrowDown",
            Key.Left => "ArrowLeft",
            Key.Right => "ArrowRight",
            _ => null,
        };

        if (key is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (ShortcutFormat.IsMac)
        {
            if (e.MetaKey || e.ControlKey)
            {
                parts.Add("CommandOrControl");
            }
        }
        else
        {
            if (e.ControlKey)
            {
                parts.Add("CommandOrControl");
            }

            if (e.MetaKey)
            {
                parts.Add("Super");
            }
        }

        if (e.AltKey)
        {
            parts.Add("Alt");
        }

        if (e.ShiftKey)
        {
            parts.Add("Shift");
        }

        if (parts.Count == 0)
        {
            return null;
        }

        parts.Add(key);
        return string.Join("+", parts);
    }

    // ── Мышь ──────────────────────────────────────────────────────────────

    public bool BeginContextMenu(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        HideTooltip(false);
        CloseSelect(false);

        if (_isSettingsOpen)
        {
            return false;
        }

        var inInput = new Rect(0, InputTop, LeftWidth, WindowHeight - InputTop).Contains(p);
        var inResult = _translationTextRect.Contains(p);
        if (!inInput && !inResult)
        {
            return false;
        }

        _ctxOpen = true;
        _ctxAnchor = p;
        _ctxEditable = inInput;
        _ctxHasSelection = inInput ? _input.SelectionLength > 0 : HasTranslationSelection;
        _pressedId = null;
        FocusView();
        InvalidateVisual();
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        HideTooltip(false);
        var p = e.GetPosition(this);

        if (e.Button == MouseButton.Right)
        {
            if (_ctxOpen)
            {
                _ctxOpen = false;
                InvalidateVisual();
            }

            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        Focus();
        var region = HitTestRegion(p);
        _pressedId = region?.Id;

        if (region is not null && region.Id == "result-text")
        {
            _pressedId = null;
            if (_ctxOpen)
            {
                _ctxOpen = false;
            }

            BeginTranslationSelection(p);
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        if (region is null)
        {
            if (_ctxOpen)
            {
                _ctxOpen = false;
                InvalidateVisual();
            }

            return;
        }

        if (region.Id == "drag")
        {
            _pressedId = null;
            LastDragActivityUtc = DateTime.UtcNow;
            _window.DragMove();
            LastDragActivityUtc = DateTime.UtcNow;
            e.Handled = true;
            return;
        }

        if (region.Id == "debounce-slider")
        {
            _sliderDragging = true;
            UpdateSliderFromX(p.X);
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);

        if (_translationSelecting)
        {
            if (e.LeftButton)
            {
                UpdateTranslationSelection(p);
                return;
            }

            _translationSelecting = false;
        }

        if (_sliderDragging)
        {
            if (e.LeftButton)
            {
                UpdateSliderFromX(p.X);
                return;
            }

            _sliderDragging = false;
        }

        UpdateHover(p);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var p = e.GetPosition(this);

        if (_translationSelecting)
        {
            if (e.Button == MouseButton.Left)
            {
                UpdateTranslationSelection(p);
                _translationSelecting = false;
            }

            return;
        }

        if (_sliderDragging)
        {
            _sliderDragging = false;
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        var pressed = _pressedId;
        _pressedId = null;
        if (pressed is null)
        {
            return;
        }

        var region = HitTestRegion(p);
        if (region is not null && region.Id == pressed)
        {
            region.Click?.Invoke();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        ClearHover();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var p = e.GetPosition(this);
        HideTooltip(false);

        if (_openSelect != SelectKind.None && _selectMenuRect.Contains(p))
        {
            ScrollSelect(-e.Delta.Y * 48);
            e.Handled = true;
            return;
        }

        if (_ctxOpen && _ctxMenuRect.Contains(p))
        {
            e.Handled = true;
            return;
        }

        if (_isSettingsOpen)
        {
            if (_settingsBodyRect.Contains(p))
            {
                SetSettingsScroll(_settingsScroll - e.Delta.Y * 48);
                e.Handled = true;
            }

            return;
        }

        if (p.X >= LeftWidth && p.Y >= ResultViewportY)
        {
            SetResultScroll(_resultScroll - e.Delta.Y * 48);
            e.Handled = true;
        }
    }

    private void SetResultScroll(double value)
    {
        var clamped = Math.Clamp(value, 0, _resultMaxScroll);
        if (Math.Abs(clamped - _resultScroll) < 0.01)
        {
            return;
        }

        _resultScroll = clamped;
        InvalidateVisual();
    }

    private void EnsureSelectedChipVisible()
    {
        if (_selectedIndex < 0)
        {
            return;
        }

        // Геометрия чипов сохраняется при отрисовке; прокручиваем к выбранному.
        if (_selectedIndex >= _chipRects.Length)
        {
            return;
        }

        var rect = _chipRects[_selectedIndex];
        if (rect.IsEmpty)
        {
            return;
        }

        var top = ResultViewportY;
        var bottom = ResultViewportY + ResultViewportHeight;
        if (rect.Top < top)
        {
            SetResultScroll(_resultScroll + rect.Top - top);
        }
        else if (rect.Bottom > bottom)
        {
            SetResultScroll(_resultScroll + rect.Bottom - bottom);
        }
    }

    // ── Регионы / hover / подсказки ───────────────────────────────────────

    private Region? AddRegion(
        string id,
        Rect rect,
        Action? click = null,
        string? tip = null,
        string? tipKeys = null,
        Action? enter = null,
        bool disabled = false,
        CursorType? cursor = CursorType.Hand)
    {
        var region = new Region
        {
            Id = id,
            Rect = rect,
            Click = disabled ? null : click,
            Enter = disabled ? null : enter,
            Tip = disabled ? null : tip,
            TipKeys = disabled ? null : tipKeys,
            Cursor = disabled ? null : cursor,
        };
        _regions.Add(region);
        return region;
    }

    private Region? HitTestRegion(Point p)
    {
        for (var i = _regions.Count - 1; i >= 0; i--)
        {
            if (_regions[i].Rect.Contains(p))
            {
                return _regions[i];
            }
        }

        return null;
    }

    private bool IsHovered(string id) => _hoverId == id;

    private void UpdateHover(Point p)
    {
        var region = HitTestRegion(p);
        var id = region?.Id ?? string.Empty;
        if (id == _hoverId)
        {
            return;
        }

        _hoverId = id;
        Cursor = region?.Cursor;
        region?.Enter?.Invoke();

        if (region is not null && region.Tip is not null)
        {
            StartTooltip(region, id);
        }
        else
        {
            HideTooltip(invalidate: true);
        }

        InvalidateVisual();
    }

    private void ClearHover()
    {
        if (_hoverId.Length > 0)
        {
            _hoverId = string.Empty;
            Cursor = null;
            InvalidateVisual();
        }

        HideTooltip(invalidate: true);
    }

    private void StartTooltip(Region region, string id)
    {
        _tipTimer.Stop();
        _tipId = id;
        _tipLabel = region.Tip;
        _tipKeys = region.TipKeys;
        _tipAnchor = region.Rect;
        _tipVisible = false;
        if (_tipLabel is null)
        {
            HideTooltip(invalidate: false);
            return;
        }

        _tipTimer.Start();
    }

    private void OnTipTick()
    {
        _tipTimer.Stop();
        if (!string.IsNullOrEmpty(_hoverId) && _hoverId == _tipId)
        {
            _tipVisible = true;
            InvalidateVisual();
        }
    }

    private void HideTooltip(bool invalidate)
    {
        _tipTimer.Stop();
        var wasVisible = _tipVisible;
        _tipVisible = false;
        _tipId = string.Empty;
        _tipLabel = null;
        _tipKeys = null;
        if (invalidate && wasVisible)
        {
            InvalidateVisual();
        }
    }

    // ── Отрисовка: основное ───────────────────────────────────────────────

    protected override void OnRender(IGraphicsContext context)
    {
        base.OnRender(context);
        _regions.Clear();
        _chipRects = [];
        _chipIndices = [];

        context.FillRectangle(new Rect(0, 0, WindowWidth, WindowHeight), Palette.Surface);
        DrawToolbar(context);
        DrawInputPanel(context);
        DrawResultPanel(context);
    }

    protected override void OnRenderOverlay(IGraphicsContext context)
    {
        base.OnRenderOverlay(context);

        if (_isSettingsOpen)
        {
            DrawSettingsOverlay(context);
        }

        DrawToast(context);

        if (_openSelect != SelectKind.None)
        {
            DrawSelectOverlay(context);
        }

        if (_ctxOpen)
        {
            DrawContextMenu(context);
        }

        DrawTooltip(context);
    }

    private void DrawToolbar(IGraphicsContext context)
    {
        var dpi = Dpi;
        var hoverDrag = IsHovered("drag");
        AddRegion("drag", new Rect(0, 0, WindowWidth, DragHeight), tip: "Перетащить окно", cursor: null);
        context.FillRoundedRectangle(
            new Rect((WindowWidth - 40) / 2, 6.5, 40, 3), 1.5, 1.5,
            hoverDrag ? Palette.White(0.25) : Palette.White(0.15));

        // Группа языков
        var sourceLabel = ShortLabel(_sourceLang);
        var targetLabel = _targetLang == TextUtil.Auto
            ? $"Auto ({Languages.ShortLabel(_settings.NativeLang)}/{Languages.ShortLabel(_settings.SecondLang)})"
            : ShortLabel(_targetLang);

        var sourceTextW = Draw.Measure(sourceLabel, 11, FontWeight.Normal, mono: true, letterSpacing: 0.6, dpi: dpi).Width;
        var targetTextW = Draw.Measure(targetLabel, 11, FontWeight.Normal, mono: true, letterSpacing: 0.6, dpi: dpi).Width;
        const double chevron = 12;
        const double selectGap = 8;
        const double selectPad = 20;
        var sourceW = Math.Max(58, sourceTextW + chevron + selectGap + selectPad);
        var targetW = Math.Max(80, targetTextW + chevron + selectGap + selectPad);
        const double swapW = 30;
        var groupW = sourceW + swapW + targetW + 2;

        var groupRect = new Rect(16, ToolbarY, groupW, ToolbarHeight);
        context.FillRoundedRectangle(groupRect, 8, 8, Palette.White(0.03));
        Draw.RoundedBorder(context, groupRect, 8, Palette.Line, 1);

        // Source select
        var sourceRect = new Rect(17, ToolbarY + 1, sourceW, ToolbarHeight - 2);
        if (IsHovered("select-source"))
        {
            context.FillRectangle(sourceRect, Palette.White(0.07));
        }

        Draw.Text(context, sourceLabel, new Rect(sourceRect.X + 10, sourceRect.Y, sourceTextW, sourceRect.Height),
            11, Palette.Zinc300, mono: true, letterSpacing: 0.6, dpi: dpi);
        Draw.IconCentered(context, Icons.ChevronDown,
            new Rect(sourceRect.Right - 10 - chevron, sourceRect.Y, chevron, sourceRect.Height), 12, Palette.Zinc500, 2);
        AddRegion("select-source", sourceRect, click: () => OpenSelect(SelectKind.SourceLang, sourceRect),
            tip: "Исходный язык", tipKeys: null);

        // Swap
        var swapRect = new Rect(sourceRect.Right, ToolbarY + 1, swapW, ToolbarHeight - 2);
        context.FillRoundedRectangle(new Rect(swapRect.X, swapRect.Y, 1, swapRect.Height), 0.5, 0.5, Palette.Line);
        context.FillRoundedRectangle(new Rect(swapRect.Right - 1, swapRect.Y, 1, swapRect.Height), 0.5, 0.5, Palette.Line);
        if (IsHovered("swap-langs"))
        {
            context.FillRectangle(swapRect, Palette.White(0.05));
        }

        Draw.IconCentered(context, Icons.ArrowLeftRight, swapRect, 14,
            IsHovered("swap-langs") ? Colors.White : Palette.White(0.65), 1.8);
        AddRegion("swap-langs", swapRect, click: SwapLanguages, tip: "Поменять языки местами");

        // Target select
        var targetRect = new Rect(swapRect.Right, ToolbarY + 1, targetW, ToolbarHeight - 2);
        if (IsHovered("select-target"))
        {
            context.FillRectangle(targetRect, Palette.White(0.07));
        }

        Draw.Text(context, targetLabel, new Rect(targetRect.X + 10, targetRect.Y, targetTextW, targetRect.Height),
            11, Palette.Zinc300, mono: true, letterSpacing: 0.6, dpi: dpi);
        Draw.IconCentered(context, Icons.ChevronDown,
            new Rect(targetRect.Right - 10 - chevron, targetRect.Y, chevron, targetRect.Height), 12, Palette.Zinc500, 2);
        AddRegion("select-target", targetRect, click: () => OpenSelect(SelectKind.TargetLang, targetRect),
            tip: "Целевой язык");

        // Провайдер
        var providerLabel = _provider == ProviderType.Google ? "GOOGLE" : "BING";
        var providerTextW = Draw.Measure(providerLabel, 11, FontWeight.Medium, mono: true, letterSpacing: 0.6, dpi: dpi).Width;
        var providerW = 8 + 14 + 6 + providerTextW + 8;
        var providerRect = new Rect(groupRect.Right + 8, ToolbarY, providerW, ToolbarHeight);
        if (IsHovered("provider"))
        {
            context.FillRoundedRectangle(providerRect, 6, 6, Palette.White(0.05));
        }

        Draw.IconCentered(context, Icons.Globe, new Rect(providerRect.X + 8, providerRect.Y, 14, providerRect.Height),
            14, IsHovered("provider") ? Colors.White : Palette.Zinc300, 1.8);
        Draw.Text(context, providerLabel,
            new Rect(providerRect.X + 8 + 14 + 6, providerRect.Y, providerTextW, providerRect.Height),
            11, IsHovered("provider") ? Colors.White : Palette.Zinc300,
            weight: FontWeight.Medium, mono: true, letterSpacing: 0.6, dpi: dpi);
        AddRegion("provider", providerRect, click: ToggleProvider, tip: "Сменить провайдера", tipKeys: "Tab");

        // Правая часть: спиннер и настройки
        var settingsRect = new Rect(WindowWidth - 16 - 30, ToolbarY, 30, 30);
        if (IsHovered("settings"))
        {
            context.FillRoundedRectangle(settingsRect, 6, 6, Palette.White(0.06));
        }

        Draw.IconCentered(context, Icons.Settings, settingsRect, 16,
            IsHovered("settings") ? Colors.White : Palette.Zinc400, 1.8);
        AddRegion("settings", settingsRect, click: OpenSettings, tip: "Настройки", cursor: CursorType.Hand);

        if (_isLoading)
        {
            DrawSpinner(context, new Point(settingsRect.X - 4 - 7, ToolbarY + 15), 14, Palette.Zinc400);
        }

        // Разделитель и полоса загрузки
        context.FillRoundedRectangle(new Rect(0, DividerY, WindowWidth, 1), 0.5, 0.5, Palette.Line);
        if (_isLoading)
        {
            var factor = 0.5 + 0.5 * Math.Abs(Math.Cos(_animMs / 2000.0 * Math.PI * 2));
            context.FillRoundedRectangle(new Rect(0, DividerY + 1, WindowWidth / 3.0, 1), 0.5, 0.5,
                Palette.White(0.40 * factor));
        }
    }

    private void DrawInputPanel(IGraphicsContext context)
    {
        var dpi = Dpi;
        context.FillRoundedRectangle(new Rect(LeftWidth - 1, ContentY, 1, WindowHeight - ContentY), 0.5, 0.5, Palette.Line);

        Draw.Text(context, "ВВОД", new Rect(16, ContentY, 120, HeaderHeight),
            10, Palette.Zinc400, weight: FontWeight.Medium, mono: true, letterSpacing: 1.6, dpi: dpi);

        if (!string.IsNullOrEmpty(_text))
        {
            var label = "Очистить";
            var textW = Draw.Measure(label, 11, FontWeight.Normal, dpi: dpi).Width;
            var btnW = 6 + 12 + 4 + textW + 6;
            var btnRect = new Rect(LeftWidth - 16 - btnW, ContentY + (HeaderHeight - 20) / 2, btnW, 20);
            if (IsHovered("clear"))
            {
                context.FillRoundedRectangle(btnRect, 6, 6, Palette.White(0.06));
            }

            var color = IsHovered("clear") ? Colors.White : Palette.Zinc400;
            Draw.IconCentered(context, Icons.X, new Rect(btnRect.X + 6, btnRect.Y, 12, btnRect.Height), 12, color, 1.8);
            Draw.Text(context, label, new Rect(btnRect.X + 6 + 12 + 4, btnRect.Y, textW, btnRect.Height),
                11, color, dpi: dpi);
            AddRegion("clear", btnRect, click: () => SetInputText(string.Empty, debounce: true),
                tip: "Очистить ввод", tipKeys: "Ctrl+U");
        }
    }

    private void DrawSpinner(IGraphicsContext context, Point center, double size, Color color)
    {
        var angle = _animMs / 900.0 * Math.PI * 2;
        context.Save();
        context.Translate(center.X, center.Y);
        context.Rotate(angle);
        Draw.Icon(context, Icons.Loader, new Rect(-size / 2, -size / 2, size, size), color, 1.8);
        context.Restore();
    }

    private static string ShortLabel(string code) => Languages.ShortLabel(code);
}
