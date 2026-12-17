using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace Mean;

internal static class Program
{
    private static TranslatorWindow? _window;
    private static TrayIcon? _tray;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test", StringComparer.Ordinal))
        {
            return SelfTest.Run();
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
            }
            catch
            {
                // Поток уже инициализирован.
            }
        }

        RegisterPlatformAndBackend();
        Fonts.Register();

        var background = args.Contains("--background", StringComparer.Ordinal);

        Application
            .Create()
            .WithApplicationId("Mean")
            .UseTheme(ThemeVariant.Dark)
            .WithShutdownMode(ShutdownMode.OnExplicitShutdown)
            .OnStartup(() => Start(background))
            .Run();

        return 0;
    }

    private static void Start(bool background)
    {
        var window = new TranslatorWindow();
        _window = window;

        var showCommand = new Command("mean.show", "_Открыть");
        var settingsCommand = new Command("mean.settings", "_Настройки");
        var toggleCommand = new Command("mean.toggle", "Показать или скрыть");
        var exitCommand = new Command("mean.exit", "В_ыход");

        var commands = Application.Current.Commands;
        commands.Register(showCommand, () => window.ShowTranslator());
        commands.Register(settingsCommand, () => window.ShowSettings());
        commands.Register(toggleCommand, () => window.ToggleTranslator());
        commands.Register(exitCommand, Exit);

        TryCreateTray(showCommand, settingsCommand, toggleCommand, exitCommand);

        if (!background || _tray is null)
        {
            window.ShowTranslator();
        }
    }

    private static void TryCreateTray(
        Command showCommand,
        Command settingsCommand,
        Command toggleCommand,
        Command exitCommand)
    {
        if (!TrayIcon.IsSupported)
        {
            return;
        }

        try
        {
            var menu = new ContextMenu()
                .Items(new MenuItem(showCommand), new MenuItem(settingsCommand))
                .Separator()
                .Item(exitCommand);

            var iconBytes = LoadResource("Mean.Assets.icon.ico");
            var tray = new TrayIcon
            {
                Icon = iconBytes is null ? null : IconSource.FromBytes(iconBytes),
                ToolTipText = "Mean — переводчик",
                ContextMenu = menu,
                Command = toggleCommand,
            };
            tray.IsVisible = true;
            _tray = tray;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[tray] не удалось создать иконку в трее: {ex.Message}");
            _tray = null;
        }
    }

    private static byte[]? LoadResource(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static void Exit()
    {
        try
        {
            _tray?.Dispose();
            _tray = null;
            _window?.PrepareExit();
        }
        finally
        {
            Application.Shutdown();
        }
    }

    private static void RegisterPlatformAndBackend()
    {
        if (OperatingSystem.IsWindows())
        {
            Win32Platform.Register();
            Direct2DBackend.Register();
        }
        else if (OperatingSystem.IsMacOS())
        {
            MacOSPlatform.Register();
            MewVGMacOSBackend.Register();
        }
        else if (OperatingSystem.IsLinux())
        {
            X11Platform.Register();
            MewVGX11Backend.Register();
        }
        else
        {
            throw new PlatformNotSupportedException("Платформа не поддерживается");
        }
    }
}
