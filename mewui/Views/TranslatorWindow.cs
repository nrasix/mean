using Aprillz.MewUI;
using Aprillz.MewUI.Controls;
using Aprillz.MewUI.Input;

namespace Mean;

/// <summary>Главное окно переводчика: фиксированный размер, без рамки, поверх всех окон.</summary>
public sealed class TranslatorWindow : Window
{
    private readonly AppView _view;
    private readonly GlobalHotkey _hotkey = new();
    private readonly DispatcherTimer _dragCheckTimer;
    private bool _allowClose;
    private bool _shown;

    public TranslatorWindow()
    {
        Title = "Mean";
        WindowSize = WindowSize.Fixed(AppView.WindowWidth, AppView.WindowHeight);
        Borderless = true;
        Topmost = true;
        ShowInTaskbar = false;
        StartupLocation = WindowStartupLocation.CenterScreen;
        Padding = new Thickness(0);

        Icon = LoadIcon();

        _view = new AppView(this);
        _hotkey.Apply(_view.MainShortcut, OnHotkey);
        if (_hotkey.ActiveShortcut is { } activeShortcut)
        {
            _view.SetEffectiveShortcut(activeShortcut);
        }

        if (OperatingSystem.IsWindows())
        {
            AllowsTransparency = true;
            Background = Color.Transparent;
            Content = new Border
            {
                CornerRadius = 10,
                Background = Palette.Surface,
                Padding = new Thickness(0),
                ClipToBounds = true,
                Child = _view,
            };
        }
        else
        {
            Background = Palette.Surface;
            Content = _view;
        }

        _dragCheckTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(300));
        _dragCheckTimer.Tick += OnDragCheckTick;

        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseDown += OnPreviewMouseDown;
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        Closed += OnClosed;
        Closing += OnClosing;
    }

    private static IconSource? LoadIcon()
    {
        try
        {
            using var stream = typeof(TranslatorWindow).Assembly.GetManifestResourceStream("Mean.Assets.icon.ico");
            if (stream is null)
            {
                return null;
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return IconSource.FromBytes(memory.ToArray());
        }
        catch
        {
            return null;
        }
    }

    private void OnPreviewKeyDown(KeyEventArgs e) => _view.HandleKeyDown(e);

    private void OnPreviewMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButton.Right && _view.BeginContextMenu(e))
        {
            e.Handled = true;
        }
    }

    private void OnActivated()
    {
        _dragCheckTimer.Stop();
        _view.OnActivated();
    }

    private void OnDeactivated()
    {
        _view.StopPlayback();
        if (!_shown)
        {
            return;
        }

        var elapsed = (DateTime.UtcNow - _view.LastDragActivityUtc).TotalMilliseconds;
        if (elapsed < 350)
        {
            _dragCheckTimer.Stop();
            _dragCheckTimer.Start();
            return;
        }

        HideTranslator();
    }

    private void OnDragCheckTick()
    {
        _dragCheckTimer.Stop();
        if (!_shown || IsActive)
        {
            return;
        }

        var elapsed = (DateTime.UtcNow - _view.LastDragActivityUtc).TotalMilliseconds;
        if (elapsed < 350)
        {
            _dragCheckTimer.Start();
            return;
        }

        HideTranslator();
    }

    private void OnClosing(ClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        HideTranslator();
    }

    private void OnClosed()
    {
        _dragCheckTimer.Stop();
        _dragCheckTimer.Dispose();
        _hotkey.Dispose();
        _view.DisposeView();
    }

    private void OnHotkey()
    {
        Application.Current.Dispatcher?.BeginInvoke(() => ToggleTranslator());
    }

    public void ApplyShortcut(string shortcut)
    {
        _hotkey.Apply(shortcut, OnHotkey);
        if (_hotkey.ActiveShortcut is { } activeShortcut)
        {
            _view.SetEffectiveShortcut(activeShortcut);
        }
    }

    public void ShowTranslator()
    {
        _dragCheckTimer.Stop();
        if (!_shown)
        {
            Show();
            _shown = true;
        }

        Activate();
        Application.Current.Dispatcher?.BeginInvoke(() =>
        {
            if (_shown)
            {
                _view.FocusInput(selectAll: true);
            }
        });
    }

    public void HideTranslator()
    {
        _dragCheckTimer.Stop();
        _view.OnHidden();
        if (_shown)
        {
            Hide();
            _shown = false;
        }
    }

    public void ToggleTranslator()
    {
        if (_shown && IsActive)
        {
            HideTranslator();
        }
        else
        {
            ShowTranslator();
        }
    }

    public void ShowSettings()
    {
        ShowTranslator();
        Application.Current.Dispatcher?.BeginInvoke(() =>
        {
            if (_shown)
            {
                _view.OpenSettingsPublic();
            }
        });
    }

    public void ResetTranslatorSession()
    {
        _view.ResetSession();
    }

    public void PrepareExit()
    {
        _allowClose = true;
        _dragCheckTimer.Stop();
        _hotkey.Dispose();
        _view.DisposeView();
    }
}
