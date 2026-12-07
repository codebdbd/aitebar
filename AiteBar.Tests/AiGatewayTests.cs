using System;
using System.Collections.Generic;
using AiteBar;
using Xunit;

namespace AiteBar.Tests;

public sealed class AiGatewayTests
{
    [Fact]
    public void BuildCandidates_RespectsProviderOrderAndFiltersDisabledOrUnknown()
    {
        string firstProvider = AiProviderCatalog.DefaultProviderOrder[0];
        string secondProvider = AiProviderCatalog.DefaultProviderOrder[1];

        var gateway = new AiGateway(new AppSettingsService());
        var settings = new AiSettings
        {
            ProviderOrder = [secondProvider, firstProvider],
            Connections =
            [
                new AiConnectionSettings { Id = "c1", ProviderId = firstProvider, DisplayName = "First", IsEnabled = true },
                new AiConnectionSettings { Id = "c2", ProviderId = secondProvider, DisplayName = "Second", IsEnabled = true },
                new AiConnectionSettings { Id = "c3", ProviderId = firstProvider, DisplayName = "Disabled", IsEnabled = false },
                new AiConnectionSettings { Id = "c4", ProviderId = "unknown-provider", DisplayName = "Unknown", IsEnabled = true }
            ]
        };

        IReadOnlyList<AiConnectionSettings> candidates = gateway.BuildCandidates(settings, new AiChatRequest());

        Assert.Equal(["c2", "c1"], new[] { candidates[0].Id, candidates[1].Id });
    }

    [Fact]
    public void BuildCandidates_PreferredConnectionId_ReturnsOnlyMatchingEnabledConnection()
    {
        string provider = AiProviderCatalog.DefaultProviderOrder[0];
        var gateway = new AiGateway(new AppSettingsService());
        var settings = new AiSettings
        {
            Connections =
            [
                new AiConnectionSettings { Id = "c1", ProviderId = provider, DisplayName = "One", IsEnabled = true },
                new AiConnectionSettings { Id = "c2", ProviderId = provider, DisplayName = "Two", IsEnabled = true }
            ]
        };

        IReadOnlyList<AiConnectionSettings> candidates = gateway.BuildCandidates(
            settings,
            new AiChatRequest { PreferredConnectionId = "c2" });

        Assert.Single(candidates);
        Assert.Equal("c2", candidates[0].Id);
    }

    [Fact]
    public void SelectModel_FiltersDeprecatedInsufficientContextAndPaidWhenFreeOnly()
    {
        string provider = AiProviderCatalog.DefaultProviderOrder[0];
        var settings = new AiSettings { FreeTierOnly = true };
        var connection = new AiConnectionSettings { Id = "c1", ProviderId = provider };
        var models = new List<AiModelDescriptor>
        {
            new(provider, "deprecated", "Deprecated", AiCapabilities.Text, 32000, AiCostStatus.VerifiedFree, IsDeprecated: true),
            new(provider, "small-ctx", "Small", AiCapabilities.Text, 2048, AiCostStatus.VerifiedFree),
            new(provider, "paid", "Paid", AiCapabilities.Text, 32000, AiCostStatus.Paid),
            new(provider, "free-ok", "Free OK", AiCapabilities.Text, 16000, AiCostStatus.VerifiedFree)
        };

        AiModelDescriptor? selected = AiGateway.SelectModel(
            settings,
            connection,
            models,
            new AiChatRequest { RequiredContextTokens = 8000 });

        Assert.NotNull(selected);
        Assert.Equal("free-ok", selected.ModelId);
    }

    [Fact]
    public void SelectModel_RequireExactModel_ReturnsNullWhenMissing()
    {
        string provider = AiProviderCatalog.DefaultProviderOrder[0];
        var settings = new AiSettings();
        var connection = new AiConnectionSettings { Id = "c1", ProviderId = provider, PreferredModelId = "fallback-model" };
        var models = new List<AiModelDescriptor>
        {
            new(provider, "fallback-model", "Fallback", AiCapabilities.Text, 16000, AiCostStatus.VerifiedFree)
        };

        AiModelDescriptor? selected = AiGateway.SelectModel(
            settings,
            connection,
            models,
            new AiChatRequest { RequireExactModel = true, PreferredModelId = "missing-model" });

        Assert.Null(selected);
    }

    [Fact]
    public void SettingsChanged_ProvidesIsolatedSnapshot()
    {
        var service = new AppSettingsService();
        SettingsChangedEventArgs? captured = null;
        service.SettingsChanged += (_, e) => captured = e as SettingsChangedEventArgs;

        service.UpdateSettings(s => s.GlobalHotkeyKey = "F8");
        service.UpdateSettings(s => s.GlobalHotkeyKey = "F9");

        Assert.NotNull(captured);
        Assert.Equal("F9", captured.SettingsSnapshot.GlobalHotkeyKey);

        // Mutating the captured snapshot must not affect service state.
        captured.SettingsSnapshot.GlobalHotkeyKey = "F10";
        Assert.Equal("F9", service.Settings.GlobalHotkeyKey);
    }
}
