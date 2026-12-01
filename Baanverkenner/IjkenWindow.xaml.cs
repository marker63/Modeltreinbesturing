using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using Baanverkenner.Kern;
using Microsoft.Win32;
using Modeltreinbesturing.Hardware;

namespace Baanverkenner;

/// <summary>
/// WAT: venster voor de snelheidsijking (Marco 29-11 09:19): de gebruiker kiest de blokken van een recht stuk baan, vult per sectie de lengte en de schaal
/// in, en de Baanverkenner meet per rijstap de snelheid van de loc. Alle logica zit in <see cref="Snelheidsijking"/> (Baanverkenner.Kern).
/// WAAROM: Modeltreinbesturing moet later weten hoe snel een loc bij elke stap rijdt, om op tijd af te remmen en netjes te stoppen.
/// De invoer wordt bewaard in ijken.json, het resultaat per loc in de map Ijking (naast de Baanverkenner-instellingen).
/// </summary>
public partial class IjkenWindow : Window
{
    private static readonly string Map = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Baanverkenner");
    private static readonly string InvoerPad = Path.Combine(Map, "ijken.json");
    /// <summary>Map met de ijkresultaten per loc (snelheidsijking_loc5408.json); Modeltreinbesturing kan die later inlezen.</summary>
    public static readonly string ResultaatMap = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Ijking");

    private readonly Func<IHardwareInterface?> _hw;
    private readonly Func<IKlok> _maakKlok;
    private readonly Func<Baankaart?> _kaart;
    private readonly Func<bool> _verkenningBezig;
    private readonly Action<bool> _meldBezig;
    private readonly ObservableCollection<IjkSectie> _secties = new();
    private CancellationTokenSource? _cts;
    private IjkResultaat? _resultaat;
    private bool _bezig;

    /// <summary>BUG #455: de instellingen en de bewaarde verkenning (module 2) voor de meetrit; null = niet beschikbaar (met reden).</summary>
    private readonly Func<(VerkenInstellingen Ins, VerkenStatus Status)?>? _meetGegevens;
    private readonly Func<string, string, Task<bool>>? _vraag;
    private SectieMetingResultaat? _sectieResultaat;

    public IjkenWindow(Func<IHardwareInterface?> hw, Func<IKlok> maakKlok, Func<Baankaart?> kaart, int locAdres, int stappen, string blokken,
                       Func<bool> verkenningBezig, Action<bool> meldBezig,
                       Func<(VerkenInstellingen Ins, VerkenStatus Status)?>? meetGegevens = null, Func<string, string, Task<bool>>? vraag = null)
    {
        InitializeComponent();
        _hw = hw; _maakKlok = maakKlok; _kaart = kaart; _verkenningBezig = verkenningBezig; _meldBezig = meldBezig;
        _meetGegevens = meetGegevens; _vraag = vraag;
        StappenCombo.ItemsSource = new[] { 14, 28, 126 };
        SectieGrid.ItemsSource = _secties;

        // WAT: de vorige invoer terugzetten; anders de standaardwaarden (schaal 1:87, vanaf stap 14 steeds sneller).
        var ins = LeesInvoer() ?? new IjkInstellingen { Blokken = blokken };
        AdresBox.Text = locAdres > 0 ? locAdres.ToString() : "";
        StappenCombo.SelectedItem = stappen is 14 or 28 or 126 ? stappen : 28;
        SchaalBox.Text = ins.Schaal.ToString();
        BlokkenBox.Text = ins.Blokken;
        MeetStappenBox.Text = ins.Stappen.Length > 0 ? ins.Stappen : StandaardStappen(stappen);
        BeginStapBox.Text = ins.BeginStap.ToString();
        MinKmhBox.Text = ins.MinKmh.ToString(System.Globalization.CultureInfo.InvariantCulture);
        StapGrootteBox.Text = ins.StapGrootte.ToString();
        AutomatischCheck.IsChecked = ins.Automatisch;
        Automatisch_Gewijzigd(this, new RoutedEventArgs());
        RittenBox.Text = ins.RittenPerStap.ToString();
        KruipBox.Text = ins.Kruipstap.ToString();
        AnaloogOmgekeerdBox.Text = ins.AnaloogOmgekeerdeBlokken ?? "";
        AnaloogLichtCheck.IsChecked = ins.AnaloogLicht;
        SnelStoppenCheck.IsChecked = ins.SnelStoppen;   // BUG #476
        if (ins.Analoog) AnaloogRadio.IsChecked = true; else DigitaalRadio.IsChecked = true;
        LocSoort_Gewijzigd(this, new RoutedEventArgs());
        foreach (var s in ins.Secties) _secties.Add(s);
    }

    /// <summary>WAT: analoge loc gekozen of niet. Bij analoog: geen decoderstappen (altijd 1-63), het adres is het locnummer, en de analoge instellingen
    /// zijn te zien. Staat de beginstap nog op een DCC-standaard, dan wordt die 24 en de stapgrootte 4 (een analoge loc rijdt pas vanaf stap 10-20).</summary>
    private void LocSoort_Gewijzigd(object sender, RoutedEventArgs e)
    {
        if (AnaloogOmgekeerdBox is null || StappenCombo is null || BeginStapBox is null) return;   // tijdens het opbouwen van het venster
        bool analoog = AnaloogRadio.IsChecked == true;
        StappenCombo.IsEnabled = !analoog;
        AdresLabel.Text = analoog ? "Locnummer" : "Decoderadres";
        var zicht = analoog ? Visibility.Visible : Visibility.Collapsed;
        AnaloogOmgekeerdBox.Visibility = zicht; AnaloogOmgekeerdLabel.Visibility = zicht; AnaloogLichtCheck.Visibility = zicht; AnaloogUitleg.Visibility = zicht;
        // Marco 30-11 10:53: "waarom doe je steeds maar 1 van de 4 stappen, het zou mooier zijn als je alle stappen doet": bij analoog standaard elke stap
        // (stapgrootte 1). De oude standaard 24 per 4 (versie #460) wordt meteen omgezet naar per 1.
        if (analoog && BeginStapBox.Text is "6" or "27" or "3" or "") { BeginStapBox.Text = "24"; StapGrootteBox.Text = "1"; }
        if (analoog && BeginStapBox.Text == "24" && StapGrootteBox.Text == "4") StapGrootteBox.Text = "1";
        if (!analoog && BeginStapBox.Text == "24" && StapGrootteBox.Text is "4" or "1") StappenCombo_SelectionChanged(this, null!);
        if (analoog && MeetStappenBox.Text is "14-28" or "63-126" or "7-14" or "") MeetStappenBox.Text = "16-63";
    }

    /// <summary>WAT: standaard vanaf de middelste rijstap steeds sneller (28 stappen: 14-28; 126 stappen: 63-126; 14 stappen: 7-14).</summary>
    private static string StandaardStappen(int stappen) => stappen switch { 126 => "63-126", 14 => "7-14", _ => "14-28" };

    /// <summary>WAT: bij 'Automatisch' gelden beginstap, ondergrens en stapgrootte; anders de eigen lijst met rijstappen.</summary>
    private void Automatisch_Gewijzigd(object sender, RoutedEventArgs e)
    {
        if (BeginStapBox is null || MeetStappenBox is null) return;   // tijdens het opbouwen van het venster
        bool auto = AutomatischCheck.IsChecked == true;
        BeginStapBox.IsEnabled = auto; MinKmhBox.IsEnabled = auto; StapGrootteBox.IsEnabled = auto;
        MeetStappenBox.IsEnabled = !auto;
    }

    private void StappenCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // Beginstap en stapgrootte meeschalen met het aantal rijstappen (28: stap 6 per 1; 126: stap 27 per 4; 14: stap 3 per 1), als de standaard nog staat.
        if (StappenCombo.SelectedItem is int st0 && BeginStapBox is not null && BeginStapBox.Text is "6" or "27" or "3" or "24" or "")
        {
            BeginStapBox.Text = st0 switch { 126 => "27", 14 => "3", _ => "6" };
            StapGrootteBox.Text = st0 == 126 ? "4" : "1";
        }
        // Alleen de standaard aanpassen als de gebruiker nog een standaard heeft staan.
        if (StappenCombo.SelectedItem is int st && MeetStappenBox.Text is "14-28" or "63-126" or "7-14" or "") MeetStappenBox.Text = StandaardStappen(st);
    }

    private static IjkInstellingen? LeesInvoer()
    {
        try { return File.Exists(InvoerPad) ? JsonSerializer.Deserialize<IjkInstellingen>(File.ReadAllText(InvoerPad)) : null; }
        catch { return null; }
    }

    private void BewaarInvoer(IjkInstellingen ins)
    {
        try { Directory.CreateDirectory(Map); File.WriteAllText(InvoerPad, JsonSerializer.Serialize(ins, new JsonSerializerOptions { WriteIndented = true })); }
        catch { /* niet erg: dan moet de gebruiker het de volgende keer opnieuw invullen */ }
    }

    private static int Geheel(string tekst, string naam, int min, int max)
    {
        if (!int.TryParse(tekst.Trim(), out int v) || v < min || v > max) throw new FormatException($"{naam}: vul een getal in van {min} t/m {max}.");
        return v;
    }

    private IjkInstellingen LeesInstellingen()
    {
        SectieGrid.CommitEdit(); SectieGrid.CommitEdit();
        double minKmh = double.TryParse(MinKmhBox.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mk) ? mk : -1;
        if (minKmh < 0 || minKmh > 300) throw new FormatException("Ondergrens: vul een snelheid in van 0 t/m 300 km/u.");
        return new IjkInstellingen
        {
            Blokken = BlokkenBox.Text.Trim(),
            Schaal = Geheel(SchaalBox.Text, "Schaal", 1, 1000),
            Stappen = MeetStappenBox.Text.Trim(),
            Automatisch = AutomatischCheck.IsChecked == true,
            BeginStap = Geheel(BeginStapBox.Text, "Beginstap", 1, 126),
            MinKmh = minKmh,
            StapGrootte = Geheel(StapGrootteBox.Text, "Stapgrootte", 1, 126),
            RittenPerStap = Geheel(RittenBox.Text, "Ritten per stap", 1, 10),
            Kruipstap = Geheel(KruipBox.Text, "Kruipstap", 1, 126),
            Analoog = AnaloogRadio.IsChecked == true,
            AnaloogOmgekeerdeBlokken = AnaloogOmgekeerdBox.Text.Trim(),
            AnaloogLicht = AnaloogLichtCheck.IsChecked == true,
            SnelStoppen = SnelStoppenCheck.IsChecked == true,   // BUG #476
            Secties = _secties.Where(s => s.Melder > 0).Select(s => new IjkSectie { Melder = s.Melder, Blok = s.Blok, LengteCm = s.LengteCm }).ToList()
        };
    }

    /// <summary>WAT: stelt de secties voor uit de baankaart (melders in de gekozen blokken, in rijvolgorde). Bekende lengtes blijven staan.</summary>
    private void Ophalen_Click(object sender, RoutedEventArgs e)
    {
        var kaart = _kaart();
        if (kaart is null) { MessageBox.Show(this, "Er is nog geen baankaart (eerst een verkenning doen of hervatten).", "Geen baankaart", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var blokken = new VerkenInstellingen { DinamoBlokken = BlokkenBox.Text }.DinamoBlokLijst();
        if (blokken.Count == 0) { MessageBox.Show(this, "Vul eerst de blokken van het ijktraject in, bijv. 10-12.", "Geen blokken", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var (voorstel, reden) = IjkInstellingen.VoorstelUitKaart(kaart, blokken);
        if (voorstel is null) { MessageBox.Show(this, reden, "Secties ophalen", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var oud = _secties.Where(s => s.Melder > 0).ToDictionary(s => s.Melder, s => s.LengteCm);
        _secties.Clear();
        foreach (var s in voorstel) { if (oud.TryGetValue(s.Melder, out var l)) s.LengteCm = l; _secties.Add(s); }
    }

    private void Verplaats(int richting)
    {
        if (SectieGrid.SelectedItem is not IjkSectie s) return;
        int i = _secties.IndexOf(s), j = i + richting;
        if (i < 0 || j < 0 || j >= _secties.Count) return;
        _secties.Move(i, j);
        SectieGrid.SelectedItem = s;
    }

    private void Omhoog_Click(object sender, RoutedEventArgs e) => Verplaats(-1);
    private void Omlaag_Click(object sender, RoutedEventArgs e) => Verplaats(+1);
    private void Omdraaien_Click(object sender, RoutedEventArgs e)
    {
        var l = _secties.Reverse().ToList();
        _secties.Clear();
        foreach (var s in l) _secties.Add(s);
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        var hw = _hw();
        if (hw is null || !hw.Verbonden) { MessageBox.Show(this, "Eerst verbinden in het hoofdscherm (1. Verbinding).", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (_verkenningBezig()) { MessageBox.Show(this, "Er loopt een verkenning of controle. Stop die eerst.", "Verkenning bezig", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        IjkInstellingen ins;
        int adres, stappen;
        try
        {
            ins = LeesInstellingen();
            adres = Geheel(AdresBox.Text, ins.Analoog ? "Locnummer" : "Decoderadres", 1, 10239);
            stappen = ins.Analoog ? 63 : StappenCombo.SelectedItem is int st ? st : 28;
            if (ins.Analoog && !hw.OndersteuntAnaloog) throw new FormatException("Deze centrale kan geen analoge rijspanning op een blok zetten (alleen Dinamo).");
            if (ins.Kruipstap > stappen) throw new FormatException($"De kruipstap is hoger dan het aantal rijstappen ({stappen}).");
            if (ins.Controleer(stappen) is string fout) throw new FormatException(fout);
            if (hw.LocCommandoVereistBlok && ins.Secties.Any(s => s.Blok <= 0)) throw new FormatException("Vul bij elke sectie het Dinamo-blok in (of gebruik 'Secties ophalen uit de baankaart').");
        }
        catch (FormatException ex) { MessageBox.Show(this, ex.Message, "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        BewaarInvoer(ins);
        // WAT (analoog): bevestigen dat er geen andere loc op het traject staat. WAAROM (Marco 29-11 18:32): in één blok nooit twee locs; een DCC-loc op een blok
        // met analoge spanning zou gaan rijden of brommen. De Baanverkenner weet niet waar andere locs staan.
        if (ins.Analoog)
        {
            var blokken = ins.Secties.Select(x => x.Blok).Where(b => b > 0).Distinct().OrderBy(b => b);
            if (MessageBox.Show(this, $"De blokken {string.Join(", ", blokken)} krijgen analoge rijspanning.{Environment.NewLine}{Environment.NewLine}Staat de analoge loc op het ijktraject, en staat er GEEN andere loc (ook geen DCC-loc) op deze blokken?",
                    "Analoge loc ijken", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }

        var klok = _maakKlok();
        var log = new VerkenLog(klok);
        LogBox.Clear();
        log.NieuweRegel += r => Dispatcher.InvokeAsync(() => { LogBox.AppendText($"{r.Tijd:HH:mm:ss}  {r.Tekst}{Environment.NewLine}"); LogBox.ScrollToEnd(); });
        var ijking = new Snelheidsijking(hw, klok, log, adres, stappen, ins);
        ijking.Bijgewerkt += r => Dispatcher.InvokeAsync(() => ResultaatBox.Text = r.AlsTekst());
        _cts = new CancellationTokenSource();
        ZetBezig(true);
        try
        {
            _resultaat = await Task.Run(() => ijking.VoerUit(_cts.Token));
        }
        catch (OperationCanceledException) { _resultaat = ijking.Resultaat; }
        catch (Exception ex)
        {
            _resultaat = ijking.Resultaat;
            _resultaat.Opmerkingen.Add("Gestopt: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Ijking gestopt", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { ZetBezig(false); }
        ResultaatBox.Text = _resultaat.AlsTekst();
        BewaarResultaat(_resultaat);
    }

    /// <summary>WAT: het resultaat automatisch bewaren (JSON voor Modeltreinbesturing, tekst om te lezen) in de map Ijking.</summary>
    private void BewaarResultaat(IjkResultaat r)
    {
        try
        {
            Directory.CreateDirectory(ResultaatMap);
            string basis = Path.Combine(ResultaatMap, $"snelheidsijking_loc{r.LocAdres}");
            // het logboek altijd bewaren (ook als er niets gemeten is), zodat een mislukte ijking achteraf te analyseren is
            File.WriteAllText(basis + $"_{r.Datum:yyyy-MM-dd_HHmm}_logboek.txt", LogBox.Text);
            if (r.Stappen.Count == 0) { BewaardTekst.Text = $"Logboek bewaard in {ResultaatMap}"; return; }
            // BUG #471: een eerder gemeten treinlengte blijft bewaard als de loc opnieuw geijkt wordt
            if (r.TreinlengteCm is null && File.Exists(basis + ".json"))
                try { if (IjkResultaat.VanJson(File.ReadAllText(basis + ".json")) is { TreinlengteCm: double tl } oud) { r.TreinlengteCm = tl; r.TreinlengteBron = oud.TreinlengteBron; } } catch { }
            File.WriteAllText(basis + ".json", r.AlsJson());
            File.WriteAllText(basis + $"_{r.Datum:yyyy-MM-dd_HHmm}.txt", r.AlsTekst());
            BewaardTekst.Text = $"Bewaard in {ResultaatMap}";
        }
        catch (Exception ex) { BewaardTekst.Text = "Bewaren mislukt: " + ex.Message; }
    }

    // ================================================================ BUG #455: sectielengtes

    /// <summary>WAT: het laatst bewaarde ijkresultaat van de loc in het adresveld (map Ijking), of null met een melding.</summary>
    private IjkResultaat? LeesIjking()
    {
        if (!int.TryParse(AdresBox.Text.Trim(), out int adres) || adres <= 0) { MessageBox.Show(this, "Vul eerst het decoderadres van de geijkte loc in.", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Information); return null; }
        string pad = Path.Combine(ResultaatMap, $"snelheidsijking_loc{adres}.json");
        try
        {
            if (File.Exists(pad) && IjkResultaat.VanJson(File.ReadAllText(pad)) is { Stappen.Count: > 0 } r) return r;
        }
        catch (Exception ex) { MessageBox.Show(this, $"{pad} is niet te lezen: {ex.Message}", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Warning); return null; }
        MessageBox.Show(this, $"Geen ijkresultaat gevonden voor loc {adres} ({pad}). Eerst de loc ijken.", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Information);
        return null;
    }

    /// <summary>WAT: de meetrit (zie BaanVerkenner2.MeetSectielengtes455). Gebruikt de bewaarde verkenning; die wordt niet veranderd of opgeslagen.</summary>
    private async void Meetrit_Click(object sender, RoutedEventArgs e)
    {
        var hw = _hw();
        if (hw is null || !hw.Verbonden) { MessageBox.Show(this, "Eerst verbinden in het hoofdscherm (1. Verbinding).", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (_verkenningBezig()) { MessageBox.Show(this, "Er loopt een verkenning of controle. Stop die eerst.", "Verkenning bezig", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var ijk = LeesIjking();
        if (ijk is null) return;
        if (ijk.Analoog) { MessageBox.Show(this, "De meetrit voor sectielengtes kan alleen met een DCC-loc (de verkenner stuurt decodercommando's). Gebruik de ijking van een DCC-loc, of de schatting uit een log.", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var g = _meetGegevens?.Invoke();
        if (g is not { } gegevens || gegevens.Status.Module2 is null)
        { MessageBox.Show(this, "Er is geen bewaarde verkenning met module 2. De meetrit gebruikt de wissels en routes van een (voltooide) verkenning.", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (!int.TryParse(MeetStapBox.Text.Trim(), out int stap) || stap < 1 || !int.TryParse(HerhalingenBox.Text.Trim(), out int herh) || herh < 1)
        { MessageBox.Show(this, "Vul een meetstap en het aantal herhalingen in (bijv. 8 en 3).", "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (Sectielengtes.Snelheid(ijk, stap, null) is null)
        { MessageBox.Show(this, $"Voor stap {stap} heeft de ijking van loc {ijk.LocAdres} geen snelheid. Kies een stap die gemeten is.", "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var klok = _maakKlok();
        var log = new VerkenLog(klok);
        LogBox.Clear();
        log.NieuweRegel += r => Dispatcher.InvokeAsync(() => { LogBox.AppendText($"{r.Tijd:HH:mm:ss}  {r.Tekst}{Environment.NewLine}"); LogBox.ScrollToEnd(); });
        gegevens.Ins.LocAdres = ijk.LocAdres;
        var v = new BaanVerkenner2(hw, gegevens.Ins, klok, log, _vraag ?? ((_, _) => Task.FromResult(false)), gegevens.Status);
        _cts = new CancellationTokenSource();
        ZetBezig(true);
        try { _sectieResultaat = await Task.Run(() => v.MeetSectielengtes455(ijk, stap, herh, _cts.Token)); }
        catch (OperationCanceledException) { log.Waarschuwing("Sectiemeting gestopt."); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Sectiemeting gestopt", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { ZetBezig(false); }
        ToonSectieResultaat(log);
    }

    /// <summary>WAT: snelle schatting zonder te rijden, uit een bewaard baanverkenner-log (zie Sectielengtes.UitLog).</summary>
    private void Schatting_Click(object sender, RoutedEventArgs e)
    {
        var ijk = LeesIjking();
        if (ijk is null) return;
        if (ijk.Analoog) { MessageBox.Show(this, "De schatting gebruikt de logs van de verkenner, en die rijdt met een DCC-loc. Kies de ijking van die DCC-loc.", "Sectielengtes", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var d = new OpenFileDialog { Filter = "Baanverkenner-log (baanverkenner-log_*.txt)|baanverkenner-log_*.txt|Tekstbestand (*.txt)|*.txt", Multiselect = true };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var doorgangen = d.FileNames.SelectMany(f => Sectielengtes.UitLog(File.ReadAllLines(f))).ToList();
            _sectieResultaat = Sectielengtes.Bereken(doorgangen, ijk, $"schatting uit {d.FileNames.Length} log(s)", DateTime.Now);
            _sectieResultaat.Opmerkingen.Insert(0, $"{doorgangen.Count} doorgangen op constante snelheid gevonden. De rijrichting van de decoder staat niet in het log: het gemiddelde van vooruit en achteruit uit de ijking is gebruikt.");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Schatting mislukt", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        ToonSectieResultaat(null);
    }

    /// <summary>WAT: het resultaat tonen en bewaren (map Ijking: sectielengtes_datum_tijd.txt en .json).</summary>
    private void ToonSectieResultaat(VerkenLog? log)
    {
        if (_sectieResultaat is null) return;
        ResultaatBox.Text = _sectieResultaat.AlsTekst();
        OvernemenKnop.IsEnabled = _sectieResultaat.Secties.Count > 0;
        try
        {
            Directory.CreateDirectory(ResultaatMap);
            string basis = Path.Combine(ResultaatMap, $"sectielengtes_{_sectieResultaat.Datum:yyyy-MM-dd_HHmm}");
            File.WriteAllText(basis + ".txt", _sectieResultaat.AlsTekst());
            File.WriteAllText(basis + ".json", _sectieResultaat.AlsJson());
            if (log is not null) File.WriteAllText(basis + "_logboek.txt", LogBox.Text);
            BewaardTekst.Text = $"Bewaard in {ResultaatMap}";
        }
        catch (Exception ex) { BewaardTekst.Text = "Bewaren mislukt: " + ex.Message; }
    }

    /// <summary>WAT: de gemeten lengtes in de sectielijst van het ijktraject zetten, pas nadat de gebruiker het overzicht heeft bevestigd.
    /// Per melder de meting met de meeste doorgangen. WAAROM (opdracht Marco): niets automatisch overnemen.</summary>
    private void Overnemen_Click(object sender, RoutedEventArgs e)
    {
        if (_sectieResultaat is null) return;
        var wijzigingen = new List<(IjkSectie S, double Nieuw)>();
        foreach (var s in _secties)
            if (_sectieResultaat.Secties.Where(x => x.Melder == s.Melder).OrderByDescending(x => x.Aantal).FirstOrDefault() is { } m && Math.Abs(m.LengteCm - s.LengteCm) >= 1)
                wijzigingen.Add((s, Math.Round(m.LengteCm)));
        if (wijzigingen.Count == 0) { MessageBox.Show(this, "Voor de secties van het ijktraject is niets nieuws gemeten.", "Overnemen", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        string tekst = string.Join(Environment.NewLine, wijzigingen.Select(w => $"melder {w.S.Melder}: {w.S.LengteCm:0} cm -> {w.Nieuw:0} cm"));
        if (MessageBox.Show(this, "Deze lengtes in het ijktraject zetten?" + Environment.NewLine + Environment.NewLine + tekst, "Overnemen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var (s, nieuw) in wijzigingen) s.LengteCm = nieuw;
        SectieGrid.Items.Refresh();
        try { BewaarInvoer(LeesInstellingen()); } catch { }
    }

    // ================================================================ BUG #471: treinlengte

    private TreinlengteResultaat? _lengteResultaat;

    /// <summary>WAT: de bekende sectielengtes voor methode 2: die van het ijktraject (door Marco gemeten), anders niets.</summary>
    private Dictionary<int, double> BekendeSectielengtes() =>
        _secties.Where(s => s.Melder > 0 && s.LengteCm > 0).GroupBy(s => s.Melder).ToDictionary(g => g.Key, g => g.First().LengteCm);

    /// <summary>WAT: de meetrit voor de treinlengte (zie BaanVerkenner2.MeetTreinlengte471). Zelfde voorwaarden als de meetrit voor sectielengtes.</summary>
    private async void LengteMeetrit_Click(object sender, RoutedEventArgs e)
    {
        var hw = _hw();
        if (hw is null || !hw.Verbonden) { MessageBox.Show(this, "Eerst verbinden in het hoofdscherm (1. Verbinding).", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (_verkenningBezig()) { MessageBox.Show(this, "Er loopt een verkenning of controle. Stop die eerst.", "Verkenning bezig", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var ijk = LeesIjking();
        if (ijk is null) return;
        if (ijk.Analoog) { MessageBox.Show(this, "De meetrit voor de treinlengte kan alleen met een DCC-loc (de verkenner stuurt decodercommando's).", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var g = _meetGegevens?.Invoke();
        if (g is not { } gegevens || gegevens.Status.Module2 is null)
        { MessageBox.Show(this, "Er is geen bewaarde verkenning met module 2. De meetrit gebruikt de wissels en routes van een (voltooide) verkenning.", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var stappen = new List<int>();
        foreach (var box in new[] { LengteStap1Box, LengteStap2Box })
            if (int.TryParse(box.Text.Trim(), out int st) && st > 0) stappen.Add(st);
        if (stappen.Count == 0 || !int.TryParse(LengteMetingenBox.Text.Trim(), out int aantal) || aantal < 1)
        { MessageBox.Show(this, "Vul minstens één stap in en het aantal metingen per stap (bijv. 8, 14 en 10). Stap 2 leeg = alleen op stap 1 (dan zonder correctie voor de vrijmeld-vertraging).", "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        foreach (var st in stappen)
            if (Sectielengtes.Snelheid(ijk, st, null) is null)
            { MessageBox.Show(this, $"Voor stap {st} heeft de ijking van loc {ijk.LocAdres} geen snelheid. Kies stappen die gemeten zijn.", "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        var klok = _maakKlok();
        var log = new VerkenLog(klok);
        LogBox.Clear();
        log.NieuweRegel += r => Dispatcher.InvokeAsync(() => { LogBox.AppendText($"{r.Tijd:HH:mm:ss}  {r.Tekst}{Environment.NewLine}"); LogBox.ScrollToEnd(); });
        gegevens.Ins.LocAdres = ijk.LocAdres;
        var v = new BaanVerkenner2(hw, gegevens.Ins, klok, log, _vraag ?? ((_, _) => Task.FromResult(false)), gegevens.Status);
        var lengtes = BekendeSectielengtes();
        _cts = new CancellationTokenSource();
        ZetBezig(true);
        try { _lengteResultaat = await Task.Run(() => v.MeetTreinlengte471(ijk, stappen, aantal, lengtes, _cts.Token)); }
        catch (OperationCanceledException) { log.Waarschuwing("Treinlengtemeting gestopt."); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Treinlengtemeting gestopt", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { ZetBezig(false); }
        ToonLengteResultaat(log);
    }

    /// <summary>WAT: snelle schatting zonder te rijden, uit een baanverkenner-log plus het hardwarelog van dezelfde sessie (zie Treinlengte.UitLogs).</summary>
    private void LengteSchatting_Click(object sender, RoutedEventArgs e)
    {
        var ijk = LeesIjking();
        if (ijk is null) return;
        if (ijk.Analoog) { MessageBox.Show(this, "De schatting gebruikt de logs van de verkenner, en die rijdt met een DCC-loc. Kies de ijking van die DCC-loc.", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var d = new OpenFileDialog { Title = "Kies de baanverkenner-log(s) én de hardwarelog(s) van dezelfde sessie(s)", Filter = "Logs (baanverkenner-log_*.txt, hardwarelog_*.txt)|baanverkenner-log_*.txt;hardwarelog_*.txt|Tekstbestand (*.txt)|*.txt", Multiselect = true };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var verken = d.FileNames.Where(f => Path.GetFileName(f).StartsWith("baanverkenner-log", StringComparison.OrdinalIgnoreCase)).SelectMany(File.ReadAllLines).ToList();
            var hwRegels = d.FileNames.Where(f => Path.GetFileName(f).StartsWith("hardwarelog", StringComparison.OrdinalIgnoreCase)).SelectMany(File.ReadAllLines).ToList();
            if (verken.Count == 0 || hwRegels.Count == 0)
            { MessageBox.Show(this, "Kies zowel een baanverkenner-log als het hardwarelog van dezelfde sessie (het hardwarelog bevat de vrij-meldingen).", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var metingen = Treinlengte.UitLogs(verken, hwRegels);
            _lengteResultaat = Treinlengte.Bereken(metingen, ijk, BekendeSectielengtes(), $"schatting uit {d.FileNames.Length} log(s)", DateTime.Now);
            _lengteResultaat.Opmerkingen.Insert(0, $"{metingen.Count} grensovergangen op constante snelheid gevonden. De rijrichting van de decoder staat niet in het log: het gemiddelde van vooruit en achteruit uit de ijking is gebruikt.");
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Schatting mislukt", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        ToonLengteResultaat(null);
    }

    /// <summary>WAT: het resultaat tonen en bewaren (map Ijking: treinlengte_loc_datum_tijd.txt en .json).</summary>
    private void ToonLengteResultaat(VerkenLog? log)
    {
        if (_lengteResultaat is null) return;
        ResultaatBox.Text = _lengteResultaat.AlsTekst();
        LengteOvernemenKnop.IsEnabled = _lengteResultaat.VoorstelCm is > 0;
        try
        {
            Directory.CreateDirectory(ResultaatMap);
            string basis = Path.Combine(ResultaatMap, $"treinlengte_loc{_lengteResultaat.LocAdres}_{_lengteResultaat.Datum:yyyy-MM-dd_HHmm}");
            File.WriteAllText(basis + ".txt", _lengteResultaat.AlsTekst());
            File.WriteAllText(basis + ".json", _lengteResultaat.AlsJson());
            if (log is not null) File.WriteAllText(basis + "_logboek.txt", LogBox.Text);
            BewaardTekst.Text = $"Bewaard in {ResultaatMap}";
        }
        catch (Exception ex) { BewaardTekst.Text = "Bewaren mislukt: " + ex.Message; }
    }

    /// <summary>
    /// WAT: de voorgestelde lengte in het ijkresultaat van de loc zetten (snelheidsijking_loc&lt;nummer&gt;.json), pas na bevestiging. In Modeltreinbesturing
    /// komt hij in de loc (Trein.Lengte) met "Ijking uit de Baanverkenner overnemen" in het locvenster.
    /// WAAROM: via de ijking is de makkelijkste weg: die wordt al overgenomen (#463), Marco hoeft niets over te typen.
    /// </summary>
    private void LengteOvernemen_Click(object sender, RoutedEventArgs e)
    {
        if (_lengteResultaat?.VoorstelCm is not double lengte || lengte <= 0) return;
        string pad = Path.Combine(ResultaatMap, $"snelheidsijking_loc{_lengteResultaat.LocAdres}.json");
        IjkResultaat? ijk;
        try { ijk = File.Exists(pad) ? IjkResultaat.VanJson(File.ReadAllText(pad)) : null; }
        catch (Exception ex) { MessageBox.Show(this, $"{pad} is niet te lezen: {ex.Message}", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (ijk is null) { MessageBox.Show(this, $"Geen ijkresultaat gevonden ({pad}).", "Treinlengte", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        string bron = _lengteResultaat.Bron + (_lengteResultaat.GecorrigeerdCm is not null ? ", gecorrigeerd voor de vrijmeld-vertraging" : "");
        string vraag = $"Treinlengte {lengte:0} cm in de ijking van loc {ijk.LocAdres} zetten?" + Environment.NewLine + Environment.NewLine +
                       (ijk.TreinlengteCm is double oud ? $"Nu: {oud:0} cm. " : "") + $"Gemeten: {bron}." + Environment.NewLine +
                       "Dit is het deel dat stroom afneemt (loc en wagons met weerstandsassen)." + Environment.NewLine +
                       "In Modeltreinbesturing komt de lengte in de loc met 'Ijking uit de Baanverkenner overnemen' (locvenster).";
        if (MessageBox.Show(this, vraag, "Treinlengte overnemen", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        ijk.TreinlengteCm = Math.Round(lengte);
        ijk.TreinlengteBron = bron;
        try { File.WriteAllText(pad, ijk.AlsJson()); BewaardTekst.Text = $"Treinlengte {lengte:0} cm bewaard in {Path.GetFileName(pad)}"; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Bewaren mislukt", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void ZetBezig(bool bezig)
    {
        _bezig = bezig;
        _meldBezig(bezig);
        InvoerPaneel.IsEnabled = true;
        StartKnop.IsEnabled = !bezig;
        MeetritKnop.IsEnabled = !bezig;
        SchattingKnop.IsEnabled = !bezig;
        LengteMeetritKnop.IsEnabled = !bezig;
        LengteSchattingKnop.IsEnabled = !bezig;
        StopKnop.IsEnabled = bezig;
        OphalenKnop.IsEnabled = !bezig;
        SectieGrid.IsReadOnly = bezig;
        OpslaanKnop.IsEnabled = !bezig && _resultaat is not null;
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void Noodstop_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        _hw()?.Noodstop();
    }

    private void Opslaan_Click(object sender, RoutedEventArgs e)
    {
        if (_resultaat is null) return;
        var d = new SaveFileDialog { FileName = $"snelheidsijking_loc{_resultaat.LocAdres}_{_resultaat.Datum:yyyy-MM-dd_HHmm}.txt", Filter = "Tekstbestand (*.txt)|*.txt|Gegevens voor Modeltreinbesturing (*.json)|*.json" };
        if (d.ShowDialog(this) != true) return;
        try { File.WriteAllText(d.FileName, d.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? _resultaat.AlsJson() : _resultaat.AlsTekst()); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opslaan mislukt", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>
    /// WAT (BUG #474): drukt alleen de snelheden in km/u per stap af: een kop (loc, rijstappen, schaal, datum) en een tabel stap | vooruit | achteruit |
    /// gemiddeld. Van de ijking die nu in het venster staat; is er nog niets gemeten, dan de bewaarde ijking van de loc in het adresveld.
    /// WAAROM (Marco 1-12 13:59): zodat iemand de snelheden kan gebruiken in een ander programma of op papier. Met 'Microsoft Print to PDF' wordt het een PDF.
    /// </summary>
    private void Afdrukken_Click(object sender, RoutedEventArgs e)
    {
        var r = _resultaat ?? LeesIjking();
        if (r is null) return;
        var rijen = r.SnelhedenKmh();
        if (rijen.Count == 0) { MessageBox.Show(this, "In deze ijking is nog geen enkele stap gemeten.", "Snelheden afdrukken", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var pd = new System.Windows.Controls.PrintDialog();
        if (pd.ShowDialog() != true) return;
        try
        {
            pd.PrintDocument(((IDocumentPaginatorSource)MaakSnelhedenDocument(r, rijen, pd.PrintableAreaWidth)).DocumentPaginator,
                $"Snelheden loc {r.LocAdres}");
            BewaardTekst.Text = $"Snelheden van loc {r.LocAdres} afgedrukt.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Afdrukken mislukt", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>WAT: het af te drukken document: titel, kop en een tabel met de snelheden in km/u (hele getallen, '-' = niet gemeten).</summary>
    private static FlowDocument MaakSnelhedenDocument(IjkResultaat r, List<IjkResultaat.SnelheidKmh> rijen, double breedte)
    {
        var c = System.Globalization.CultureInfo.GetCultureInfo("nl-NL");
        string G(double? x) => x is double d ? d.ToString("0", c) : "-";
        var doc = new FlowDocument
        {
            PageWidth = breedte, PagePadding = new Thickness(60), ColumnWidth = double.PositiveInfinity,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 12
        };
        doc.Blocks.Add(new Paragraph(new Run($"Snelheden loc {r.LocAdres} (km/u)")) { FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) });
        doc.Blocks.Add(new Paragraph(new Run(r.SnelhedenKop())) { Margin = new Thickness(0, 0, 0, 12) });
        var tabel = new Table { CellSpacing = 0, BorderBrush = System.Windows.Media.Brushes.Gray, BorderThickness = new Thickness(0.5) };
        foreach (var _ in Enumerable.Range(0, 4)) tabel.Columns.Add(new TableColumn { Width = new GridLength(110) });
        var groep = new TableRowGroup();
        TableCell Cel(string tekst, bool kop = false, bool rechts = true) => new(new Paragraph(new Run(tekst))
        {
            TextAlignment = rechts ? TextAlignment.Right : TextAlignment.Left, FontWeight = kop ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0)
        })
        { Padding = new Thickness(6, 2, 6, 2), BorderBrush = System.Windows.Media.Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 0.5) };
        var kopRij = new TableRow { Background = System.Windows.Media.Brushes.Gainsboro };
        foreach (var k in new[] { r.Analoog ? "Analoge stap" : "Rijstap", "Vooruit km/u", "Achteruit km/u", "Gemiddeld km/u" }) kopRij.Cells.Add(Cel(k, kop: true));
        groep.Rows.Add(kopRij);
        foreach (var x in rijen)
        {
            var rij = new TableRow();
            rij.Cells.Add(Cel(x.Stap.ToString(c)));
            rij.Cells.Add(Cel(G(x.Vooruit)));
            rij.Cells.Add(Cel(G(x.Achteruit)));
            rij.Cells.Add(Cel(G(x.Gemiddeld)));
            groep.Rows.Add(rij);
        }
        tabel.RowGroups.Add(groep);
        doc.Blocks.Add(tabel);
        doc.Blocks.Add(new Paragraph(new Run("- = niet gemeten. Snelheid op schaal, afgerond op hele km/u.")) { FontSize = 10, Margin = new Thickness(0, 10, 0, 0) });
        return doc;
    }

    /// <summary>WAT: sluiten tijdens een ijking stopt eerst de ijking (de loc stopt dan).</summary>
    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_bezig)
        {
            if (MessageBox.Show(this, "De ijking stoppen en het venster sluiten?", "Ijking bezig", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { e.Cancel = true; return; }
            _cts?.Cancel();
        }
        try { BewaarInvoer(LeesInstellingen()); } catch { }
    }
}
