using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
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

    public IjkenWindow(Func<IHardwareInterface?> hw, Func<IKlok> maakKlok, Func<Baankaart?> kaart, int locAdres, int stappen, string blokken,
                       Func<bool> verkenningBezig, Action<bool> meldBezig)
    {
        InitializeComponent();
        _hw = hw; _maakKlok = maakKlok; _kaart = kaart; _verkenningBezig = verkenningBezig; _meldBezig = meldBezig;
        StappenCombo.ItemsSource = new[] { 14, 28, 126 };
        SectieGrid.ItemsSource = _secties;

        // WAT: de vorige invoer terugzetten; anders de standaardwaarden (schaal 1:87, vanaf stap 14 steeds sneller).
        var ins = LeesInvoer() ?? new IjkInstellingen { Blokken = blokken };
        AdresBox.Text = locAdres > 0 ? locAdres.ToString() : "";
        StappenCombo.SelectedItem = stappen is 14 or 28 or 126 ? stappen : 28;
        SchaalBox.Text = ins.Schaal.ToString();
        BlokkenBox.Text = ins.Blokken;
        MeetStappenBox.Text = ins.Stappen.Length > 0 ? ins.Stappen : StandaardStappen(stappen);
        RittenBox.Text = ins.RittenPerStap.ToString();
        KruipBox.Text = ins.Kruipstap.ToString();
        MargeBox.Text = ins.MargeCm.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var s in ins.Secties) _secties.Add(s);
    }

    /// <summary>WAT: standaard vanaf de middelste rijstap steeds sneller (28 stappen: 14-28; 126 stappen: 63-126; 14 stappen: 7-14).</summary>
    private static string StandaardStappen(int stappen) => stappen switch { 126 => "63-126", 14 => "7-14", _ => "14-28" };

    private void StappenCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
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
        double marge = double.TryParse(MargeBox.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : -1;
        if (marge < 0 || marge > 200) throw new FormatException("Afstand tot eind: vul een getal in van 0 t/m 200 cm.");
        return new IjkInstellingen
        {
            Blokken = BlokkenBox.Text.Trim(),
            Schaal = Geheel(SchaalBox.Text, "Schaal", 1, 1000),
            Stappen = MeetStappenBox.Text.Trim(),
            RittenPerStap = Geheel(RittenBox.Text, "Ritten per stap", 1, 10),
            Kruipstap = Geheel(KruipBox.Text, "Kruipstap", 1, 126),
            MargeCm = marge,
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
            adres = Geheel(AdresBox.Text, "Decoderadres", 1, 10239);
            stappen = StappenCombo.SelectedItem is int st ? st : 28;
            if (ins.Kruipstap > stappen) throw new FormatException($"De kruipstap is hoger dan het aantal rijstappen ({stappen}).");
            if (ins.Controleer(stappen) is string fout) throw new FormatException(fout);
            if (hw.LocCommandoVereistBlok && ins.Secties.Any(s => s.Blok <= 0)) throw new FormatException("Vul bij elke sectie het Dinamo-blok in (of gebruik 'Secties ophalen uit de baankaart').");
        }
        catch (FormatException ex) { MessageBox.Show(this, ex.Message, "Invoer", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        BewaarInvoer(ins);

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
        if (r.Stappen.Count == 0) return;
        try
        {
            Directory.CreateDirectory(ResultaatMap);
            string basis = Path.Combine(ResultaatMap, $"snelheidsijking_loc{r.LocAdres}");
            File.WriteAllText(basis + ".json", r.AlsJson());
            File.WriteAllText(basis + $"_{r.Datum:yyyy-MM-dd_HHmm}.txt", r.AlsTekst());
            BewaardTekst.Text = $"Bewaard in {ResultaatMap}";
        }
        catch (Exception ex) { BewaardTekst.Text = "Bewaren mislukt: " + ex.Message; }
    }

    private void ZetBezig(bool bezig)
    {
        _bezig = bezig;
        _meldBezig(bezig);
        InvoerPaneel.IsEnabled = true;
        StartKnop.IsEnabled = !bezig;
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
