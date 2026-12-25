using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sugarista.Application.AiAgent;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Infrastructure.AiAgent;

/// <summary>
/// Unified LLM client supporting BOTH native Google Gemini function-calling
/// and OpenAI-Compatible chat/tool-calling APIs (OpenRouter, Groq, AvalAI,
/// Liara AI, GapGPT, local Ollama), routed through <see cref="AiAgentHttpClientFactory"/>
/// so momentary HTTP/SOCKS5 proxies apply exclusively to AI requests.
/// </summary>
public sealed class AiAgentLlmClient : IAiAgentLlmClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly AiAgentHttpClientFactory _httpClientFactory;
    private readonly IAiAgentPolicyEvaluator _policyEvaluator;
    private readonly ILogger<AiAgentLlmClient> _logger;

    public AiAgentLlmClient(
        AiAgentHttpClientFactory httpClientFactory,
        IAiAgentPolicyEvaluator policyEvaluator,
        ILogger<AiAgentLlmClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _policyEvaluator = policyEvaluator;
        _logger = logger;
    }

    public async Task<AiLlmCompletionResult> CompleteAsync(
        AiAgentRuntimeSettings settings,
        string systemPrompt,
        IReadOnlyList<AiLlmTurnMessage> messages,
        IReadOnlyList<AiLlmToolSchema> tools,
        CancellationToken cancellationToken = default)
    {
        var provider = AiAgentProviders.Normalize(settings.Provider);
        var effectiveBaseUrl = _policyEvaluator.ResolveEffectiveBaseUrl(settings);
        var endpointHost = Uri.TryCreate(effectiveBaseUrl, UriKind.Absolute, out var baseUri)
            ? baseUri.Host
            : effectiveBaseUrl;

        var isLocalOllama = IsLocalEndpoint(effectiveBaseUrl);
        if (string.IsNullOrWhiteSpace(settings.ApiKey) && !isLocalOllama)
        {
            throw new DomainException(
                "کلید API هوش مصنوعی هنوز تنظیم نشده است. در تب «تنظیمات اتصال و پراکسی» کلید API را وارد و ذخیره کنید.");
        }

        var (client, proxyUsed) = _httpClientFactory.CreateClient(settings);
        using (client)
        {
            return provider == AiAgentProviders.OpenAiCompatible
                ? await CallOpenAiCompatibleAsync(client, settings, effectiveBaseUrl, endpointHost, proxyUsed, systemPrompt, messages, tools, cancellationToken)
                : await CallGeminiAsync(client, settings, effectiveBaseUrl, endpointHost, proxyUsed, systemPrompt, messages, tools, cancellationToken);
        }
    }

    public async Task<AiAgentConnectionTestResultDto> TestConnectionAsync(
        AiAgentRuntimeSettings settings,
        CancellationToken cancellationToken = default)
    {
        var provider = AiAgentProviders.Normalize(settings.Provider);
        var effectiveBaseUrl = _policyEvaluator.ResolveEffectiveBaseUrl(settings);
        var endpointHost = Uri.TryCreate(effectiveBaseUrl, UriKind.Absolute, out var baseUri)
            ? baseUri.Host
            : effectiveBaseUrl;
        var proxyUsed = settings.ProxyEnabled && !string.IsNullOrWhiteSpace(settings.ProxyUrl);

        var sw = Stopwatch.StartNew();
        try
        {
            var result = await CompleteAsync(
                settings,
                systemPrompt: "You are a connectivity test. Reply briefly with OK.",
                messages: [new AiLlmTurnMessage("user", "ping")],
                tools: Array.Empty<AiLlmToolSchema>(),
                cancellationToken: cancellationToken);
            sw.Stop();

            var ok = !string.IsNullOrWhiteSpace(result.AssistantText);
            var routeText = result.ProxyUsed ? "از طریق پراکسی لحظه‌ای" : "به‌صورت مستقیم / BaseUrl";
            return new AiAgentConnectionTestResultDto(
                Success: ok,
                Message: ok
                    ? $"اتصال موفق ({routeText}) — مدل {settings.Model} در {sw.ElapsedMilliseconds} میلی‌ثانیه پاسخ داد."
                    : "پاسخ خالی از مدل دریافت شد.",
                Provider: provider,
                Model: settings.Model,
                EndpointHost: result.EndpointHost,
                ProxyUsed: result.ProxyUsed,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (DomainException ex)
        {
            sw.Stop();
            return new AiAgentConnectionTestResultDto(
                Success: false,
                Message: ex.Message,
                Provider: provider,
                Model: settings.Model,
                EndpointHost: endpointHost,
                ProxyUsed: proxyUsed,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    private async Task<AiLlmCompletionResult> CallGeminiAsync(
        HttpClient client,
        AiAgentRuntimeSettings settings,
        string baseUrl,
        string endpointHost,
        bool proxyUsed,
        string systemPrompt,
        IReadOnlyList<AiLlmTurnMessage> messages,
        IReadOnlyList<AiLlmToolSchema> tools,
        CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(settings.Model)
            ? AiAgentProviders.DefaultGeminiModel
            : settings.Model.Trim();

        var normalizedBase = baseUrl.TrimEnd('/');
        var url = normalizedBase.Contains("/v1beta", StringComparison.OrdinalIgnoreCase)
            ? $"{normalizedBase}/models/{Uri.EscapeDataString(model)}:generateContent"
            : $"{normalizedBase}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";

        var contents = BuildGeminiContents(messages);

        var body = new Dictionary<string, object>
        {
            ["system_instruction"] = new
            {
                parts = new[] { new { text = systemPrompt } },
            },
            ["contents"] = contents,
            ["generationConfig"] = new
            {
                temperature = 0.2,
            },
        };

        if (tools.Count > 0)
        {
            body["tools"] = new[]
            {
                new
                {
                    functionDeclarations = tools.Select(t => new
                    {
                        name = t.Name,
                        description = t.Description,
                        parameters = t.ParametersSchema,
                    }).ToArray(),
                },
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Add("x-goog-api-key", settings.ApiKey.Trim());
        }

        var responseBody = await SendWithFriendlyErrorsAsync(client, request, "Gemini", proxyUsed, cancellationToken);

        using var doc = JsonDocument.Parse(responseBody);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
        {
            throw new DomainException("مدل Gemini پاسخی تولید نکرد (احتمالاً به‌دلیل فیلتر محتوا یا خطای موقت).");
        }

        var textParts = new List<string>();
        var toolCalls = new List<AiLlmToolCall>();

        if (candidates[0].TryGetProperty("content", out var contentEl)
            && contentEl.TryGetProperty("parts", out var partsEl))
        {
            var callIndex = 0;
            foreach (var part in partsEl.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var textEl))
                {
                    var textVal = textEl.GetString();
                    if (!string.IsNullOrWhiteSpace(textVal))
                    {
                        textParts.Add(textVal);
                    }
                }

                if (part.TryGetProperty("functionCall", out var fnEl))
                {
                    var name = fnEl.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                    var argsJson = fnEl.TryGetProperty("args", out var argsEl) ? argsEl.GetRawText() : "{}";
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        toolCalls.Add(new AiLlmToolCall($"gemini_call_{++callIndex}", name, argsJson));
                    }
                }
            }
        }

        return new AiLlmCompletionResult(
            AssistantText: textParts.Count > 0 ? string.Join("\n", textParts).Trim() : null,
            ToolCalls: toolCalls,
            ProxyUsed: proxyUsed,
            EndpointHost: endpointHost);
    }

    private async Task<AiLlmCompletionResult> CallOpenAiCompatibleAsync(
        HttpClient client,
        AiAgentRuntimeSettings settings,
        string baseUrl,
        string endpointHost,
        bool proxyUsed,
        string systemPrompt,
        IReadOnlyList<AiLlmTurnMessage> messages,
        IReadOnlyList<AiLlmToolSchema> tools,
        CancellationToken cancellationToken)
    {
        var model = string.IsNullOrWhiteSpace(settings.Model)
            ? AiAgentProviders.DefaultOpenAiModel
            : settings.Model.Trim();

        var normalizedBase = baseUrl.TrimEnd('/');
        var url = normalizedBase.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? normalizedBase
            : $"{normalizedBase}/chat/completions";

        var openAiMessages = new List<object>
        {
            new { role = "system", content = systemPrompt },
        };

        foreach (var msg in messages)
        {
            if (msg.Role == "user")
            {
                openAiMessages.Add(new { role = "user", content = msg.Text ?? string.Empty });
            }
            else if (msg.Role == "assistant")
            {
                if (msg.ToolCalls is { Count: > 0 })
                {
                    openAiMessages.Add(new
                    {
                        role = "assistant",
                        content = msg.Text,
                        tool_calls = msg.ToolCalls.Select(tc => new
                        {
                            id = tc.CallId,
                            type = "function",
                            function = new
                            {
                                name = tc.Name,
                                arguments = tc.ArgumentsJson,
                            },
                        }).ToArray(),
                    });
                }
                else
                {
                    openAiMessages.Add(new { role = "assistant", content = msg.Text ?? string.Empty });
                }
            }
            else if (msg.Role == "tool")
            {
                openAiMessages.Add(new
                {
                    role = "tool",
                    tool_call_id = msg.ToolCallId ?? "call_1",
                    name = msg.ToolName ?? "tool",
                    content = msg.Text ?? "{}",
                });
            }
        }

        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = openAiMessages,
            ["temperature"] = 0.2,
        };

        if (tools.Count > 0)
        {
            body["tools"] = tools.Select(t => new
            {
                type = "function",
                function = new
                {
                    name = t.Name,
                    description = t.Description,
                    parameters = t.ParametersSchema,
                },
            }).ToArray();
            body["tool_choice"] = "auto";
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
        }

        var responseBody = await SendWithFriendlyErrorsAsync(client, request, "سرویس هوش مصنوعی", proxyUsed, cancellationToken);

        using var doc = JsonDocument.Parse(responseBody);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
        {
            throw new DomainException("پاسخ معتبری از سرویس هوش مصنوعی دریافت نشد.");
        }

        var messageEl = choices[0].GetProperty("message");
        var assistantText = messageEl.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String
            ? contentEl.GetString()?.Trim()
            : null;

        var toolCalls = new List<AiLlmToolCall>();
        if (messageEl.TryGetProperty("tool_calls", out var callsEl) && callsEl.ValueKind == JsonValueKind.Array)
        {
            var idx = 0;
            foreach (var call in callsEl.EnumerateArray())
            {
                var id = call.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? $"call_{++idx}" : $"call_{++idx}";
                if (call.TryGetProperty("function", out var fnEl))
                {
                    var name = fnEl.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                    var argsJson = fnEl.TryGetProperty("arguments", out var argsEl)
                        ? (argsEl.ValueKind == JsonValueKind.String ? argsEl.GetString() ?? "{}" : argsEl.GetRawText())
                        : "{}";
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        toolCalls.Add(new AiLlmToolCall(id, name, argsJson));
                    }
                }
            }
        }

        return new AiLlmCompletionResult(
            AssistantText: string.IsNullOrWhiteSpace(assistantText) ? null : assistantText,
            ToolCalls: toolCalls,
            ProxyUsed: proxyUsed,
            EndpointHost: endpointHost);
    }

    private static List<object> BuildGeminiContents(IReadOnlyList<AiLlmTurnMessage> messages)
    {
        var contents = new List<object>();
        var pendingToolParts = new List<object>();

        void FlushToolParts()
        {
            if (pendingToolParts.Count == 0)
            {
                return;
            }

            contents.Add(new
            {
                role = "user",
                parts = pendingToolParts.ToArray(),
            });
            pendingToolParts.Clear();
        }

        foreach (var msg in messages)
        {
            if (msg.Role == "tool")
            {
                object responsePayload;
                try
                {
                    using var parsed = JsonDocument.Parse(msg.Text ?? "{}");
                    responsePayload = parsed.RootElement.ValueKind == JsonValueKind.Object
                        ? parsed.RootElement.Clone()
                        : new { result = parsed.RootElement.Clone() };
                }
                catch
                {
                    responsePayload = new { result = msg.Text ?? string.Empty };
                }

                pendingToolParts.Add(new
                {
                    functionResponse = new
                    {
                        name = msg.ToolName ?? "tool",
                        response = responsePayload,
                    },
                });
                continue;
            }

            FlushToolParts();

            if (msg.Role == "user")
            {
                contents.Add(new
                {
                    role = "user",
                    parts = new[] { new { text = msg.Text ?? string.Empty } },
                });
            }
            else if (msg.Role == "assistant")
            {
                var parts = new List<object>();
                if (!string.IsNullOrWhiteSpace(msg.Text))
                {
                    parts.Add(new { text = msg.Text });
                }

                if (msg.ToolCalls is { Count: > 0 })
                {
                    foreach (var tc in msg.ToolCalls)
                    {
                        JsonElement argsEl;
                        try
                        {
                            using var parsed = JsonDocument.Parse(string.IsNullOrWhiteSpace(tc.ArgumentsJson) ? "{}" : tc.ArgumentsJson);
                            argsEl = parsed.RootElement.Clone();
                        }
                        catch
                        {
                            using var fallback = JsonDocument.Parse("{}");
                            argsEl = fallback.RootElement.Clone();
                        }

                        parts.Add(new
                        {
                            functionCall = new
                            {
                                name = tc.Name,
                                args = argsEl,
                            },
                        });
                    }
                }

                if (parts.Count > 0)
                {
                    contents.Add(new
                    {
                        role = "model",
                        parts = parts.ToArray(),
                    });
                }
            }
        }

        FlushToolParts();
        return contents;
    }

    private async Task<string> SendWithFriendlyErrorsAsync(
        HttpClient client,
        HttpRequestMessage request,
        string providerLabel,
        bool proxyUsed,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var hint = proxyUsed
                ? "پراکسی لحظه‌ای پاسخ نداد یا زمان اتصال تمام شد. مطمئن شوید کلاینت پراکسی (مثل Hysteria2/sing-box) روی پورت واردشده روشن است."
                : $"اتصال به {providerLabel} با تایم‌اوت مواجه شد. در صورت محدودیت شبکه ایران، پراکسی لحظه‌ای یا BaseUrl (مثلاً Cloudflare Worker) را فعال کنید.";
            throw new DomainException(hint);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "AI Agent HTTP request failed (proxyUsed={ProxyUsed}).", proxyUsed);
            var hint = proxyUsed
                ? $"اتصال از طریق پراکسی لحظه‌ای ناموفق بود ({ex.Message}). آدرس و پورت SOCKS5/HTTP و روشن بودن کلاینت پراکسی را بررسی کنید."
                : $"برقراری ارتباط با {providerLabel} ناموفق بود ({ex.Message}). اگر روی سرور ایران هستید، پراکسی لحظه‌ای یا Cloudflare Worker BaseUrl را فعال کنید.";
            throw new DomainException(hint);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return body;
            }

            var detail = ExtractApiErrorMessage(body);
            _logger.LogWarning("AI provider returned {Status}: {Detail}", (int)response.StatusCode, detail);

            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new DomainException($"کلید API نامعتبر یا منقضی است ({detail})."),
                HttpStatusCode.Forbidden => new DomainException(
                    $"دسترسی توسط {providerLabel} مسدود شد ({detail}). در صورت محدودیت جغرافیایی (تحریم)، پراکسی لحظه‌ای یا BaseUrl را فعال کنید."),
                HttpStatusCode.NotFound => new DomainException($"مدل یا آدرس BaseUrl پیدا نشد ({detail}). نام مدل و BaseUrl را بررسی کنید."),
                HttpStatusCode.TooManyRequests => new DomainException($"سقف سهمیه رایگان/درخواست {providerLabel} موقتاً پر شده است. کمی بعد امتحان کنید ({detail})."),
                _ => new DomainException($"خطای {(int)response.StatusCode} از {providerLabel}: {detail}"),
            };
        }
    }

    private static string ExtractApiErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "پاسخ خالی";
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var msg))
                {
                    return msg.GetString() ?? body[..Math.Min(body.Length, 220)];
                }

                if (err.ValueKind == JsonValueKind.String)
                {
                    return err.GetString() ?? body[..Math.Min(body.Length, 220)];
                }
            }
        }
        catch
        {
            // ignore
        }

        return body.Length > 220 ? body[..220] + "…" : body;
    }

    private static bool IsLocalEndpoint(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.IsLoopback
            || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "host.docker.internal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, "ollama", StringComparison.OrdinalIgnoreCase);
    }
}
