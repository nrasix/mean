namespace Mean;

public enum ProviderType
{
    Google,
    Bing,
}

public sealed record TranslationRequest(
    string Text,
    string SourceLang,
    string TargetLang,
    ProviderType Provider);

public sealed record DictionaryEntry(
    string PartOfSpeech,
    IReadOnlyList<string> Terms,
    IReadOnlyList<(string Word, IReadOnlyList<string> Reverse)> ReverseTranslations);

public sealed record TranslationResponse(
    string TranslatedText,
    string? DetectedSourceLang,
    string? Phonetic,
    IReadOnlyList<DictionaryEntry> Dictionary,
    string Provider);

public sealed record FlatDictionaryItem(
    string Term,
    string PartOfSpeech,
    IReadOnlyList<string> ReverseTranslations);

public static class DictionaryFlattening
{
    public static IReadOnlyList<FlatDictionaryItem> Flatten(IReadOnlyList<DictionaryEntry> dictionary)
    {
        var items = new List<FlatDictionaryItem>();
        foreach (var entry in dictionary)
        {
            foreach (var term in entry.Terms)
            {
                IReadOnlyList<string> reverse = [];
                foreach (var (word, translations) in entry.ReverseTranslations)
                {
                    if (string.Equals(word, term, StringComparison.Ordinal))
                    {
                        reverse = translations;
                        break;
                    }
                }

                items.Add(new FlatDictionaryItem(term, entry.PartOfSpeech, reverse));
            }
        }

        return items;
    }
}

public enum TranslateErrorKind
{
    Network,
    HttpStatus,
    RateLimited,
    Parse,
    EmptyResponse,
    InvalidRequest,
}

public sealed class TranslateException : Exception
{
    public TranslateException(TranslateErrorKind kind, string message, Exception? inner = null)
        : base(message, inner)
    {
        Kind = kind;
    }

    public TranslateErrorKind Kind { get; }

    public bool ShouldFallback => Kind != TranslateErrorKind.InvalidRequest;
}

public static class TextUtil
{
    public const string Auto = "auto";

    public static bool ContainsCyrillic(string text)
    {
        foreach (var ch in text)
        {
            if (ch >= '\u0400' && ch <= '\u04FF')
            {
                return true;
            }
        }

        return false;
    }

    public static string ResolveTargetLang(string text, string targetLang, string nativeLang, string secondLang)
        => targetLang != Auto ? targetLang : ContainsCyrillic(text) ? secondLang : nativeLang;

    public static string NormalizeLang(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim().ToLowerInvariant();
        return trimmed.Length == 0 ? Auto : trimmed;
    }

    public static ProviderType ParseProvider(string? value)
        => string.Equals(value?.Trim(), "bing", StringComparison.OrdinalIgnoreCase)
            ? ProviderType.Bing
            : ProviderType.Google;

    public static string TruncateBody(string body)
    {
        const int maxChars = 300;
        var cleaned = body.Replace('\n', ' ').Replace('\r', ' ');
        return cleaned.Length <= maxChars ? cleaned : cleaned[..maxChars] + "…";
    }
}
