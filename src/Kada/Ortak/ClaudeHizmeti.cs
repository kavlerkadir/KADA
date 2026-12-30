using System.Net.Http;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;
using Kada.Core;

namespace Kada.Services;

/// <summary>Anthropic'in resmî SDK'sıyla Claude API.</summary>
public sealed class ClaudeHizmeti : IHizmet
{
    readonly List<BetaMessageParam> _sohbet = [];

    public async Task SorAsync(string anahtar, string model, string yonerge, string soru, Cevap cevap, Action degisti, CancellationToken iptal)
    {
        // Düşünme blokları geçmişte olduğu gibi durur; tur tamamlanmadan geçmişe yazılmaz.
        List<BetaMessageParam> sohbet = [.. _sohbet, new BetaUserMessageParam { Content = soru }];
        var yedek = model != "claude-haiku-5-5"; // Haiku için sunucu tarafında yedek model yok.
        try
        {
            var istemci = new AnthropicClient { ApiKey = anahtar };
            // Web araması uzun sürerse API sırayı "pause_turn" ile keser; aynı sohbetle sürdürülür.
            for (var tur = 0; tur < 4; tur++)
            {
                var toplayici = new BetaMessageContentAggregator();
                await foreach (var o in istemci.Beta.Messages.CreateStreaming(new MessageCreateParams
                {
                    Model = model, MaxTokens = 8000, Messages = [.. sohbet], System = yonerge,
                    OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
                    Tools = [new BetaToolUnion(new BetaWebSearchTool20260318 { MaxUses = 3 })],
                    Fallbacks = yedek ? new Default() : (BetaFallbacksParam?)null,
                    Betas = yedek ? ["server-side-fallback-2026-07-01"] : null,
                }, iptal).CollectAsync(toplayici).WithCancellation(iptal))
                {
                    if (o.TryPickContentBlockStart(out var b))
                    {
                        if (b.ContentBlock.TryPickBetaServerToolUse(out _)) { cevap.Ara(); degisti(); }
                        else if (b.ContentBlock.TryPickBetaText(out _) && cevap.Araniyor) cevap.YeniParca();
                    }
                    else if (o.TryPickContentBlockDelta(out var d) && d.Delta.TryPickText(out var t)) { cevap.Ekle(t.Text); degisti(); }
                }
                var mesaj = toplayici.Message();
                if (mesaj.StopReason == "refusal") throw new YzHatasi(YzHata.Ret, "refusal");
                foreach (var b in mesaj.Content)
                    if (b.Json.TryGetProperty("citations", out var c) && c.ValueKind == JsonValueKind.Array)
                        foreach (var k in c.EnumerateArray()) cevap.KaynakEkle(k.Yazi("title"), k.Yazi("url"));
                sohbet.Add(new BetaAssistantMessageParam { Content = mesaj.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
                if (mesaj.StopReason != "pause_turn") break;
            }
        }
        catch (AnthropicException e)
        {
            var kod = (e as AnthropicApiException)?.StatusCode;
            throw new YzHatasi(Sohbet.Tur(kod), $"{e.GetType().Name} {kod}");
        }
        _sohbet.Clear(); _sohbet.AddRange(sohbet);
    }
}
