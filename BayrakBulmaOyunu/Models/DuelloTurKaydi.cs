namespace BayrakBulmaOyunu.Models;

/// <summary>
/// 2 Kişilik Düello / Turnuva modunda her turun skor karşılaştırmasını tutan model sınıfı.
/// </summary>
public class DuelloTurKaydi
{
    public int TurNo { get; set; }
    public string Oyuncu1Adi { get; set; } = string.Empty;
    public int Oyuncu1Puan { get; set; }
    public string Oyuncu2Adi { get; set; } = string.Empty;
    public int Oyuncu2Puan { get; set; }

    public string TurBaslik => $"{TurNo}. Tur";
    public string SkorOzeti => $"{Oyuncu1Adi}: {Oyuncu1Puan} p   🆚   {Oyuncu2Adi}: {Oyuncu2Puan} p";

    public string TurSonucuRozet
    {
        get
        {
            if (Oyuncu1Puan > Oyuncu2Puan) return $"🏅 {Oyuncu1Adi}";
            if (Oyuncu2Puan > Oyuncu1Puan) return $"🏅 {Oyuncu2Adi}";
            return "🤝 Berabere";
        }
    }
}
