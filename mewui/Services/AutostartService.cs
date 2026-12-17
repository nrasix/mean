using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Mean;

/// <summary>Автозапуск приложения при входе в систему (реестр Windows / XDG autostart / LaunchAgent).</summary>
public static class AutostartService
{
    private const string WinRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WinValueName = "Mean";

    public static bool IsEnabled()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return WindowsIsEnabled();
            }

            var path = AutostartFile();
            return path is not null && File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySet(bool enabled, out string? error)
    {
        error = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return enabled ? WindowsSet(true, out error) : WindowsSet(false, out error);
            }

            if (enabled)
            {
                WriteUnixEntry();
            }
            else
            {
                var path = AutostartFile();
                if (path is not null && File.Exists(path))
                {
                    File.Delete(path);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string? ExecutablePath()
    {
        var path = Environment.ProcessPath;
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static string? AutostartFile()
    {
        if (OperatingSystem.IsMacOS())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "LaunchAgents", "com.mean.translator.plist");
        }

        if (OperatingSystem.IsLinux())
        {
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(config))
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                config = Path.Combine(home, ".config");
            }

            return Path.Combine(config, "autostart", "mean.desktop");
        }

        return null;
    }

    private static void WriteUnixEntry()
    {
        var exe = ExecutablePath() ?? throw new InvalidOperationException("Не удалось определить путь к приложению");
        var path = AutostartFile() ?? throw new PlatformNotSupportedException("Автозапуск не поддерживается на этой ОС");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        if (OperatingSystem.IsMacOS())
        {
            var escaped = System.Security.SecurityElement.Escape(exe) ?? exe;
            var plist =
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
                "<plist version=\"1.0\">\n<dict>\n" +
                "  <key>Label</key><string>com.mean.translator</string>\n" +
                "  <key>ProgramArguments</key><array>\n" +
                $"    <string>{escaped}</string>\n    <string>--background</string>\n" +
                "  </array>\n" +
                "  <key>RunAtLoad</key><true/>\n" +
                "</dict>\n</plist>\n";
            File.WriteAllText(path, plist, new UTF8Encoding(false));
            return;
        }

        var exec = exe.Contains(' ') ? $"\"{exe}\" --background" : $"{exe} --background";
        var desktop =
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Name=Mean\n" +
            "Comment=Лаунчер-переводчик\n" +
            $"Exec={exec}\n" +
            "Terminal=false\n" +
            "X-GNOME-Autostart-enabled=true\n";
        File.WriteAllText(path, desktop, new UTF8Encoding(false));
    }

    public static bool HasStaleEntry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            return WindowsReadCommand() is not null && !WindowsIsEnabled();
        }
        catch
        {
            return false;
        }
    }

    private static string? WindowsReadCommand()
    {
        var size = 0;
        if (RegGetValueW(HkeyCurrentUser, WinRunKey, WinValueName, RrfRtRegSz, out _, null, ref size) != 0
            || size <= 2)
        {
            return null;
        }

        var buffer = new byte[size];
        if (RegGetValueW(HkeyCurrentUser, WinRunKey, WinValueName, RrfRtRegSz, out _, buffer, ref size) != 0)
        {
            return null;
        }

        return Encoding.Unicode.GetString(buffer, 0, Math.Max(0, Math.Min(size, buffer.Length) - 2)).Trim();
    }

    private static bool WindowsIsEnabled()
    {
        var exe = ExecutablePath();
        if (string.IsNullOrWhiteSpace(exe))
        {
            return false;
        }

        var command = WindowsReadCommand();
        return string.Equals(command, $"\"{exe}\" --background", StringComparison.OrdinalIgnoreCase);
    }

    private static bool WindowsSet(bool enabled, out string? error)
    {
        error = null;
        var subkey = WinRunKey;
        if (RegCreateKeyExW(HkeyCurrentUser, subkey, 0, null, 0, KeySetValue | KeyQueryValue, IntPtr.Zero,
                out var key, out _) != 0)
        {
            error = "Не удалось открыть реестр Windows";
            return false;
        }

        try
        {
            if (!enabled)
            {
                var deleted = RegDeleteValueW(key, WinValueName);
                if (deleted != 0 && deleted != 2)
                {
                    error = "Не удалось удалить запись автозапуска";
                    return false;
                }

                return true;
            }

            var exe = ExecutablePath() ?? throw new InvalidOperationException("Не удалось определить путь к приложению");
            var command = $"\"{exe}\" --background";
            var bytes = Encoding.Unicode.GetBytes(command + "\0");
            if (RegSetValueExW(key, WinValueName, 0, RegSz, bytes, bytes.Length) != 0)
            {
                error = "Не удалось записать автозапуск в реестр";
                return false;
            }

            return true;
        }
        finally
        {
            RegCloseKey(key);
        }
    }

    private const int HkeyCurrentUser = unchecked((int)0x80000001);
    private const int KeySetValue = 0x0002;
    private const int KeyQueryValue = 0x0001;
    private const int RegSz = 1;
    private const int RrfRtRegSz = 0x00000002;

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyExW(int hKey, string subKey, int options, int samDesired, out IntPtr result);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegCreateKeyExW(int hKey, string subKey, int reserved, string? classType, int options,
        int samDesired, IntPtr securityAttributes, out IntPtr result, out int disposition);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueExW(IntPtr hKey, string valueName, int reserved, int type, byte[] data, int dataSize);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegDeleteValueW(IntPtr hKey, string valueName);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(IntPtr hKey, string valueName, IntPtr reserved, out int type,
        byte[]? data, ref int dataSize);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegGetValueW(int hKey, string? subKey, string? valueName, int flags, out int type,
        byte[]? data, ref int dataSize);

    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr hKey);
}
