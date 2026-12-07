using System;
using System.Collections.Generic;
using AiteBar;
using Xunit;

namespace AiteBar.Tests;

public sealed class GlobalHotkeyCoordinatorTests
{
    private sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
    {
        public List<(IntPtr Hwnd, int Id, uint Modifiers, uint VirtualKey)> Registered { get; } = [];
        public List<(IntPtr Hwnd, int Id)> Unregistered { get; } = [];
        public Func<int, bool> ShouldSucceed { get; init; } = _ => true;

        public bool RegisterHotkey(IntPtr hwnd, int id, uint modifiers, uint virtualKey)
        {
            Registered.Add((hwnd, id, modifiers, virtualKey));
            return ShouldSucceed(id);
        }

        public void UnregisterHotkey(IntPtr hwnd, int id) => Unregistered.Add((hwnd, id));
    }

    [Fact]
    public void RegisterAll_SkipsRegistrationWhenSuppressedInFullscreen()
    {
        var registrar = new FakeHotkeyRegistrar();
        var coordinator = new GlobalHotkeyCoordinator(new HotkeyService(registrar));
        var settings = new AppSettings { SuppressHotkeysInFullscreen = true };

        IReadOnlyList<string> failed = coordinator.RegisterAll(
            new IntPtr(123),
            settings,
            isFullscreenForeground: true,
            key => key);

        Assert.Empty(failed);
        Assert.Empty(registrar.Registered);
    }

    [Fact]
    public void RegisterAll_ReturnsFailedDisplayNamesWhenRegistrarFails()
    {
        var registrar = new FakeHotkeyRegistrar
        {
            ShouldSucceed = id => id != HotkeyService.NextContextId
        };
        var coordinator = new GlobalHotkeyCoordinator(new HotkeyService(registrar));
        var settings = new AppSettings
        {
            SuppressHotkeysInFullscreen = false,
            NextContextHotkey = new HotkeyBinding { Alt = true, Key = "D4" }
        };

        IReadOnlyList<string> failed = coordinator.RegisterAll(
            new IntPtr(123),
            settings,
            isFullscreenForeground: false,
            key => key);

        Assert.NotEmpty(registrar.Registered);
        Assert.Contains(failed, name => name.StartsWith("AppSettingsWindow_NextPanel", StringComparison.Ordinal));
    }

    [Fact]
    public void TryResolveInvocation_BlocksMostCommandsWhenOwnedWindowVisible_AllowsQuickNoteAndTimer()
    {
        var coordinator = new GlobalHotkeyCoordinator(new HotkeyService(new FakeHotkeyRegistrar()));
        var settings = new AppSettings { SuppressHotkeysInFullscreen = false };

        bool blockedAddButton = coordinator.TryResolveInvocation(
            HotkeyService.AddButtonId,
            settings,
            isFullscreenForeground: false,
            hasVisibleOwnedWindow: true,
            out _);

        bool allowedQuickNote = coordinator.TryResolveInvocation(
            HotkeyService.QuickNoteId,
            settings,
            isFullscreenForeground: false,
            hasVisibleOwnedWindow: true,
            out HotkeyCommand quickNoteCommand);

        bool allowedTimer = coordinator.TryResolveInvocation(
            HotkeyService.TimerStopwatchId,
            settings,
            isFullscreenForeground: false,
            hasVisibleOwnedWindow: true,
            out HotkeyCommand timerCommand);

        Assert.False(blockedAddButton);
        Assert.True(allowedQuickNote);
        Assert.Equal(HotkeyCommand.QuickNote, quickNoteCommand);
        Assert.True(allowedTimer);
        Assert.Equal(HotkeyCommand.TimerStopwatch, timerCommand);
    }

    [Fact]
    public void TryResolveInvocation_BlocksAllCommandsWhenSuppressedInFullscreen()
    {
        var coordinator = new GlobalHotkeyCoordinator(new HotkeyService(new FakeHotkeyRegistrar()));
        var settings = new AppSettings { SuppressHotkeysInFullscreen = true };

        bool resolved = coordinator.TryResolveInvocation(
            HotkeyService.QuickNoteId,
            settings,
            isFullscreenForeground: true,
            hasVisibleOwnedWindow: false,
            out _);

        Assert.False(resolved);
    }
}
