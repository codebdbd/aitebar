# Decompose MainWindow Orchestration and Simplify AppSettings Cloning

This ExecPlan is a living document. The sections `Progress`, `Surprises & Discoveries`, `Decision Log`, and `Outcomes & Retrospective` must be kept up to date as work proceeds.

This plan must be maintained in accordance with `PLANS.md` in the repository root.

## Purpose / Big Picture

After this work is completed, `AiteBar/MainWindow.xaml.cs` will no longer act as a 2,360-line catch-all coordinator for window positioning, global hotkey registration, and background IPTV playlist refresh, and `AiteBar/AppSettingsService.cs` will no longer require maintaining ~360 lines of manual property-by-property cloning in `CloneAppSettings`. For the user, every existing panel behavior remains identical (docking on Top/Bottom/Left/Right edges, multi-monitor drag-and-drop, smooth show/hide animations, global hotkeys, tray menu, and settings persistence), while developers gain smaller, unit-testable components and eliminate the risk of forgetting new fields during settings cloning.

You can verify the outcome by building the solution in Release mode, running the unit test suites (`AiteBar.Tests` and `TelegramPostEditor.Server.Tests`), and manually exercising panel docking on all four screen edges, context switching, global hotkeys, and tray actions.

## Progress

- [x] (2026-11-26 23:12Z) Authored initial self-contained ExecPlan covering Phase 2 decomposition and cloning simplification.
- [x] (2026-11-26 23:43Z) Milestone 1: Extracted `AiteBar/IptvPlayer/IptvBackgroundRefreshCoordinator.cs` from `AiteBar/MainWindow.xaml.cs` (reducing `MainWindow.xaml.cs` from 2,362 to 2,273 lines) and verified with `IptvBackgroundRefreshCoordinatorTests` (109/109 targeted `Iptv*`, `AiGatewayTests`, and `AppSettingsServiceTests` passing).
- [x] (2026-11-26 23:53Z) Milestone 2: Extracted `AiteBar/GlobalHotkeyCoordinator.cs` around `AiteBar/HotkeyService.cs` (reducing `MainWindow.xaml.cs` from 2,273 to 2,244 lines) and verified with `GlobalHotkeyCoordinatorTests` (115/115 targeted `Hotkey*`, `IptvBackgroundRefreshCoordinatorTests`, `AiGatewayTests`, and `AppSettingsServiceTests` passing).
- [x] (2026-11-27 00:05Z) Milestone 3: Extracted `AiteBar/PanelPositioningCoordinator.cs` around `PanelPositionHelper` and `TaskbarGeometryHelper` (reducing `MainWindow.xaml.cs` from 2,244 to 2,182 lines) and verified with `PanelPositioningCoordinatorTests` (267/267 targeted `Panel*`, `Hotkey*`, and Milestone 1–3 tests passing).
- [x] (2026-11-27 00:10Z) Milestone 4: Replaced manual `AppSettingsService.CloneAppSettings` with `System.Text.Json` round-trip in `AiteBar/AppSettingsService.cs` (reducing `AppSettingsService.cs` from 1,299 to 946 lines) and added `CloneAppSettings_DeepClonesNestedCollectionsAndObjects` in `AiteBar.Tests/AppSettingsServiceTests.cs` (368/368 targeted `AppSettings*`, `Panel*`, `Hotkey*`, `Iptv*`, `AiGatewayTests` passing, plus 3/3 in `TelegramPostEditor.Server.Tests`).

## Surprises & Discoveries

- Observation: Pure calculation and registration helpers (`PanelLayoutHelper`, `HotkeyService`, `UiDispatcher`, `Constants`) already exist in `AiteBar/`.
  Evidence: `AiteBar/PanelLayoutHelper.cs` (295 lines), `AiteBar/HotkeyService.cs` (287 lines), `AiteBar/UiDispatcher.cs`, `AiteBar/Constants.cs`. The remaining bloat in `AiteBar/MainWindow.xaml.cs` is stateful WPF orchestration and timer/handle lifecycle rather than missing pure helpers.
- Observation: In sandboxed or restricted environments, plain `dotnet build` can fail with 0 errors due to shared compilation / parallel MSBuild nodes; `Build-Safe.ps1` documents the reliable flags `-m:1 -p:UseSharedCompilation=false`.
  Evidence: `Build-Safe.ps1` lines 40-46 and `AGENTS.md` fallback `dotnet vstest`.

## Decision Log

- Decision: Keep `MainWindow` partial handlers (`MainWindow.ContextMenuHandler.cs`, `MainWindow.DropHandler.cs`, `MainWindow.ImportExportHandler.cs`, `MainWindow.TrayMenuHandler.cs`) intact and extract stateful coordinators as separate classes in `AiteBar/` rather than creating more partial files.
  Rationale: Separate classes with explicit dependencies (such as `AppSettingsService`, `TimeProvider`, or small interfaces) can be unit-tested without instantiating a WPF `Window`, whereas partial files still couple directly to `MainWindow` fields.
  Date/Author: 2026-11-26 / Assistant
- Decision: Sequence the extraction from lowest UI coupling (`IptvBackgroundRefreshCoordinator`) to highest (`PanelPositioningCoordinator`), followed by `CloneAppSettings` simplification.
  Rationale: Starting with background IPTV refresh isolates async timer/gate logic without touching WPF layout or Win32 handles, establishing a clean pattern before touching hotkeys and screen geometry.
  Date/Author: 2026-11-26 / Assistant

## Outcomes & Retrospective

- Milestone 1 (2026-11-26): Extracted `IptvBackgroundRefreshCoordinator` into `AiteBar/IptvPlayer/IptvBackgroundRefreshCoordinator.cs` and added `AiteBar.Tests/IptvBackgroundRefreshCoordinatorTests.cs`. `MainWindow.xaml.cs` shrank from 2,362 to 2,273 lines. Build succeeded (0 errors) and 109/109 targeted tests (`Iptv*`, `AiGatewayTests`, `AppSettingsServiceTests`) passed.
- Milestone 2 (2026-11-26): Extracted `GlobalHotkeyCoordinator` into `AiteBar/GlobalHotkeyCoordinator.cs` around `HotkeyService` and added `AiteBar.Tests/GlobalHotkeyCoordinatorTests.cs`. `MainWindow.xaml.cs` shrank from 2,273 to 2,244 lines. Build succeeded (0 errors) and 115/115 targeted tests (`Hotkey*`, `IptvBackgroundRefreshCoordinatorTests`, `AiGatewayTests`, `AppSettingsServiceTests`) passed.
- Milestone 3 (2026-11-27): Extracted `PanelPositioningCoordinator` into `AiteBar/PanelPositioningCoordinator.cs` around `PanelPositionHelper` and `TaskbarGeometryHelper`, and added `AiteBar.Tests/PanelPositioningCoordinatorTests.cs`. `MainWindow.xaml.cs` shrank from 2,244 to 2,182 lines. Build succeeded (0 errors) and 267/267 targeted tests (`Panel*`, `Hotkey*`, and Milestone 1–3 tests) passed.
- Milestone 4 (2026-11-27): Replaced manual `CloneAppSettings` with `System.Text.Json` round-trip in `AiteBar/AppSettingsService.cs` (1,299 -> 946 lines) after verifying that `[JsonIgnore]` attributes in `IptvPlayerModels.cs` are only on computed getters or non-`AppSettings` channel models. Added `CloneAppSettings_DeepClonesNestedCollectionsAndObjects` to `AiteBar.Tests/AppSettingsServiceTests.cs`. All 4 milestones complete: Release build succeeded (0 errors), 368/368 targeted `AiteBar.Tests` and 3/3 `TelegramPostEditor.Server.Tests` passed. Manual UI verification of all 4 dock edges and drag-and-drop monitor switching remains recommended before release.

## Context and Orientation

`AiteBar` is a .NET 10 WPF desktop utility (`AiteBar/AiteBar.csproj`, target `net10.0-windows`). The solution `AiteBar.sln` contains `AiteBar`, `AiteBar.Tests`, `TelegramPostEditor.Server`, and `TelegramPostEditor.Server.Tests`.

Key files relevant to this plan:

- `AiteBar/MainWindow.xaml.cs` (2,362 lines): hosts the dockable edge panel, global hotkey registration (`RegisterGlobalHotkey` around line 648), screen/DPI metrics and immediate window positioning (`GetTargetScreenMetrics` around line 888, `PositionWindowImmediately` around line 961), and background IPTV playlist refresh (`StartIptvBackgroundRefresh` around line 2202, `QueueIptvSourceRefresh` around line 2224, `RefreshIptvSourcesAsync` around line 2231).
- `AiteBar/HotkeyService.cs`: already defines `HotkeyCommand`, `HotkeyDefinition`, `HotkeyRegistrationData`, `HotkeyRegistrationResult`, and `IHotkeyRegistrar`.
- `AiteBar/PanelLayoutHelper.cs` and `AiteBar/PanelPositionHelper.cs`: already compute panel metrics and dock coordinates from screen bounds, work area, dock edge, and panel dimensions.
- `AiteBar/AppSettingsService.cs` (1,270 lines): manages `AppSettings` persistence, normalization, backup rotation, and deep cloning via `CloneAppSettings` (lines 82-443) and `CloneElement` (line 1228+).
- `AiteBar.Tests/AppSettingsServiceTests.cs`: existing contract tests for `AppSettingsService` normalization, cloning isolation, and persistence.

In this plan, a "coordinator" means a small non-UI class that owns one slice of runtime state (for example, a `PeriodicTimer` and `SemaphoreSlim`, or registered hotkey IDs) and communicates with `MainWindow` through explicit methods or events, without inheriting from `Window`.

## Plan of Work

Work proceeds in four incremental, independently verifiable milestones.

### Milestone 1: Extract `IptvBackgroundRefreshCoordinator`

Create `AiteBar/IptvPlayer/IptvBackgroundRefreshCoordinator.cs` to own `_iptvRefreshGate` (`SemaphoreSlim`), `_iptvRefreshStarted`, `Start(CancellationToken)`, `QueueSources(HashSet<string>, CancellationToken)`, and `RefreshAsync(...)`. Move the `PeriodicTimer` loop and source-refresh orchestration out of `MainWindow.xaml.cs` lines 2202-2310 into this coordinator, keeping `MainWindow` responsible only for applying refreshed channel/UI updates on the dispatcher when notified. Add unit tests in `AiteBar.Tests/IptvBackgroundRefreshCoordinatorTests.cs` verifying single-start idempotency, cancellation via `CancellationToken`, and serialized execution under concurrent queue requests.

### Milestone 2: Extract `GlobalHotkeyCoordinator`

Create `AiteBar/GlobalHotkeyCoordinator.cs` sitting between `MainWindow` and `HotkeyService` (`IHotkeyRegistrar`). Move registration state tracking, hotkey ID mapping, and `RegisterGlobalHotkey()` orchestration out of `MainWindow.xaml.cs` (around line 648) into `GlobalHotkeyCoordinator`. `MainWindow` retains only the `HwndSource` hook forwarding `WM_HOTKEY` to the coordinator and dispatching the resulting `HotkeyCommand` action. Add unit tests in `AiteBar.Tests/GlobalHotkeyCoordinatorTests.cs` using a fake `IHotkeyRegistrar` to verify registration, re-registration cleanup, and failure reporting.

### Milestone 3: Extract `PanelPositioningCoordinator`

Create `AiteBar/PanelPositioningCoordinator.cs` to encapsulate screen lookup (`GetTargetScreen`), DPI-aware `GetTargetScreenMetrics`, and dock coordinate calculation (calling `PanelPositionHelper.GetDockCoordinates`). `MainWindow.xaml.cs` delegates coordinate calculation to `PanelPositioningCoordinator` and only applies `Left`/`Top` (or animation targets) to the WPF window. Keep `MainWindow` layout invariants from `AGENTS.md` intact: all four edges (`Top`, `Bottom`, `Left`, `Right`), drag-to-reposition across monitors, and smooth show/hide animations must behave identically. Add unit tests in `AiteBar.Tests/PanelPositioningCoordinatorTests.cs` for fallback metrics and multi-monitor coordinate clamping.

### Milestone 4: Simplify `AppSettingsService.CloneAppSettings`

In `AiteBar/AppSettingsService.cs`, replace the ~360-line manual field-by-field copy in `CloneAppSettings` (lines 82-443) with a `System.Text.Json` round-trip clone using a dedicated `JsonSerializerOptions` instance (or `AppSettingsJsonContext` if source-generated). Preserve all existing edge-case semantics: null-collection initialization (`Contexts ??= []`, `Elements ??= []`, etc.) and independent deep copies of nested `AiSettings`, `IptvSettings`, and `CustomElement` lists. Verify against `AiteBar.Tests/AppSettingsServiceTests.cs` and add a round-trip test proving that adding a new property to `AppSettings` is automatically preserved by cloning.

## Concrete Steps

All commands run from the repository root `d:\01_Codebdbd\01_projects\aitebar`.

1. Build the full solution in Release mode using the serialized MSBuild flags from `Build-Safe.ps1`:

    dotnet build .\AiteBar.sln -c Release -m:1 -p:UseSharedCompilation=false --no-restore

   Expected output: `Сборка успешно завершена.` (or `Build succeeded.`) with `0` errors.

2. Run the targeted test suites for the refactored area and server:

    dotnet vstest .\AiteBar.Tests\bin\Release\net10.0-windows\AiteBar.Tests.dll --TestCaseFilter:"FullyQualifiedName~AppSettingsServiceTests|FullyQualifiedName~AiGatewayTests|FullyQualifiedName~PanelLayout|FullyQualifiedName~Hotkey"
    dotnet vstest .\TelegramPostEditor.Server.Tests\bin\Release\net10.0\TelegramPostEditor.Server.Tests.dll

   Expected output: `0` failed tests in both runs.

3. After Milestone 3 (UI positioning changes), launch `AiteBar` locally and manually verify the checklist from `AGENTS.md`:
   - Dock panel to `Top`, `Bottom`, `Left`, and `Right`.
   - Drag the panel handle across monitors and restart to confirm edge and monitor persistence.
   - Trigger show/hide animation, global hotkeys, context switching, and tray menu actions.

## Validation and Acceptance

Each milestone is accepted only when:
- `dotnet build .\AiteBar.sln -c Release -m:1 -p:UseSharedCompilation=false --no-restore` exits with code `0`.
- New unit tests written for the extracted coordinator fail before the extraction/fix and pass after it.
- All existing tests in `AppSettingsServiceTests`, `PanelLayout*Tests`, and `Hotkey*Tests` pass with `0` failures.
- After Milestone 3, manual UI verification confirms all four dock edges (`Top`, `Bottom`, `Left`, `Right`), drag-and-drop monitor switching, smooth show/hide animation, and hotkeys work without regression.

## Idempotence and Recovery

Each milestone touches a distinct, narrow slice of `MainWindow.xaml.cs` or `AppSettingsService.cs` and can be committed independently. If a milestone causes regressions in WPF behavior, revert only that milestone's commit without losing prior progress. Avoid modifying `App.xaml` or `SettingsWindow.xaml` layout contracts.

## Artifacts and Notes

Reference baseline established before starting Phase 2:
- `AiteBar/MainWindow.xaml.cs`: 2,362 lines.
- `AiteBar/AppSettingsService.cs`: 1,270 lines.
- `AiteBar.Tests`: 145 `*Tests.cs` files; `AppSettingsServiceTests` + `AiGatewayTests` pass 53/53; `TelegramPostEditor.Server.Tests` passes 3/3.

## Interfaces and Dependencies

In `AiteBar/IptvPlayer/IptvBackgroundRefreshCoordinator.cs`:

    internal sealed class IptvBackgroundRefreshCoordinator
    {
        public IptvBackgroundRefreshCoordinator(
            AppSettingsService settingsService,
            Func<HashSet<string>?, bool, CancellationToken, Task> refreshCallback);
        public void Start(CancellationToken cancellationToken);
        public void QueueSources(HashSet<string> sourceIds, CancellationToken cancellationToken);
    }

In `AiteBar/GlobalHotkeyCoordinator.cs`:

    internal sealed class GlobalHotkeyCoordinator
    {
        public GlobalHotkeyCoordinator(IHotkeyRegistrar registrar);
        public IReadOnlyList<string> RegisterAll(AppSettings settings);
        public void UnregisterAll();
        public bool TryResolveCommand(int hotkeyId, out HotkeyCommand command);
    }

In `AiteBar/PanelPositioningCoordinator.cs`:

    internal sealed class PanelPositioningCoordinator
    {
        public (Rect WorkArea, Rect Bounds) GetTargetScreenMetrics(int monitorIndex, string? monitorDeviceName = null, double? cachedDpi = null);
        public Point CalculateDockOrigin(AppSettings settings, double width, double height, bool shown, double topPanelVisibleOffset);
    }
