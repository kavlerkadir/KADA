using System.Text.Json;

namespace Kada.Core;

/// <param name="No">Sayfanın sırasındaki yeri.</param>
public sealed record SiradakiSarki(int No, SarkiSonucu Sarki);

/// <summary>
/// YouTube Music sayfasının kendi sırası. Belgelenmiş bir arayüz değildir; site değişirse komutlar hata verir ve
/// sırayı KADA tutar.
/// </summary>
public static class YtSira
{
    // Eklenenler çalan şarkının hemen ardına, eklenme sırasıyla girer; radyonun seçtikleri onlardan sonra gelir.
    const string Ortak = """
        const q=document.querySelector('ytmusic-player-queue').queue,al=()=>q.store.store.getState().queue;
        const c=x=>x?.playlistPanelVideoRenderer??x?.playlistPanelVideoWrapperRenderer?.primaryRenderer?.playlistPanelVideoRenderer;
        const k=window.__kadaSira??=new Set();
        """;

    static string Sar(string govde) => "(async()=>{" + Ortak + govde + "})()";

    public static string Ekle(IEnumerable<string> kimlikler)
    {
        var k = kimlikler.ToArray();
        if (k.Length == 0 || !k.All(YtArama.KimlikGecerli)) throw new ArgumentException("Geçersiz şarkı kimliği", nameof(kimlikler));
        return Sar($$$"""
            const yeni={{{JsonSerializer.Serialize(k)}}},s=al();
            if(!(s.items?.length>0)) return false;
            const r=await document.querySelector('ytmusic-app').networkManager.fetch('/music/get_queue',{queueContextParams:s.queueContextParams,queueInsertPosition:'INSERT_AFTER_CURRENT_VIDEO',videoIds:yeni});
            const items=r.queueDatas.map(x=>x.content).filter(c); if(!items.length) return false;
            const d=al(); let i=d.selectedItemIndex+1; while(i<d.items.length&&k.has(c(d.items[i])?.videoId)) i++;
            document.querySelector('ytmusic-player-queue').dispatch({type:'ADD_ITEMS',payload:{nextQueueItemId:d.nextQueueItemId,index:i,items,shuffleEnabled:false,shouldAssignIds:true}});
            items.forEach(x=>k.add(c(x).videoId)); return true;
            """);
    }

    /// <summary>Çalandan sonraki şarkılar; "e" kullanıcının eklediğini gösterir.</summary>
    public static readonly string Oku = Sar("""
        const s=al(),y=t=>(t?.runs??[]).map(x=>x.text).join('');
        return (s.items??[]).map((x,n)=>({n,v:c(x)})).slice((s.selectedItemIndex??-1)+1).filter(x=>x.v?.videoId).slice(0,100)
          .map(({n,v})=>({n,id:v.videoId,b:y(v.title),a:y(v.shortBylineText??v.longBylineText),s:y(v.lengthText),k:v.thumbnail?.thumbnails?.[0]?.url??'',e:k.has(v.videoId)}));
        """);

    static string Bul(int no, string kimlik) =>
        YtArama.KimlikGecerli(kimlik) ? $"const o=al().items[{no}]; if(c(o)?.videoId!=='{kimlik}') return false;" : throw new ArgumentException("Geçersiz şarkı kimliği", nameof(kimlik));

    /// <summary>Liste bu arada değişmişse hiçbir şey yapmaz ve false döner.</summary>
    public static string Gec(int no, string kimlik) => Sar(Bul(no, kimlik) + "q.selectQueueItem(o); return true;");
    public static string Sil(int no, string kimlik) => Sar(Bul(no, kimlik) + $"q.removeItem(o); k.delete('{kimlik}'); return true;");

    /// <summary>Okunan sıra ve içinden kullanıcının eklediklerinin kimlikleri.</summary>
    public static (List<SiradakiSarki> Sira, List<string> Eklenen) Coz(JsonElement e)
    {
        var (sira, eklenen) = (new List<SiradakiSarki>(), new List<string>());
        if (e.ValueKind != JsonValueKind.Array) return (sira, eklenen);
        foreach (var x in e.EnumerateArray())
        {
            string Al(string ad) => x.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var (kimlik, baslik, kapak) = (Al("id"), Al("b"), Al("k"));
            if (!YtArama.KimlikGecerli(kimlik) || baslik.Length == 0 || !x.TryGetProperty("n", out var n) || !n.TryGetInt32(out var no)) continue;
            sira.Add(new(no, new(kimlik, baslik, string.Join(" • ", new[] { Al("a"), Al("s") }.Where(y => y.Length > 0)), kapak.StartsWith("https://", StringComparison.Ordinal) ? kapak : null)));
            if (x.TryGetProperty("e", out var ek) && ek.ValueKind == JsonValueKind.True) eklenen.Add(kimlik);
        }
        return (sira, eklenen);
    }
}
