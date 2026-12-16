namespace BayrakBulmaOyunu.Models;

/// <summary>
/// Klasik modda her oyuncunun son turda aldığı bağımsız puanı, süresini, oynadığı tur sayısını ve seri bilgisini tutan model sınıfı.
/// </summary>
public class OyunSonucu
{
    public string OyuncuAdi { get; set; } = string.Empty;
    public int Puan { get; set; }
    public int OyunSayisi { get; set; }
    public int GuncelSeri { get; set; }
    public int EnYuksekSeri { get; set; }
    public int SonTurPuani { get; set; }
    public int DenemeSayisi { get; set; }
    public string TahminDurumu { get; set; } = string.Empty;
    public string ZorlukAdi { get; set; } = "Kolay";
    public double GecenSure { get; set; }
    public string SiraRozeti { get; set; } = string.Empty;

    /// <summary>
    /// Klasik yatay özet formatı (Örn: "Ali: 100 p (⏱️ 2,4 sn • Seri: 3)")
    /// </summary>
    public string KisaOzet => $"{OyuncuAdi}: {Puan} p (⏱️ {GecenSure:F1} sn • Seri: {GuncelSeri})";

    /// <summary>
    /// Liderlik tablosunda gösterilen detaylı tur, zorluk, süre ve seri bilgisi
    /// </summary>
    public string DetayBilgi
    {
        get
        {
            string seriMetni = EnYuksekSeri > GuncelSeri
                ? $"🔥 Seri: {GuncelSeri} (En İyi: {EnYuksekSeri})"
                : $"🔥 Seri: {GuncelSeri}";

            string sonTur = DenemeSayisi > 0
                ? $"{DenemeSayisi}. hakta • {TahminDurumu}"
                : TahminDurumu;

            return $"{OyunSayisi}. tur • [{ZorlukAdi}] • ⏱️ {GecenSure:F1} sn • {seriMetni} • {sonTur}";
        }
    }
}
