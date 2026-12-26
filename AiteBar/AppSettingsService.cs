using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AiteBar
{
    public sealed class SettingsChangedEventArgs(AppSettings settingsSnapshot) : EventArgs
    {
        public AppSettings SettingsSnapshot { get; } = settingsSnapshot;
    }

    public class AppSettingsService
    {
        private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = false };
        private readonly string _configFile;
        private readonly string _settingsFile;
        private readonly SemaphoreSlim _saveSemaphore = new(1, 1);
        private readonly object _stateLock = new();
        internal const long MaxSettingsFileBytes = 10 * 1024 * 1024;

        private AppSettings _appSettings = new();
        private AppSettings? _readOnlySnapshot;
        private List<CustomElement> _elements = new();

        /// <summary>
        /// Raised synchronously on the thread that changes settings. UI subscribers must dispatch to their UI thread.
        /// </summary>
        public event EventHandler? SettingsChanged;

        public AppSettingsService(string? configFile = null, string? settingsFile = null)
        {
            _configFile = string.IsNullOrWhiteSpace(configFile) ? PathHelper.ConfigFile : configFile;
            _settingsFile = string.IsNullOrWhiteSpace(settingsFile) ? PathHelper.SettingsFile : settingsFile;
        }

        internal AppSettings GetReadOnlySnapshot()
        {
            lock (_stateLock)
            {
                _readOnlySnapshot ??= CloneAppSettings(_appSettings);
                return _readOnlySnapshot;
            }
        }

        public AppSettings Settings
        {
            get
            {
                lock (_stateLock)
                {
                    return CloneAppSettings(_appSettings);
                }
            }
            set
            {
                AppSettings snapshot;
                lock (_stateLock)
                {
                    _appSettings = CloneAppSettings(value);
                    _elements = _appSettings.Elements;
                    snapshot = CloneAppSettings(_appSettings);
                    _readOnlySnapshot = snapshot;
                }
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            }
        }

        public void UpdateSettings(Action<AppSettings> update)
        {
            ArgumentNullException.ThrowIfNull(update);

            AppSettings snapshot;
            lock (_stateLock)
            {
                var next = CloneAppSettings(_appSettings);
                update(next);
                next.Elements = [.. _elements];
                _appSettings = CloneAppSettings(next);
                _elements = _appSettings.Elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
        }

        public IReadOnlyList<CustomElement> Elements
        {
            get
            {
                lock (_stateLock)
                {
                    return _elements.Select(CloneElement).ToList();
                }
            }
        }

        internal static AppSettings CloneAppSettings(AppSettings original)
        {
            ArgumentNullException.ThrowIfNull(original);

            string json = JsonSerializer.Serialize(original, _jsonOptions);
            AppSettings clone = JsonSerializer.Deserialize<AppSettings>(json, _jsonOptions) ?? new AppSettings();
            clone.Contexts ??= [];
            clone.Elements ??= [];
            return clone;
        }
        public async Task LoadAsync()
        {
            try
            {
                bool changed = false;
                bool loadedFromBackup = false;

                if (File.Exists(_settingsFile))
                {
                    try
                    {
                        EnsureFileSizeWithinLimit(_settingsFile, MaxSettingsFileBytes);
                        string json = await File.ReadAllTextAsync(_settingsFile);
                        lock (_stateLock)
                        {
                            _appSettings = JsonSerializer.Deserialize<AppSettings>(json, _jsonOptions) ?? new();
                            _readOnlySnapshot = null;
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Log(ex);
                        // Если не удалось загрузить основной файл - попробуем бэкапы
                        loadedFromBackup = TryLoadFromBackup();
                        if (!loadedFromBackup)
                        {
                            lock (_stateLock)
                            {
                                _appSettings = new AppSettings();
                                _readOnlySnapshot = null;
                            }
                        }
                    }
                    changed = NormalizeAppState();
                }
                else if (File.Exists(_configFile))
                {
                    try
                    {
                        EnsureFileSizeWithinLimit(_configFile, MaxSettingsFileBytes);
                        string json = await File.ReadAllTextAsync(_configFile);
                        lock (_stateLock)
                        {
                            _appSettings.Elements = JsonSerializer.Deserialize<List<CustomElement>>(json, _jsonOptions) ?? [];
                            _readOnlySnapshot = null;
                        }
                        changed = NormalizeAppState();
                        await SaveAsync();
                    }
                    catch (Exception ex)
                    {
                        Logger.Log(ex);
                        loadedFromBackup = TryLoadFromBackup();
                        if (!loadedFromBackup)
                        {
                            lock (_stateLock)
                            {
                                _appSettings = new AppSettings();
                                _readOnlySnapshot = null;
                            }
                            changed = NormalizeAppState();
                        }
                    }
                }
                else
                {
                    // Если вообще нет файлов - сначала попробуем бэкапы
                    loadedFromBackup = TryLoadFromBackup();
                    if (!loadedFromBackup)
                    {
                        changed = NormalizeAppState();
                    }
                }

                if (loadedFromBackup)
                {
                    changed = NormalizeAppState() || changed;
                }

                if (changed || loadedFromBackup)
                {
                    await SaveAsync();
                    SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(Settings));
                }
            }
            catch (Exception ex)
            {
                Logger.Log(ex);
            }
        }

        internal const int MaxBackupCount = 5;

        internal string GetBackupFilePath(int backupIndex)
        {
            return $"{_settingsFile}.backup.{backupIndex}";
        }

        public void ClearSettingsBackups()
        {
            for (int index = 0; index < MaxBackupCount; index++)
            {
                try
                {
                    string backupFile = GetBackupFilePath(index);
                    if (File.Exists(backupFile))
                    {
                        File.Delete(backupFile);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log(ex);
                }
            }
        }

        internal void RotateBackups()
        {
            try
            {
                // Удаляем самый старый бэкап
                string oldestBackup = GetBackupFilePath(MaxBackupCount - 1);
                if (File.Exists(oldestBackup))
                {
                    File.Delete(oldestBackup);
                }

                // Сдвигаем все бэкапы на один индекс вперёд
                for (int i = MaxBackupCount - 2; i >= 0; i--)
                {
                    string source = GetBackupFilePath(i);
                    string destination = GetBackupFilePath(i + 1);
                    if (File.Exists(source))
                    {
                        if (File.Exists(destination))
                        {
                            File.Delete(destination);
                        }
                        File.Move(source, destination);
                    }
                }

                // Сохраняем текущий файл как новый бэкап 0
                if (File.Exists(_settingsFile))
                {
                    string newBackup = GetBackupFilePath(0);
                    if (File.Exists(newBackup))
                    {
                        File.Delete(newBackup);
                    }
                    File.Move(_settingsFile, newBackup);
                }
            }
            catch (Exception ex)
            {
                Logger.Log(ex);
            }
        }

        internal bool TryLoadFromBackup()
        {
            for (int i = 0; i < MaxBackupCount; i++)
            {
                string backupFile = GetBackupFilePath(i);
                if (!File.Exists(backupFile)) continue;

                try
                {
                    EnsureFileSizeWithinLimit(backupFile, MaxSettingsFileBytes);
                    string json = File.ReadAllText(backupFile);
                    var loadedSettings = JsonSerializer.Deserialize<AppSettings>(json, _jsonOptions);
                    if (loadedSettings != null)
                    {
                        lock (_stateLock)
                        {
                            loadedSettings.Elements ??= [];
                            _appSettings = loadedSettings;
                            _elements = [.. loadedSettings.Elements];
                            _readOnlySnapshot = null;
                        }
                        Logger.Log(new Exception($"Restored settings from backup {i}"));
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log(ex);
                }
            }
            return false;
        }

        public async Task SaveAsync()
        {
            await _saveSemaphore.WaitAsync();
            try
            {
                AppSettings snapshot;
                lock (_stateLock)
                {
                    // Update _appSettings with latest elements
                    _appSettings.Elements = [.. _elements];
                    // Create snapshot via deep clone INSIDE lock
                    snapshot = CloneAppSettings(_appSettings);
                }

                string json = JsonSerializer.Serialize(snapshot, _jsonOptions);

                await WriteSettingsWithBackupAsync(json);
            }
            finally
            {
                _saveSemaphore.Release();
            }
        }

        private async Task WriteSettingsWithBackupAsync(string json)
        {
            string? settingsDirectory = Path.GetDirectoryName(_settingsFile);
            if (!string.IsNullOrEmpty(settingsDirectory))
            {
                Directory.CreateDirectory(settingsDirectory);
            }

            string tempFile = $"{_settingsFile}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(tempFile, json);

            try
            {
                // First create backup of current file before rotating
                if (File.Exists(_settingsFile))
                {
                    // Rotate existing backups first (0→1, 1→2, ...)
                    RotateExistingBackupsOnly();
                    
                    // Now backup current file to backup.0
                    string newestBackup = GetBackupFilePath(0);
                    File.Copy(_settingsFile, newestBackup, overwrite: true);
                }

                // Now replace the main file
                if (File.Exists(_settingsFile))
                {
                    try
                    {
                        File.Replace(tempFile, _settingsFile, null);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Some managed folders deny Replace despite allowing an overwrite move.
                        File.Move(tempFile, _settingsFile, overwrite: true);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        File.Move(tempFile, _settingsFile, overwrite: true);
                    }
                }
                else
                {
                    File.Move(tempFile, _settingsFile);
                }
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        private void RotateExistingBackupsOnly()
        {
            string oldestBackup = GetBackupFilePath(MaxBackupCount - 1);
            if (File.Exists(oldestBackup))
            {
                File.Delete(oldestBackup);
            }

            for (int i = MaxBackupCount - 2; i >= 0; i--)
            {
                string source = GetBackupFilePath(i);
                string destination = GetBackupFilePath(i + 1);
                if (!File.Exists(source))
                {
                    continue;
                }

                if (File.Exists(destination))
                {
                    File.Delete(destination);
                }

                File.Move(source, destination);
            }
        }

        public bool NormalizeAppState()
        {
            bool changed = false;

            lock (_stateLock)
            {
                if (UsesPreviousDefaultShowHotkey(_appSettings))
                {
                    _appSettings.GlobalHotkeyCtrl = false;
                    _appSettings.GlobalHotkeyAlt = true;
                    _appSettings.GlobalHotkeyShift = false;
                    _appSettings.GlobalHotkeyWin = false;
                    _appSettings.GlobalHotkeyKey = "D4";
                    changed = true;
                }

                // Set default value for old settings files that don't have ShowTaskbarPositionIndicator at all
                if (_appSettings.ShowTaskbarPositionIndicator == null)
                {
                    _appSettings.ShowTaskbarPositionIndicator = true;
                    changed = true;
                }
                
                // Set default value for old settings files that don't have UiCulture at all
                if (_appSettings.UiCulture == null)
                {
                    _appSettings.UiCulture = LocalizationService.AutoCulture;
                    changed = true;
                }
                string normalizedUiCulture = LocalizationService.NormalizeCultureName(_appSettings.UiCulture);
                if (!string.Equals(_appSettings.UiCulture, normalizedUiCulture, StringComparison.Ordinal))
                {
                    _appSettings.UiCulture = normalizedUiCulture;
                    changed = true;
                }

                var originalContexts = _appSettings.Contexts ?? [];
                var normalizedContexts = ContextStateHelper.NormalizeContexts(originalContexts);
                if (originalContexts.Count != normalizedContexts.Count ||
                    originalContexts.Zip(normalizedContexts, (left, right) =>
                        left.Id != right.Id ||
                        left.Name != right.Name ||
                        left.IsNameCustomized != right.IsNameCustomized ||
                        left.IconGlyph != right.IconGlyph ||
                        left.IsEnabled != right.IsEnabled ||
                        left.Color != right.Color).Any(hasDifference => hasDifference))
                {
                    changed = true;
                }
                _appSettings.Contexts = normalizedContexts;

                if (OperatingSystem.IsWindows())
                {
                    string monitorDeviceName = _appSettings.MonitorDeviceName ?? string.Empty;
                    int resolvedMonitorIndex = FindMonitorIndex(monitorDeviceName);
                    if (resolvedMonitorIndex >= 0)
                    {
                        if (_appSettings.MonitorIndex != resolvedMonitorIndex)
                        {
                            _appSettings.MonitorIndex = resolvedMonitorIndex;
                            changed = true;
                        }
                    }
                    else if (string.IsNullOrWhiteSpace(monitorDeviceName))
                    {
                        string detectedMonitorDeviceName = GetMonitorDeviceName(_appSettings.MonitorIndex);
                        if (!string.IsNullOrWhiteSpace(detectedMonitorDeviceName))
                        {
                            _appSettings.MonitorDeviceName = detectedMonitorDeviceName;
                            changed = true;
                        }
                    }
                }

                AiSettings normalizedAi = AiSettingsNormalizer.Normalize(_appSettings.Ai, out bool aiChanged);
                if (aiChanged)
                {
                    changed = true;
                }
                _appSettings.Ai = normalizedAi;

                var normalizedIptv = IptvPlayer.IptvSettingsNormalizer.Normalize(_appSettings.Iptv, out bool iptvChanged);
                if (iptvChanged)
                {
                    changed = true;
                }
                _appSettings.Iptv = normalizedIptv;

                string normalizedActiveContextId = ContextStateHelper.NormalizeActiveContextId(_appSettings.ActiveContextId, _appSettings.Contexts);
                if (!string.Equals(_appSettings.ActiveContextId, normalizedActiveContextId, StringComparison.Ordinal))
                {
                    _appSettings.ActiveContextId = normalizedActiveContextId;
                    changed = true;
                }

                // Ограничиваем размер панели минимум 50%
                double oldPanelSizePercent = _appSettings.PanelSizePercent;
                _appSettings.PanelSizePercent = Math.Clamp(_appSettings.PanelSizePercent, 50, 100);
                if (Math.Abs(oldPanelSizePercent - _appSettings.PanelSizePercent) > 0.001)
                {
                    changed = true;
                }

                // Prompt Builder now supports only creative categories. Migrate
                // removed Code, Text, Ideas, and Analytics modes to Images.
                int oldPromptBuilderMode = _appSettings.PromptBuilderLastMode;
                int normalizedPromptBuilderMode = oldPromptBuilderMode switch
                {
                    (int)PromptBuilderCategory.Images or
                    (int)PromptBuilderCategory.Video or
                    (int)PromptBuilderCategory.Music or
                    (int)PromptBuilderCategory.ArtNude or
                    (int)PromptBuilderCategory.Paintings or
                    (int)PromptBuilderCategory.Animation or
                    (int)PromptBuilderCategory.Graphics => oldPromptBuilderMode,
                    (int)PromptBuilderCategory.Icons => (int)PromptBuilderCategory.Graphics,
                    _ => (int)PromptBuilderCategory.Images
                };
                if (oldPromptBuilderMode != normalizedPromptBuilderMode)
                {
                    _appSettings.PromptBuilderLastMode = normalizedPromptBuilderMode;
                    changed = true;
                }

                var normalizedElements = NormalizeElements(_appSettings.Elements, GetPrimaryContextId(), out bool elementsNormalized);
                if (elementsNormalized)
                {
                    changed = true;
                }
                if (_appSettings.Elements.Count != normalizedElements.Count)
                {
                    changed = true;
                }
                else
                {
                    for (int i = 0; i < normalizedElements.Count; i++)
                    {
                        if (!AreElementsEquivalent(_appSettings.Elements[i], normalizedElements[i]))
                        {
                            changed = true;
                            break;
                        }
                    }
                }

                _elements = normalizedElements;
                _appSettings.Elements = [.. normalizedElements];
                _readOnlySnapshot = null;
            }

            return changed;
        }

        private static void EnsureFileSizeWithinLimit(string path, long maxBytes)
        {
            long length = new FileInfo(path).Length;
            if (length > maxBytes)
            {
                throw new InvalidDataException($"Settings file is too large: {length} bytes. Maximum allowed size is {maxBytes} bytes.");
            }
        }

        private static bool UsesPreviousDefaultShowHotkey(AppSettings settings)
        {
            bool usesWinZ = !settings.GlobalHotkeyCtrl
                && !settings.GlobalHotkeyAlt
                && !settings.GlobalHotkeyShift
                && settings.GlobalHotkeyWin
                && string.Equals(settings.GlobalHotkeyKey, "Z", StringComparison.OrdinalIgnoreCase);

            bool usesCtrlAltZ = settings.GlobalHotkeyCtrl
                && settings.GlobalHotkeyAlt
                && !settings.GlobalHotkeyShift
                && !settings.GlobalHotkeyWin
                && string.Equals(settings.GlobalHotkeyKey, "Z", StringComparison.OrdinalIgnoreCase);

            return usesWinZ || usesCtrlAltZ;
        }

        private static List<CustomElement> NormalizeElements(IEnumerable<CustomElement> source, string defaultContextId, out bool changed)
        {
            changed = false;
            var result = new List<CustomElement>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in source)
            {
                if (item == null)
                {
                    changed = true;
                    continue;
                }

                string id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString() : item.Id;
                if (!seen.Add(id))
                {
                    changed = true;
                    continue;
                }

                string contextId = string.IsNullOrWhiteSpace(item.ContextId) ? defaultContextId : item.ContextId;
                string actionType = ActionTargetHelper.NormalizePersistedActionType(item.ActionType, item.ActionValue);
                bool needsChange = !string.Equals(item.Id, id, StringComparison.Ordinal) ||
                                    !string.Equals(item.ContextId, contextId, StringComparison.Ordinal) ||
                                   !string.Equals(item.ActionType, actionType, StringComparison.Ordinal) ||
                                    item.RotationProfilePaths == null;

                if (needsChange)
                {
                    changed = true;
                }

                // Создаем копию объекта, не меняя входной
                var normalizedItem = new CustomElement
                {
                    Id = id,
                    Name = item.Name,
                    Icon = item.Icon,
                    IconFont = item.IconFont,
                    Color = item.Color,
                    ActionType = actionType,
                    ActionValue = item.ActionValue,
                    Browser = item.Browser,
                    ChromeProfile = item.ChromeProfile,
                    RotationProfilePaths = item.RotationProfilePaths ?? [],
                    IsAppMode = item.IsAppMode,
                    IsIncognito = item.IsIncognito,
                    UseRotation = item.UseRotation,
                    OpenFullscreen = item.OpenFullscreen,
                    IsTopmost = item.IsTopmost,
                    LastUsedProfile = item.LastUsedProfile,
                    Alt = item.Alt,
                    Ctrl = item.Ctrl,
                    Shift = item.Shift,
                    Win = item.Win,
                    Key = item.Key,
                    ImagePath = item.ImagePath,
                    ScriptArguments = item.ScriptArguments,
                    SkipScriptConfirmation = item.SkipScriptConfirmation,
                    HideScriptWindow = item.HideScriptWindow,
                    KeepScriptWindowOpen = item.KeepScriptWindowOpen,
                    RunAsAdmin = item.RunAsAdmin,
                    ContextId = contextId
                };

                result.Add(normalizedItem);
            }
            return result;
        }

        private static bool AreElementsEquivalent(CustomElement left, CustomElement right)
        {
            return left.Id == right.Id &&
                   left.Name == right.Name &&
                   left.Icon == right.Icon &&
                   left.IconFont == right.IconFont &&
                   left.Color == right.Color &&
                   left.ActionType == right.ActionType &&
                   left.ActionValue == right.ActionValue &&
                   left.Browser == right.Browser &&
                   left.ChromeProfile == right.ChromeProfile &&
                   (left.RotationProfilePaths ?? []).SequenceEqual(right.RotationProfilePaths ?? []) &&
                   left.IsAppMode == right.IsAppMode &&
                   left.IsIncognito == right.IsIncognito &&
                   left.UseRotation == right.UseRotation &&
                   left.OpenFullscreen == right.OpenFullscreen &&
                   left.IsTopmost == right.IsTopmost &&
                   left.LastUsedProfile == right.LastUsedProfile &&
                   left.Alt == right.Alt &&
                   left.Ctrl == right.Ctrl &&
                   left.Shift == right.Shift &&
                   left.Win == right.Win &&
                   left.Key == right.Key &&
                   left.ImagePath == right.ImagePath &&
                   left.ScriptArguments == right.ScriptArguments &&
                   left.SkipScriptConfirmation == right.SkipScriptConfirmation &&
                   left.HideScriptWindow == right.HideScriptWindow &&
                   left.KeepScriptWindowOpen == right.KeepScriptWindowOpen &&
                   left.RunAsAdmin == right.RunAsAdmin &&
                   left.ContextId == right.ContextId;
        }

        [SupportedOSPlatform("windows")]
        private static int FindMonitorIndex(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName))
            {
                return -1;
            }

            System.Windows.Forms.Screen[] screens = System.Windows.Forms.Screen.AllScreens;
            for (int index = 0; index < screens.Length; index++)
            {
                if (string.Equals(screens[index].DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            return -1;
        }

        [SupportedOSPlatform("windows")]
        private static string GetMonitorDeviceName(int monitorIndex)
        {
            System.Windows.Forms.Screen[] screens = System.Windows.Forms.Screen.AllScreens;
            return monitorIndex >= 0 && monitorIndex < screens.Length
                ? screens[monitorIndex].DeviceName
                : System.Windows.Forms.Screen.PrimaryScreen?.DeviceName ?? string.Empty;
        }

        public string GetPrimaryContextId()
        {
            lock (_stateLock)
            {
                return _appSettings.Contexts.FirstOrDefault()?.Id ?? ContextStateHelper.GetDefaultContextId(0);
            }
        }

        public string GetContextDisplayName(string contextId)
        {
            lock (_stateLock)
            {
                for (int i = 0; i < _appSettings.Contexts.Count; i++)
                {
                    PanelContext context = _appSettings.Contexts[i];
                    if (string.Equals(context.Id, contextId, StringComparison.Ordinal))
                    {
                        return ResolveContextDisplayName(context, i);
                    }
                }

                return contextId;
            }
        }

        public IReadOnlyList<PanelContext> GetContextsSnapshot()
        {
            lock (_stateLock)
            {
                return [.. GetEnabledContextsSnapshot()];
            }
        }

        public IReadOnlyList<PanelContext> GetAllContextsSnapshot()
        {
            lock (_stateLock)
            {
                return [.. _appSettings.Contexts.Select((context, index) => CloneContext(context, index))];
            }
        }

        public IReadOnlyList<PanelContext> GetEnabledContextsSnapshot()
        {
            lock (_stateLock)
            {
                return [.. _appSettings.Contexts
                    .Select((context, index) => new { context, index })
                    .Where(entry => entry.context.IsEnabled)
                    .Select(entry => CloneContext(entry.context, entry.index))];
            }
        }

        private static PanelContext CloneContext(PanelContext context, int index) => new()
        {
            Id = context.Id,
            Name = ResolveContextDisplayName(context, index),
            IsNameCustomized = context.IsNameCustomized,
            IconGlyph = context.IconGlyph,
            IsEnabled = context.IsEnabled,
            Color = context.Color
        };

        private static string ResolveContextDisplayName(PanelContext context, int index)
        {
            if (context.IsNameCustomized)
            {
                return context.Name;
            }

            return ContextStateHelper.GetDefaultContextName(index);
        }

        public async Task SaveElementAsync(CustomElement updated, string? removeId = null)
        {
            AppSettings snapshot;
            lock (_stateLock)
            {
                if (removeId != null && !string.Equals(removeId, updated.Id, StringComparison.Ordinal))
                {
                    _elements.RemoveAll(x => x.Id == removeId);
                }

                var existing = _elements.FirstOrDefault(x => x.Id == updated.Id);
                if (existing != null)
                {
                    _elements[_elements.IndexOf(existing)] = updated;
                }
                else
                {
                    _elements.Add(updated);
                }
                _appSettings.Elements = _elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            await SaveAsync();
        }

        public void ReorderElements(int oldIndex, int newIndex, string contextId)
        {
            lock (_stateLock)
            {
                var contextElements = _elements.Where(e => e.ContextId == contextId).ToList();
                if (oldIndex < 0 || oldIndex >= contextElements.Count || newIndex < 0 || newIndex >= contextElements.Count)
                    return;

                var item = contextElements[oldIndex];
                int realOldIndex = _elements.IndexOf(item);
                _elements.RemoveAt(realOldIndex);
                var targetItem = contextElements[newIndex];
                int realNewIndex = _elements.IndexOf(targetItem);
                if (oldIndex < newIndex) realNewIndex++;
                realNewIndex = Math.Clamp(realNewIndex, 0, _elements.Count);

                _elements.Insert(realNewIndex, item);
                _appSettings.Elements = _elements;
                _readOnlySnapshot = null;
            }
        }

        public async Task DeleteElementAsync(string id)
        {
            AppSettings snapshot;
            lock (_stateLock)
            {
                _elements.RemoveAll(x => x.Id == id);
                _appSettings.Elements = _elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            await SaveAsync();
        }

        internal int RemoveElementsForContexts(IReadOnlySet<string> contextIds)
        {
            ArgumentNullException.ThrowIfNull(contextIds);
            if (contextIds.Count == 0)
            {
                return 0;
            }

            int removed;
            AppSettings? snapshot = null;
            lock (_stateLock)
            {
                int before = _elements.Count;
                _elements.RemoveAll(element => contextIds.Contains(element.ContextId));
                removed = before - _elements.Count;
                _appSettings.Elements = _elements;
                if (removed > 0)
                {
                    snapshot = CloneAppSettings(_appSettings);
                    _readOnlySnapshot = snapshot;
                }
            }

            if (snapshot != null)
            {
                SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            }
            return removed;
        }

        internal async Task AddElementsAsync(IEnumerable<CustomElement> elements)
        {
            AppSettings snapshot;
            lock (_stateLock)
            {
                _elements.AddRange(elements);
                _appSettings.Elements = _elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            await SaveAsync();
        }

        public async Task InsertElementAfterAsync(string sourceId, CustomElement element)
        {
            AppSettings snapshot;
            lock (_stateLock)
            {
                int sourceIndex = _elements.FindIndex(x => string.Equals(x.Id, sourceId, StringComparison.Ordinal));
                if (sourceIndex >= 0) _elements.Insert(sourceIndex + 1, element);
                else _elements.Add(element);
                _appSettings.Elements = _elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            await SaveAsync();
        }

        public async Task UpdateElementAsync(string id, Action<CustomElement> update)
        {
            AppSettings snapshot;
            lock (_stateLock)
            {
                var element = _elements.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.Ordinal));
                if (element == null) return;
                update(element);
                _appSettings.Elements = _elements;
                snapshot = CloneAppSettings(_appSettings);
                _readOnlySnapshot = snapshot;
            }

            SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(snapshot));
            await SaveAsync();
        }

        public CustomElement CloneElement(CustomElement s) => new()
        {
            Id = s.Id,
            Name = s.Name,
            Icon = s.Icon,
            IconFont = s.IconFont,
            Color = s.Color,
            ImagePath = s.ImagePath,
            ActionType = s.ActionType,
            ActionValue = s.ActionValue,
            Browser = s.Browser,
            ChromeProfile = s.ChromeProfile,
            RotationProfilePaths = [.. (s.RotationProfilePaths ?? [])],
            IsAppMode = s.IsAppMode,
            IsIncognito = s.IsIncognito,
            UseRotation = s.UseRotation,
            OpenFullscreen = s.OpenFullscreen,
            IsTopmost = s.IsTopmost,
            LastUsedProfile = s.LastUsedProfile,
            Alt = s.Alt,
            Ctrl = s.Ctrl,
            Shift = s.Shift,
            Win = s.Win,
            Key = s.Key,
            ContextId = s.ContextId,
            ScriptArguments = s.ScriptArguments,
            SkipScriptConfirmation = s.SkipScriptConfirmation,
            HideScriptWindow = s.HideScriptWindow,
            KeepScriptWindowOpen = s.KeepScriptWindowOpen,
            RunAsAdmin = s.RunAsAdmin
        };

        public void SetUtilityVisibility(string utilityId, bool visible)
        {
            if (!UtilityButtonCatalog.TryGet(utilityId, out UtilityButtonDefinition? definition))
            {
                return;
            }

            UpdateSettings(settings => definition.SetVisible(settings, visible));
        }
    }
}
