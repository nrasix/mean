using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Aprillz.MewUI;

namespace Mean;

/// <summary>Проигрывает MP3-озвучку: MCI на Windows, внешний плеер (ffplay/mpv/vlc/mpg123) на остальных ОС.</summary>
public sealed class TtsPlayer
{
    public event Action? PlaybackEnded;

    private IDispatcher? _dispatcher;
    private Process? _process;
    private DispatcherTimer? _mciTimer;
    private string? _tempFile;
    private int _generation;
    private bool _mciStarted;

    public bool IsPlaying => _process is not null || _mciTimer is not null;

    public bool Play(byte[] audio, IDispatcher? dispatcher)
    {
        Stop();
        if (audio.Length == 0)
        {
            return false;
        }

        _dispatcher = dispatcher;
        _tempFile = Path.Combine(Path.GetTempPath(), $"mean-tts-{Guid.NewGuid():N}.mp3");
        File.WriteAllBytes(_tempFile, audio);

        return OperatingSystem.IsWindows()
            ? StartMci(_tempFile)
            : StartExternal(_tempFile);
    }

    public void Stop()
    {
        _generation++;
        if (_mciTimer is not null)
        {
            _mciTimer.Tick -= OnMciTick;
            _mciTimer.Stop();
            _mciTimer = null;
        }

        if (OperatingSystem.IsWindows() && _mciStarted)
        {
            MciSendString("stop mean_tts", null, 0, IntPtr.Zero);
            MciSendString("close mean_tts", null, 0, IntPtr.Zero);
        }

        _mciStarted = false;

        if (_process is not null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Процесс уже завершился.
            }

            _process.Exited -= OnProcessExited;
            _process.Dispose();
            _process = null;
        }

        if (_tempFile is not null)
        {
            try
            {
                File.Delete(_tempFile);
            }
            catch
            {
                // Временный файл не критичен.
            }

            _tempFile = null;
        }
    }

    private bool StartMci(string file)
    {
        var open = $"open \"{file}\" type mpegvideo alias mean_tts";
        if (MciSendString(open, null, 0, IntPtr.Zero) != 0)
        {
            return false;
        }

        MciSendString("play mean_tts", null, 0, IntPtr.Zero);
        _mciStarted = true;
        _mciTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(180));
        _mciTimer.Tick += OnMciTick;
        _mciTimer.Start();
        return true;
    }

    private void OnMciTick()
    {
        var buffer = new StringBuilder(64);
        MciSendString("status mean_tts mode", buffer, buffer.Capacity, IntPtr.Zero);
        var mode = buffer.ToString().Trim();
        if (mode.Length == 0 || string.Equals(mode, "stopped", StringComparison.OrdinalIgnoreCase))
        {
            Finish();
        }
    }

    private bool StartExternal(string file)
    {
        var candidates = new (string Exe, string Args)[]
        {
            ("ffplay", $"-nodisp -autoexit -loglevel quiet \"{file}\""),
            ("mpv", $"--no-video --really-quiet --no-terminal \"{file}\""),
            ("cvlc", $"--play-and-exit --quiet \"{file}\""),
            ("mpg123", $"-q \"{file}\""),
        };

        foreach (var (exe, args) in candidates)
        {
            var path = FindExecutable(exe);
            if (path is null)
            {
                continue;
            }

            try
            {
                var info = new ProcessStartInfo(path, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                var process = new Process { StartInfo = info, EnableRaisingEvents = true };
                var generation = ++_generation;
                process.Exited += (_, _) =>
                {
                    _dispatcher?.BeginInvoke(() =>
                    {
                        if (generation == _generation)
                        {
                            Finish();
                        }
                    });
                };
                if (process.Start())
                {
                    _process = process;
                    return true;
                }

                process.Dispose();
            }
            catch
            {
                // Пробуем следующий плеер.
            }
        }

        CleanupTempFile();
        return false;
    }

    private void OnProcessExited(object? sender, EventArgs e)
    {
        var generation = _generation;
        _dispatcher?.BeginInvoke(() =>
        {
            if (generation == _generation)
            {
                Finish();
            }
        });
    }

    private void Finish()
    {
        Stop();
        PlaybackEnded?.Invoke();
    }

    private void CleanupTempFile()
    {
        if (_tempFile is null)
        {
            return;
        }

        try
        {
            File.Delete(_tempFile);
        }
        catch
        {
            // Игнорируем.
        }

        _tempFile = null;
    }

    private static string? FindExecutable(string name)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in paths)
        {
            var candidate = Path.Combine(dir, OperatingSystem.IsWindows() ? name + ".exe" : name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int MciSendString(string command, StringBuilder? returnValue, int returnLength, IntPtr hwnd);
}
