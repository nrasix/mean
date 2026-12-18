namespace Mean;

public sealed record LanguageOption(string Code, string Label);

public static class Languages
{
    public static readonly IReadOnlyList<LanguageOption> All =
    [
        new("ru", "Русский"),
        new("en", "Английский"),
        new("de", "Немецкий"),
        new("fr", "Французский"),
        new("es", "Испанский"),
        new("it", "Итальянский"),
        new("pt", "Португальский"),
        new("zh", "Китайский"),
        new("ja", "Японский"),
        new("ko", "Корейский"),
        new("tr", "Турецкий"),
        new("uk", "Украинский"),
        new("pl", "Польский"),
    ];

    public static string Label(string code)
    {
        if (code == TextUtil.Auto)
        {
            return "Auto";
        }

        foreach (var language in All)
        {
            if (language.Code == code)
            {
                return language.Label;
            }
        }

        return code.ToUpperInvariant();
    }

    public static string ShortLabel(string code)
        => code == TextUtil.Auto ? "AUTO" : code.ToUpperInvariant();
}
