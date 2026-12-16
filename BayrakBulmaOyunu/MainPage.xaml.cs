using System.Diagnostics;
using System.Globalization;
using BayrakBulmaOyunu.Models;
using Microsoft.Maui.Media;

namespace BayrakBulmaOyunu;

public enum ZorlukSeviyesi
{
    Kolay,
    Zor
}

public partial class MainPage : ContentPage
{
    private const int MaxTahminHakki = 1;  // Bir turda yalnızca 1 kez tahmin yapılabilir (başında veya içinde)
    private const int DuelloToplamTur = 3; // 2 Kişilik Düello sabit 3 turdur

    private static readonly CultureInfo TurkceKultur = new("tr-TR");

    // 6 gizem kutusu için canlı arcade renk paleti (Dolgu + Kenarlık)
    private static readonly (string Dolgu, string Kenarlik)[] KutuRenkPaleti =
    {
        ("#00B4D8", "#0284C7"), // Kutu 1: Parlak Turkuaz Mavi
        ("#EC4899", "#BE185D"), // Kutu 2: Parlak Çilek Pembe
        ("#FF8C00", "#C2410C"), // Kutu 3: Parlak Güneş Turuncu
        ("#10B981", "#047857"), // Kutu 4: Parlak Zümrüt Yeşil
        ("#8B5CF6", "#5B21B6"), // Kutu 5: Parlak Elektrik Mor
        ("#EF4444", "#B91C1C")  // Kutu 6: Parlak Kiraz Kırmızı
    };

    private readonly Random _random = new();
    private readonly Stopwatch _turKronometresi = new();
    private readonly List<OyunSonucu> _sonuclar = new();
    private readonly List<int> _yapilanTahminler = new();
    private readonly HashSet<int> _acilanKutular = new();
    private readonly List<Button> _kutuButonlari = new();
    private readonly List<Button> _tahminButonlari = new();
    private readonly List<DuelloTurKaydi> _duelloTurlari = new();

    private IDispatcherTimer? _timer;
    private CancellationTokenSource? _ttsCts;
    private CancellationTokenSource? _duelloGecisCts;
    private Locale? _turkceDil;
    private bool _dilArandi;
    private bool _sesAcik = true;

    // Zorluk Ayarları (Kolay -> 4 kutu, 20 sn | Zor -> 6 kutu, 15 sn)
    private ZorlukSeviyesi _zorluk = ZorlukSeviyesi.Kolay;
    private int _kutuSayisi = 4;
    private int _toplamSure = 20;

    // Aktif Tur Durumu
    private int _bayrakKonumu;
    private int _aktifTahmin;     // Seçilen tahmin kutusu (Örn: Tahmin 2 -> üstte sadece 2. kutu açılabilir)
    private int _denemeSayisi;
    private int _kalanSure;
    private bool _oyunAktif;
    private string _aktifOyuncu = string.Empty;

    // 2 Kişilik Düello / Turnuva Durumu
    private bool _duelloModu;
    private bool _duelloAktif;
    private int _duelloMevcutTur = 1;
    private int _duelloSiraOyuncu = 1; // 1 veya 2
    private string _duelloOyuncu1 = string.Empty;
    private string _duelloOyuncu2 = string.Empty;
    private int _duelloPuan1;
    private int _duelloPuan2;
    private int _duelloSeri1;
    private int _duelloSeri2;
    private int _duelloEnIyiSeri1;
    private int _duelloEnIyiSeri2;
    private int _duelloTurPuan1;
    private double _duelloToplamSure1;
    private double _duelloToplamSure2;

    public MainPage()
    {
        InitializeComponent();

        ZamanlayiciyiHazirla();
        ZorlukAyarlariniUygula(ZorlukSeviyesi.Kolay, ilkKurulum: true);
        ModGorunumunuGuncelle();
    }

    #region Zamanlayıcı ve Ses Kontrolü

    private void ZamanlayiciyiHazirla()
    {
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += Timer_Tick;
    }

    private void BtnSes_Clicked(object? sender, EventArgs e)
    {
        _sesAcik = !_sesAcik;
        btnSes.Text = _sesAcik ? "🔊" : "🔇";
        btnSes.BackgroundColor = _sesAcik ? Colors.White : Color.FromArgb("#E2E8F0");
        btnSes.TextColor = _sesAcik ? Color.FromArgb("#EA580C") : Color.FromArgb("#64748B");
        btnSes.BorderColor = _sesAcik ? Color.FromArgb("#FEF08A") : Color.FromArgb("#94A3B8");

        if (_sesAcik)
            SesliOku("Sesli okuma açıldı.");
        else
            SesliOkumayiDurdur();
    }

    private async void Timer_Tick(object? sender, EventArgs e)
    {
        if (!_oyunAktif) return;

        _kalanSure--;
        SureGostergesiniGuncelle();

        int kritikEsik = Math.Max(3, (int)Math.Ceiling(_toplamSure * 0.30));
        if (_kalanSure > 0 && _kalanSure <= kritikEsik)
        {
            await brdSure.ScaleToAsync(1.10, 90, Easing.CubicOut);
            await brdSure.ScaleToAsync(1.0, 90, Easing.CubicIn);
        }

        if (_kalanSure <= 0)
        {
            _timer?.Stop();
            _turKronometresi.Stop();
            _oyunAktif = false;
            _aktifTahmin = 0;

            BayragiAc();
            TahminSonuclariniGoster();
            TumOyunButonlariniKilitle();

            if (_duelloModu && _duelloAktif)
            {
                await DuelloHamlesiniTamamla(turPuani: 0, gecenSure: _toplamSure, tekteBildiMi: false, sureDolduMu: true);
            }
            else
            {
                var oyuncuKaydi = OyuncuSkorunuKaydet(
                    turPuani: 0,
                    denemeSayisi: _denemeSayisi,
                    tahminDurumu: "Süre Doldu",
                    gecenSure: _toplamSure,
                    tekteBildiMi: false);

                lblSeri.Text = $"🔥 Seri: {oyuncuKaydi.GuncelSeri}";
                DurumGuncelle(
                    $"⏰ Süre doldu {oyuncuKaydi.OyuncuAdi}! Bayrak {_bayrakKonumu}. kutudaydı (Bu tur: 0 p).",
                    "#FFEDD5", "#F97316", "#9A3412");

                if (pnlSonuclar.IsVisible)
                    SonuclariYenile();

                SesliOku($"Süre doldu {oyuncuKaydi.OyuncuAdi}. Bayrak {_bayrakKonumu}. kutudaydı. Bu turdan 0 puan aldın.");
            }
        }
    }

    #endregion

    #region Oyun Modu ve Zorluk Seviyeleri (Kolay: 4 Kutu • Zor: 6 Kutu)

    private async void BtnModKlasik_Clicked(object? sender, EventArgs e)
    {
        if (!_duelloModu) return;

        if (_oyunAktif || _duelloAktif)
        {
            bool onay = await DisplayAlertAsync("Mod Değiştir", "Devam eden düello durdurulup Klasik Moda geçilsin mi?", "Evet", "Vazgeç");
            if (!onay) return;
            AktifOyunuDurdur();
        }

        _duelloModu = false;
        _duelloAktif = false;
        pnlDuelloSkor.IsVisible = false;
        pnlKupaEkrani.IsVisible = false;

        ModGorunumunuGuncelle();
        TahtayiHazirla();
        DurumGuncelle(
            $"🎮 Klasik Mod seçildi ({ZorlukAdiAl()} • {_kutuSayisi} kutu • {_toplamSure} sn). Oyuncu adını yazıp BAŞLA butonuna bas!",
            "#E0F2FE", "#38BDF8", "#0C4A6E");
        SesliOku("Klasik mod seçildi.");
    }

    private async void BtnModDuello_Clicked(object? sender, EventArgs e)
    {
        if (_duelloModu) return;

        if (_oyunAktif)
        {
            bool onay = await DisplayAlertAsync("Mod Değiştir", "Devam eden tur durdurulup 2 Kişilik Düello Moduna geçilsin mi?", "Evet", "Vazgeç");
            if (!onay) return;
            AktifOyunuDurdur();
        }

        _duelloModu = true;
        _duelloAktif = false;
        pnlSonuclar.IsVisible = false;
        pnlDuelloSkor.IsVisible = false;
        pnlKupaEkrani.IsVisible = false;

        ModGorunumunuGuncelle();
        TahtayiHazirla();
        DurumGuncelle(
            $"⚔️ 2 Kişilik Düello ({DuelloToplamTur} Tur) seçildi! İki oyuncunun adını yaz ve DÜELLO butonuna bas!",
            "#FCE7F3", "#EC4899", "#831843");
        SesliOku("İki kişilik 3 turluk düello modu seçildi. İki oyuncu adını yazıp düello butonuna basabilirsiniz.");
    }

    private void ModGorunumunuGuncelle()
    {
        if (_duelloModu)
        {
            btnModKlasik.BackgroundColor = Color.FromArgb("#F1F5F9");
            btnModKlasik.BorderColor = Color.FromArgb("#CBD5E1");
            btnModKlasik.TextColor = Color.FromArgb("#475569");

            btnModDuello.BackgroundColor = Color.FromArgb("#EC4899");
            btnModDuello.BorderColor = Color.FromArgb("#9D174D");
            btnModDuello.TextColor = Colors.White;

            pnlKlasikGiris.IsVisible = false;
            pnlDuelloGiris.IsVisible = true;
            btnBasla.Text = "⚔️ DÜELLO";
        }
        else
        {
            btnModKlasik.BackgroundColor = Color.FromArgb("#4F46E5");
            btnModKlasik.BorderColor = Color.FromArgb("#312E81");
            btnModKlasik.TextColor = Colors.White;

            btnModDuello.BackgroundColor = Color.FromArgb("#F1F5F9");
            btnModDuello.BorderColor = Color.FromArgb("#CBD5E1");
            btnModDuello.TextColor = Color.FromArgb("#475569");

            pnlKlasikGiris.IsVisible = true;
            pnlDuelloGiris.IsVisible = false;
            btnBasla.Text = "▶ BAŞLA";
        }

        AltBasligiGuncelle();
    }

    private async void BtnZorluk_Clicked(object? sender, EventArgs e)
    {
        if (sender is not Button btn || btn.CommandParameter is null) return;

        ZorlukSeviyesi yeniZorluk = btn.CommandParameter.ToString() == "Zor"
            ? ZorlukSeviyesi.Zor
            : ZorlukSeviyesi.Kolay;

        if (yeniZorluk == _zorluk) return;

        if (_oyunAktif || _duelloAktif)
        {
            bool onay = await DisplayAlertAsync("Zorluk Değiştir", "Aktif oyun durdurulup yeni zorluk seviyesine geçilsin mi?", "Evet", "Vazgeç");
            if (!onay) return;
            AktifOyunuDurdur();
            _duelloAktif = false;
            pnlDuelloSkor.IsVisible = false;
        }

        ZorlukAyarlariniUygula(yeniZorluk, ilkKurulum: false);
    }

    private void ZorlukAyarlariniUygula(ZorlukSeviyesi seviye, bool ilkKurulum)
    {
        _zorluk = seviye;
        (_kutuSayisi, _toplamSure) = seviye switch
        {
            ZorlukSeviyesi.Zor => (6, 15),
            _ => (4, 20)
        };

        _kalanSure = _toplamSure;
        _aktifTahmin = 0;
        _yapilanTahminler.Clear();
        _acilanKutular.Clear();
        _denemeSayisi = 0;

        ZorlukButonlariniGuncelle();
        DinamikOyunAlaniniOlustur();
        SureGostergesiniGuncelle();
        AltBasligiGuncelle();
        TahtayiHazirla();

        if (!ilkKurulum)
        {
            DurumGuncelle(
                $"✨ {ZorlukAdiAl()} mod aktif! {_kutuSayisi} gizem kutusu ve {_toplamSure} saniye süre hazır.",
                "#EEF2FF", "#6366F1", "#312E81");
            SesliOku($"{ZorlukAdiAl()} mod seçildi. {_kutuSayisi} kutu ve {_toplamSure} saniye.");
        }
    }

    private void ZorlukButonlariniGuncelle()
    {
        void Ayarla(Button btn, bool secili, string dolgu, string kenarlik)
        {
            btn.BackgroundColor = Color.FromArgb(secili ? dolgu : "#F1F5F9");
            btn.BorderColor = Color.FromArgb(secili ? kenarlik : "#CBD5E1");
            btn.TextColor = secili ? Colors.White : Color.FromArgb("#475569");
        }

        Ayarla(btnZorlukKolay, _zorluk == ZorlukSeviyesi.Kolay, "#10B981", "#047857");
        Ayarla(btnZorlukZor, _zorluk == ZorlukSeviyesi.Zor, "#EF4444", "#B91C1C");
    }

    /// <summary>
    /// Zorluk seviyesine göre Kolay modda 4 (4x1), Zor modda 6 (3x2) kutu ve tahmin butonunu dinamik oluşturur.
    /// </summary>
    private void DinamikOyunAlaniniOlustur()
    {
        _kutuButonlari.Clear();
        _tahminButonlari.Clear();

        grdKutular.Children.Clear();
        grdKutular.RowDefinitions.Clear();
        grdKutular.ColumnDefinitions.Clear();

        grdTahminler.Children.Clear();
        grdTahminler.RowDefinitions.Clear();
        grdTahminler.ColumnDefinitions.Clear();

        int sutunSayisi = _kutuSayisi == 6 ? 3 : 4;
        int satirSayisi = _kutuSayisi == 6 ? 2 : 1;
        double kutuYukseklik = _kutuSayisi == 6 ? 84 : 96;
        double kutuFont = _kutuSayisi == 6 ? 20 : 22;
        double tahminYukseklik = _kutuSayisi == 6 ? 46 : 52;
        double tahminFont = 12;

        for (int c = 0; c < sutunSayisi; c++)
        {
            grdKutular.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grdTahminler.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        for (int r = 0; r < satirSayisi; r++)
        {
            grdKutular.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grdTahminler.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        for (int i = 0; i < _kutuSayisi; i++)
        {
            int kutuNo = i + 1;
            int row = i / sutunSayisi;
            int col = i % sutunSayisi;
            var (dolgu, kenarlik) = KutuRenkPaleti[i];

            var kutuBtn = new Button
            {
                Text = $"🎁 {kutuNo}",
                CommandParameter = kutuNo.ToString(),
                HeightRequest = kutuYukseklik,
                CornerRadius = 18,
                FontSize = kutuFont,
                FontAttributes = FontAttributes.Bold,
                BorderWidth = 3.5,
                Padding = new Thickness(4),
                BackgroundColor = Color.FromArgb(dolgu),
                BorderColor = Color.FromArgb(kenarlik),
                TextColor = Colors.White
            };
            kutuBtn.Clicked += Kutu_Clicked;
            Grid.SetRow(kutuBtn, row);
            Grid.SetColumn(kutuBtn, col);
            grdKutular.Children.Add(kutuBtn);
            _kutuButonlari.Add(kutuBtn);

            var tahminBtn = new Button
            {
                Text = $"Tahmin {kutuNo}",
                CommandParameter = kutuNo.ToString(),
                HeightRequest = tahminYukseklik,
                CornerRadius = 14,
                FontSize = tahminFont,
                FontAttributes = FontAttributes.Bold,
                BorderWidth = 2.5,
                Padding = new Thickness(4),
                BackgroundColor = Color.FromArgb("#7C3AED"),
                BorderColor = Color.FromArgb("#C4B5FD"),
                TextColor = Colors.White
            };
            tahminBtn.Clicked += Tahmin_Clicked;
            Grid.SetRow(tahminBtn, row);
            Grid.SetColumn(tahminBtn, col);
            grdTahminler.Children.Add(tahminBtn);
            _tahminButonlari.Add(tahminBtn);
        }
    }

    private string ZorlukAdiAl() => _zorluk == ZorlukSeviyesi.Zor ? "Zor" : "Kolay";

    private string PuanTablosuMetniAl() => _zorluk == ZorlukSeviyesi.Zor
        ? "120 • 100 • 80 • 60 • 40 • 20 PUAN"
        : "100 • 75 • 50 • 25 PUAN";

    private int TemelPuanHesapla(int denemeSayisi) => _zorluk == ZorlukSeviyesi.Zor
        ? Math.Max(20, 140 - (denemeSayisi * 20))
        : Math.Max(25, 125 - (denemeSayisi * 25));

    private void AltBasligiGuncelle()
    {
        string modMetni = _duelloModu ? $"Düello ({DuelloToplamTur} Tur)" : "Klasik Mod";
        lblAltBaslik.Text = $"{ZorlukAdiAl()} • {_kutuSayisi} Kutu • {_toplamSure} sn • {modMetni}";
    }

    #endregion

    #region Oyun Başlatma, Tahmin ve Kutu Mekaniği

    private async void BtnBasla_Clicked(object? sender, EventArgs e)
    {
        if (_duelloModu)
        {
            await DuelloBaslatAsync();
            return;
        }

        string ad = txtOyuncuAdi.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(ad))
        {
            SesliOku("Lütfen oyuna başlamadan önce oyuncu adını giriniz.");
            await DisplayAlertAsync("Eksik Bilgi", "Lütfen oyuna başlamadan önce oynayan kişinin adını giriniz.", "Tamam");
            return;
        }

        _aktifOyuncu = ad;
        YeniTuruHazirlaVeBaslat();

        var mevcutOyuncu = OyuncuBul(_aktifOyuncu);
        int mevcutSeri = mevcutOyuncu?.GuncelSeri ?? 0;
        lblSeri.Text = $"🔥 Seri: {mevcutSeri}";

        string mesaj = mevcutOyuncu is not null
            ? $"🎮 Tekrar hoş geldin {mevcutOyuncu.OyuncuAdi} ({mevcutOyuncu.OyunSayisi + 1}. tur • {ZorlukAdiAl()})! Tahmin seç ya da bir kutu aç!"
            : $"🎮 {_aktifOyuncu}, oyun başladı ({ZorlukAdiAl()} • {_kutuSayisi} kutu)! İstersen alttan tahmin seç, istersen hemen bir kutu aç!";

        DurumGuncelle(mesaj, "#F3E8FF", "#A855F7", "#581C87");
        SesliOku($"{_aktifOyuncu}, oyun başladı. Tahmin seçebilir veya bir kutu açabilirsin.");

        await KutuGirisDalgasiAnimasyonu();
    }

    private void YeniTuruHazirlaVeBaslat()
    {
        _timer?.Stop();
        _bayrakKonumu = _random.Next(1, _kutuSayisi + 1);
        _aktifTahmin = 0;
        _yapilanTahminler.Clear();
        _acilanKutular.Clear();
        _denemeSayisi = 0;
        _kalanSure = _toplamSure;
        _oyunAktif = true;

        SureGostergesiniGuncelle();
        TahtayiHazirla();
        _turKronometresi.Restart();
        _timer?.Start();
    }

    /// <summary>
    /// Oyuncunun tur başında veya tur içinde yalnızca 1 kez tahmin hakkı kullanmasını sağlar.
    /// Örn: Tahmin 2 seçildiğinde üstte yalnızca 2. kutu seçilir ve diğer kutulara basılamaz.
    /// </summary>
    private async void Tahmin_Clicked(object? sender, EventArgs e)
    {
        if (!_oyunAktif)
        {
            await OyunBaslatUyarisiGoster();
            return;
        }

        // Bir turda yalnızca 1 kez tahmin yapılabilir
        if (_yapilanTahminler.Count >= MaxTahminHakki || _aktifTahmin > 0) return;
        if (sender is not Button secilenButon || secilenButon.CommandParameter is null) return;

        int tahmin = int.Parse(secilenButon.CommandParameter.ToString() ?? "0");

        // Açılmış boş kutu tahmin edilemez
        if (_acilanKutular.Contains(tahmin)) return;

        _yapilanTahminler.Add(tahmin);
        _aktifTahmin = tahmin;

        KutuGorunumunuGuncelle();
        TahminGorunumunuGuncelle();

        DurumGuncelle(
            $"🎯 Tek tahmin hakkın kullanıldı: {tahmin}. Kutu seçildi! Diğer kutular kilitlendi, şimdi yukarıdan {tahmin}. kutuyu aç!",
            "#FEF9C3", "#F59E0B", "#92400E");

        SesliOku($"Tahmin olarak {tahmin}. kutu seçildi. Şimdi {tahmin}. kutuyu aç.");

        var hedefKutu = _kutuButonlari[tahmin - 1];
        await HedefKutuAnimasyonu(hedefKutu);
    }

    /// <summary>
    /// Üstteki gizli kutulardan birine tıklandığında bayrak kontrolü ve animasyonları yürütür.
    /// </summary>
    private async void Kutu_Clicked(object? sender, EventArgs e)
    {
        if (!_oyunAktif)
        {
            await OyunBaslatUyarisiGoster();
            return;
        }

        if (sender is not Button secilenButon || secilenButon.CommandParameter is null) return;

        int kutuNo = int.Parse(secilenButon.CommandParameter.ToString() ?? "0");
        if (_acilanKutular.Contains(kutuNo)) return;

        // Tahmin seçiliyse sadece o tahmine ait kutu açılabilir
        if (_aktifTahmin > 0 && kutuNo != _aktifTahmin) return;

        bool tahminliHamleMi = _aktifTahmin == kutuNo;
        _aktifTahmin = 0;
        _acilanKutular.Add(kutuNo);
        _denemeSayisi++;

        if (kutuNo == _bayrakKonumu)
        {
            _oyunAktif = false;
            _timer?.Stop();
            _turKronometresi.Stop();

            secilenButon.Text = "🚩";
            secilenButon.Opacity = 1.0;
            secilenButon.BackgroundColor = Color.FromArgb("#22C55E");
            secilenButon.BorderColor = Color.FromArgb("#FEF08A");
            secilenButon.TextColor = Colors.White;

            TahminSonuclariniGoster();
            TumOyunButonlariniKilitle();

            await DogruKutuAnimasyonu(secilenButon);
            await TuruPuanlaVeKaydetAsync();
        }
        else
        {
            KutuGorunumunuGuncelle();
            TahminGorunumunuGuncelle();

            await YanlisKutuAnimasyonu(secilenButon);

            bool tahminHakkiKaldi = _yapilanTahminler.Count < MaxTahminHakki;

            string durumMesaji;
            string sesMetni;

            if (tahminliHamleMi)
            {
                durumMesaji = $"💥 {kutuNo}. kutu boş! ({kutuNo}. kutu tahmini yanlış çıktı, -50 p • Tahmin hakkın bitti, başka bir kutu aç!)";
                sesMetni = $"{kutuNo}. kutu boş, tahminin yanlış çıktı. Başka bir kutu aç.";
            }
            else if (tahminHakkiKaldi)
            {
                durumMesaji = $"💥 {kutuNo}. kutu boş! ({_denemeSayisi}. deneme bitti, istersen tek tahmin hakkını kullan veya başka bir kutu aç!)";
                sesMetni = $"{kutuNo}. kutu boş. İstersen tahmin hakkını kullan veya başka bir kutu aç.";
            }
            else
            {
                durumMesaji = $"💥 {kutuNo}. kutu boş! ({_denemeSayisi}. deneme bitti, başka bir kutu aç!)";
                sesMetni = $"{kutuNo}. kutu boş. Başka bir kutu aç.";
            }

            DurumGuncelle(durumMesaji, "#FFE4E6", "#F43F5E", "#9F1239");
            SesliOku(sesMetni);
        }
    }

    private async Task OyunBaslatUyarisiGoster()
    {
        string uyari = _duelloModu
            ? "👉 Önce iki oyuncu adını yazıp yeşil DÜELLO butonuna bas!"
            : "👉 Önce aşağıdan oyuncu adını yazıp yeşil BAŞLA butonuna bas!";

        DurumGuncelle(uyari, "#FEF3C7", "#F59E0B", "#92400E");
        SesliOku(_duelloModu
            ? "Önce iki oyuncu adını yazıp düello butonuna bas."
            : "Önce oyuncu adını yazıp başla butonuna bas.");

        await btnBasla.ScaleToAsync(1.10, 100, Easing.CubicOut);
        await btnBasla.ScaleToAsync(1.0, 100, Easing.CubicIn);
    }

    /// <summary>
    /// Hız bonusu olmadan yalnızca temel puan ve tahmin puanını hesaplar; geçen süreyi eşitlik sıralaması için kaydeder.
    /// </summary>
    private async Task TuruPuanlaVeKaydetAsync()
    {
        double gecenSure = Math.Clamp(Math.Round(_turKronometresi.Elapsed.TotalSeconds, 1), 0.1, _toplamSure);
        int temelPuan = TemelPuanHesapla(_denemeSayisi);

        int tahminPuani = 0;
        string tahminMetni = "Tahmin Yok";

        if (_yapilanTahminler.Count > 0)
        {
            int secilenTahmin = _yapilanTahminler[0];
            bool tahminDogru = secilenTahmin == _bayrakKonumu;
            tahminPuani = tahminDogru ? 50 : -50;
            tahminMetni = tahminDogru
                ? $"Tahmin ({secilenTahmin}) ✅ +50p"
                : $"Tahmin ({secilenTahmin}) ❌ -50p";
        }

        // Hızdan ek puan verilmez; süre yalnızca aynı puanlı oyuncuları sıralamak için kullanılır
        int turPuani = temelPuan + tahminPuani;
        bool tekteBildiMi = _denemeSayisi == 1;

        if (_duelloModu && _duelloAktif)
        {
            await DuelloHamlesiniTamamla(turPuani, gecenSure, tekteBildiMi, sureDolduMu: false);
            return;
        }

        var oyuncuKaydi = OyuncuSkorunuKaydet(
            turPuani: turPuani,
            denemeSayisi: _denemeSayisi,
            tahminDurumu: tahminMetni,
            gecenSure: gecenSure,
            tekteBildiMi: tekteBildiMi);

        lblSeri.Text = $"🔥 Seri: {oyuncuKaydi.GuncelSeri}";

        DurumGuncelle(
            $"🎉 Tebrikler {oyuncuKaydi.OyuncuAdi}! {_denemeSayisi}. hakta ({gecenSure:F1} sn) bayrağı buldun.\n" +
            $"Temel: {temelPuan}p | {tahminMetni} ➔ Puan: {oyuncuKaydi.Puan} p | 🔥 Seri: {oyuncuKaydi.GuncelSeri}",
            "#DCFCE7", "#22C55E", "#166534");

        if (pnlSonuclar.IsVisible)
            SonuclariYenile();

        string seriSes = oyuncuKaydi.GuncelSeri switch
        {
            >= 2 => $" Üst üste {oyuncuKaydi.GuncelSeri} defa tekte bildin, serin {oyuncuKaydi.GuncelSeri} oldu!",
            1 => " Tekte bildin, serin 1 oldu.",
            _ => string.Empty
        };

        SesliOku($"Tebrikler {oyuncuKaydi.OyuncuAdi}! {_denemeSayisi}. hakta bayrağı buldun. Bu tur puanın {oyuncuKaydi.Puan}.{seriSes}");

        if (oyuncuKaydi.GuncelSeri > 0)
        {
            await brdSeri.ScaleToAsync(1.20, 120, Easing.CubicOut);
            await brdSeri.ScaleToAsync(1.0, 120, Easing.CubicIn);
        }
    }

    #endregion

    #region 2 Kişilik Düello / Turnuva Modu ve Kupa Ekranı

    private async Task DuelloBaslatAsync()
    {
        string o1 = txtOyuncu1.Text?.Trim() ?? string.Empty;
        string o2 = txtOyuncu2.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(o1) || string.IsNullOrWhiteSpace(o2))
        {
            SesliOku("Düello için lütfen her iki oyuncunun adını giriniz.");
            await DisplayAlertAsync("Eksik Oyuncu", "Düelloya başlamak için lütfen 1. ve 2. oyuncunun adını giriniz.", "Tamam");
            return;
        }

        if (TurkceKultur.CompareInfo.Compare(o1, o2, CompareOptions.IgnoreCase) == 0)
        {
            SesliOku("Lütfen iki farklı oyuncu adı giriniz.");
            await DisplayAlertAsync("Aynı İsim", "Lütfen iki farklı oyuncu adı giriniz.", "Tamam");
            return;
        }

        if (_duelloAktif)
        {
            bool yeniden = await DisplayAlertAsync("Yeni Düello", "Devam eden düello sıfırlanıp baştan başlatılsın mı?", "Evet", "Hayır");
            if (!yeniden) return;
        }

        DuelloGecisiniIptalEt();

        _duelloOyuncu1 = o1;
        _duelloOyuncu2 = o2;
        _duelloPuan1 = 0;
        _duelloPuan2 = 0;
        _duelloSeri1 = 0;
        _duelloSeri2 = 0;
        _duelloEnIyiSeri1 = 0;
        _duelloEnIyiSeri2 = 0;
        _duelloTurPuan1 = 0;
        _duelloToplamSure1 = 0;
        _duelloToplamSure2 = 0;
        _duelloMevcutTur = 1;
        _duelloSiraOyuncu = 1;
        _duelloAktif = true;
        _duelloTurlari.Clear();

        pnlKupaEkrani.IsVisible = false;
        pnlSonuclar.IsVisible = false;
        pnlDuelloSkor.IsVisible = true;

        lblDuelloSonTurOzet.Text = $"⚔️ {DuelloToplamTur} turluk {ZorlukAdiAl()} turnuva başladı! İlk hamle {_duelloOyuncu1} ile başlıyor.";
        await DuelloSiradakiHamleyiBaslatAsync();
    }

    private async Task DuelloSiradakiHamleyiBaslatAsync()
    {
        _aktifOyuncu = _duelloSiraOyuncu == 1 ? _duelloOyuncu1 : _duelloOyuncu2;
        int mevcutSeri = _duelloSiraOyuncu == 1 ? _duelloSeri1 : _duelloSeri2;

        lblSeri.Text = $"🔥 Seri: {mevcutSeri}";
        DuelloSkorTabelasiniGuncelle();
        YeniTuruHazirlaVeBaslat();

        string renkArka = _duelloSiraOyuncu == 1 ? "#E0F2FE" : "#FCE7F3";
        string renkKenar = _duelloSiraOyuncu == 1 ? "#0EA5E9" : "#EC4899";
        string renkYazi = _duelloSiraOyuncu == 1 ? "#0C4A6E" : "#831843";
        string ikon = _duelloSiraOyuncu == 1 ? "🔵" : "🔴";

        DurumGuncelle(
            $"{ikon} TUR {_duelloMevcutTur}/{DuelloToplamTur} • Sıra {_aktifOyuncu}'de! Tahmin seç ya da kutu aç!",
            renkArka, renkKenar, renkYazi);

        SesliOku($"Tur {_duelloMevcutTur}. Sıra {_aktifOyuncu} oyuncusunda. Başla!");
        await KutuGirisDalgasiAnimasyonu();
    }

    private async Task DuelloHamlesiniTamamla(int turPuani, double gecenSure, bool tekteBildiMi, bool sureDolduMu)
    {
        string oynayan = _aktifOyuncu;
        int aktifSeri;

        if (_duelloSiraOyuncu == 1)
        {
            _duelloPuan1 += turPuani;
            _duelloTurPuan1 = turPuani;
            _duelloToplamSure1 = Math.Round(_duelloToplamSure1 + gecenSure, 1);
            _duelloSeri1 = tekteBildiMi ? _duelloSeri1 + 1 : 0;
            if (_duelloSeri1 > _duelloEnIyiSeri1) _duelloEnIyiSeri1 = _duelloSeri1;
            aktifSeri = _duelloSeri1;
        }
        else
        {
            _duelloPuan2 += turPuani;
            _duelloToplamSure2 = Math.Round(_duelloToplamSure2 + gecenSure, 1);
            _duelloSeri2 = tekteBildiMi ? _duelloSeri2 + 1 : 0;
            if (_duelloSeri2 > _duelloEnIyiSeri2) _duelloEnIyiSeri2 = _duelloSeri2;
            aktifSeri = _duelloSeri2;

            _duelloTurlari.Add(new DuelloTurKaydi
            {
                TurNo = _duelloMevcutTur,
                Oyuncu1Adi = _duelloOyuncu1,
                Oyuncu1Puan = _duelloTurPuan1,
                Oyuncu2Adi = _duelloOyuncu2,
                Oyuncu2Puan = turPuani
            });

            lblDuelloSonTurOzet.Text = $"📋 {_duelloMevcutTur}. Tur Sonucu: {_duelloOyuncu1} ({_duelloTurPuan1} p) 🆚 {_duelloOyuncu2} ({turPuani} p)";
        }

        lblSeri.Text = $"🔥 Seri: {aktifSeri}";
        DuelloSkorTabelasiniGuncelle();

        bool macBitti = _duelloSiraOyuncu == 2 && _duelloMevcutTur >= DuelloToplamTur;

        if (macBitti)
        {
            _duelloAktif = false;
            DurumGuncelle(
                sureDolduMu
                    ? $"⏰ {oynayan} için süre doldu! Turnuva sona erdi, kupa ekranı açılıyor..."
                    : $"🎉 {oynayan} bu turdan {turPuani} p aldı ({gecenSure:F1} sn)! Turnuva bitti, kupa ekranı açılıyor...",
                "#FEF9C3", "#F59E0B", "#92400E");

            await Task.Delay(1300);
            await KupaEkraniniAcAsync();
            return;
        }

        if (_duelloSiraOyuncu == 1)
        {
            _duelloSiraOyuncu = 2;
        }
        else
        {
            _duelloSiraOyuncu = 1;
            _duelloMevcutTur++;
        }

        string siradakiOyuncu = _duelloSiraOyuncu == 1 ? _duelloOyuncu1 : _duelloOyuncu2;
        string sonucMetni = sureDolduMu
            ? $"⏰ {oynayan} için süre doldu (0 p)!"
            : $"🎉 {oynayan} {_denemeSayisi}. hakta ({gecenSure:F1} sn) bayrağı buldu ({turPuani} p)!";

        DurumGuncelle(
            $"{sonucMetni}\n🔄 Sıra otomatik olarak {siradakiOyuncu}'ye geçiyor...",
            "#DCFCE7", "#22C55E", "#166534");

        SesliOku(sureDolduMu
            ? $"{oynayan} için süre doldu. Şimdi sıra {siradakiOyuncu} oyuncusuna geçiyor."
            : $"{oynayan} {turPuani} puan aldı. Sıra {siradakiOyuncu} oyuncusuna geçiyor.");

        DuelloGecisiniIptalEt();
        var cts = new CancellationTokenSource();
        _duelloGecisCts = cts;

        try
        {
            await Task.Delay(2200, cts.Token);
            if (!cts.IsCancellationRequested && _duelloAktif && _duelloModu)
            {
                await DuelloSiradakiHamleyiBaslatAsync();
            }
        }
        catch (TaskCanceledException)
        {
            // Sıfırlama veya mod değişikliğinde geçiş güvenle iptal edilir
        }
    }

    private void DuelloSkorTabelasiniGuncelle()
    {
        lblDuelloO1Ad.Text = $"🔵 {_duelloOyuncu1}";
        lblDuelloO1Puan.Text = $"{_duelloPuan1} p";

        lblDuelloO2Ad.Text = $"🔴 {_duelloOyuncu2}";
        lblDuelloO2Puan.Text = $"{_duelloPuan2} p";

        lblDuelloTur.Text = $"TUR {_duelloMevcutTur} / {DuelloToplamTur}";

        bool o1Aktif = _duelloAktif && _duelloSiraOyuncu == 1;
        bool o2Aktif = _duelloAktif && _duelloSiraOyuncu == 2;

        brdDuelloO1.BackgroundColor = Color.FromArgb(o1Aktif ? "#0EA5E9" : "#312E81");
        brdDuelloO1.Stroke = new SolidColorBrush(Color.FromArgb(o1Aktif ? "#FEF08A" : "#6366F1"));
        lblDuelloO1Durum.Text = o1Aktif ? $"🎯 SIRA SENDE • 🔥 {_duelloSeri1}" : $"⏳ BEKLİYOR • 🔥 {_duelloSeri1}";

        brdDuelloO2.BackgroundColor = Color.FromArgb(o2Aktif ? "#EC4899" : "#312E81");
        brdDuelloO2.Stroke = new SolidColorBrush(Color.FromArgb(o2Aktif ? "#FEF08A" : "#6366F1"));
        lblDuelloO2Durum.Text = o2Aktif ? $"🎯 SIRA SENDE • 🔥 {_duelloSeri2}" : $"⏳ BEKLİYOR • 🔥 {_duelloSeri2}";
    }

    private async Task KupaEkraniniAcAsync()
    {
        string kazananMetni;
        string sesMetni;
        int kazananNo = 0; // 1: O1, 2: O2, 0: Berabere
        bool sureIleKazandi = false;

        // Önce puan, puanlar eşitse toplam süre (daha hızlı olan), o da eşitse en iyi seri
        if (_duelloPuan1 > _duelloPuan2)
        {
            kazananNo = 1;
        }
        else if (_duelloPuan2 > _duelloPuan1)
        {
            kazananNo = 2;
        }
        else if (Math.Abs(_duelloToplamSure1 - _duelloToplamSure2) > 0.05)
        {
            kazananNo = _duelloToplamSure1 < _duelloToplamSure2 ? 1 : 2;
            sureIleKazandi = true;
        }
        else if (_duelloEnIyiSeri1 != _duelloEnIyiSeri2)
        {
            kazananNo = _duelloEnIyiSeri1 > _duelloEnIyiSeri2 ? 1 : 2;
        }

        if (kazananNo == 1)
        {
            lblKupaIkon.Text = "🏆";
            lblKupaBaslik.Text = sureIleKazandi ? "⚡ SÜRE AVANTAJIYLA ŞAMPİYON ⚡" : "🎊 TURNUVA ŞAMPİYONU 🎊";
            kazananMetni = $"{_duelloOyuncu1.ToUpper(TurkceKultur)} KAZANDI!";
            sesMetni = sureIleKazandi
                ? $"Puanlar eşit! Daha kısa sürede tamamlayan {_duelloOyuncu1} kupayı kazandı. Tebrikler!"
                : $"Turnuva bitti! Şampiyon {_duelloOyuncu1}! {_duelloPuan1} puanla kupayı kazandı. Tebrikler!";
            brdKupaO1.Stroke = new SolidColorBrush(Color.FromArgb("#FACC15"));
            brdKupaO1.StrokeThickness = 4;
            brdKupaO2.Stroke = new SolidColorBrush(Color.FromArgb("#FBCFE8"));
            brdKupaO2.StrokeThickness = 2;
        }
        else if (kazananNo == 2)
        {
            lblKupaIkon.Text = "🏆";
            lblKupaBaslik.Text = sureIleKazandi ? "⚡ SÜRE AVANTAJIYLA ŞAMPİYON ⚡" : "🎊 TURNUVA ŞAMPİYONU 🎊";
            kazananMetni = $"{_duelloOyuncu2.ToUpper(TurkceKultur)} KAZANDI!";
            sesMetni = sureIleKazandi
                ? $"Puanlar eşit! Daha kısa sürede tamamlayan {_duelloOyuncu2} kupayı kazandı. Tebrikler!"
                : $"Turnuva bitti! Şampiyon {_duelloOyuncu2}! {_duelloPuan2} puanla kupayı kazandı. Tebrikler!";
            brdKupaO2.Stroke = new SolidColorBrush(Color.FromArgb("#FACC15"));
            brdKupaO2.StrokeThickness = 4;
            brdKupaO1.Stroke = new SolidColorBrush(Color.FromArgb("#BAE6FD"));
            brdKupaO1.StrokeThickness = 2;
        }
        else
        {
            lblKupaIkon.Text = "🤝";
            lblKupaBaslik.Text = "✨ EŞİTLİK BOZULMADI ✨";
            kazananMetni = "BERABERE BİTTİ!";
            sesMetni = $"Turnuva berabere bitti! Her iki oyuncu da {_duelloPuan1} puan topladı.";
            brdKupaO1.Stroke = new SolidColorBrush(Color.FromArgb("#FACC15"));
            brdKupaO1.StrokeThickness = 3;
            brdKupaO2.Stroke = new SolidColorBrush(Color.FromArgb("#FACC15"));
            brdKupaO2.StrokeThickness = 3;
        }

        lblKupaKazanan.Text = kazananMetni;
        lblKupaAltBilgi.Text = $"{DuelloToplamTur} Turluk • {ZorlukAdiAl()} Mod ({_kutuSayisi} Kutu / {_toplamSure} sn)";

        lblKupaO1Ad.Text = $"🔵 {_duelloOyuncu1}";
        lblKupaO1Puan.Text = $"{_duelloPuan1} p";
        lblKupaO1Detay.Text = $"⏱️ {_duelloToplamSure1:F1} sn • En İyi Seri: {_duelloEnIyiSeri1}";

        lblKupaO2Ad.Text = $"🔴 {_duelloOyuncu2}";
        lblKupaO2Puan.Text = $"{_duelloPuan2} p";
        lblKupaO2Detay.Text = $"⏱️ {_duelloToplamSure2:F1} sn • En İyi Seri: {_duelloEnIyiSeri2}";

        BindableLayout.SetItemsSource(lstDuelloTurlari, _duelloTurlari.ToList());

        brdKupaKarti.Scale = 0.80;
        pnlKupaEkrani.Opacity = 0;
        pnlKupaEkrani.IsVisible = true;

        SesliOku(sesMetni);

        await Task.WhenAll(
            pnlKupaEkrani.FadeToAsync(1.0, 260, Easing.CubicOut),
            brdKupaKarti.ScaleToAsync(1.0, 300, Easing.SpringOut));

        await lblKupaIkon.ScaleToAsync(1.25, 160, Easing.CubicOut);
        await lblKupaIkon.RotateToAsync(12, 90);
        await lblKupaIkon.RotateToAsync(-12, 90);
        await lblKupaIkon.RotateToAsync(0, 90);
        await lblKupaIkon.ScaleToAsync(1.0, 160, Easing.CubicIn);
    }

    private async void BtnRovans_Clicked(object? sender, EventArgs e)
    {
        pnlKupaEkrani.IsVisible = false;
        await DuelloBaslatAsync();
    }

    private void BtnKupaKapat_Clicked(object? sender, EventArgs e)
    {
        pnlKupaEkrani.IsVisible = false;
        DurumGuncelle(
            "🏆 Turnuva tamamlandı! Rövanş için tekrar DÜELLO butonuna basabilirsin.",
            "#E0F2FE", "#38BDF8", "#0C4A6E");
    }

    private void DuelloGecisiniIptalEt()
    {
        var mevcut = _duelloGecisCts;
        _duelloGecisCts = null;
        if (mevcut is null) return;

        try
        {
            mevcut.Cancel();
            mevcut.Dispose();
        }
        catch
        {
            // İptal hataları yoksayılır
        }
    }

    #endregion

    #region Klasik Mod Skor Kaydı, Süreye Göre Eşitlik Sıralaması ve Sıfırlama

    /// <summary>
    /// Oyuncu listede varsa adını tekrar eklemeden önceki puanına ekleme yapmaz, o turdaki yeni puanını yazar ve serisini günceller.
    /// </summary>
    private OyunSonucu OyuncuSkorunuKaydet(int turPuani, int denemeSayisi, string tahminDurumu, double gecenSure, bool tekteBildiMi)
    {
        var mevcut = OyuncuBul(_aktifOyuncu);

        if (mevcut is null)
        {
            int baslangicSerisi = tekteBildiMi ? 1 : 0;
            mevcut = new OyunSonucu
            {
                OyuncuAdi = _aktifOyuncu,
                Puan = turPuani,
                OyunSayisi = 1,
                GuncelSeri = baslangicSerisi,
                EnYuksekSeri = baslangicSerisi,
                SonTurPuani = turPuani,
                DenemeSayisi = denemeSayisi,
                TahminDurumu = tahminDurumu,
                ZorlukAdi = ZorlukAdiAl(),
                GecenSure = gecenSure
            };
            _sonuclar.Add(mevcut);
        }
        else
        {
            mevcut.Puan = turPuani;
            mevcut.OyunSayisi++;
            mevcut.SonTurPuani = turPuani;
            mevcut.DenemeSayisi = denemeSayisi;
            mevcut.TahminDurumu = tahminDurumu;
            mevcut.ZorlukAdi = ZorlukAdiAl();
            mevcut.GecenSure = gecenSure;

            if (tekteBildiMi)
            {
                mevcut.GuncelSeri++;
                if (mevcut.GuncelSeri > mevcut.EnYuksekSeri)
                    mevcut.EnYuksekSeri = mevcut.GuncelSeri;
            }
            else
            {
                mevcut.GuncelSeri = 0;
            }
        }

        return mevcut;
    }

    private OyunSonucu? OyuncuBul(string ad)
    {
        return _sonuclar.FirstOrDefault(s =>
            TurkceKultur.CompareInfo.Compare(s.OyuncuAdi, ad, CompareOptions.IgnoreCase) == 0);
    }

    private async void BtnSonuclar_Clicked(object? sender, EventArgs e)
    {
        if (_duelloModu && _duelloTurlari.Count > 0 && !_duelloAktif)
        {
            await KupaEkraniniAcAsync();
            return;
        }

        if (_sonuclar.Count == 0)
        {
            SesliOku("Henüz tamamlanan bir klasik oyun bulunmuyor.");
            await DisplayAlertAsync("Sonuç Yok", "Sıfırlamadan sonra henüz tamamlanan bir oyun bulunmuyor.", "Tamam");
            return;
        }

        SonuclariYenile();
        pnlSonuclar.IsVisible = true;

        // Puana göre azalan; aynı puan alanlar süreye göre artan (en hızlı üstte)
        var lider = _sonuclar
            .OrderByDescending(s => s.Puan)
            .ThenBy(s => s.GecenSure)
            .ThenByDescending(s => s.EnYuksekSeri)
            .First();

        SesliOku($"Sonuçlar açıldı. Lider {lider.OyuncuAdi}, {lider.Puan} puan.");
    }

    private void SonuclariYenile()
    {
        if (_sonuclar.Count == 0) return;

        // Önce puana göre yüksekten düşüğe, aynı puanda geçen süreye göre en hızlıdan en yavaşa sırala
        var siraliListe = _sonuclar
            .OrderByDescending(s => s.Puan)
            .ThenBy(s => s.GecenSure)
            .ThenByDescending(s => s.EnYuksekSeri)
            .Select((s, index) => new OyunSonucu
            {
                OyuncuAdi = s.OyuncuAdi,
                Puan = s.Puan,
                OyunSayisi = s.OyunSayisi,
                GuncelSeri = s.GuncelSeri,
                EnYuksekSeri = s.EnYuksekSeri,
                SonTurPuani = s.SonTurPuani,
                DenemeSayisi = s.DenemeSayisi,
                TahminDurumu = s.TahminDurumu,
                ZorlukAdi = s.ZorlukAdi,
                GecenSure = s.GecenSure,
                SiraRozeti = index switch
                {
                    0 => "🥇",
                    1 => "🥈",
                    2 => "🥉",
                    _ => $"{index + 1}."
                }
            })
            .ToList();

        lblKlasikListe.Text = string.Join("   |   ", siraliListe.Select(s => s.KisaOzet));
        BindableLayout.SetItemsSource(lstLiderlik, siraliListe);

        int toplamTur = _sonuclar.Sum(s => s.OyunSayisi);
        double ortalama = _sonuclar.Average(s => s.Puan);
        int enYuksek = _sonuclar.Max(s => s.Puan);
        int enUzunSeri = _sonuclar.Max(s => s.EnYuksekSeri);

        lblIstatistik.Text = $"👥 Oyuncu: {_sonuclar.Count}  •  🎮 Tur: {toplamTur}  •  🏆 En Yüksek: {enYuksek} p  •  🔥 En İyi Seri: {enUzunSeri}  •  ⏱️ Eşitlikte En Hızlı Üstte";
    }

    private void AktifOyunuDurdur()
    {
        _timer?.Stop();
        _turKronometresi.Stop();
        DuelloGecisiniIptalEt();
        _oyunAktif = false;
        _aktifTahmin = 0;
        _yapilanTahminler.Clear();
        _acilanKutular.Clear();
        _denemeSayisi = 0;
        _kalanSure = _toplamSure;
        SureGostergesiniGuncelle();
    }

    private void BtnSifirla_Clicked(object? sender, EventArgs e)
    {
        AktifOyunuDurdur();

        _sonuclar.Clear();
        _duelloAktif = false;
        _duelloTurlari.Clear();
        _duelloPuan1 = 0;
        _duelloPuan2 = 0;
        _duelloSeri1 = 0;
        _duelloSeri2 = 0;
        _duelloEnIyiSeri1 = 0;
        _duelloEnIyiSeri2 = 0;
        _duelloToplamSure1 = 0;
        _duelloToplamSure2 = 0;

        txtOyuncuAdi.Text = string.Empty;
        txtOyuncu1.Text = string.Empty;
        txtOyuncu2.Text = string.Empty;
        lblSeri.Text = "🔥 Seri: 0";

        pnlSonuclar.IsVisible = false;
        pnlDuelloSkor.IsVisible = false;
        pnlKupaEkrani.IsVisible = false;
        BindableLayout.SetItemsSource(lstLiderlik, Array.Empty<OyunSonucu>());
        BindableLayout.SetItemsSource(lstDuelloTurlari, Array.Empty<DuelloTurKaydi>());

        TahtayiHazirla();
        DurumGuncelle(
            "🔄 Tüm sonuçlar ve oyun alanı sıfırlandı. Yeni bir oyuna başlayabilirsin!",
            "#E0F2FE", "#38BDF8", "#0C4A6E");

        SesliOku("Oyun ve tüm sonuçlar sıfırlandı.");
    }

    #endregion

    #region Sesli Okuma (Text-to-Speech)

    private void SesliOku(string metin)
    {
        if (!_sesAcik || string.IsNullOrWhiteSpace(metin)) return;
        _ = SesliOkuAsync(metin);
    }

    private async Task SesliOkuAsync(string metin)
    {
        CancellationTokenSource? yeniCts = null;
        try
        {
            SesliOkumayiDurdur();
            yeniCts = new CancellationTokenSource();
            _ttsCts = yeniCts;
            var token = yeniCts.Token;

            if (!_dilArandi)
            {
                _dilArandi = true;
                var diller = await TextToSpeech.Default.GetLocalesAsync();
                _turkceDil = diller.FirstOrDefault(l =>
                    l.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase));
            }

            token.ThrowIfCancellationRequested();

            var secenekler = new SpeechOptions
            {
                Locale = _turkceDil,
                Pitch = 1.0f,
                Volume = 1.0f
            };

            await TextToSpeech.Default.SpeakAsync(metin, secenekler, token);
        }
        catch (OperationCanceledException)
        {
            // Yeni bildirim geldiğinde önceki okuma güvenle iptal edilir
        }
        catch
        {
            // Cihazda sesli okuma motoru desteklenmiyorsa oyun kesintisiz devam eder
        }
        finally
        {
            if (ReferenceEquals(_ttsCts, yeniCts))
                _ttsCts = null;

            yeniCts?.Dispose();
        }
    }

    private void SesliOkumayiDurdur()
    {
        var mevcutCts = _ttsCts;
        _ttsCts = null;
        if (mevcutCts is null) return;

        try
        {
            mevcutCts.Cancel();
        }
        catch
        {
            // İptal sırasında oluşabilecek istisnalar yoksayılır
        }
    }

    #endregion

    #region Görsel Güncelleme, Canlı Renkler ve Animasyonlar

    private void SureGostergesiniGuncelle()
    {
        lblSure.Text = $"⏱️ {_kalanSure} sn";
        double oran = _toplamSure > 0 ? Math.Clamp((double)_kalanSure / _toplamSure, 0.0, 1.0) : 0.0;
        pbSure.Progress = oran;

        if (oran <= 0.35)
        {
            lblSure.TextColor = Color.FromArgb("#DC2626");
            brdSure.BackgroundColor = Color.FromArgb("#FEE2E2");
            brdSure.Stroke = new SolidColorBrush(Color.FromArgb("#EF4444"));
            pbSure.ProgressColor = Color.FromArgb("#FB7185");
        }
        else if (oran <= 0.60)
        {
            lblSure.TextColor = Color.FromArgb("#B45309");
            brdSure.BackgroundColor = Color.FromArgb("#FEF3C7");
            brdSure.Stroke = new SolidColorBrush(Color.FromArgb("#F59E0B"));
            pbSure.ProgressColor = Color.FromArgb("#FACC15");
        }
        else
        {
            lblSure.TextColor = Color.FromArgb("#0284C7");
            brdSure.BackgroundColor = Colors.White;
            brdSure.Stroke = new SolidColorBrush(Color.FromArgb("#38BDF8"));
            pbSure.ProgressColor = Color.FromArgb("#4ADE80");
        }
    }

    private void DurumGuncelle(string metin, string arkaPlanHex, string kenarlikHex, string yaziHex)
    {
        lblDurum.Text = metin;
        lblDurum.TextColor = Color.FromArgb(yaziHex);
        brdDurum.BackgroundColor = Color.FromArgb(arkaPlanHex);
        brdDurum.Stroke = new SolidColorBrush(Color.FromArgb(kenarlikHex));
        _ = DurumNabizAnimasyonu();
    }

    private void TahtayiHazirla()
    {
        foreach (var btn in _kutuButonlari)
        {
            btn.Scale = 1;
            btn.Rotation = 0;
            btn.TranslationX = 0;
        }

        KutuGorunumunuGuncelle();
        TahminGorunumunuGuncelle();
    }

    /// <summary>
    /// Dinamik kutuların canlı oyun renklerini ve tahmin seçildiğinde tek kutu kilidini yönetir.
    /// </summary>
    private void KutuGorunumunuGuncelle()
    {
        if (_aktifTahmin > 0)
        {
            lblKutuBaslik.Text = $"🎯 TAHMİN KİLİDİ AKTİF: YALNIZCA {_aktifTahmin}. KUTUYU AÇABİLİRSİN!";
            lblKutuBaslik.TextColor = Color.FromArgb("#92400E");
            brdKutuBaslik.BackgroundColor = Color.FromArgb("#FEF08A");
            brdKutuBaslik.Stroke = new SolidColorBrush(Color.FromArgb("#F59E0B"));
        }
        else
        {
            lblKutuBaslik.Text = $"🎁 {ZorlukAdiAl().ToUpper(TurkceKultur)} ARENA ({_kutuSayisi} KUTU • {PuanTablosuMetniAl()})";
            lblKutuBaslik.TextColor = Color.FromArgb("#4338CA");
            brdKutuBaslik.BackgroundColor = Color.FromArgb("#EEF2FF");
            brdKutuBaslik.Stroke = new SolidColorBrush(Color.FromArgb("#818CF8"));
        }

        for (int i = 0; i < _kutuButonlari.Count; i++)
        {
            int kutuNo = i + 1;
            var btn = _kutuButonlari[i];
            var (dolgu, kenarlik) = KutuRenkPaleti[i];

            if (!_oyunAktif && _acilanKutular.Count == 0)
            {
                btn.Text = $"🎁 {kutuNo}";
                btn.BackgroundColor = Color.FromArgb(dolgu);
                btn.BorderColor = Color.FromArgb(kenarlik);
                btn.TextColor = Colors.White;
                btn.Opacity = 0.95;
                btn.IsEnabled = true;
                continue;
            }

            if (_acilanKutular.Contains(kutuNo))
            {
                if (kutuNo == _bayrakKonumu)
                {
                    btn.Text = "🚩";
                    btn.BackgroundColor = Color.FromArgb("#22C55E");
                    btn.BorderColor = Color.FromArgb("#FEF08A");
                    btn.TextColor = Colors.White;
                    btn.Opacity = 1.0;
                }
                else
                {
                    btn.Text = "💥";
                    btn.BackgroundColor = Color.FromArgb("#FECDD3");
                    btn.BorderColor = Color.FromArgb("#F43F5E");
                    btn.TextColor = Color.FromArgb("#9F1239");
                    btn.Opacity = 0.78;
                }

                btn.IsEnabled = false;
                continue;
            }

            if (_aktifTahmin > 0)
            {
                if (kutuNo == _aktifTahmin)
                {
                    btn.Text = $"🎯 {kutuNo}";
                    btn.BackgroundColor = Color.FromArgb("#F59E0B");
                    btn.BorderColor = Color.FromArgb("#FEF08A");
                    btn.TextColor = Colors.White;
                    btn.Opacity = 1.0;
                    btn.IsEnabled = _oyunAktif;
                }
                else
                {
                    btn.Text = $"🔒 {kutuNo}";
                    btn.BackgroundColor = Color.FromArgb("#E2E8F0");
                    btn.BorderColor = Color.FromArgb("#94A3B8");
                    btn.TextColor = Color.FromArgb("#64748B");
                    btn.Opacity = 0.50;
                    btn.IsEnabled = false;
                }
            }
            else
            {
                btn.Text = $"🎁 {kutuNo}";
                btn.BackgroundColor = Color.FromArgb(dolgu);
                btn.BorderColor = Color.FromArgb(kenarlik);
                btn.TextColor = Colors.White;
                btn.Opacity = 1.0;
                btn.IsEnabled = _oyunAktif;
            }
        }
    }

    private void TahminGorunumunuGuncelle()
    {
        bool tahminHakkiBitti = _yapilanTahminler.Count >= MaxTahminHakki;

        if (_aktifTahmin > 0)
        {
            lblTahminBaslik.Text = $"🔒 {_aktifTahmin}. KUTU SEÇİLDİ — YUKARIDAN {_aktifTahmin}. KUTUYU AÇIN (1/1 Kullanıldı)";
        }
        else if (tahminHakkiBitti)
        {
            lblTahminBaslik.Text = "🔒 TEK TAHMİN HAKKI KULLANILDI (1/1 • Başka tahmin yapılamaz)";
        }
        else
        {
            lblTahminBaslik.Text = "🎯 TEK KULLANIMLIK TAHMİN HAKKI (0/1 • Doğru: +50 p | Yanlış: -50 p)";
        }

        for (int i = 0; i < _tahminButonlari.Count; i++)
        {
            int kutuNo = i + 1;
            var btn = _tahminButonlari[i];
            bool tahminEdildi = _yapilanTahminler.Contains(kutuNo);
            bool kutuAcildi = _acilanKutular.Contains(kutuNo);

            if (!_oyunAktif && _acilanKutular.Count == 0)
            {
                btn.Text = $"Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#7C3AED");
                btn.BorderColor = Color.FromArgb("#C4B5FD");
                btn.TextColor = Colors.White;
                btn.Opacity = 0.95;
                btn.IsEnabled = true;
                continue;
            }

            if (tahminEdildi && kutuAcildi && kutuNo != _bayrakKonumu)
            {
                btn.Text = $"❌ Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#EF4444");
                btn.BorderColor = Color.FromArgb("#FCA5A5");
                btn.TextColor = Colors.White;
                btn.Opacity = 0.85;
                btn.IsEnabled = false;
            }
            else if (tahminEdildi && _aktifTahmin == kutuNo)
            {
                btn.Text = $"🎯 Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#F59E0B");
                btn.BorderColor = Color.FromArgb("#FEF08A");
                btn.TextColor = Colors.White;
                btn.Opacity = 1.0;
                btn.IsEnabled = false;
            }
            else if (tahminEdildi)
            {
                btn.Text = $"✓ Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#D97706");
                btn.BorderColor = Color.FromArgb("#FDE047");
                btn.TextColor = Colors.White;
                btn.Opacity = 0.9;
                btn.IsEnabled = false;
            }
            else if (kutuAcildi || _aktifTahmin > 0 || tahminHakkiBitti)
            {
                // Kutu açıldıysa, aktif tahmin bekleniyorsa veya 1 tahmin hakkı kullanıldıysa diğer tüm tahminler kilitlenir
                btn.Text = $"Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#E2E8F0");
                btn.BorderColor = Color.FromArgb("#CBD5E1");
                btn.TextColor = Color.FromArgb("#94A3B8");
                btn.Opacity = 0.50;
                btn.IsEnabled = false;
            }
            else
            {
                btn.Text = $"Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#7C3AED");
                btn.BorderColor = Color.FromArgb("#C4B5FD");
                btn.TextColor = Colors.White;
                btn.Opacity = 1.0;
                btn.IsEnabled = _oyunAktif;
            }
        }
    }

    private void TahminSonuclariniGoster()
    {
        for (int i = 0; i < _tahminButonlari.Count; i++)
        {
            int kutuNo = i + 1;
            var btn = _tahminButonlari[i];
            if (!_yapilanTahminler.Contains(kutuNo)) continue;

            btn.Opacity = 1.0;
            if (kutuNo == _bayrakKonumu)
            {
                btn.Text = $"✅ Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#22C55E");
                btn.BorderColor = Color.FromArgb("#BBF7D0");
                btn.TextColor = Colors.White;
            }
            else
            {
                btn.Text = $"❌ Tahmin {kutuNo}";
                btn.BackgroundColor = Color.FromArgb("#EF4444");
                btn.BorderColor = Color.FromArgb("#FCA5A5");
                btn.TextColor = Colors.White;
            }
        }
    }

    private void TahminButonlariniKilitle()
    {
        foreach (var btn in _tahminButonlari)
            btn.IsEnabled = false;
    }

    private void TumOyunButonlariniKilitle()
    {
        foreach (var btn in _kutuButonlari)
            btn.IsEnabled = false;

        TahminButonlariniKilitle();
    }

    private void BayragiAc()
    {
        if (_bayrakKonumu >= 1 && _bayrakKonumu <= _kutuButonlari.Count)
        {
            var bayrakButonu = _kutuButonlari[_bayrakKonumu - 1];
            bayrakButonu.Text = "🚩";
            bayrakButonu.Opacity = 1.0;
            bayrakButonu.BackgroundColor = Color.FromArgb("#22C55E");
            bayrakButonu.BorderColor = Color.FromArgb("#FEF08A");
            bayrakButonu.TextColor = Colors.White;
        }
    }

    private async Task KutuGirisDalgasiAnimasyonu()
    {
        foreach (var btn in _kutuButonlari)
        {
            _ = KutuGirisAnimasyonu(btn);
            await Task.Delay(35);
        }
    }

    private async Task KutuGirisAnimasyonu(Button buton)
    {
        await buton.ScaleToAsync(1.10, 90, Easing.CubicOut);
        await buton.ScaleToAsync(1.0, 90, Easing.CubicIn);
    }

    private async Task HedefKutuAnimasyonu(Button buton)
    {
        await buton.ScaleToAsync(1.14, 110, Easing.CubicOut);
        await buton.ScaleToAsync(1.02, 90, Easing.CubicInOut);
        await buton.ScaleToAsync(1.09, 90, Easing.CubicOut);
        await buton.ScaleToAsync(1.0, 100, Easing.CubicIn);
    }

    private async Task DurumNabizAnimasyonu()
    {
        await brdDurum.ScaleToAsync(1.02, 80, Easing.CubicOut);
        await brdDurum.ScaleToAsync(1.0, 80, Easing.CubicIn);
    }

    private async Task DogruKutuAnimasyonu(Button buton)
    {
        await buton.ScaleToAsync(1.22, 120, Easing.CubicOut);
        await buton.RotateToAsync(12, 70);
        await buton.RotateToAsync(-12, 70);
        await buton.RotateToAsync(6, 60);
        await buton.RotateToAsync(0, 60);
        await buton.ScaleToAsync(1.0, 120, Easing.CubicIn);
    }

    private async Task YanlisKutuAnimasyonu(Button buton)
    {
        await buton.TranslateToAsync(-9, 0, 45);
        await buton.TranslateToAsync(9, 0, 45);
        await buton.TranslateToAsync(-6, 0, 45);
        await buton.TranslateToAsync(6, 0, 45);
        await buton.TranslateToAsync(0, 0, 45);
    }

    #endregion
}
