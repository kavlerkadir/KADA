using System.Net.Http;
using System.Text;
using Kada.Core;

namespace Kada.Services;

public static class SarkiArama
{
    public static readonly HttpClient Ag = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static async Task<List<SarkiSonucu>> AraAsync(string sorgu, CancellationToken iptal)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Post, YtArama.Adres) { Content = new StringContent(YtArama.Istek(sorgu, DateTime.UtcNow), Encoding.UTF8, "application/json") };
        istek.Headers.TryAddWithoutValidation("Origin", "https://music.youtube.com");
        istek.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
        using var yanit = await Ag.SendAsync(istek, iptal);
        yanit.EnsureSuccessStatusCode();
        var json = await yanit.Content.ReadAsStringAsync(iptal);
        return await Task.Run(() => YtArama.Coz(json, 4), iptal);
    }
}
