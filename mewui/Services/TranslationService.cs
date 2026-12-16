using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mean;

public sealed class TranslationService
{
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private const string GoogleEndpoint = "https://translate.googleapis.com/translate_a/single";
    private const string GoogleChromeEndpoint = "https://translate.googleapis.com/translate_a/t";
    private const string TtsEndpoint = "https://translate.googleapis.com/translate_tts";

    private const string BingPage = "https://www.bing.com/translator";
    private const string BingEndpoint = "https://www.bing.com/ttranslatev3";

    private readonly HttpClient _http;
    private readonly BingProvider _bing = new();

    public TranslationService()
    {
        var handler = new SocketsHttpHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
    }

    public async Task<TranslationResponse> TranslateAsync(
        string rawText,
        string? sourceLang,
        string? targetLang,
        ProviderType provider,
        CancellationToken cancellationToken = default)
    {
        var text = rawText.Trim();
        if (text.Length == 0)
        {
            throw new TranslateException(TranslateErrorKind.InvalidRequest, "Текст для перевода пуст");
        }

        var source = TextUtil.NormalizeLang(sourceLang);
        var target = TextUtil.NormalizeLang(targetLang);
        if (target == TextUtil.Auto)
        {
            target = TextUtil.ContainsCyrillic(text) ? "en" : "ru";
        }

        var request = new TranslationRequest(text, source, target, provider);
        try
        {
            if (provider == ProviderType.Google)
            {
                try
                {
                    return await TranslateGoogleAsync(request, cancellationToken);
                }
                catch (TranslateException primary) when (primary.ShouldFallback)
                {
                    Console.Error.WriteLine($"Google недоступен, переключаюсь на Bing: {primary.Message}");
                    try
                    {
                        var fallback = await _bing.TranslateAsync(_http, request, cancellationToken);
                        return fallback with { Provider = "Bing" };
                    }
                    catch (Exception fallbackError)
                    {
                        Console.Error.WriteLine($"Резервный Bing тоже не сработал: {fallbackError.Message}");
                        throw primary;
                    }
                }
            }

            return await _bing.TranslateAsync(_http, request, cancellationToken);
        }
        catch (TranslateException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new TranslateException(TranslateErrorKind.Network, "превышено время ожидания запроса");
        }
        catch (HttpRequestException error)
        {
            throw new TranslateException(TranslateErrorKind.Network, $"сетевой запрос не удался: {error.Message}", error);
        }
    }

    public async Task<byte[]> FetchTtsAudioAsync(string rawText, string? lang, CancellationToken cancellationToken = default)
    {
        var text = rawText.Trim();
        if (text.Length == 0)
        {
            throw new TranslateException(TranslateErrorKind.InvalidRequest, "Текст для озвучки пуст");
        }

        var language = string.IsNullOrWhiteSpace(lang) ? "en" : lang.Trim();
        using var audio = new MemoryStream();

        foreach (var chunk in SplitText(text, 180))
        {
            var url = $"{TtsEndpoint}?ie=UTF-8&client=gtx&tl={Uri.EscapeDataString(language)}&q={Uri.EscapeDataString(chunk)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Referer", "https://translate.google.com/");
            request.Headers.TryAddWithoutValidation("Accept", "audio/mpeg,*/*");

            using var response = await _http.SendAsync(request, cancellationToken);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw ResponseError(response.StatusCode, Encoding.UTF8.GetString(bytes));
            }

            if (bytes.Length == 0)
            {
                throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
            }

            var preview = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 512));
            if (LooksLikeCaptcha(preview))
            {
                throw new TranslateException(TranslateErrorKind.RateLimited, "провайдер ограничил частоту запросов");
            }

            audio.Write(bytes);
        }

        if (audio.Length == 0)
        {
            throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
        }

        return audio.ToArray();
    }

    private async Task<TranslationResponse> TranslateGoogleAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await TranslateGoogleGtxAsync(request, cancellationToken);
        }
        catch (TranslateException primary)
        {
            try
            {
                return await TranslateGoogleChromeAsync(request, cancellationToken);
            }
            catch (TranslateException secondary)
            {
                Console.Error.WriteLine($"Google GTX недоступен ({primary.Message}), резервный эндпоинт тоже: {secondary.Message}");
                throw primary;
            }
        }
    }

    private async Task<TranslationResponse> TranslateGoogleGtxAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        var url = $"{GoogleEndpoint}?client=gtx&sl={Uri.EscapeDataString(request.SourceLang)}"
            + $"&tl={Uri.EscapeDataString(request.TargetLang)}&dt=t&dt=bd&dt=rm&dj=1"
            + $"&q={Uri.EscapeDataString(request.Text)}";
        var body = await SendGoogleAsync(url, cancellationToken);

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var translated = new StringBuilder();
            string? phonetic = null;
            string? detected = null;

            if (root.TryGetProperty("sentences", out var sentences) && sentences.ValueKind == JsonValueKind.Array)
            {
                foreach (var sentence in sentences.EnumerateArray())
                {
                    if (sentence.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (sentence.TryGetProperty("trans", out var trans) && trans.ValueKind == JsonValueKind.String)
                    {
                        translated.Append(trans.GetString());
                    }

                    if (phonetic is null
                        && sentence.TryGetProperty("src_translit", out var translit)
                        && translit.ValueKind == JsonValueKind.String)
                    {
                        var value = translit.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(value))
                        {
                            phonetic = value;
                        }
                    }
                }
            }

            var translatedText = translated.ToString().Trim();
            if (translatedText.Length == 0)
            {
                throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
            }

            if (root.TryGetProperty("src", out var source) && source.ValueKind == JsonValueKind.String)
            {
                var value = source.GetString();
                detected = string.IsNullOrEmpty(value) ? null : value;
            }

            var dictionary = ParseGoogleDictionary(root);
            return new TranslationResponse(translatedText, detected, phonetic, dictionary, "Google");
        }
        catch (JsonException error)
        {
            throw new TranslateException(TranslateErrorKind.Parse, $"не удалось разобрать ответ провайдера: {error.Message}", error);
        }
    }

    private static List<DictionaryEntry> ParseGoogleDictionary(JsonElement root)
    {
        var result = new List<DictionaryEntry>();
        if (!root.TryGetProperty("dict", out var dict) || dict.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in dict.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var terms = new List<string>();
            if (item.TryGetProperty("terms", out var termsElement) && termsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var term in termsElement.EnumerateArray())
                {
                    if (term.ValueKind == JsonValueKind.String)
                    {
                        var value = term.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(value))
                        {
                            terms.Add(value);
                        }
                    }
                }
            }

            var reverse = new List<(string, IReadOnlyList<string>)>();
            if (item.TryGetProperty("entry", out var entries) && entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object
                        || !entry.TryGetProperty("word", out var wordElement)
                        || wordElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var word = wordElement.GetString()?.Trim();
                    if (string.IsNullOrEmpty(word))
                    {
                        continue;
                    }

                    var translations = new List<string>();
                    if (entry.TryGetProperty("reverse_translation", out var reverseElement)
                        && reverseElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var value in reverseElement.EnumerateArray())
                        {
                            if (value.ValueKind == JsonValueKind.String)
                            {
                                var text = value.GetString()?.Trim();
                                if (!string.IsNullOrEmpty(text))
                                {
                                    translations.Add(text);
                                }
                            }
                        }
                    }

                    reverse.Add((word, translations));
                }
            }

            if (terms.Count == 0 && reverse.Count == 0)
            {
                continue;
            }

            var pos = item.TryGetProperty("pos", out var posElement) && posElement.ValueKind == JsonValueKind.String
                ? posElement.GetString() ?? string.Empty
                : string.Empty;
            result.Add(new DictionaryEntry(MapPartOfSpeech(pos), terms, reverse));
        }

        return result;
    }

    private async Task<TranslationResponse> TranslateGoogleChromeAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        var url = $"{GoogleChromeEndpoint}?client=dict-chrome-ex&sl={Uri.EscapeDataString(request.SourceLang)}"
            + $"&tl={Uri.EscapeDataString(request.TargetLang)}&q={Uri.EscapeDataString(request.Text)}";
        var body = await SendGoogleAsync(url, cancellationToken);

        try
        {
            using var document = JsonDocument.Parse(body);
            var (translated, detected) = ParseChromePayload(document.RootElement);
            var translatedText = translated.Trim();
            if (translatedText.Length == 0)
            {
                throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
            }

            return new TranslationResponse(translatedText, detected, null, [], "Google");
        }
        catch (JsonException error)
        {
            throw new TranslateException(TranslateErrorKind.Parse, $"не удалось разобрать ответ провайдера: {error.Message}", error);
        }
    }

    private async Task<string> SendGoogleAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Referer", "https://translate.google.com/");
        request.Headers.TryAddWithoutValidation("Origin", "https://translate.google.com");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.TryAddWithoutValidation("Accept", "*/*");

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw ResponseError(response.StatusCode, body);
        }

        if (LooksLikeCaptcha(body))
        {
            throw new TranslateException(TranslateErrorKind.RateLimited, "провайдер ограничил частоту запросов");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
        }

        return body;
    }

    private static (string Text, string? Detected) ParseChromePayload(JsonElement payload)
    {
        var text = new StringBuilder();
        string? detected = null;

        static void Push(StringBuilder builder, string? segment)
        {
            var value = segment?.Trim();
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(value);
        }

        static bool LooksLikeLanguageCode(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 8)
            {
                return false;
            }

            foreach (var ch in value)
            {
                if (!char.IsAsciiLetter(ch) && ch != '-')
                {
                    return false;
                }
            }

            return true;
        }

        void Walk(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.String)
            {
                Push(text, value.GetString());
                return;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            var items = value.EnumerateArray().ToArray();
            if (items.Length == 2
                && items[0].ValueKind == JsonValueKind.String
                && items[1].ValueKind == JsonValueKind.String)
            {
                var lang = items[1].GetString() ?? string.Empty;
                if (LooksLikeLanguageCode(lang))
                {
                    Push(text, items[0].GetString());
                    detected ??= lang;
                    return;
                }
            }

            foreach (var item in items)
            {
                Walk(item);
            }
        }

        Walk(payload);
        return (text.ToString(), detected);
    }

    private static string MapPartOfSpeech(string pos)
    {
        var value = pos.Trim();
        if (value.Length == 0)
        {
            return "другое";
        }

        return value.ToLowerInvariant() switch
        {
            "noun" => "существительное",
            "verb" => "глагол",
            "adjective" => "прилагательное",
            "adverb" => "наречие",
            "pronoun" => "местоимение",
            "preposition" => "предлог",
            "conjunction" => "союз",
            "interjection" => "междометие",
            "numeral" => "числительное",
            "article" => "артикль",
            "particle" => "частица",
            _ => value,
        };
    }

    internal static TranslateException ResponseError(HttpStatusCode status, string body)
    {
        if (status == HttpStatusCode.TooManyRequests)
        {
            return new TranslateException(TranslateErrorKind.RateLimited, "провайдер ограничил частоту запросов");
        }

        return new TranslateException(
            TranslateErrorKind.HttpStatus,
            $"провайдер вернул статус {(int)status}: {TextUtil.TruncateBody(body)}");
    }

    internal static bool LooksLikeCaptcha(string body)
    {
        var lower = body.ToLowerInvariant();
        return lower.Contains("unusual traffic")
            || lower.Contains("/sorry/")
            || lower.Contains("g-recaptcha")
            || lower.Contains("data-sitekey")
            || lower.Contains("id=\"captcha");
    }

    internal static IReadOnlyList<string> SplitText(string text, int maxChars)
    {
        if (CountChars(text) <= maxChars)
        {
            return [text];
        }

        var chunks = new List<string>();
        var current = new StringBuilder();
        var currentCount = 0;

        foreach (var word in Regex.Split(text, @"(\s+)"))
        {
            if (word.Length == 0)
            {
                continue;
            }

            var wordCount = CountChars(word);
            if (currentCount > 0 && currentCount + wordCount > maxChars)
            {
                var chunk = current.ToString().TrimEnd();
                if (chunk.Length > 0)
                {
                    chunks.Add(chunk);
                }

                current.Clear();
                currentCount = 0;
            }

            if (wordCount > maxChars)
            {
                foreach (var rune in word.EnumerateRunes())
                {
                    if (currentCount >= maxChars)
                    {
                        chunks.Add(current.ToString());
                        current.Clear();
                        currentCount = 0;
                    }

                    current.Append(rune.ToString());
                    currentCount++;
                }
            }
            else
            {
                current.Append(word);
                currentCount += wordCount;
            }
        }

        var tail = current.ToString().TrimEnd();
        if (tail.Length > 0)
        {
            chunks.Add(tail);
        }

        return chunks;
    }

    private static int CountChars(string value) => value.EnumerateRunes().Count();

    private sealed class BingProvider
    {
        private static readonly Regex IgRegex = new(@"IG\s*:\s*""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex IidRegex = new(@"data-iid=""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex AbuseRegex = new(
            @"params_AbusePreventionHelper\s*=\s*\[\s*(\d+)\s*,\s*""([^""]+)""\s*,\s*(\d+)\s*\]",
            RegexOptions.Compiled);

        private readonly SemaphoreSlim _tokenLock = new(1, 1);
        private BingToken? _token;

        public async Task<TranslationResponse> TranslateAsync(
            HttpClient http,
            TranslationRequest request,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                throw new TranslateException(TranslateErrorKind.InvalidRequest, "некорректный запрос: текст пуст");
            }

            for (var attempt = 0; attempt < 2; attempt++)
            {
                var token = await GetTokenAsync(http, attempt > 0, cancellationToken);
                var fromLang = string.Equals(request.SourceLang, TextUtil.Auto, StringComparison.OrdinalIgnoreCase)
                    ? "auto-detect"
                    : request.SourceLang;
                var url = $"{BingEndpoint}?isVertical=1&IG={Uri.EscapeDataString(token.Ig)}&IID={Uri.EscapeDataString(token.Iid)}";

                using var message = new HttpRequestMessage(HttpMethod.Post, url);
                message.Headers.TryAddWithoutValidation("Referer", BingPage);
                message.Headers.TryAddWithoutValidation("Origin", "https://www.bing.com");
                message.Headers.TryAddWithoutValidation("Accept", "application/json");
                message.Content = new FormUrlEncodedContent(
                [
                    new KeyValuePair<string, string>("fromLang", fromLang),
                    new KeyValuePair<string, string>("to", request.TargetLang),
                    new KeyValuePair<string, string>("text", request.Text),
                    new KeyValuePair<string, string>("token", token.Token),
                    new KeyValuePair<string, string>("key", token.Key),
                ]);

                using var response = await http.SendAsync(message, cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var status = response.StatusCode;

                var tokenIsStale = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    || (response.IsSuccessStatusCode && string.IsNullOrWhiteSpace(body));
                if (tokenIsStale)
                {
                    await InvalidateAsync();
                    if (attempt == 0)
                    {
                        continue;
                    }
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw ResponseError(status, body);
                }

                if (LooksLikeCaptcha(body))
                {
                    throw new TranslateException(TranslateErrorKind.RateLimited, "провайдер ограничил частоту запросов");
                }

                if (string.IsNullOrWhiteSpace(body))
                {
                    throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
                }

                return ParseResponse(body);
            }

            throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
        }

        private async Task InvalidateAsync()
        {
            await _tokenLock.WaitAsync();
            try
            {
                _token = null;
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        private async Task<BingToken> GetTokenAsync(HttpClient http, bool forceRefresh, CancellationToken cancellationToken)
        {
            await _tokenLock.WaitAsync(cancellationToken);
            try
            {
                if (!forceRefresh && _token is { } cached && cached.ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(60))
                {
                    return cached;
                }

                _token = await FetchTokenAsync(http, cancellationToken);
                return _token;
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        private static async Task<BingToken> FetchTokenAsync(HttpClient http, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, BingPage);
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");

            using var response = await http.SendAsync(request, cancellationToken);
            var html = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw ResponseError(response.StatusCode, html);
            }

            return ParseToken(html);
        }

        internal static BingToken ParseToken(string html)
        {
            var ig = IgRegex.Match(html).Groups[1].Value;
            if (ig.Length == 0)
            {
                throw new TranslateException(TranslateErrorKind.Parse, "не удалось разобрать ответ провайдера: не найден параметр IG");
            }

            var iid = IidRegex.Match(html).Groups[1].Value;
            if (iid.Length == 0)
            {
                throw new TranslateException(TranslateErrorKind.Parse, "не удалось разобрать ответ провайдера: не найден параметр IID");
            }

            var abuse = AbuseRegex.Match(html);
            if (!abuse.Success)
            {
                throw new TranslateException(TranslateErrorKind.Parse, "не удалось разобрать ответ провайдера: не найден params_AbusePreventionHelper");
            }

            if (!long.TryParse(abuse.Groups[3].Value, out var validityMs))
            {
                throw new TranslateException(TranslateErrorKind.Parse, "не удалось разобрать ответ провайдера: некорректный срок жизни токена");
            }

            return new BingToken(
                ig,
                iid,
                abuse.Groups[1].Value,
                abuse.Groups[2].Value,
                DateTimeOffset.UtcNow.AddMilliseconds(validityMs));
        }

        internal static TranslationResponse ParseResponse(string body)
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                JsonElement first;
                if (root.ValueKind == JsonValueKind.Array)
                {
                    if (root.GetArrayLength() == 0)
                    {
                        throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
                    }

                    first = root[0];
                }
                else if (root.ValueKind == JsonValueKind.Object)
                {
                    first = root;
                }
                else
                {
                    throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
                }

                if (!first.TryGetProperty("translations", out var translations)
                    || translations.ValueKind != JsonValueKind.Array
                    || translations.GetArrayLength() == 0)
                {
                    throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
                }

                var translation = translations[0];
                var text = translation.TryGetProperty("text", out var textElement) && textElement.ValueKind == JsonValueKind.String
                    ? textElement.GetString()?.Trim() ?? string.Empty
                    : string.Empty;
                if (text.Length == 0)
                {
                    throw new TranslateException(TranslateErrorKind.EmptyResponse, "провайдер вернул пустой ответ");
                }

                string? phonetic = null;
                if (translation.TryGetProperty("transliteration", out var transliteration)
                    && transliteration.ValueKind == JsonValueKind.Object
                    && transliteration.TryGetProperty("text", out var ph)
                    && ph.ValueKind == JsonValueKind.String)
                {
                    var value = ph.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(value))
                    {
                        phonetic = value;
                    }
                }

                string? detected = null;
                if (first.TryGetProperty("detectedLanguage", out var detectedElement)
                    && detectedElement.ValueKind == JsonValueKind.Object
                    && detectedElement.TryGetProperty("language", out var langElement)
                    && langElement.ValueKind == JsonValueKind.String)
                {
                    var value = langElement.GetString();
                    if (!string.IsNullOrEmpty(value))
                    {
                        detected = value;
                    }
                }

                return new TranslationResponse(text, detected, phonetic, [], "Bing");
            }
            catch (JsonException error)
            {
                throw new TranslateException(
                    TranslateErrorKind.Parse,
                    $"не удалось разобрать ответ провайдера: {error.Message}: {TextUtil.TruncateBody(body)}",
                    error);
            }
        }
    }

    private sealed record BingToken(string Ig, string Iid, string Key, string Token, DateTimeOffset ExpiresAt);
}
