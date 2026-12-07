using System;
using System.Collections.Generic;
using System.Runtime.Versioning;

namespace AiteBar;

internal sealed class GlobalHotkeyCoordinator
{
    private static readonly HashSet<HotkeyCommand> AllowedHotkeysWithOwnedWindows =
    [
        HotkeyCommand.QuickNote,
        HotkeyCommand.TimerStopwatch
    ];

    private readonly HotkeyService _hotkeyService;

    [SupportedOSPlatform("windows6.1")]
    public GlobalHotkeyCoordinator()
        : this(new HotkeyService())
    {
    }

    internal GlobalHotkeyCoordinator(HotkeyService hotkeyService)
    {
        _hotkeyService = hotkeyService ?? throw new ArgumentNullException(nameof(hotkeyService));
    }

    public IReadOnlyList<string> RegisterAll(
        IntPtr hwnd,
        AppSettings settings,
        bool isFullscreenForeground,
        Func<string, string> getDisplayName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(getDisplayName);

        if (settings.SuppressHotkeysInFullscreen && isFullscreenForeground)
        {
            return Array.Empty<string>();
        }

        IReadOnlyList<HotkeyDefinition> definitions = _hotkeyService.CreateDefinitions(settings, getDisplayName);
        IReadOnlyList<HotkeyRegistrationResult> results = _hotkeyService.RegisterAll(hwnd, definitions);
        return _hotkeyService.GetFailedDisplayNames(results);
    }

    public void UnregisterAll(IntPtr hwnd) => _hotkeyService.UnregisterAll(hwnd);

    public bool TryResolveInvocation(
        int hotkeyId,
        AppSettings settings,
        bool isFullscreenForeground,
        bool hasVisibleOwnedWindow,
        out HotkeyCommand command)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.SuppressHotkeysInFullscreen && isFullscreenForeground)
        {
            command = default;
            return false;
        }

        if (!_hotkeyService.TryGetCommand(hotkeyId, out command))
        {
            return false;
        }

        if (hasVisibleOwnedWindow && !AllowedHotkeysWithOwnedWindows.Contains(command))
        {
            command = default;
            return false;
        }

        return true;
    }
}
