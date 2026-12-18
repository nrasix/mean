# AGENTS.md — Лаунчер-переводчик mean (C# + MewUI)

Настоящий файл — краткое руководство для AI-агентов и разработчиков. Актуальное описание продукта и инструкции — в `README.md`; техническая истина — в коде. Версия 1.2.0 — релиз портирования на MewUI / C# / NativeAOT.

## Что это за проект

Кроссплатформенный (Windows / macOS / Linux) фоновый лаунчер-переводчик в стиле Spotlight / Command Palette.
Работает как «stealth»-приложение: стартует скрытым в трее (при `--background`), вызывается глобальным шорткатом поверх всех окон и сразу переводит введённый текст без API-ключей.

## Стек

| Слой | Технологии |
| --- | --- |
| Язык / рантайм | C# / .NET 10, NativeAOT |
| UI | Aprillz.MewUI 0.23.0 (кастомная отрисовка через `IGraphicsContext`) |
| Глобальные шорткаты | подмодуль `MewUI-Hotkeys` (`Nrasix.MewUI.Hotkeys`) |
| HTTP | `HttpClient`, `SocketsHttpHandler` (cookies, gzip, timeout 10 с) |
| Парсинг | `System.Text.Json`, `Regex` |
| Настройки | JSON (`System.Text.Json` source generation) в `%APPDATA%/mean/settings.json` |
| Шрифты | `Inter`, `Geist Mono` (встроенные ресурсы) |

## Структура проекта

```
.
├── src/                          # Основной проект Mean.csproj
│   ├── Program.cs                # Точка входа, трей, --background, --self-test
│   ├── Models.cs                 # Общие модели, TextUtil, DictionaryFlattening
│   ├── Languages.cs              # Список языков и подписи
│   ├── Settings.cs               # AppSettings, SettingsStore, ShortcutFormat
│   ├── Theme.cs                  # Palette, Fonts, Icons, Draw, Ui
│   ├── SelfTest.cs               # Проверки без запуска UI (--self-test)
│   ├── Services/
│   │   ├── TranslationService.cs # Google, Bing, TTS-запросы
│   │   ├── TtsPlayer.cs          # Воспроизведение MP3 (MCI / внешний плеер)
│   │   ├── GlobalHotkey.cs       # Регистрация глобального шортката + fallback
│   │   ├── AutostartService.cs   # Автозапуск (реестр / XDG / LaunchAgent)
│   │   └── SystemClipboard.cs    # Копирование в системный буфер
│   ├── Views/
│   │   ├── TranslatorWindow.cs   # Окно 760×480, без рамки, поверх всех
│   │   ├── AppView.cs            # Состояние, ввод, клавиатура, мышь, toolbar
│   │   ├── AppView.Result.cs     # Отрисовка перевода, выделение текста
│   │   └── AppView.Overlays.cs   # Настройки, select, контекстное меню, тосты
│   ├── Assets/                   # Иконки и шрифты (embedded resources)
│   ├── Mean.csproj
│   └── app.manifest
├── MewUI-Hotkeys/                # Git-подмодуль библиотеки глобальных шорткатов
├── build.sh                      # Локальная NativeAOT-сборка в artifacts/
├── install.ps1                   # Установка портативной Windows-сборки
├── .github/workflows/
│   ├── ci.yml                    # build + self-test для PR
│   └── release.yml               # NativeAOT-сборки по тегу v*
├── README.md / README.ru.md
├── AGENTS.md
├── inst.md
└── LICENSE
```

## Критические архитектурные правила

1. **Все сетевые запросы — в `TranslationService` через `HttpClient`.** UI не ходит в сеть напрямую.
2. **Окно — инструмент, а не приложение.** Фиксированный размер `760×480`, без рамки, `Topmost`, без иконки в панели задач. Скрывается по повторному шорткату, `Escape`, потере фокуса (кроме перетаскивания) и копированию с закрытием.
3. **Никаких API-ключей.** Используются публичные веб-эндпоинты Google Translate (`translate.googleapis.com`) и Bing Translator (`bing.com/ttranslatev3`).
4. **Один контракт данных.** Google и Bing нормализуются в `TranslationResponse`; UI не зависит от провайдера.
5. **Устойчивость к rate-limit.** При `429` / капче Google — fallback на extension-эндпоинт Google (`client=dict-chrome-ex`), затем на Bing. В UI провайдер отображается как `Google` или `Bing`.
6. **Порядок ответов.** Debounce 150–800 мс + проверка актуальности `requestId`, устаревшие ответы не перезатирают свежие.
7. **Состояние — в экземплярах классов** (`AppView`, `TranslatorWindow`), без глобальных `static mut`-подобных костылей.

## Ключевые технические детали

### Переводчики и TTS

- `TranslationService`: общий `HttpClient` с `CookieContainer`, `AutomaticDecompression = All`, timeout 10 с, `User-Agent` Chrome.
- **Google** — `GET /translate_a/single` с `client=gtx`, `sl`, `tl`, `dt=t`, `dt=bd`, `dt=rm`, `dj=1`, `q`. Ответ: `sentences[].trans` → перевод, `sentences[].src_translit` → фонетика, `dict[]` → словарь. При ошибке с `ShouldFallback` — `GET /translate_a/t?client=dict-chrome-ex`, затем Bing.
- **Bing** — `BingProvider` с кэшем токена (`IG`, `IID`, `key`, `token`, expiry) из HTML `https://www.bing.com/translator`; перевод — `POST /ttranslatev3` form-urlencoded; при `401` / пустом ответе — сброс кэша и повтор.
- **Авто-цель** (`target_lang == "auto"`): в `AppView` выбирается через `TextUtil.ResolveTargetLang` (кириллица → второй язык, иначе родной); в `TranslationService` запасное правило: кириллица → `en`, иначе `ru`.
- **TTS** — `FetchTtsAudioAsync` → MP3 из `translate.googleapis.com/translate_tts` частями до 180 символов; `TtsPlayer` играет через MCI на Windows или внешний плеер (`ffplay`/`mpv`/`vlc`/`mpg123`) на остальных ОС.
- Ошибки — через `TranslateException` с `TranslateErrorKind`; в UI показываются человекочитаемым текстом.

### Окно и системная интеграция

- `TranslatorWindow`: `760×480`, `Borderless`, `Topmost`, `ShowInTaskbar = false`, старт по центру. На Windows — прозрачность и скруглённый контейнер `Border` с радиусом 10.
- `Program`: `--self-test` запускает `SelfTest.Run()` без UI; `--background` стартует скрытым в трее. Трей: левый клик — toggle окна, меню — «Открыть», «Настройки», «Показать или скрыть», «Выход».
- Скрытие по `Deactivated` откладывается на `350 мс`, если окно только что перетаскивали (`LastDragActivityUtc`, `DispatcherTimer`).
- Глобальный шорткат по умолчанию — `Shift+Alt+T`, резервный — `CommandOrControl+Shift+Space` (`Ctrl+Shift+Space` / `Cmd+Shift+Space`). `GlobalHotkey.Apply` перерегистрирует шорткат на лету и откатывается на резервный, если сочетание занято/неподдерживаемо. Платформенные провайдеры в `MewUI-Hotkeys`: Win32 `RegisterHotKey`, macOS Carbon, Linux X11 `XGrabKey` (Wayland не поддерживается).
- Автозапуск: `AutostartService` — реестр Windows (`HKCU\...\Run`), XDG autostart на Linux, LaunchAgent на macOS; всегда с флагом `--background`. Состояние синхронизируется при старте.

### UI / UX-правила

- Компоновка: сверху `Toolbar` (drag-область, языки, провайдер, настройки), ниже две колонки — ввод слева (`MultiLineTextBox`) и результат справа (кастомная отрисовка).
- Размер шрифта перевода равен размеру ввода (`InputFontSize = 19`, вес `SemiBold`, межстрочный `1.3`).
- Перевод можно выделять мышью: `HitTestPoint` / `GetRangeBounds` у `ITextLayout`, состояние выделения хранится в `AppView.Result.cs`. Копируется выделенный фрагмент, а если его нет — весь перевод. Выделение сбрасывается при изменении ввода/результата/сбросе сессии.
- Клавиатура: `Enter` — копировать выделенный фрагмент / выбранное слово словаря / весь перевод и скрыть окно; `Ctrl+C` — копировать без скрытия; `Ctrl+A` — выделить весь перевод (когда фокус не в поле ввода); `Ctrl+Enter` — TTS toggle; `Ctrl+U` — очистить ввод; `Tab` — сменить провайдера; `↑`/`↓` — навигация по словарю; `Escape` — скрыть окно.
- Подсказки хоткеев перечислены в настройках (`LayoutSettingsBody`, раздел «ГОРЯЧИЕ КЛАВИШИ») и всплывают через `Region.Tip` / `TipKeys` (`DrawTooltip`).
- Аудио останавливается при потере фокуса, скрытии окна, `Escape` и копировании с закрытием.
- При показе окна автофокус на вводе с выделением текста; при скрытии сессия очищается.
- Контекстное меню собственное: в поле ввода — вырезать / копировать / вставить / выделить всё; в результате — копировать / выделить всё.
- Тема строго монохромная: canvas `#050506`, surface `#08080a`, raised `#0e0e11`, modal `#0b0b0d`, ink `#f5f5f7`, границы `white/10%` и `white/18%`. Активные элементы — белая инверсия.
- Шрифты: `Inter` для интерфейса, `Geist Mono` для кодов/метаданных; встроены в сборку.
- Никаких тяжёлых зависимостей и анимаций: только `Aprillz.MewUI` и подмодуль `MewUI-Hotkeys`.

## Команды

```bash
dotnet run --project src/Mean.csproj
dotnet build src/Mean.csproj -c Release
dotnet run --project src/Mean.csproj -- --self-test
./build.sh                               # NativeAOT publish в artifacts/
```

## Конвенции разработки

- **Язык интерфейса и комментариев** — русский; имена кода — английский.
- **Не ослаблять проверки ради «зелёного» результата**: не удалять тесты, не добавлять `#pragma warning disable` / `[SuppressMessage]` без причины.
- **Новые проверки** добавлять в `SelfTest.cs` и запускать `--self-test`.
- **Парсинг ответов переводчиков** — терпимый к изменениям: отсутствующие поля → `null`/пустые коллекции, без паник.
- **Фронтенд/UI** — функциональные методы, строгая типизация, кастомная отрисовка через `Draw.*`.
- **Конфигурация** — только через `SettingsStore` (`settings.json`), не хардкодить пользовательские настройки в UI.
- **Git**: коммиты только по явному разрешению пользователя.

## Definition of Done

- `dotnet build src/Mean.csproj -c Release` и `dotnet run --project src/Mean.csproj -- --self-test` проходят без ошибок.
- Приложение работает по «горячему» сценарию: шорткат → ввод → перевод → Enter → копирование и скрытие.
- Нет сетевых запросов из UI-слоя в обход `TranslationService`; нет API-ключей; нет регрессий по скорости открытия окна.
- README (EN/RU) и этот файл соответствуют текущей реализации и дефолтным шорткатам.
