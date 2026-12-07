# Профессиональное код-ревью: AiteBar

**Дата:** 2026-11-26  
**Версия проекта:** 1.16.1 (`AiteBar/AiteBar.csproj`)  
**Технологический стек:** .NET 10, WPF, ASP.NET Core, SQLite, LibVLC, SkiaSharp

---

## Резюме

**AiteBar** — функционально насыщенное WPF-приложение (панель быстрого доступа для Windows) с сопутствующим ASP.NET Core сервером `TelegramPostEditor.Server` для планирования публикаций в Telegram. Кодовая база демонстрирует зрелые инженерные практики: разделение чистой расчётной логики в отдельные helper-классы, потокобезопасную работу с настройками, развитую маршрутизацию AI-провайдеров и крупную тестовую базу (`145` файлов `*Tests.cs` в `AiteBar.Tests` + тесты сервера в `TelegramPostEditor.Server.Tests`). Основные точки роста: разгрузка **`MainWindow.xaml.cs`**, унификация обработки ошибок, сокращение ручного кода клонирования в `AppSettingsService` и усиление security/rate-limiting на сервере.

---

## Обзор архитектуры

| Компонент | Роль | Строк | Оценка |
|-----------|------|-------|--------|
| **AiteBar/MainWindow.xaml.cs** | UI-оркестрация, хоткеи, анимации, позиционирование, tray, IPTV refresh | 2 362 | ⚠️ **Перегружен** — требует дальнейшей декомпозиции |
| **AiteBar/AppSettingsService.cs** | Персистентность настроек, нормализация, клонирование, бэкапы | 1 270 | ✅ Хорошо структурирован, но `CloneAppSettings` громоздкий |
| **AiteBar/AiGateway.cs** | Маршрутизация AI-провайдеров, фейловер, кэш моделей, квоты | 731 | ✅ Продвинутый, но без unit-тестов на routing/failover |
| **TelegramPostEditor.Server/Program.cs** | ASP.NET Core Minimal API, SQLite, токен-аутентификация, загрузка медиа | 662 | ✅ Чистый Minimal API, есть точки усиления безопасности |
| **Хелперы и сервисы (`AiteBar/*.cs`)** | Доменная и расчётная логика (`PanelLayoutHelper`, `HotkeyService`, `UiDispatcher`, `Constants` и др.) | — | ✅ Хорошее выделение pure-логики |

---

## Критические находки (Высокий приоритет)

### 1. **MainWindow — перегруженный класс оркестрации** (2 362 строки)
**Файл:** `AiteBar/MainWindow.xaml.cs` (при наличии partial-файлов `MainWindow.ContextMenuHandler.cs`, `MainWindow.DropHandler.cs`, `MainWindow.ImportExportHandler.cs`, `MainWindow.TrayMenuHandler.cs`)

**Проблемы:**
- В одном классе смешаны UI-оркестрация, привязка глобальных хоткеев (`RegisterGlobalHotkey`, строка 648), позиционирование на мониторах (`GetTargetScreenMetrics`, строка 888), анимации показа/скрытия, фоновый цикл обновления IPTV (`StartIptvBackgroundRefresh`, строка 2202), работа с буфером обмена и системными событиями.
- Большое количество приватного состояния затрудняет изолированное тестирование и сопровождение.

**Рекомендация (с опорой на уже существующие абстракции):**
Часть чистой логики уже вынесена в `PanelLayoutHelper.cs`, `HotkeyService.cs` и `UiDispatcher.cs`. Следующий шаг — вынести из `MainWindow` именно stateful/интеграционную оркестрацию:

| Извлекаемый компонент | Ответственность |
|----------------------|-----------------|
| `PanelPositioningService` / расширение `PanelLayoutHelper` | Работа с экранами, DPI и вычисление `Rect` окна |
| `GlobalHotkeyCoordinator` (поверх `HotkeyService`) | Регистрация/отмена хоткеев окна и маппинг команд |
| `PanelAnimationController` | Анимации показа, скрытия и переключения контекстов |
| `IptvBackgroundRefreshService` | Фоновый цикл `PeriodicTimer` и `_iptvRefreshGate` |
| `TrayIconCoordinator` | Инициализация и жизненный цикл `NotifyIcon` |

---

### 2. **Неконсистентная обработка ошибок и тихие `catch`**

**Наблюдаемый паттерн:** Широкие блоки `catch (Exception ...)` встречаются во многих файлах (в том числе 24 раза в `AiteBar/MainWindow.xaml.cs`, 11 в `AppSettingsWindow.xaml.cs`, 9 в `ClipboardHistoryService.cs`, 7 в `QuickNoteFileStore.cs` и др.), часто ограничиваясь `Logger.Log(...)` без обратной связи пользователю или типизированного результата.

**Проблемы:**
- Тихие отказы при сохранении настроек, работе с файлами или внешними процессами оставляют UI без явного статуса.
- Нет единого контракта ошибок (например, `Result<T>`), чтобы отличать ожидаемые ошибки ввода-вывода от критических сбоев.

**Рекомендация:**
- Ввести лёгкий `Result<T>` / `Error` для операций сохранения настроек, импорта/экспорта и фоновых действий, чтобы UI мог осознанно показывать статус или предупреждение.

---

### 3. **Константы, разбросанные по `MainWindow.xaml.cs`, при наличии `Constants.cs`**

В проекте уже существует `AiteBar/Constants.cs` (46 строк), однако часть UI/поведенческих констант остаётся в `AiteBar/MainWindow.xaml.cs` (например, `TopPanelVisibleOffset` на строке 65, `WheelDeltaPerContextSwitch` на строке 104, `ContextWheelSwitchCooldown` на строке 105).

**Рекомендация:** Перенести общие константы панели и таймаутов в `AiteBar/Constants.cs` (или `PanelConstants.cs`) с краткими комментариями по UX-обоснованию.

---

### 4. **Fire-and-forget фоновые вызовы без централизованного трекинга ошибок**

В `AiteBar/MainWindow.xaml.cs` встречаются fire-and-forget запуски:
- `Dispatcher.BeginInvoke(IconPickerWindow.WarmupCatalogMetadata, DispatcherPriority.ApplicationIdle)` (строка 1309) — асинхронная постановка в UI-очередь с idle-приоритетом (не блокирующий вызов), но без явного логирования при отказе прогрева;
- `_ = Task.Run(...)` в `StartIptvBackgroundRefresh` (строка 2207) и `QueueIptvSourceRefresh` (строка 2228).

**Рекомендация:** Обернуть фоновые `Task.Run` в единый safe-wrapper с логированием необработанных исключений (кроме `OperationCanceledException`).

---

### 5. **AppSettingsService.CloneAppSettings — ~360 строк ручного клонирования**

**Файл:** `AiteBar/AppSettingsService.cs:82-443`

**Проблема:** Ручное глубокое копирование десятков свойств и вложенных коллекций увеличивает риск забыть новое поле при расширении `AppSettings`.

**Рекомендация:**
- Заменить ручное клонирование на `System.Text.Json` round-trip (или source-generated JSON context), либо перевести модели конфигурации на `record` с `with`/глубоким копированием коллекций, сохранив существующие тесты `AppSettingsServiceTests.cs`.

---

## Основные находки (Средний приоритет)

### 6. **Гонка при вызове `SettingsChanged` в `AppSettingsService`**

**Файл:** `AiteBar/AppSettingsService.cs:46-69`

В `Settings.set` (строки 46–51) и `UpdateSettings` (строки 59–68) обновление `_appSettings` и `_elements` происходит внутри `lock (_stateLock)`, а `SettingsChanged?.Invoke(this, EventArgs.Empty)` вызывается уже после выхода из `lock`. При конкурентных обновлениях подписчики могут прочитать более новое или промежуточное состояние, не совпадающее с порядком событий.

**Исправление:** Передавать snapshot настроек в аргументах события (или гарантировать последовательную доставку snapshot-а) без удержания `lock` на пользовательских обработчиках, чтобы избежать deadlock.

---

### 7. **Устранить интерполяцию SQL в `TelegramPostEditor.Server`**

**Файл:** `TelegramPostEditor.Server/Program.cs:611-627`

```csharp
string allowed = string.Join(", ", allowedFrom.Select(s => $"'{s}'"));
cmd.CommandText = $"""
    UPDATE publication_targets
    SET status = $newStatus,
        updated_utc = $now
    WHERE id = $id AND device_id = $dev AND status IN ({allowed});
    """;
```

Сейчас `allowedFrom` передаётся из константных массивов внутри сервера, поэтому уязвимости нет, но сам паттерн интерполяции значений в `IN (...)` небезопасен при дальнейшем развитии кода.

**Рекомендация:** Генерировать параметризованные плейсхолдеры (`$s0, $s1, ...`) и добавлять их через `cmd.Parameters.AddWithValue(...)`.

---

### 8. **TelegramPostEditor.Server — Rate Limiting и ограничения на загрузки**

- На эндпоинтах авторизации/pairing (`/api/v1/pair/confirm` и др.) стоит добавить встроенный `Microsoft.AspNetCore.RateLimiting`.
- При загрузке медиа в `TelegramPostEditor.Server/Program.cs:264-267` расширение файла проверяется только по длине (`<= 10`) и ASCII-буквам/цифрам (`char.IsAsciiLetterOrDigit`), без allowlist допустимых форматов и квот по устройству.

**Рекомендация:** Добавить allowlist расширений/MIME-типов, квоты на устройство и встроенный rate limiter ASP.NET Core.

---

### 9. **AiGateway — устойчивость при длительных сбоях провайдера**

**Файл:** `AiteBar/AiGateway.cs` (731 строка)

Текущий механизм использует cooldown по соединению/модели. При затяжной деградации внешнего API можно усилить его паттерном Circuit Breaker (например, через `Polly` или явную state-machine) и покрыть логику выбора/фейловера unit-тестами.

---

## Качество кода и модернизация

### 10. **Последовательное использование `UiDispatcher`**

В проекте уже есть `AiteBar/UiDispatcher.cs`, но в `MainWindow.xaml.cs` (например, строки 219–228) всё ещё используются прямые проверки `Dispatcher.CheckAccess()` / `Dispatcher.BeginInvoke(...)`. Унификация через `UiDispatcher` упростит код.

### 11. **Консолидация дефолтов и регистрации хоткеев**

`MainWindow.RegisterGlobalHotkey()` (`MainWindow.xaml.cs:648`) и `AppSettingsService.NormalizeAppState()` (`AppSettingsService.cs:731`) совместно работают с набором хоткеев и их нормализацией; стоит убедиться, что все дефолты и правила валидации живут в одном месте (`HotkeyService.cs` / `HotkeyValidationHelper.cs`).

### 12. **Очистить комментарии с битой кодировкой в `MainWindow.xaml.cs`**

**Файл:** `AiteBar/MainWindow.xaml.cs:892-898`

```csharp
// Р•СЃР»Рё СЌРєСЂР°РЅ РЅРµ РЅР°Р№РґРµРЅ, РёСЃРїРѕР»СЊР·СѓРµРј PrimaryScreen...
```

Повреждённая кодировка (mojibake) в комментариях снижает читаемость. Нужно восстановить нормальный текст комментариев (и проверить остальные файлы проекта на UTF-8).

---

## Security Review

| Область | Статус | Примечания |
|---------|--------|------------|
| **Управление секретами** | ✅ Хорошо | Используется DPAPI / env vars и хеширование токенов |
| **SQL-инъекции** | ✅ В основном безопасно | Запросы параметризованы; исключение — `IN ({allowed})` в `Program.cs:616-621` |
| **Валидация загрузки файлов** | ⚠️ Частично | Проверка расширения в `Program.cs:264-267` без allowlist |
| **Ротация auth-токенов** | ⚠️ Требует усиления | Добавить expiry / refresh токенов |
| **HTTPS / Rate Limiting** | ⚠️ Требует усиления | Для production-развёртывания принудительный HTTPS и rate limiting |

---

## Оценка тестового покрытия

- **`AiteBar.Tests`:** 145 файлов `*Tests.cs`, включая тесты хелперов (`PanelLayoutHelper`, `HotkeyValidationHelper`, `QuickNoteLayoutHelper`, и др.), сервисов (`AppSettingsServiceTests.cs`, `QRCodeService`, `UpdateCheck`, `PanelPackage`, `Localization`) и интеграционные сценарии.
- **`TelegramPostEditor.Server.Tests`:** содержит `ServerEndpointsTests.cs` и `ServerWorkerAndSecurityTests.cs`.

**Основные пробелы:**
- Нет изолированных unit-тестов на routing/failover-логику `AiGateway`.
- Логика внутри `MainWindow.xaml.cs` слабо покрыта тестами из-за высокой связанности с WPF-окном.

---

## Дорожная карта рефакторинга (статус выполнения)

### Фаза 1: Быстрые улучшения — ✅ Выполнено
1. ~~Исправить битые комментарии (`MainWindow.xaml.cs:892-898`) и доперенести общие константы в `Constants.cs`.~~ — **Выполнено:** восстановлены комментарии в `AiteBar/MainWindow.xaml.cs`, добавлена `TopPanelVisibleOffset` в `AiteBar/Constants.cs`.
2. ~~Параметризовать `IN (...)` в `TelegramPostEditor.Server/Program.cs:616-622` и добавить allowlist расширений в `Program.cs:264-267`.~~ — **Выполнено:** `TransitionStatus` параметризован (`$s0, $s1, ...`), добавлен `AllowedMediaExtensions` в `TelegramPostEditor.Server/Program.cs`.
3. ~~Передавать snapshot в `SettingsChanged` (`AppSettingsService.cs`) и добавить unit-тесты на `AiGateway` routing/failover.~~ — **Выполнено:** добавлен `SettingsChangedEventArgs` в `AiteBar/AppSettingsService.cs` и тесты в `AiteBar.Tests/AiGatewayTests.cs`.

### Фаза 2: Разгрузка `MainWindow` и надёжность — ✅ Выполнено по `MAIN_WINDOW_AND_SETTINGS_REFACTOR_EXECPLAN.md`
4. ~~Составить `ExecPlan` (по `PLANS.md`) и поэтапно вынести из `MainWindow.xaml.cs` координаторы позиционирования, хоткеев, анимаций и фонового обновления IPTV.~~ — **Выполнено (Milestones 1–3):** оформлен `docs/execplans/MAIN_WINDOW_AND_SETTINGS_REFACTOR_EXECPLAN.md`; вынесены `IptvBackgroundRefreshCoordinator`, `GlobalHotkeyCoordinator` и `PanelPositioningCoordinator` (с тестами в `AiteBar.Tests`), `MainWindow.xaml.cs` сокращён с 2 362 до 2 182 строк. (Контроллер анимаций остаётся кандидатом на следующий цикл при необходимости.)
5. ~~Упростить `CloneAppSettings` в `AppSettingsService.cs` (JSON round-trip или immutable/record-модели) под защитой `AppSettingsServiceTests.cs`.~~ — **Выполнено (Milestone 4):** `CloneAppSettings` переведён на `System.Text.Json` round-trip (`AppSettingsService.cs` сокращён с 1 299 до 946 строк), добавлен тест `CloneAppSettings_DeepClonesNestedCollectionsAndObjects`.
6. Ввести `Result<T>` для критичных пользовательских операций с файлами и настройками — *в резерве (backlog)*.

### Фаза 3: Усиление сервера — ✅ Выполнено
7. ~~Добавить ASP.NET Core Rate Limiting, квоты на устройство и expiry/refresh для токенов в `TelegramPostEditor.Server`.~~ — **Выполнено:** добавлены политики `RateLimiter` (`pair`, `media`), квота `Storage:MaxMediaBytesPerDevice` (`413`), проверка `expires_utc` и эндпоинт `POST /api/v1/auth/refresh`, покрытые интеграционным тестом `AuthRefresh_MediaQuota_AndPairRateLimiting_Enforced` в `TelegramPostEditor.Server.Tests/ServerEndpointsTests.cs`.

---

## Итоговая оценка

Кодовая база `AiteBar` имеет сильный фундамент: хорошую модульность расчётных helper-ов, развитую систему тестов (145 тестовых файлов в `AiteBar.Tests` + тесты сервера) и продуманную работу с настройками и AI-провайдерами. Главный технический долг сосредоточен в **`MainWindow.xaml.cs`** (2 362 строки), в ручном клонировании `AppSettingsService.CloneAppSettings` и в точечных местах обработки ошибок и безопасности сервера.
