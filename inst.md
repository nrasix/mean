# Настройка репозитория и CI

Инструкция для владельца репозитория `nrasix/mean`: как залить проект на GitHub, включить проверки для pull request и настроить релизы.

## 1. Что уже лежит в репозитории

| Файл | Назначение |
| --- | --- |
| `.github/workflows/ci.yml` | Сборка и self-test для каждого pull request |
| `.github/workflows/release.yml` | NativeAOT-сборки для Windows, macOS и Linux по тегу `v*` |
| `build.sh` | Локальная NativeAOT-сборка в `artifacts/` |
| `install.ps1` | Установка портативной Windows-сборки из GitHub Release |
| `src/` | Исходники приложения (C# / MewUI) |
| `MewUI-Hotkeys/` | Git-подмодуль библиотеки глобальных шорткатов |

## 2. Первый push на GitHub

Создайте публичный репозиторий `mean` под аккаунтом `nrasix` (без README и лишних файлов), затем:

```bash
git remote add origin https://github.com/nrasix/mean.git
git add .
git commit -m "release: v1.2.0"
git push -u origin master
```

После первого push создайте pull request (можно из отдельной ветки в `master`). CI запускается только на `pull_request`.

## 3. Настройки GitHub Actions

1. **Settings → Actions → General → Actions permissions** — выберите *Allow all actions and reusable workflows*.
2. Там же, **Workflow permissions** — включите *Read and write permissions* (нужно для создания релиза и загрузки артефактов).
3. Сохраните.

## 4. Защита ветки и обязательные проверки

1. **Settings → Branches → Add branch protection rule**.
2. Branch name pattern: `master`.
3. Включите:
   - **Require a pull request before merging**;
   - **Require status checks to pass before merging**;
   - **Require branches to be up to date before merging**.
4. В списке статусов выберите **.NET** (появится после первого pull request и запуска CI).
5. При желании включите **Do not allow bypassing the above settings**.

## 5. Что проверяет CI

Workflow `.github/workflows/ci.yml` запускается только на `pull_request` и подтягивает подмодули.

```bash
dotnet restore src/Mean.csproj
dotnet build src/Mean.csproj -c Release --no-restore
dotnet run --project src/Mean.csproj -c Release --no-build -- --self-test
```

Ловит ошибки компиляции и падения self-test (языки, настройки, шорткаты, разбиение TTS, валидация запросов).

Те же команды можно запускать локально:

```bash
dotnet build src/Mean.csproj -c Release
dotnet run --project src/Mean.csproj -- --self-test
```

## 6. Релиз v1.2.0

Версия задаётся в `src/Mean.csproj` (`<Version>1.2.0</Version>`) и `src/app.manifest` (`assemblyIdentity version`). Для нового релиза:

1. Обновите версию в этих двух файлах.
2. Закоммитьте изменения.
3. Создайте и запушьте тег:

```bash
git tag v1.2.0
git push origin v1.2.0
```

`release.yml` соберёт и приложит к GitHub Release:

- `mean-v1.2.0-windows-x64-portable.zip`;
- `mean-v1.2.0-linux-x64.tar.gz`;
- `mean-v1.2.0-osx-x64.tar.gz`;
- `mean-v1.2.0-osx-arm64.tar.gz`.

## 7. Частые проблемы

- **CI не находит `MewUI-Hotkeys`** — проверьте, что checkout в workflow идёт с `submodules: recursive`, а подмодуль доступен.
- **NativeAOT-сборка падает локально** — проверьте наличие C-компилятора и линкера для вашей платформы.
- **Release не создаётся** — проверьте, что тег начинается с `v` и в настройках Actions разрешены read/write permissions.
- **SmartScreen предупреждает** — Windows-сборка не подписана сертификатом.
