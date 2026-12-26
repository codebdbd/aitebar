using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

    [Fact]
    public async Task GenerateTextProcessingStreamingAsync_PrefersCertifiedAcrossConnections_AndFallsBackToManualOnly()
    {
        var credentials = new StubCredentialStore();
        credentials.Write("AiteBar/AI/c1", "k1");
        credentials.Write("AiteBar/AI/c2", "k2");

        var usedModels = new List<string>();
        var handler = new StubAiHttpHandler(request =>
        {
            string url = request.RequestUri!.AbsoluteUri;
            if (request.Method == HttpMethod.Get && url.Contains("groq.com", StringComparison.OrdinalIgnoreCase))
            {
                return JsonOk("{\"data\":[{\"id\":\"new-general-chat-model\",\"name\":\"New Chat\"}]}");
            }
            if (request.Method == HttpMethod.Get && url.Contains("cerebras.ai", StringComparison.OrdinalIgnoreCase))
            {
                return JsonOk("{\"data\":[{\"id\":\"llama-3.3-70b\",\"name\":\"Llama 3.3 70B\"}]}");
            }

            string body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            usedModels.Add(body);
            return SseOk("исправлено");
        });

        var settingsService = new AppSettingsService();
        settingsService.Settings = new AppSettings
        {
            Ai = new AiSettings
            {
                ProviderOrder = ["groq", "cerebras"],
                Connections =
                [
                    new AiConnectionSettings { Id = "c1", ProviderId = "groq", DisplayName = "Groq", CredentialTarget = "AiteBar/AI/c1", IsEnabled = true },
                    new AiConnectionSettings { Id = "c2", ProviderId = "cerebras", DisplayName = "Cerebras", CredentialTarget = "AiteBar/AI/c2", IsEnabled = true }
                ]
            }
        };
        var gateway = new AiGateway(settingsService, new AiProviderClient(new HttpClient(handler), credentials), TimeProvider.System);
        var chatRequest = new AiChatRequest
        {
            Messages = [new AiChatMessage("user", "привет")],
            RequireFreeModel = true,
            RequireWritingModel = true
        };

        AiGatewayStream certifiedStream = await gateway.GenerateTextProcessingStreamingAsync(chatRequest);
        Assert.Equal("llama-3.3-70b", certifiedStream.ModelId);
        await DrainAsync(certifiedStream.Chunks);

        // Disable certified connection so only ManualOnly remains.
        settingsService.UpdateSettings(s => s.Ai.Connections[1].IsEnabled = false);
        AiGatewayStream fallbackStream = await gateway.GenerateTextProcessingStreamingAsync(chatRequest);
        Assert.Equal("new-general-chat-model", fallbackStream.ModelId);
        await DrainAsync(fallbackStream.Chunks);
    }

    [Fact]
    public async Task Gateway_EditingConnectionConfig_InvalidatesCachedModelsAndAuthFailures()
    {
        var credentials = new StubCredentialStore();
        credentials.Write("AiteBar/AI/old", "bad-key");
        credentials.Write("AiteBar/AI/new", "good-key");

        var handler = new StubAiHttpHandler(request =>
        {
            string? token = request.Headers.Authorization?.Parameter;
            if (token == "bad-key")
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }
            string modelId = request.RequestUri!.AbsoluteUri.Contains("127.0.0.1", StringComparison.Ordinal)
                ? "updated-custom-model"
                : "initial-custom-model";
            if (request.Method == HttpMethod.Get)
            {
                return JsonOk($"{{\"data\":[{{\"id\":\"{modelId}\",\"name\":\"{modelId}\"}}]}}");
            }
            return SseOk("ok");
        });

        var settingsService = new AppSettingsService();
        settingsService.Settings = new AppSettings
        {
            Ai = new AiSettings
            {
                Connections =
                [
                    new AiConnectionSettings
                    {
                        Id = "c1",
                        ProviderId = "custom",
                        DisplayName = "My Custom",
                        CredentialTarget = "AiteBar/AI/old",
                        CustomBaseUrl = "https://localhost:8443/v1",
                        IsEnabled = true
                    }
                ]
            }
        };
        var gateway = new AiGateway(settingsService, new AiProviderClient(new HttpClient(handler), credentials), TimeProvider.System);
        var request = new AiChatRequest { Messages = [new AiChatMessage("user", "hi")], RequireFreeModel = true };

        await Assert.ThrowsAsync<NoAvailableConnectionException>(() => gateway.GenerateTextProcessingStreamingAsync(request));

        // Editing CredentialTarget and CustomBaseUrl on the same connection id must invalidate cached error & models.
        settingsService.UpdateSettings(s =>
        {
            s.Ai.Connections[0].CredentialTarget = "AiteBar/AI/new";
            s.Ai.Connections[0].CustomBaseUrl = "http://127.0.0.1:11434/v1";
        });

        AiGatewayStream stream = await gateway.GenerateTextProcessingStreamingAsync(request);
        Assert.Equal("updated-custom-model", stream.ModelId);
        await DrainAsync(stream.Chunks);
    }

    [Fact]
    public void BuildConnectionsFingerprint_IgnoresNonAiSettingsAndDetectsConnectionChanges()
    {
        var first = new AiSettings
        {
            FreeTierOnly = true,
            ProviderOrder = ["cerebras", "groq"],
            Connections =
            [
                new AiConnectionSettings
                {
                    Id = "c1",
                    ProviderId = "custom",
                    DisplayName = "Local",
                    CredentialTarget = "AiteBar/AI/c1",
                    CustomBaseUrl = "http://127.0.0.1:11434/v1",
                    IsEnabled = true
                }
            ]
        };
        var same = new AiSettings
        {
            FreeTierOnly = true,
            ProviderOrder = ["cerebras", "groq"],
            Connections =
            [
                new AiConnectionSettings
                {
                    Id = "c1",
                    ProviderId = "custom",
                    DisplayName = "Local",
                    CredentialTarget = "AiteBar/AI/c1",
                    CustomBaseUrl = "http://127.0.0.1:11434/v1",
                    IsEnabled = true
                }
            ]
        };
        var toggled = new AiSettings
        {
            FreeTierOnly = true,
            ProviderOrder = ["cerebras", "groq"],
            Connections =
            [
                new AiConnectionSettings
                {
                    Id = "c1",
                    ProviderId = "custom",
                    DisplayName = "Local",
                    CredentialTarget = "AiteBar/AI/c1",
                    CustomBaseUrl = "http://127.0.0.1:11434/v1",
                    IsEnabled = false
                }
            ]
        };

        Assert.Equal(
            AiModelSelectionHelper.BuildConnectionsFingerprint(first),
            AiModelSelectionHelper.BuildConnectionsFingerprint(same));
        Assert.NotEqual(
            AiModelSelectionHelper.BuildConnectionsFingerprint(first),
            AiModelSelectionHelper.BuildConnectionsFingerprint(toggled));
    }

    private static HttpResponseMessage JsonOk(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage SseOk(string text) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($"data: {{\"choices\":[{{\"delta\":{{\"content\":\"{text}\"}}}}]}}\n\ndata: [DONE]\n\n", Encoding.UTF8, "text/event-stream")
    };

    private static async Task DrainAsync(IAsyncEnumerable<string> chunks)
    {
        await foreach (string _ in chunks) { }
    }

    private sealed class StubCredentialStore : IAiCredentialStore
    {
        private readonly Dictionary<string, string> _secrets = new(StringComparer.Ordinal);
        public void Write(string target, string secret) => _secrets[target] = secret;
        public string? Read(string target) => _secrets.GetValueOrDefault(target);
        public bool Delete(string target) => _secrets.Remove(target);
    }

    private sealed class StubAiHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
