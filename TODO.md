# AiteBar — TODO: Code Review Action Items

> Generated from code review 2026-11-26 | Project v1.16.1

---

## 🔴 Critical (P0) — Must Fix This Sprint

### MainWindow Decomposition (God Class: 2,363 lines)
- [ ] **Extract `PanelLayoutService`** — Move 300+ lines of layout metrics, orientation, size constraints (`ComputePanelMetrics`, `ComputeStablePrimaryPanelMetrics`, `ApplyPanelSizeConstraints`, `UpdateOrientation`)
- [ ] **Extract `HotkeyManager`** — Move `RegisterGlobalHotkey`, `UnregisterGlobalHotkey`, `ExecuteHotkeyCommand`, `WndProc` hotkey handling
- [ ] **Extract `PanelAnimationService`** — Move `Toggle`, `ShowDock`, `HideDock`, `AnimateContextTransitionIfNeeded`, `StopPanelAnimationAtCurrentPosition`
- [ ] **Extract `ActivationZoneService`** — Move `ActivationDwellTracker` usage, mouse hover detection, `_timer` tick logic
- [ ] **Extract `IptvBackgroundService`** — Move `StartIptvBackgroundRefresh`, `RefreshIptvSourcesAsync`, `QueueIptvSourceRefresh`, `PeriodicTimer` loop
- [ ] **Extract `TrayIconService`** — Move `InitTrayIcon`, `_notifyIcon` lifecycle, context menu building
- [ ] **Extract `PowerModeService`** — Move `SubscribeToPowerEvents`, `HandleSystemSuspend`, `HandleSystemResume`, `_powerResumeGuard`

### Error Handling & Result Pattern
- [ ] **Define `Result<T>` / `Error` types** in `AiteBar.Core` or `AiteBar.Common`
- [ ] **Refactor `AppSettingsService.SaveAsync`** → return `Task<Result<Unit>>`
- [ ] **Refactor `MainWindow.SaveSettingsWithNotificationAsync`** → return `Task<Result<Unit>>` with user-facing error
- [ ] **Replace all `catch (Exception ex) { Logger.Log(ex); }`** with typed catches + `Result<T>` or rethrow
- [ ] **Add correlation IDs** to `Logger` calls (e.g., `Logger.LogError(ex, "SaveSettings", correlationId)`)

### AppSettingsService.CloneAppSettings (400+ lines manual cloning)
- [ ] **Replace with JSON round-trip**: `JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(original))`
- [ ] **OR** Convert `AppSettings` and nested types to `record` with `Clone()` using `with` expressions
- [ ] **Add unit test** verifying deep clone preserves all nested collections

---

## 🟠 High (P1) — Next Sprint

### Constants & Magic Numbers
- [ ] **Create `PanelConstants.cs`** — Move all `TopPanelVisibleOffset`, `WheelDeltaPerContextSwitch`, `ContextWheelSwitchCooldown`, `PanelScreenPadding`, `ButtonPitch`, `DragHandleSpan`, animation durations
- [ ] **Create `AppConstants.cs`** — Move `DonatePageUrl`, mutex name, backup count, max settings file size
- [ ] **Add XML docs** explaining UX rationale for each constant

### Thread Safety Fixes
- [ ] **Fix `AppSettingsService.SettingsChanged` race** — Fire event inside `lock(_stateLock)` or use snapshot pattern
- [ ] **Audit all `SettingsChanged` subscribers** for thread-safe UI dispatch (`UiDispatcher.RunAsync`)

### CancellationToken Propagation
- [ ] **Fix `PeriodicTimer` cancellation** in `StartIptvBackgroundRefresh` — ensure `token` cancels `WaitForNextTickAsync`
- [ ] **Pass `CancellationToken`** through `RefreshIptvSourcesAsync` → `IptvPlaylistService.RefreshSourceAsync`
- [ ] **Use `CancellationTokenSource.Cancel()`** in `OnClosed` before awaiting background tasks

### AiGateway Resilience
- [ ] **Add Polly NuGet** (`Polly.Core`, `Polly.Extensions.Http`)
- [ ] **Implement Circuit Breaker** per connection + per model
- [ ] **Add Retry with Exponential Backoff + Jitter** for transient HTTP errors
- [ ] **Add Timeout policy** (e.g., 30s per request)
- [ ] **Expose `ResiliencePipeline`** for DI injection and testing

---

## 🟡 Medium (P2) — Within 2 Sprints

### Modern C# Patterns
- [ ] **Convert DTOs to `record` types**: `CustomElement`, `PanelContext`, `AiConnectionSettings`, `AiModelDescriptor`, `CustomElement`, `FileSortUndoState`, `MultiFileSortUndoState`, `SentrySettings`, `HotkeyBinding`, `AiSettings`, `IptvSettings`, `PromptBuilderDraft`, server DTOs (`PairResponse`, `ChannelResponse`, `MediaUploadResponse`, `CreatePublicationResponse`, `TargetStatusDto`, `PublicationEventDto`)
- [ ] **Convert `AppSettings` to `record`** with `Clone()` using `with`
- [ ] **Use `with` expressions** in `NormalizeAppState` instead of manual property copying

### UiDispatcher Consistency
- [ ] **Audit all `Dispatcher.CheckAccess()` / `BeginInvoke` / `InvokeAsync`** usages
- [ ] **Replace with `UiDispatcher.RunAsync` / `UiDispatcher.Run`** consistently
- [ ] **Remove direct `Dispatcher` references** from services (inject `IDispatcher` abstraction if needed)

### Hotkey Registration Consolidation
- [ ] **Single source of truth** for default hotkeys — move to `HotkeyDefaults` static class or `AppSettings` defaults
- [ ] **Remove duplicate logic** from `AppSettingsService.NormalizeAppState` (lines 737-745) and `MainWindow.RegisterGlobalHotkey`

### Cyrillic Comment Cleanup
- [ ] **Find all corrupted comments** (grep: `Р•СЃР»Рё\|РЅРµ\|РёСЃРїРѕР»СЊР·СѓРµРј`)
- [ ] **Translate to English** or remove if redundant

---

## 🟢 Low (P3) — Technical Debt / Nice to Have

### Security Hardening (Server)
- [ ] **Add token expiry** (90 days) + `revoked_utc` column to `auth_tokens`
- [ ] **Add `/api/v1/auth/refresh` endpoint** with rotating refresh tokens
- [ ] **Enforce HTTPS** in production (Kestrel config + HSTS)
- [ ] **Add CORS policy** (restrict to known origins)
- [ ] **Add rate limiting** (`AspNetCoreRateLimit` or custom middleware)
- [ ] **Add audit logging** for all mutating endpoints
- [ ] **Strengthen file extension allowlist** in media upload (line 264)

### SQL Safety
- [ ] **Replace string interpolation in `TransitionStatus`** (Program.cs:617) with parameterized `IN` clause
- [ ] **Consider Dapper** for type-safe SQL mapping
- [ ] **Add integration tests** for all server endpoints

### SQLite Connection Pooling
- [ ] **Evaluate `Microsoft.Data.Sqlite` pooling** (not built-in)
- [ ] **Option A:** Implement simple connection pool wrapper
- [ ] **Option B:** Migrate to EF Core (migrations, LINQ, pooling, change tracking)

### Testing Gaps
- [ ] **Test `AiGateway` routing/failover** — mock `AiProviderClient`, verify route ordering, quota handling
- [ ] **Test `AppSettingsService` normalization** — round-trip serialize/deserialize, backup rotation
- [ ] **Test server auth flow** — pair start/confirm, token auth, media upload, publication CRUD
- [ ] **Add contract tests** for settings JSON schema (verify backward compatibility)

### Architecture Evolution
- [ ] **Extract `AiteBar.Core` class library** — shared models, `Result<T>`, `Error`, constants, interfaces
- [ ] **Evaluate MediatR** for command/query separation in MainWindow → services
- [ ] **Consider ReactiveUI / MVVM** for WPF bindings (reduce code-behind)
- [ ] **Add structured logging** (Serilog + Seq / file sink with JSON output)

---

## ✅ Already Good (No Action Needed)

- [x] `Nullable` enabled project-wide
- [x] `ImplicitUsings` enabled
- [x] Thread-safe settings with `SemaphoreSlim` + `lock`
- [x] Backup rotation (5 versions) with atomic `File.Replace`
- [x] AI failover with per-model quota, connection cooldown, deterministic routing
- [x] Server: parameterized SQL, SHA-256 token hashing, idempotency keys
- [x] 40+ test files covering helpers, services, integration
- [x] Localization infrastructure with culture change propagation
- [x] Safe native interop (`SafeHandle`, hook cleanup)
- [x] Target .NET 10 (preview)

---

## 📋 Tracking Template

### Per-Item Checklist
When picking up an item:
- [ ] **Create branch**: `feat/panel-layout-service` or `fix/error-handling-result-pattern`
- [ ] **Write failing test first** (TDD)
- [ ] **Implement fix**
- [ ] **Run full test suite**: `dotnet test`
- [ ] **Verify no regressions** in related areas
- [ ] **Update TODO.md** ✅
- [ ] **Open PR** with description linking to this TODO item

### Progress Tracking

| Phase | Items Total | Done | In Progress | Blocked |
|-------|-------------|------|-------------|---------|
| P0 Critical | 15 | 0 | 0 | 0 |
| P1 High | 12 | 0 | 0 | 0 |
| P2 Medium | 18 | 0 | 0 | 0 |
| P3 Low | 20 | 0 | 0 | 0 |
| **Total** | **65** | **0** | **0** | **0** |

---

## 🔗 Related Files

- **Full Review:** `CODE_REVIEW.md`
- **MainWindow:** `AiteBar/MainWindow.xaml.cs` (2,363 lines)
- **Settings:** `AiteBar/AppSettingsService.cs` (1,270 lines)
- **AI Gateway:** `AiteBar/AiGateway.cs` (732 lines)
- **Server:** `TelegramPostEditor.Server/Program.cs` (662 lines)

---

*Last updated: 2026-11-26 | Update this file as items are completed*