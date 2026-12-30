using System.Net;
using System.Text;
using System.Text.Json;
using Kada.Core;
using Kada.Services;
using Xunit;

/// <summary>Yapay zekâ hizmetlerine giden istek ve gelen cevap, bu bilgisayardaki sahte bir sunucuyla denenir; gerçek anahtar ve ücret yoktur.</summary>
[Collection("ag")]
public class YapayZekaTests
{
    sealed class Sunucu : IDisposable
    {
        readonly HttpListener _d = new();
        public readonly List<JsonElement> Istekler = [];
        public readonly List<string?> Anahtarlar = []; public readonly List<string> Yollar = [];
        public Sunucu(params (int Kod, string Govde)[] cevaplar)
        {
            var kapi = BosKapi.Al();
            _d.Prefixes.Add($"http://127.0.0.1:{kapi}/"); _d.Start();
            Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", $"http://127.0.0.1:{kapi}");
            OpenAiHizmeti.Kok = GeminiHizmeti.Kok = $"http://127.0.0.1:{kapi}";
            _ = Task.Run(async () =>
            {
                for (var i = 0; ; i++)
                {
                    HttpListenerContext c;
                    try { c = await _d.GetContextAsync(); } catch { return; }
                    Istekler.Add(JsonDocument.Parse(await new StreamReader(c.Request.InputStream).ReadToEndAsync()).RootElement);
                    Anahtarlar.Add(c.Request.Headers["Authorization"] ?? c.Request.Headers["x-goog-api-key"]); Yollar.Add(c.Request.RawUrl!);
                    var (kod, govde) = cevaplar[Math.Min(i, cevaplar.Length - 1)];
                    c.Response.StatusCode = kod;
                    c.Response.ContentType = kod == 200 ? "text/event-stream" : "application/json";
                    await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(govde));
                    c.Response.Close();
                }
            });
        }
        public void Dispose() { _d.Close(); Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", null); }
    }

    static string Sse(string durma, params string[] bloklar)
    {
        var s = new StringBuilder();
        void O(string tur, string veri) => s.Append($"event: {tur}\ndata: {veri}\n\n");
        O("message_start", """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-6","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":1,"output_tokens":1}}}""");
        for (var i = 0; i < bloklar.Length; i++)
        {
            var p = bloklar[i].Split('|');
            O("content_block_start", $$"""{"type":"content_block_start","index":{{i}},"content_block":{{p[0]}} }""");
            foreach (var d in p.Skip(1)) O("content_block_delta", $$$"""{"type":"content_block_delta","index":{{{i}}},"delta":{{{d}}}}""");
            O("content_block_stop", $$"""{"type":"content_block_stop","index":{{i}}}""");
        }
        O("message_delta", $$$"""{"type":"message_delta","delta":{"stop_reason":"{{{durma}}}","stop_sequence":null},"usage":{"output_tokens":5}}""");
        O("message_stop", """{"type":"message_stop"}""");
        return s.ToString();
    }

    const string Dusunme = """{"type":"thinking","thinking":"","signature":""}|{"type":"signature_delta","signature":"imza"}""";
    const string Arama = """{"type":"server_tool_use","id":"srvtoolu_1","name":"web_search","input":{}}|{"type":"input_json_delta","partial_json":"{\"query\":\"hava\"}"}""";
    static string Metin(params string[] p) => """{"type":"text","text":""}""" + string.Concat(p.Select(x => $$"""|{"type":"text_delta","text":"{{x}}"}"""));

    static Sohbet Kur(Saglayici s, string? model = null) => new(() => s, _ => "deneme", x => model ?? SaglayiciBilgisi.Al(x).VarsayilanModel);
    static string Veri(params string[] o) => string.Concat(o.Select(x => $"data: {x}\n\n"));

    [Fact]
    public async Task Claude_parca_parca_gelir_ve_sohbet_surer()
    {
        using var s = new Sunucu((200, Sse("pause_turn", Dusunme, Arama)), (200, Sse("end_turn", Metin("Mer", "haba"))), (200, Sse("end_turn", Metin("Evet"))));
        var c = Kur(Saglayici.Claude);
        var arandi = false; var ara = new List<string>();
        var a = await c.SorAsync("Selam", x => { arandi |= x.Araniyor; ara.Add(x.Yazi); });
        Assert.Equal((YzHata.Yok, "Merhaba", true), (a.Hata, a.Yazi, a.Bitti));
        Assert.True(arandi); Assert.Contains("Mer", ara);
        Assert.Equal("Evet", (await c.SorAsync("Emin misin?", _ => { })).Yazi);
        var i = s.Istekler[2];
        Assert.Equal("claude-opus-5-6", i.GetProperty("model").GetString());
        Assert.Equal("default", i.GetProperty("fallbacks").GetString());
        Assert.Equal(["user", "assistant", "assistant", "user"], i.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
        var ilk = i.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal("imza", ilk[0].GetProperty("signature").GetString());
        Assert.Equal("hava", ilk[1].GetProperty("input").GetProperty("query").GetString());
        Assert.All(s.Anahtarlar, k => Assert.Equal("Bearer deneme", k));
        c.Yeni(); await c.SorAsync("Yeni", _ => { });
        Assert.Equal(1, s.Istekler[3].GetProperty("messages").GetArrayLength());
    }

    [Fact]
    public async Task ChatGPT_arama_kaynak_ve_gecmis()
    {
        var akis = Veri("""{"type":"response.created"}""", """{"type":"response.output_item.added","item":{"type":"web_search_call","id":"w"}}""", """{"type":"response.output_item.added","item":{"type":"message","role":"assistant"}}""",
            """{"type":"response.output_text.delta","delta":"Hava "}""", """{"type":"response.output_text.delta","delta":"açık"}""",
            """{"type":"response.completed","response":{"output":[{"type":"web_search_call"},{"type":"message","content":[{"type":"output_text","text":"Hava açık","annotations":[{"type":"url_citation","title":"MGM","url":"https://mgm.gov.tr/a"},{"type":"url_citation","title":"x","url":"javascript:alert(1)"}]}]}]}}""");
        using var s = new Sunucu((200, akis));
        var c = Kur(Saglayici.ChatGPT);
        var arandi = false;
        var a = await c.SorAsync("Hava nasıl?", x => arandi |= x.Araniyor);
        Assert.Equal((YzHata.Yok, "Hava açık", true), (a.Hata, a.Yazi, arandi));
        Assert.Equal([new Kaynak("MGM", "https://mgm.gov.tr/a")], a.Kaynaklar);
        await c.SorAsync("Yarın?", _ => { });
        Assert.Equal(("/v1/responses", "Bearer deneme"), (s.Yollar[1], s.Anahtarlar[1]));
        Assert.False(s.Istekler[1].GetProperty("store").GetBoolean());
        Assert.Equal(["user:Hava nasıl?", "assistant:Hava açık", "user:Yarın?"], s.Istekler[1].GetProperty("input").EnumerateArray().Select(m => $"{m.GetProperty("role")}:{m.GetProperty("content")}"));
    }

    [Fact]
    public async Task Gemini_cevap_ve_gecmis()
    {
        using var s = new Sunucu((200, Veri("""{"candidates":[{"content":{"parts":[{"text":"düşünce","thought":true},{"text":"Mer"}],"role":"model"}}]}""", """{"candidates":[{"content":{"parts":[{"text":"haba"}]},"finishReason":"STOP"}]}""")));
        var c = Kur(Saglayici.Gemini, "gemini-3.8-flash");
        Assert.Equal("Merhaba", (await c.SorAsync("Selam", _ => { })).Yazi);
        await c.SorAsync("Nasılsın?", _ => { });
        Assert.Equal(("/v1beta/models/gemini-3.8-flash:streamGenerateContent?alt=sse", "deneme"), (s.Yollar[1], s.Anahtarlar[1]));
        Assert.Equal(["user", "model", "user"], s.Istekler[1].GetProperty("contents").EnumerateArray().Select(m => m.GetProperty("role").GetString()));
    }

    [Theory]
    [InlineData(Saglayici.Claude, 401, """{"type":"error","error":{"type":"authentication_error","message":"x"}}""", YzHata.Anahtar)]
    [InlineData(Saglayici.Claude, 403, """{"type":"error","error":{"type":"permission_error","message":"x"}}""", YzHata.Hesap)]
    [InlineData(Saglayici.ChatGPT, 401, """{"error":{"code":"invalid_api_key"}}""", YzHata.Anahtar)]
    [InlineData(Saglayici.ChatGPT, 429, """{"error":{"code":"insufficient_quota"}}""", YzHata.Hesap)]
    [InlineData(Saglayici.ChatGPT, 429, """{"error":{"code":"rate_limit_exceeded"}}""", YzHata.Limit)]
    [InlineData(Saglayici.Gemini, 400, """{"error":{"code":400,"status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""", YzHata.Anahtar)]
    [InlineData(Saglayici.Gemini, 429, """{"error":{"code":429,"status":"RESOURCE_EXHAUSTED"}}""", YzHata.Limit)]
    [InlineData(Saglayici.Gemini, 502, "<html>bozuk</html>", YzHata.Diger)]
    public async Task Hatalar_ayrilir_ve_soru_gecmiste_kalmaz(Saglayici saglayici, int kod, string govde, YzHata beklenen)
    {
        using var s = new Sunucu((kod, govde));
        var c = Kur(saglayici);
        Assert.Equal(beklenen, (await c.SorAsync("Bir", _ => { })).Hata);
        await c.SorAsync("İki", _ => { });
        var son = s.Istekler[^1];
        Assert.Equal(1, son.GetProperty(saglayici switch { Saglayici.Claude => "messages", Saglayici.ChatGPT => "input", _ => "contents" }).GetArrayLength());
    }

    [Fact]
    public async Task Ret_yarida_kesilme_ve_anahtarsiz()
    {
        using (new Sunucu((200, Sse("refusal")))) Assert.Equal(YzHata.Ret, (await Kur(Saglayici.Claude).SorAsync("x", _ => { })).Hata);
        using (new Sunucu((200, Veri("""{"promptFeedback":{"blockReason":"SAFETY"}}""")))) Assert.Equal(YzHata.Ret, (await Kur(Saglayici.Gemini).SorAsync("x", _ => { })).Hata);
        using (new Sunucu((200, Veri("""{"type":"response.output_text.delta","delta":"yarı"}""")))) Assert.Equal(YzHata.Diger, (await Kur(Saglayici.ChatGPT).SorAsync("x", _ => { })).Hata);
        Assert.Equal(YzHata.Anahtar, (await new Sohbet(() => Saglayici.Claude, _ => null, _ => "m").SorAsync("x", _ => { })).Hata);
        Assert.Equal(YzHata.Anahtar, (await new Sohbet(() => null, _ => "k", _ => "m").SorAsync("x", _ => { })).Hata);
    }
}
