namespace Kada.Core;

/// <summary>"Ctrl+Alt+F9" gibi yazılan kısayol. Windows ve X11 karşılıkları buradan alınır.</summary>
public sealed record Kisayol(bool Ctrl, bool Alt, bool Shift, bool Super, string Tus)
{
    public const string Kapali = "Kapalı";

    /// <summary>Kısayoldaki adı, WPF ve Avalonia'daki adları, Windows sanal tuş kodu, X11 adı.</summary>
    static readonly (string Ad, string[] Enum, uint Vk, string X11)[] Tuslar =
    [
        .. Enumerable.Range(0, 26).Select(i => ((char)('A' + i)).ToString()).Select(h => (h, new[] { h }, (uint)h[0], h.ToLowerInvariant())),
        .. Enumerable.Range(0, 10).Select(i => ($"{i}", new[] { $"D{i}" }, (uint)(0x30 + i), $"{i}")),
        .. Enumerable.Range(1, 24).Select(i => ($"F{i}", new[] { $"F{i}" }, (uint)(0x6F + i), $"F{i}")),
        .. Enumerable.Range(0, 10).Select(i => ($"Num {i}", new[] { $"NumPad{i}" }, (uint)(0x60 + i), $"KP_{i}")),
        ("Num Çarpı", ["Multiply"], 0x6A, "KP_Multiply"), ("Num Artı", ["Add"], 0x6B, "KP_Add"), ("Num Eksi", ["Subtract"], 0x6D, "KP_Subtract"), ("Num Bölü", ["Divide"], 0x6F, "KP_Divide"),
        ("Home", ["Home"], 0x24, "Home"), ("End", ["End"], 0x23, "End"), ("PageUp", ["PageUp", "Prior"], 0x21, "Prior"), ("PageDown", ["PageDown", "Next"], 0x22, "Next"),
        ("Insert", ["Insert"], 0x2D, "Insert"), ("Delete", ["Delete"], 0x2E, "Delete"), ("Pause", ["Pause"], 0x13, "Pause"),
        ("Yukarı", ["Up"], 0x26, "Up"), ("Aşağı", ["Down"], 0x28, "Down"), ("Sol", ["Left"], 0x25, "Left"), ("Sağ", ["Right"], 0x27, "Right"),
    ];

    /// <summary>Kapalı ya da tanınmayan kısayolda null.</summary>
    public static Kisayol? Coz(string? yazi)
    {
        var p = yazi?.Split('+') ?? [];
        if (p.Length == 0 || Tuslar.All(t => t.Ad != p[^1])) return null;
        var on = p[..^1];
        return on.All(x => x is "Ctrl" or "Alt" or "Shift" or "Super") ? new(on.Contains("Ctrl"), on.Contains("Alt"), on.Contains("Shift"), on.Contains("Super"), p[^1]) : null;
    }

    /// <summary>Basılan tuşun WPF ya da Avalonia adından kısayoldaki adı; kısayol olamayan tuşta null.</summary>
    public static string? TusAdi(string enumAdi) => Tuslar.FirstOrDefault(t => t.Enum?.Contains(enumAdi) == true).Ad;

    public override string ToString() => string.Concat(Ctrl ? "Ctrl+" : "", Alt ? "Alt+" : "", Shift ? "Shift+" : "", Super ? "Super+" : "", Tus);

    public uint Vk => Tuslar.First(t => t.Ad == Tus).Vk;
    public uint WindowsMod => (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0) | (Super ? 8u : 0);
    public string X11Tus => Tuslar.First(t => t.Ad == Tus).X11;
    public uint X11Mod => (Shift ? 1u : 0) | (Ctrl ? 4u : 0) | (Alt ? 8u : 0) | (Super ? 64u : 0);

    bool TekBasina => Tus == "Pause" || Tus.StartsWith("Num ", StringComparison.Ordinal) || Tus is ['F', _, ..];

    /// <summary>
    /// Atanan tuş her uygulamada KADA'ya gelir. Yazı yazmayı ya da herkesin bildiği kısayolları bozacak olanlar
    /// kabul edilmez; dönen yazı nedenidir, uygunsa null.
    /// </summary>
    public string? Engel()
    {
        if (Alt && !Ctrl && Tus == "F4") return "Alt+F4 pencereleri kapatır, başka bir tuş seç.";
        if (TekBasina) return null;
        if (!Ctrl && !Alt && !Super) return "Bu tuş yazı yazarken lazım. Yanına Ctrl ya da Alt ekle.";
        if (Tus.Length > 1) return null;
        if (Ctrl && Alt && !Shift && !Super && (char.IsAsciiDigit(Tus[0]) || Tus is "Q" or "E" or "T")) return "Bu tuşla @, €, ₺ gibi işaretler yazılıyor, başka bir tuş seç.";
        if (Ctrl && !Alt && !Shift && !Super) return "Ctrl ile tek harf başka uygulamalarda kullanılıyor. Yanına Alt ya da Shift ekle.";
        return null;
    }
}
