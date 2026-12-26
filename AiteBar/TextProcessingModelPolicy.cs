namespace AiteBar;

public enum TextProcessingModelTier
{
    Unsupported = 0,
    ManualOnly = 1,
    CertifiedAutomatic = 2
}

internal static class TextProcessingModelPolicy
{
    private static readonly string[] UnsupportedModelMarkers =
    [
        "allam",
        "jais",
        "arabic",
        "lyria",
        "orpheus",
        "whisper",
        "text-to-speech",
        "speech-to-text",
        "tts",
        "embed",
        "ocr",
        "leanstral"
    ];

    private static readonly IReadOnlyDictionary<string, string[]> CertifiedModelMarkers =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["cerebras"] =
            [
                "llama-3.3-70b",
                "llama-3.1-70b",
                "llama-4-maverick",
                "qwen3-32b",
                "qwen-3-32b",
                "gpt-oss-120b",
                "qwen-3-235b",
                "llama3.1-8b",
                "llama-3.1-8b"
            ],
            ["groq"] =
            [
                "llama-3.3-70b",
                "llama-3.1-70b",
                "llama-4-maverick",
                "qwen3-32b",
                "qwen-3-32b",
                "gpt-oss-120b",
                "llama-4-scout",
                "kimi-k2",
                "gpt-oss-20b",
                "llama-3.1-8b"
            ],
            ["mistral"] =
            [
                "mistral-large",
                "mistral-medium",
                "mistral-small",
                "open-mistral-nemo",
                "magistral",
                "ministral"
            ],
            ["codestral"] =
            [
                "codestral-latest",
                "codestral"
            ],
            ["gemini"] =
            [
                "gemini-2.5-flash",
                "gemini-2.5-pro",
                "gemini-2.0-flash",
                "gemini-3",
                "gemma-3"
            ],
            ["nvidia"] =
            [
                "llama-3.3-70b",
                "llama-3.1-70b",
                "nemotron",
                "qwen"
            ],
            ["openrouter"] =
            [
                "llama-3.3-70b",
                "deepseek",
                "qwen",
                "gemini",
                "mistral",
                "gpt-oss",
                "gemma",
                "nemotron",
                "glm",
                "llama-3"
            ],
            ["sambanova"] =
            [
                "llama-3.3-70b",
                "llama-3.1-70b",
                "llama-4-maverick",
                "qwen"
            ],
            ["huggingface"] =
            [
                "llama-3.3-70b",
                "qwen",
                "mistral"
            ],
            ["scaleway"] =
            [
                "llama-3.3-70b",
                "qwen",
                "mistral"
            ],
            ["ovhcloud"] =
            [
                "llama-3.3-70b",
                "qwen",
                "mistral"
            ],
            ["novita"] =
            [
                "llama-3.3-70b",
                "deepseek",
                "qwen"
            ],
            ["siliconflow"] =
            [
                "qwen",
                "deepseek",
                "glm"
            ],
            ["ollama_cloud"] =
            [
                "gpt-oss",
                "deepseek",
                "qwen",
                "gemma",
                "llama",
                "mistral",
                "kimi",
                "glm"
            ]
        };

    internal static int GetCertifiedModelRank(AiModelDescriptor model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (CertifiedModelMarkers.TryGetValue(model.ProviderId, out string[]? markers))
        {
            for (int i = 0; i < markers.Length; i++)
            {
                if (model.ModelId.Contains(markers[i], StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }
        return int.MaxValue;
    }

    internal static TextProcessingModelTier Classify(AiModelDescriptor model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!TextProcessingService.IsSuitableForWritingModel(model))
        {
            return TextProcessingModelTier.Unsupported;
        }

        string identity = $"{model.ModelId} {model.DisplayName}";
        if (UnsupportedModelMarkers.Any(marker =>
                identity.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return TextProcessingModelTier.Unsupported;
        }

        if (string.Equals(model.ProviderId, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return TextProcessingModelTier.CertifiedAutomatic;
        }

        if (CertifiedModelMarkers.TryGetValue(model.ProviderId, out string[]? markers) &&
            markers.Any(marker => model.ModelId.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return TextProcessingModelTier.CertifiedAutomatic;
        }

        return TextProcessingModelTier.ManualOnly;
    }
}
