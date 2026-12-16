using Nrasix.MewUI.Hotkeys;

namespace Mean;

/// <summary>Регистрирует глобальную горячую клавишу и перерегистрирует её при смене в настройках.</summary>
internal sealed class GlobalHotkey : IDisposable
{
    private IHotkeyProvider? _provider;
    private string _shortcut = string.Empty;
    private Action? _activated;

    public void Apply(string shortcut, Action activated)
    {
        _activated = activated;
        var normalized = (shortcut ?? string.Empty).Trim();
        if (_provider is not null && string.Equals(_shortcut, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var parsed = TryParse(normalized);
        if (parsed is null)
        {
            Console.Error.WriteLine($"[hotkey] неподдерживаемое сочетание: {normalized}");
            return;
        }

        try
        {
            var provider = HotkeyProviderFactory.Create(parsed);
            provider.Start(() => _activated?.Invoke());
            var previous = _provider;
            _provider = provider;
            _shortcut = normalized;
            previous?.Dispose();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"[hotkey] не удалось зарегистрировать {normalized}: {error.Message}");
        }
    }

    public void Dispose()
    {
        var provider = _provider;
        _provider = null;
        _shortcut = string.Empty;
        _activated = null;
        provider?.Dispose();
    }

    public static Hotkey? TryParse(string shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return null;
        }

        var modifiers = HotkeyModifiers.None;
        HotkeyKey? key = null;

        foreach (var raw in shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var part = raw.ToLowerInvariant();
            switch (part)
            {
                case "commandorcontrol":
                    modifiers |= OperatingSystem.IsMacOS() ? HotkeyModifiers.Meta : HotkeyModifiers.Control;
                    continue;
                case "ctrl":
                case "control":
                    modifiers |= HotkeyModifiers.Control;
                    continue;
                case "super":
                case "meta":
                case "win":
                case "cmd":
                case "command":
                    modifiers |= HotkeyModifiers.Meta;
                    continue;
                case "alt":
                case "option":
                    modifiers |= HotkeyModifiers.Alt;
                    continue;
                case "shift":
                    modifiers |= HotkeyModifiers.Shift;
                    continue;
            }

            if (key is not null || !TryParseKey(part, out var parsedKey))
            {
                return null;
            }
            key = parsedKey;
        }

        return key is null ? null : new Hotkey(key.Value, modifiers);
    }

    private static bool TryParseKey(string part, out HotkeyKey key)
    {
        key = default;
        if (part.Length == 1 && char.IsDigit(part[0]))
        {
            return Enum.TryParse("Digit" + part, true, out key);
        }

        var name = part switch
        {
            "arrowup" or "up" => HotkeyKey.Up,
            "arrowdown" or "down" => HotkeyKey.Down,
            "arrowleft" or "left" => HotkeyKey.Left,
            "arrowright" or "right" => HotkeyKey.Right,
            _ => (HotkeyKey?)null,
        };
        if (name is not null)
        {
            key = name.Value;
            return true;
        }

        return Enum.TryParse(part, true, out key) && Enum.IsDefined(key);
    }
}
