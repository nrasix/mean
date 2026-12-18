using System.Text;
using Nrasix.MewUI.Hotkeys;

namespace Mean;

public static class SelfTest
{
    private static int _failures;

    public static int Run()
    {
        _failures = 0;

        Check("целевой язык: кириллица → en", TextUtil.ResolveTargetLang("Привет", "auto", "ru", "en") == "en");
        Check("целевой язык: латиница → ru", TextUtil.ResolveTargetLang("Hello", "auto", "ru", "en") == "ru");
        Check("целевой язык: явный", TextUtil.ResolveTargetLang("Привет", "de", "ru", "en") == "de");
        Check("провайдер по умолчанию", TextUtil.ParseProvider(null) == ProviderType.Google);
        Check("провайдер bing", TextUtil.ParseProvider(" Bing ") == ProviderType.Bing);
        Check("нормализация языка", TextUtil.NormalizeLang(" RU ") == "ru");
        Check("пустой язык → auto", TextUtil.NormalizeLang("") == "auto");

        var dict = new List<DictionaryEntry>
        {
            new("существительное",
                ["дом", "здание"],
                [("дом", ["house", "home"])]),
        };
        var flat = DictionaryFlattening.Flatten(dict);
        Check("словарь: плоский список", flat.Count == 2 && flat[0].Term == "дом" && flat[1].Term == "здание");
        Check("словарь: обратный перевод", flat[0].ReverseTranslations.SequenceEqual(["house", "home"]));
        Check("словарь: пустой обратный перевод", flat[1].ReverseTranslations.Count == 0);

        var clamped = new AppSettings { DebounceMs = 5000, Provider = "bing", MainShortcut = "  " }.Sanitized();
        Check("настройки: зажим задержки", clamped.DebounceMs == 800);
        Check("настройки: провайдер", clamped.Provider == "bing");
        Check("настройки: шорткат по умолчанию", clamped.MainShortcut == "Shift+Alt+T");
        Check("настройки: нижний зажим задержки",
            new AppSettings { DebounceMs = 10 }.Sanitized().DebounceMs == 150);

        Check("языки: подпись", Languages.Label("ru") == "Русский");
        Check("языки: короткая подпись auto", Languages.ShortLabel("auto") == "AUTO");
        Check("языки: неизвестный код", Languages.ShortLabel("xx") == "XX");

        var shortcut = ShortcutFormat.Format("CommandOrControl+Shift+A");
        Check("формат шортката", shortcut == $"{(ShortcutFormat.IsMac ? "Cmd" : "Ctrl")} + Shift + A");

        var defaultShortcut = GlobalHotkey.TryParse(new AppSettings().MainShortcut);
        Check("шорткат: основной по умолчанию",
            defaultShortcut is { Key: HotkeyKey.T, Modifiers: HotkeyModifiers.Shift | HotkeyModifiers.Alt });
        var fallbackShortcut = GlobalHotkey.TryParse(GlobalHotkey.FallbackShortcut);
        Check("шорткат: резервный разбирается",
            fallbackShortcut is not null && fallbackShortcut.Key == HotkeyKey.Space);

        var longText = string.Join(" ", Enumerable.Repeat("слово", 80));
        var chunks = TranslationService.SplitText(longText, 180);
        Check("TTS: разбиение на части", chunks.Count > 1);
        Check("TTS: длина частей", chunks.All(c => c.EnumerateRunes().Count() <= 180));
        Check("TTS: текст сохранён",
            string.Concat(chunks).Replace(" ", string.Empty) == longText.Replace(" ", string.Empty));

        var single = TranslationService.SplitText("коротко", 180);
        Check("TTS: короткий текст одной частью", single.Count == 1 && single[0] == "коротко");

        var service = new TranslationService();
        var emptyRejected = false;
        try
        {
            service.TranslateAsync("   ", "auto", "ru", ProviderType.Google).GetAwaiter().GetResult();
        }
        catch (TranslateException ex)
        {
            emptyRejected = ex.Kind == TranslateErrorKind.InvalidRequest && ex.Message == "Текст для перевода пуст";
        }

        Check("перевод: пустой текст отклонён", emptyRejected);

        var ttsRejected = false;
        try
        {
            service.FetchTtsAudioAsync(" ", "en").GetAwaiter().GetResult();
        }
        catch (TranslateException ex)
        {
            ttsRejected = ex.Kind == TranslateErrorKind.InvalidRequest;
        }

        Check("TTS: пустой текст отклонён", ttsRejected);

        if (_failures == 0)
        {
            Console.WriteLine("[self-test] OK");
            return 0;
        }

        Console.Error.WriteLine($"[self-test] FAILED: {_failures}");
        return 1;
    }

    private static void Check(string name, bool condition)
    {
        if (condition)
        {
            Console.WriteLine($"  ok  {name}");
            return;
        }

        _failures++;
        Console.Error.WriteLine($"  FAIL {name}");
    }
}
