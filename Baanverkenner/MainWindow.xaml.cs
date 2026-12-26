using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Baanverkenner.Kern;
using Baanverkenner.Kern.Simulatie;
using Modeltreinbesturing.Hardware;

namespace Baanverkenner;

/// <summary>Eén regel in een van de loglijsten (tekst + kleur).</summary>
public class LogItem
{
    public string Tekst { get; init; } = "";
    public Brush Kleur { get; init; } = Brushes.Black;
    public FontWeight Gewicht { get; init; } = FontWeights.Normal;
}

public partial class MainWindow : Window
{
    private record CentraleKeuze(string Naam, string Soort)
    {
        public override string ToString() => Naam;
        public bool IsSimulatie => Soort.StartsWith("Sim");
        public bool IsDinamo => Soort is "Dinamo" or "SimDinamo";
    }

    private static readonly CentraleKeuze[] Centrales =
    {
        new("VPEB Dinamo", "Dinamo"),
        new("DCC-EX", "DccEx"),
        new("Intellibox (LocoNet)", "Intellibox"),
        new("Roco/Fleischmann Z21 (netwerk, nog niet getest)", "Z21"),
        new("Simulatie-proefbaan, als Dinamo (zonder echte baan)", "SimDinamo"),
        new("Simulatie-proefbaan, als DCC-centrale (zonder echte baan)", "SimDcc"),
    };

    private static readonly string Map = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Baanverkenner");
    private static readonly string VoortgangPad = Path.Combine(Map, "voortgang.json");
    private static readonly string InstellingenPad = Path.Combine(Map, "instellingen.json");
    private static readonly string LeerprofielPad = Path.Combine(Map, "leerprofiel.json");
    private static readonly string KoploperReferentiePad = Path.Combine(AppContext.BaseDirectory, "koploper_referentie.json");
    private static readonly string LeerprofielZaadPad = Path.Combine(AppContext.BaseDirectory, "leerprofiel_zaad.json");

    private class OpgeslagenKeuzes
    {
        public string Centrale { get; set; } = "Dinamo";
        public string? ComPoort { get; set; }
        public int SimTempo { get; set; } = 20;
        public VerkenInstellingen Instellingen { get; set; } = new();
    }

    private IHardwareInterface? _hw;
    private SimulatieBaan? _sim;
    /// <summary>De lopende verkenner: module 1 (<see cref="BaanVerkenner"/>) of module 2 (<see cref="BaanVerkenner2"/>), zie optie 7.</summary>
    private IBaanVerkenner? _verkenner;
    private VerkenLog? _log;
    private CancellationTokenSource? _cts;
    private bool _bezig;
    private DateTime _startTijd;
    /// <summary>BUG #226: tijdstip van de laatste automatische tussenstand en de instellingen van de lopende verkenning.</summary>
    private DateTime? _laatsteAutoTussenstand;
    private VerkenInstellingen? _autoIns;
    private string? _laatsteStatusJson;
    private readonly DispatcherTimer _tijdTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ObservableCollection<LogItem> _logRegels = new();
    private readonly ObservableCollection<LogItem> _hardwareRegels = new();

    public MainWindow()
    {
        InitializeComponent();

        InterfaceCombo.ItemsSource = Centrales;
        LocStappenCombo.ItemsSource = new[] { 14, 28, 126 };
        SimSnelheidCombo.ItemsSource = new[] { "1x (echte tijd)", "5x sneller", "20x sneller", "50x sneller" };
        LogLijst.ItemsSource = _logRegels;
        HardwareLijst.ItemsSource = _hardwareRegels;
        VulComPoorten547();

        LaadKeuzes();

        _tijdTimer.Tick += (_, _) =>
        {
            if (_bezig) TellerTijd.Text = $"Tijd: {DateTime.Now - _startTijd:h\\:mm\\:ss}";
            // BUG #226: elke AutoTussenstandMinuten (standaard 10) automatisch een tussenstand wegschrijven
            if (_bezig && _autoIns is { } ai && AutoTussenstand.IsTijd(_laatsteAutoTussenstand ?? _startTijd, DateTime.Now, ai.AutoTussenstandMinuten))
                SchrijfAutoTussenstand("elke " + ai.AutoTussenstandMinuten + " minuten");
            ControleerStilgevallen558();
            ControleerGeenMelders570();
        };
        HardwareCommunicatieLog.NieuweRegel += HardwareRegelBinnen;
        WerkKnoppenBij();
    }

    // =====================================================================
    // Instellingen lezen/schrijven
    // =====================================================================

    /// <summary>BUG #239: blijft bewaard bij elke keer dat de instellingen uit het scherm worden opgeslagen (anders zou een eenmalige aanpassing steeds opnieuw gebeuren).</summary>
    private List<string> _uitgevoerdeAanpassingen = new();

    private void LaadKeuzes()
    {
        var k = new OpgeslagenKeuzes();
        try
        {
            if (File.Exists(InstellingenPad))
                k = JsonSerializer.Deserialize<OpgeslagenKeuzes>(File.ReadAllText(InstellingenPad)) ?? k;
        }
        catch { /* beschadigd: standaardwaarden */ }

        InterfaceCombo.SelectedItem = Centrales.FirstOrDefault(c => c.Soort == k.Centrale) ?? Centrales[0];
        ComPoortCombo.Text = k.ComPoort ?? "";
        SimSnelheidCombo.SelectedIndex = k.SimTempo switch { 1 => 0, 5 => 1, 50 => 3, _ => 2 };
        // BUG #239: eenmalige aanpassingen van Claude (bijv. wissel 6 omgekeerd aangesloten); daarna meteen bewaren, zodat ze maar één keer gebeuren
        bool open239 = EenmaligeAanpassingen.Open(k.Instellingen);
        _uitgevoerdeAanpassingen = k.Instellingen.UitgevoerdeAanpassingen;
        var gedaan239 = EenmaligeAanpassingen.PasToe(k.Instellingen);
        ToonInstellingen(k.Instellingen);
        if (open239)
        {
            try { Directory.CreateDirectory(Map); File.WriteAllText(InstellingenPad, JsonSerializer.Serialize(k, new JsonSerializerOptions { WriteIndented = true })); } catch { /* comfort */ }
            if (gedaan239.Count > 0)
                Dispatcher.BeginInvoke(() => MessageBox.Show("De volgende instelling is eenmalig aangepast:\n\n" + string.Join("\n", gedaan239) + "\n\nU kunt dit in het scherm altijd zelf weer wijzigen.", "Instelling aangepast", MessageBoxButton.OK, MessageBoxImage.Information));
        }
    }

    private void BewaarKeuzes(VerkenInstellingen ins)
    {
        try
        {
            Directory.CreateDirectory(Map);
            var k = new OpgeslagenKeuzes
            {
                Centrale = (InterfaceCombo.SelectedItem as CentraleKeuze)?.Soort ?? "Dinamo",
                ComPoort = ComPoortCombo.Text,
                SimTempo = SimTempo(),
                Instellingen = ins
            };
            File.WriteAllText(InstellingenPad, JsonSerializer.Serialize(k, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* comfort, geen ramp */ }
    }

    private int SimTempo() => SimSnelheidCombo.SelectedIndex switch { 0 => 1, 1 => 5, 3 => 50, _ => 20 };

    private void ToonInstellingen(VerkenInstellingen i)
    {
        LocAdresBox.Text = i.LocAdres.ToString();
        LocStappenCombo.SelectedItem = i.LocStappen is 14 or 28 or 126 ? i.LocStappen : 28;
        VerkensnelheidBox.Text = i.Verkensnelheid.ToString();
        KruipsnelheidBox.Text = i.Kruipsnelheid.ToString();
        AdresVanBox.Text = i.WisselAdresVan.ToString();
        AdresTotBox.Text = i.WisselAdresTot.ToString();
        WisselPauzeBox.Text = i.WisselPauzeMs.ToString();
        DinamoBlokkenBox.Text = i.DinamoBlokken;
        HoogsteMelderBox.Text = i.HoogsteMelder.ToString();
        KruisMotorenBox.Text = i.KruisMotoren ?? "";
        OmgekeerdBox.Text = i.OmgekeerdAangesloten ?? "";   // BUG #235
        GekoppeldBox.Text = i.GekoppeldeWissels ?? "";   // BUG #259
        MaxSecBox.Text = i.MaxSecondenTussenMelders.ToString();
        SlimmeTimeoutCheck.IsChecked = i.SlimmeTimeout;
        MinSecBox.Text = i.MinSecondenTussenMelders.ToString();
        LegeMeldersBox.Text = i.LegeMeldersSeconden.ToString("0.0#");
        MaxKortsluitBox.Text = i.MaxKortsluitingenPerPlek.ToString();
        OntdenderBox.Text = i.OntdenderMs.ToString();
        BlokLangBox.Text = i.BlokproefLangSeconden.ToString();
        BlokKortBox.Text = i.BlokproefKortSeconden.ToString();
        BlokInrijBox.Text = i.BlokproefInrijSeconden.ToString("0.0#");
        ExtraMeldersBox.Text = i.ExtraMeldersNaAfwijking.ToString();
        BasisHerhalenCheck.IsChecked = i.BasisritHerhalen;
        AutoSnelheidCheck.IsChecked = i.AutoSnelheid;
        StapVoorStapCheck.IsChecked = i.StapVoorStap;   // BUG #622: optie 6 (rondritten) is verwijderd
        Module2Check.IsChecked = i.Module2;
        StapAanloopCheck.IsChecked = i.StapAanloop;
        // BUG #178: de oude standaard (1 s) wordt de nieuwe (2 s); een bewuste andere waarde blijft staan
        StapDoorrijBox.Text = (Math.Abs(i.StapDoorrijSeconden - 1.0) < 0.001 ? 2.0 : i.StapDoorrijSeconden).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static int Geheel(TextBox box, string naam, int min, int max)
    {
        if (!int.TryParse(box.Text.Trim(), out int v) || v < min || v > max)
            throw new FormatException($"{naam}: vul een geheel getal in van {min} t/m {max}.");
        return v;
    }

    private static double Getal(TextBox box, string naam, double min, double max)
    {
        var t = box.Text.Trim().Replace(',', '.');
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) || v < min || v > max)
            throw new FormatException($"{naam}: vul een getal in van {min} t/m {max}.");
        return v;
    }

    private VerkenInstellingen LeesInstellingen()
    {
        var i = new VerkenInstellingen
        {
            LocAdres = Geheel(LocAdresBox, "Decoderadres", 1, 10239),
            LocStappen = LocStappenCombo.SelectedItem is int st ? st : 28,
            Verkensnelheid = Geheel(VerkensnelheidBox, "Verkensnelheid", 1, 126),
            Kruipsnelheid = Geheel(KruipsnelheidBox, "Kruipsnelheid", 1, 126),
            WisselAdresVan = Geheel(AdresVanBox, "Adressen van", 1, 2048),
            WisselAdresTot = Geheel(AdresTotBox, "Adressen t/m", 1, 2048),
            WisselPauzeMs = Geheel(WisselPauzeBox, "Pauze na wisselcommando", 50, 10000),
            DinamoBlokken = DinamoBlokkenBox.Text.Trim(),
            HoogsteMelder = Geheel(HoogsteMelderBox, "Hoogste meldernummer", 1, 2048),
            KruisMotoren = KruisMotorenBox.Text.Trim(),
            OmgekeerdAangesloten = OmgekeerdBox.Text.Trim(),   // BUG #235
            GekoppeldeWissels = GekoppeldBox.Text.Trim(),   // BUG #259
            UitgevoerdeAanpassingen = _uitgevoerdeAanpassingen.ToList(),   // BUG #239
            MaxSecondenTussenMelders = Geheel(MaxSecBox, "Max. seconden tussen melders", 5, 600),
            SlimmeTimeout = SlimmeTimeoutCheck.IsChecked == true,
            MinSecondenTussenMelders = Geheel(MinSecBox, "Min. seconden tussen melders", 2, 600),
            LegeMeldersSeconden = Getal(LegeMeldersBox, "Kortsluittijd", 0.5, 60),
            MaxKortsluitingenPerPlek = Geheel(MaxKortsluitBox, "Max. kortsluitingen per plek", 1, 20),
            OntdenderMs = Geheel(OntdenderBox, "Ontdenderen", 0, 5000),
            BlokproefLangSeconden = Geheel(BlokLangBox, "Blokproef bij start", 3, 120),
            BlokproefKortSeconden = Geheel(BlokKortBox, "Blokproef onderweg", 2, 60),
            BlokproefInrijSeconden = Getal(BlokInrijBox, "Doorrijden vóór blokproef", 0, 20),
            ExtraMeldersNaAfwijking = Geheel(ExtraMeldersBox, "Extra melders na afwijking", 0, 10),
            BasisritHerhalen = BasisHerhalenCheck.IsChecked == true,
            AutoSnelheid = AutoSnelheidCheck.IsChecked == true,
            StapVoorStap = StapVoorStapCheck.IsChecked == true,
            Rondrit = false,   // BUG #622 (Marco 20-12): optie 6 (rondritten) is helemaal verwijderd
            Module2 = Module2Check.IsChecked == true,
            StapAanloop = StapAanloopCheck.IsChecked == true,
            StapDoorrijSeconden = Getal(StapDoorrijBox, "Doorrijden na nieuwe melder", 0, 10)
        };
        if (i.Kruipsnelheid > i.Verkensnelheid)
            throw new FormatException($"De kruipsnelheid ({i.Kruipsnelheid}) is hoger dan de verkensnelheid ({i.Verkensnelheid}). Verhoog ook de verkensnelheid, of kies een lagere kruipsnelheid.");
        if (i.LocStappen <= 28 && i.Verkensnelheid > i.LocStappen)
            throw new FormatException($"De verkensnelheid is hoger dan het aantal rijstappen ({i.LocStappen}).");
        if ((InterfaceCombo.SelectedItem as CentraleKeuze)?.IsDinamo == true && i.DinamoBlokLijst().Count == 0)
            throw new FormatException("Vul bij Dinamo de blokken in, bijvoorbeeld 1-16.");
        if (i.MinSecondenTussenMelders > i.MaxSecondenTussenMelders)
            throw new FormatException("De minimale wachttijd tussen melders is groter dan de maximale.");
        return i;
    }

    // =====================================================================
    // Verbinding
    // =====================================================================

    /// <summary>
    /// WAT (BUG #547): de lijst met COM-poorten opnieuw vullen, elke keer dat de keuzelijst opengaat, gesorteerd op nummer (COM3 vóór COM10).
    /// WAAROM (Marco 15-12, andere pc: "ik kan de COM-poort niet selecteren, ik blijf een foutmelding krijgen"): de lijst werd alleen bij het
    /// starten gevuld. Werd de Dinamo (USB) later aangesloten, of heeft deze pc een ander COM-nummer, dan stond de juiste poort er niet in.
    /// </summary>
    private void VulComPoorten547()
    {
        string huidig = ComPoortCombo.Text;
        ComPoortCombo.ItemsSource = BeschikbarePoorten547();
        ComPoortCombo.Text = huidig;
    }

    private static string[] BeschikbarePoorten547()
    {
        try
        {
            return SerialPort.GetPortNames().Distinct()
                .OrderBy(p => int.TryParse(new string(p.Where(char.IsDigit).ToArray()), out int n) ? n : int.MaxValue).ThenBy(p => p).ToArray();
        }
        catch { return Array.Empty<string>(); }
    }

    private bool InterfaceKeuzeIsCom547() => ComPoortCombo.Visibility == Visibility.Visible;

    private void ComPoortCombo_DropDownOpened(object? sender, EventArgs e) => VulComPoorten547();

    private void InterfaceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InterfaceCombo.SelectedItem is not CentraleKeuze k) return;
        var zichtbaarCom = k.IsSimulatie ? Visibility.Collapsed : Visibility.Visible;
        ComPoortLabel.Visibility = zichtbaarCom;
        if (ComPoortLabel is System.Windows.Controls.TextBlock poortTekst) poortTekst.Text = k.Soort == "Z21" ? "IP-adres" : "COM-poort";
        ComPoortCombo.Visibility = zichtbaarCom;
        SimSnelheidLabel.Visibility = k.IsSimulatie ? Visibility.Visible : Visibility.Collapsed;
        SimSnelheidCombo.Visibility = SimSnelheidLabel.Visibility;
        DinamoGroep.IsEnabled = k.IsDinamo;
        if (k.IsSimulatie)
        {
            // De proefbaan heeft vaste adressen/blokken: handige standaardwaarden invullen.
            if (AdresTotBox.Text == "32") AdresTotBox.Text = "16";
            if (DinamoBlokkenBox.Text == "1-16") DinamoBlokkenBox.Text = "1-8";
            if (HoogsteMelderBox.Text == "64") HoogsteMelderBox.Text = "16";
        }
    }

    private async void Verbinden_Click(object sender, RoutedEventArgs e)
    {
        if (InterfaceCombo.SelectedItem is not CentraleKeuze k) return;
        OntkoppelHuidige();
        VerbindenKnop.IsEnabled = false;
        VerbindingStatus.Text = "Verbinden…";
        try
        {
            IHardwareInterface hw;
            _sim = null;
            switch (k.Soort)
            {
                case "Dinamo": hw = new DinamoHardware(); break;
                case "DccEx": hw = new DccExHardware(); break;
                case "Intellibox": hw = new IntelliboxHardware(); break;
                case "Z21": hw = new Z21Hardware(); break;
                default:
                    _sim = DemoBaan.Maak(k.Soort == "SimDinamo");
                    hw = _sim;
                    break;
            }
            hw.StatusBericht += HardwareStatus;
            string poort = k.IsSimulatie ? "SIM" : ComPoortCombo.Text.Trim();
            if (!k.IsSimulatie && poort.Length == 0) throw new InvalidOperationException("Kies eerst een COM-poort.");
            await hw.VerbindenAsync(poort);
            _hw = hw;
            _hardwareBepaald549 = false;   // BUG #549: nieuwe verbinding (misschien een andere Dinamo): bij de volgende verkenning opnieuw bepalen
            VerbindingStatus.Text = k.IsSimulatie
                ? "Verbonden met de simulatie-proefbaan: een ovaal met inhaalspoor, kopspoor en twee zijsporen (melders 1-11, wissels 1, 2, 5, 9 en 14). De loc (adres 3) staat op melder 1."
                : $"Verbonden met {hw.Naam} op {poort}.";
            if (k.IsSimulatie) LocAdresBox.Text = "3";
            BewaarKeuzesStil();
        }
        catch (Exception ex)
        {
            _hw = null;
            _sim = null;
            VerbindingStatus.Text = "Niet verbonden.";
            // BUG #547: meteen laten zien welke COM-poorten deze pc wel heeft (andere pc = vaak een ander COM-nummer dan COM10)
            var poorten = BeschikbarePoorten547();
            string extra = InterfaceKeuzeIsCom547() ? "\n\nCOM-poorten op deze pc: " + (poorten.Length == 0 ? "geen gevonden (is de USB-kabel van de Dinamo aangesloten?)" : string.Join(", ", poorten)) : "";
            MessageBox.Show(this, ex.Message + extra, "Verbinden mislukt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            WerkKnoppenBij();
        }
    }

    private void BewaarKeuzesStil()
    {
        try { BewaarKeuzes(LeesInstellingen()); } catch { /* ongeldige invoer: niet bewaren */ }
    }

    private void Ontkoppelen_Click(object sender, RoutedEventArgs e)
    {
        OntkoppelHuidige();
        VerbindingStatus.Text = "Niet verbonden.";
        WerkKnoppenBij();
    }

    private void OntkoppelHuidige()
    {
        if (_hw is null) return;
        try
        {
            _hw.StatusBericht -= HardwareStatus;
            _hw.Ontkoppelen();
        }
        catch { }
        _hw = null;
        _sim = null;
    }

    private void HardwareStatus(string s) => HardwareCommunicatieLog.Log("Info", s);

    private void HardwareRegelBinnen(HardwareCommunicatieLog.LogRegel r)
    {
        if (r.Tekst.Contains("keepalive")) return; // Dinamo: 5x per seconde, geen informatie
        Dispatcher.InvokeAsync(() =>
        {
            // BUG #120 (Marco 17:16: "op het scherm alleen In-berichten, geen Uit"): de Dinamo stuurt 5x per seconde een In-statusbericht; de lijst liep
            // daarmee vol en bleef bovenaan staan, zodat de (zeldzame) Uit-berichten niet te zien waren. Nu worden herhalende statusberichten
            // (kop 4A/0A met een melderstand die niet veranderd is) standaard verborgen en scrolt de lijst mee met de nieuwste regel.
            // BUG #582: bijhouden sinds wanneer elke melder bezet is (voor het alarm: knipperen telt niet als bezet)
            if (r.Richting == "In" && MelderRegel582.Match(r.Tekst) is { Success: true } mm582 && int.TryParse(mm582.Groups[1].Value, out var mel582))
            {
                if (mm582.Groups[2].Value == "bezet") _bezetSinds582.TryAdd(mel582, DateTime.Now); else _bezetSinds582.Remove(mel582);   // herhaalde statusberichten verschuiven het begin niet
            }
            if (r.Richting == "In" && VerbergInBox.IsChecked == true && IsHerhaaldStatusBericht(r.Tekst)) return;
            var kleur = r.Richting switch { "Uit" => Brushes.DarkOrange, "In" => Brushes.SteelBlue, _ => Brushes.DarkGoldenrod };
            _hardwareRegels.Add(new LogItem { Tekst = $"{r.Tijdstip:HH:mm:ss.fff}  {r.Richting,-4} {r.Tekst}", Kleur = kleur });
            while (_hardwareRegels.Count > 3000) _hardwareRegels.RemoveAt(0);
            if (_hardwareRegels.Count > 0) HardwareLijst.ScrollIntoView(_hardwareRegels[^1]);
        });
    }

    private string? _vorigeInA, _vorigeInB;

    /// <summary>Een In-bericht van de Dinamo is "herhaald" als de inhoud (zonder de vaste kop en de laatste byte) gelijk is aan het vorige bericht met dezelfde kop.</summary>
    private bool IsHerhaaldStatusBericht(string tekst)
    {
        int i = tekst.IndexOf("[Dinamo] ", StringComparison.Ordinal);
        if (i < 0) return false;
        var hex = new string(tekst[(i + 9)..].Trim().TakeWhile(Uri.IsHexDigit).ToArray()); // BUG #140: achter de hex-bytes staat nu ook de vertaling
        if (hex.Length < 8) return false;
        bool a = hex.StartsWith("4A", StringComparison.Ordinal);
        bool b = hex.StartsWith("0A", StringComparison.Ordinal);
        if (!a && !b) return false;
        // Het statusbericht bevat een lopende teller in de laatste bytes; vergelijk daarom alleen het midden (de melderbits).
        var kern = hex.Substring(2, hex.Length - 4);
        ref string? vorig = ref (a ? ref _vorigeInA : ref _vorigeInB);
        bool gelijk = vorig == kern;
        vorig = kern;
        return gelijk;
    }

    // =====================================================================
    // Starten / hervatten / pauze / stop / noodstop
    // =====================================================================

    private void StapVoorStap_Checked(object sender, RoutedEventArgs e)
    {
        if (Module2Check is not null) Module2Check.IsChecked = false;
    }

    /// <summary>Optie 7 (module 2) sluit optie 5 en 6 uit: module 2 heeft zijn eigen werkwijze.</summary>
    private void Module2_Checked(object sender, RoutedEventArgs e)
    {
        // BUG #613: optie 6 (werkwijze Marco) hoort juist bij module 2, die blijft aan staan
        if (StapVoorStapCheck is not null) StapVoorStapCheck.IsChecked = false;
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_hw is null || !_hw.Verbonden)
        {
            MessageBox.Show(this, "Maak eerst verbinding met de centrale (stap 1).", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // BUG #549: bij een nieuwe verkenning op een Dinamo eerst de hardware bepalen (één keer per verbinding) en de aantallen invullen
        if (!_hardwareBepaald549 && _hw is DinamoHardware && !await BepaalHardware549(false)) return;
        VerkenInstellingen ins;
        try { ins = LeesInstellingen(); }
        catch (FormatException ex)
        {
            MessageBox.Show(this, ex.Message, "Controleer de instellingen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // BUG #32 (gebruikerscasus: verkenning liep vast - de loc "kon niet netjes op melder
        // 16 gezet worden" en kwam uiteindelijk bijna een hele ronde verder op melder 29/30
        // terecht): bytes-analyse van de hardware-log liet zien dat dit NIET de bekende
        // kortsluitstatus-vlucht was (die trad hier tweemaal kort op en werd beide keren
        // netjes opgeheven, precies zoals BUG #31 bedoeld is) - de loc schoot simpelweg door
        // tijdens het "kruipen" (Nastellen hieronder in BaanVerkenner.Rijden.cs), omdat de
        // kruipsnelheid in deze sessie op 20 stond (verkensnelheid 28, dus bijna even snel als
        // "vol gas") op een baan waar een heel blok in minder dan 1 seconde wordt doorlopen
        // (zie de bezetmeldingen in het log, vaak <1 sec na elkaar). "Kruipen" is bedoeld om
        // heel langzaam precies op de juiste melder te stoppen; bij zo'n hoge kruipsnelheid kan
        // de software dat venster nooit op tijd zien en schiet de loc door voordat er ooit
        // gestopt wordt. De bestaande validatie controleerde alleen "kruip ≤ verken", niet of
        // kruip ABSOLUUT laag genoeg is om nog echt te kunnen "kruipen" - vandaar deze extra,
        // niet-blokkerende waarschuwing (de gebruiker kan nog steeds bewust doorgaan).
        if (ins.Kruipsnelheid > 10 && ins.Kruipsnelheid * 2 > ins.Verkensnelheid)
        {
            var kruipWaarschuwing = MessageBox.Show(this,
                $"De kruipsnelheid ({ins.Kruipsnelheid}) is vrij hoog ten opzichte van de verkensnelheid ({ins.Verkensnelheid}). " +
                "\"Kruipen\" is bedoeld om heel langzaam precies op de juiste melder te stoppen - bij een hoge kruipsnelheid, " +
                "zeker op een baan met korte blokken, kan de software niet op tijd ingrijpen en schiet de loc ver door " +
                "(dit veroorzaakte eerder een mislukte verkenning: de loc kwam bijna een hele ronde verder terecht).\n\n" +
                "Een veel lagere kruipsnelheid (bijvoorbeeld 3-5) wordt aangeraden.\n\n" +
                $"Toch doorgaan met kruipsnelheid {ins.Kruipsnelheid}?",
                "Kruipsnelheid lijkt hoog", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (kruipWaarschuwing != MessageBoxResult.Yes) return;
        }

        BewaarKeuzes(ins);

        var vorige = LaadVoortgang();
        if (vorige is not null && !vorige.Kaart.Voltooid)
        {
            var r = MessageBox.Show(this,
                "Er is nog een onderbroken verkenning. Een nieuwe verkenning overschrijft die.\n\nToch een nieuwe verkenning starten? (Kies Nee om eerst die te hervatten met de knop 'Vorige verkenning hervatten'.)",
                "Onderbroken verkenning", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }

        string bereik = $"{Math.Min(ins.WisselAdresVan, ins.WisselAdresTot)} t/m {Math.Max(ins.WisselAdresVan, ins.WisselAdresTot)}";
        var ok = MessageBox.Show(this,
            $"Voordat de verkenning begint:\n\n" +
            $"•  Alleen de testloc (adres {ins.LocAdres}) staat op de baan, helemaal binnen één melder. Haal alle andere voertuigen weg.\n" +
            $"•  De vooruit-richting van de loc wordt de 'vooruit' in het rapport.\n" +
            $"•  Alle adressen {bereik} worden geschakeld, ook seinen en ontkoppelrails op die adressen.\n" +
            $"•  Bij een wissel die van achteren verkeerd staat volgt een kortsluiting; de verkenner stopt dan direct en rijdt terug.\n" +
            $"•  Blijf in de buurt van de noodstop, zeker de eerste keer.\n\n" +
            $"Starten?",
            "Verkenning starten", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;

        // BUG #263 (21-10 07:55): een nieuwe verkenning overschreef de voortgang van een onderbroken verkenning (12 opdrachten) zonder kopie. Eerst een kopie, ook in de map van de tussenstanden.
        if (vorige is not null)
        {
            try
            {
                var naam = $"voortgang_voor_nieuwe_verkenning_{DateTime.Now:yyyyMMdd_HHmm}.json";
                File.Copy(VoortgangPad, Path.Combine(Map, naam), true);
                var autoMap = AutoTussenstand.Map(ins.AutoTussenstandMap);
                Directory.CreateDirectory(autoMap);
                File.Copy(VoortgangPad, Path.Combine(autoMap, naam), true);
            }
            catch { /* een mislukte kopie houdt de start niet tegen */ }
        }

        await VoerVerkenningUit(ins, null);
    }

    private async void HervatVorige_Click(object sender, RoutedEventArgs e)
    {
        var st = LaadVoortgang();
        if (st is null)
        {
            MessageBox.Show(this, "Er is geen bewaarde verkenning gevonden.", "Hervatten", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // BUG #74: een voltooide verkenning kan worden uitgebreid met een tweede, fysiek los traject (alles blijft in dezelfde kaart).
        bool uitbreiden = false;
        if (st.Kaart.Voltooid && !st.Controle)
        {
            ToonResultaat(st);
            var keuze = MessageBox.Show(this,
                $"De laatste verkenning is voltooid ({st.Kaart.Melders.Count} melders, {st.Kaart.Wissels.Count} wissels).\n\n" +
                "Wil je die uitbreiden met een tweede traject, bijvoorbeeld een los stuk spoor dat niet met het eerste verbonden is? " +
                "Alles wat al gevonden is blijft staan; het nieuwe traject komt in dezelfde baankaart, zodat je later alles in één keer kunt importeren.\n\n" +
                "Kies Nee om alleen het resultaat te bekijken.",
                "Voltooide verkenning uitbreiden", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (keuze != MessageBoxResult.Yes) return;
            uitbreiden = true;
        }
        // BUG #283 (Marco 21-10 15:43: "je gaat er nu ineens van uit dat de loc altijd op melder 13 moet komen, maar ik wil het 2e traject gaan rijden"): de verkenning was gestopt met nog
        // melders zonder Dinamo-blok (niet 'voltooid'), en dan bood Hervatten alleen 'verder vanaf startmelder 13'. Nu kan ook dan gekozen worden voor een tweede, los traject.
        else if (!st.Controle && st.Kaart.Melders.Count > 0)
        {
            int open = st.Wachtrij.Count;
            var keuze2 = MessageBox.Show(this,
                $"De bewaarde verkenning is nog niet af ({st.Kaart.Melders.Count} melders, {st.Kaart.Wissels.Count} wissels, startmelder {st.Kaart.StartMelder}).\n\n" +
                $"Ja = verder op dit traject: de loc moet op startmelder {st.Kaart.StartMelder} staan.\n" +
                "Nee = een ander, los traject (een nieuw traject, bijvoorbeeld een pendelbaan, of terug naar een eerder verkend traject): alles wat al gevonden is blijft staan en de melder waar de loc nu op staat wordt de startmelder" +
                (open > 0 ? $" ({open} opdracht(en) van het eerste traject in de wachtrij vervallen)" : "") + ".\n" +
                "Annuleren = niets doen.",
                "Hervatten of tweede traject?", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (keuze2 == MessageBoxResult.Cancel) return;
            uitbreiden = keuze2 == MessageBoxResult.No;
        }
        if (_hw is null || !_hw.Verbonden)
        {
            MessageBox.Show(this, uitbreiden ? "Maak eerst verbinding met dezelfde centrale als bij de vorige verkenning." : "Maak eerst verbinding met dezelfde centrale als bij de onderbroken verkenning.", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // Snelheden en tijden: wat NU in het scherm staat (die mag je tussendoor aanpassen).
        // Loc, rijstappen, adresbereik en Dinamo-blokken: van de onderbroken verkenning,
        // want anders klopt de bewaarde voortgang niet meer.
        VerkenInstellingen scherm;
        try { scherm = LeesInstellingen(); }
        catch (FormatException ex)
        {
            MessageBox.Show(this, ex.Message, "Controleer de instellingen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var vast = st.Instellingen;
        var behouden = new List<string>();
        if (scherm.LocAdres != vast.LocAdres) behouden.Add($"decoderadres {vast.LocAdres}");
        if (scherm.LocStappen != vast.LocStappen) behouden.Add($"{vast.LocStappen} rijstappen");
        if (scherm.WisselAdresVan != vast.WisselAdresVan || scherm.WisselAdresTot != vast.WisselAdresTot) behouden.Add($"adressen {vast.WisselAdresVan} t/m {vast.WisselAdresTot}");
        if (scherm.DinamoBlokken != vast.DinamoBlokken) behouden.Add($"Dinamo-blokken {vast.DinamoBlokken}");
        vast.Verkensnelheid = scherm.Verkensnelheid;
        vast.Kruipsnelheid = scherm.Kruipsnelheid;
        vast.WisselPauzeMs = scherm.WisselPauzeMs;
        vast.HoogsteMelder = scherm.HoogsteMelder;
        vast.MaxSecondenTussenMelders = scherm.MaxSecondenTussenMelders;
        vast.SlimmeTimeout = scherm.SlimmeTimeout;
        vast.MinSecondenTussenMelders = scherm.MinSecondenTussenMelders;
        vast.LegeMeldersSeconden = scherm.LegeMeldersSeconden;
        vast.MaxKortsluitingenPerPlek = scherm.MaxKortsluitingenPerPlek;
        vast.OntdenderMs = scherm.OntdenderMs;
        vast.BlokproefLangSeconden = scherm.BlokproefLangSeconden;
        vast.BlokproefKortSeconden = scherm.BlokproefKortSeconden;
        vast.BlokproefInrijSeconden = scherm.BlokproefInrijSeconden;
        vast.ExtraMeldersNaAfwijking = scherm.ExtraMeldersNaAfwijking;
        vast.BasisritHerhalen = scherm.BasisritHerhalen;
        vast.AutoSnelheid = scherm.AutoSnelheid;
        VerkenInstellingen.NeemMeldingInstellingenOver(vast, scherm);   // BUG #244: o.a. wissel 6 omgekeerd aangesloten
        if (vast.LocStappen <= 28 && (vast.Verkensnelheid > vast.LocStappen || vast.Kruipsnelheid > vast.LocStappen))
        {
            MessageBox.Show(this, $"De onderbroken verkenning gebruikt {vast.LocStappen} rijstappen; de snelheden mogen daar niet boven komen.", "Controleer de instellingen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ToonInstellingen(vast);
        BewaarKeuzes(vast);
        string behoudenTekst = behouden.Count == 0 ? ""
            : $"\n\nLet op: {string.Join(", ", behouden)} blijven zoals bij de start van deze verkenning (anders klopt de bewaarde voortgang niet).";
        var ok = MessageBox.Show(this,
            uitbreiden
                ? $"De voltooide verkenning ({st.Kaart.Wissels.Count} wissels en {st.Kaart.Melders.Count} melders) wordt uitgebreid met een tweede traject, met verkensnelheid {vast.Verkensnelheid} en kruipsnelheid {vast.Kruipsnelheid}.{behoudenTekst}\n\n" +
                  $"Zet de testloc (adres {vast.LocAdres}) op het ANDERE traject, helemaal binnen één melder (alleen die melder bezet). Die melder wordt de nieuwe startmelder.\n\nUitbreiden?"
                : st.Controle ? $"De onderbroken controle van de baan wordt hervat met verkensnelheid {vast.Verkensnelheid} en kruipsnelheid {vast.Kruipsnelheid}.{behoudenTekst}\n\nZet de testloc (adres {vast.LocAdres}) op startmelder {st.Kaart.StartMelder}, met dezelfde kant vooruit als de vorige keer.\n\nHervatten?"
                : $"De onderbroken verkenning (gestart {st.Kaart.Gestart:dd-MM-yyyy HH:mm}, {st.Kaart.Wissels.Count} wissels en {st.Kaart.Melders.Count} melders gevonden) wordt hervat met verkensnelheid {vast.Verkensnelheid} en kruipsnelheid {vast.Kruipsnelheid}.{behoudenTekst}\n\n" +
                  $"Zet de testloc (adres {vast.LocAdres}) op startmelder {st.Kaart.StartMelder}, met dezelfde kant vooruit als de vorige keer.\n\nHervatten?",
            uitbreiden ? "Verkenning uitbreiden" : st.Controle ? "Controle hervatten" : "Verkenning hervatten", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        if (uitbreiden) st.VoorUitbreiding();
        else if (_sim is not null) _sim.ZetLocOpMelder(st.Kaart.StartMelder);
        await VoerVerkenningUit(st.Instellingen, st);
    }

    /// <summary>BUG #104: "Voltooide baan nogmaals checken". De baan wordt opnieuw gereden op een aparte controlekaart en daarna vergeleken met
    /// de voltooide kaart; die blijft ongewijzigd (alleen een verslag erbij). Nog niet getest op de baan; dit WPF-deel is niet gecompileerd.</summary>
    private async void Controle_Click(object sender, RoutedEventArgs e)
    {
        var st = LaadVoortgang();
        if (st is null || !st.Kaart.Voltooid)
        {
            MessageBox.Show(this, st is { Controle: true }
                ? "Er is nog een onderbroken controle. Hervat die met de knop 'Vorige verkenning hervatten / uitbreiden'."
                : st is null ? "Er is geen bewaarde verkenning om te controleren."
                : $"De verkenning is nog niet voltooid: van melder {string.Join(", ", st.Kaart.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer).OrderBy(x => x))} is het Dinamo-blok nog niet bekend. Maak die eerst af met 'Vorige verkenning hervatten / uitbreiden'.", "Baan checken", MessageBoxButton.OK, MessageBoxImage.Information);   // BUG #295
            return;
        }
        if (st.Controle)
        {
            // BUG #114: een onderbroken controle mag ook weggegooid worden; dan begint de controle opnieuw vanaf de voltooide kaart.
            var keuze = MessageBox.Show(this,
                "Er is nog een onderbroken controle.\n\nJa = opnieuw beginnen (de onderbroken controle wordt weggegooid; je bestaande baankaart blijft ongewijzigd).\n" +
                "Nee = niets doen; hervat die controle dan met de knop 'Vorige verkenning hervatten / uitbreiden'.",
                "Baan checken", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (keuze != MessageBoxResult.Yes) return;
        }
        if (_hw is null || !_hw.Verbonden)
        {
            MessageBox.Show(this, "Maak eerst verbinding met dezelfde centrale als bij de verkenning.", "Niet verbonden", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        VerkenInstellingen scherm;
        try { scherm = LeesInstellingen(); }
        catch (FormatException ex)
        {
            MessageBox.Show(this, ex.Message, "Controleer de instellingen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var vast = st.Instellingen;
        vast.Verkensnelheid = scherm.Verkensnelheid;
        vast.Kruipsnelheid = scherm.Kruipsnelheid;
        vast.WisselPauzeMs = scherm.WisselPauzeMs;
        vast.HoogsteMelder = scherm.HoogsteMelder;
        vast.MaxSecondenTussenMelders = scherm.MaxSecondenTussenMelders;
        vast.SlimmeTimeout = scherm.SlimmeTimeout;
        vast.MinSecondenTussenMelders = scherm.MinSecondenTussenMelders;
        vast.LegeMeldersSeconden = scherm.LegeMeldersSeconden;
        vast.MaxKortsluitingenPerPlek = scherm.MaxKortsluitingenPerPlek;
        vast.OntdenderMs = scherm.OntdenderMs;
        vast.BlokproefLangSeconden = scherm.BlokproefLangSeconden;
        vast.BlokproefKortSeconden = scherm.BlokproefKortSeconden;
        vast.BlokproefInrijSeconden = scherm.BlokproefInrijSeconden;
        vast.ExtraMeldersNaAfwijking = scherm.ExtraMeldersNaAfwijking;
        vast.BasisritHerhalen = scherm.BasisritHerhalen;
        vast.AutoSnelheid = scherm.AutoSnelheid;
        VerkenInstellingen.NeemMeldingInstellingenOver(vast, scherm);   // BUG #244: o.a. wissel 6 omgekeerd aangesloten
        vast.StapVoorStap = scherm.StapVoorStap;
        vast.Rondrit = false;   // BUG #622: optie 6 verwijderd (ook bij hervatten van een oude verkenning)
        vast.Module2 = scherm.Module2 && st.Module == 2;   // module 2: een hervatting blijft bij de module waarmee hij begon
        vast.StapAanloop = scherm.StapAanloop;
        vast.StapDoorrijSeconden = scherm.StapDoorrijSeconden;
        if (vast.LocStappen <= 28 && (vast.Verkensnelheid > vast.LocStappen || vast.Kruipsnelheid > vast.LocStappen))
        {
            MessageBox.Show(this, $"De verkenning gebruikt {vast.LocStappen} rijstappen; de snelheden mogen daar niet boven komen.", "Controleer de instellingen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ToonInstellingen(vast);
        BewaarKeuzes(vast);
        string extra = st.Kaart.EerdereStartMelders.Count > 0
            ? "\n\nLet op: deze kaart heeft meerdere trajecten. De controle rijdt alleen het traject van startmelder " + st.Kaart.StartMelder + "; de andere trajecten worden als 'niet gereden' gemeld."
            : "";
        var ok = MessageBox.Show(this,
            $"De baan ({st.Kaart.Melders.Count} melders, {st.Kaart.Wissels.Count} wissels) wordt nogmaals helemaal gereden, met verkensnelheid {vast.Verkensnelheid} en kruipsnelheid {vast.Kruipsnelheid}.\n\n" +
            "•  Je bestaande baankaart blijft ongewijzigd. De nieuwe rit komt op een aparte controlekaart; aan het eind volgt een vergelijking met de verschillen.\n" +
            "•  De bekende wisselstanden en kortsluitoplossingen worden gebruikt, zodat kortsluitingen zoveel mogelijk vermeden worden.\n" +
            "•  Er wordt een kopie van de voortgang bewaard (voortgang_voor_controle_….json)." + extra + "\n\n" +
            $"Zet de testloc (adres {vast.LocAdres}) op startmelder {st.Kaart.StartMelder}, met dezelfde kant vooruit als bij de verkenning.\n\nControle starten?",
            "Voltooide baan nogmaals checken", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        try
        {
            Directory.CreateDirectory(Map);
            if (File.Exists(VoortgangPad))
                File.Copy(VoortgangPad, Path.Combine(Map, $"voortgang_voor_controle_{DateTime.Now:yyyyMMdd_HHmm}.json"), true);
        }
        catch { /* een mislukte kopie houdt de controle niet tegen: de bestaande kaart wordt niet gewijzigd */ }
        st.VoorControle(DateTime.Now);
        if (_sim is not null) _sim.ZetLocOpMelder(st.Kaart.StartMelder);
        await VoerVerkenningUit(st.Instellingen, st);
    }

    private async Task VoerVerkenningUit(VerkenInstellingen ins, VerkenStatus? hervat)
    {
        if (_hw is null) return;
        var hw = _hw;
        if (_ijkBezig)
        {
            MessageBox.Show(this, "Er loopt een snelheidsijking. Stop die eerst (venster 'Snelheden ijken').", "Ijking bezig", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // BUG #263 (21-10 07:50-07:57): na een nacht aan stond de poort dicht ("Access to the path is denied", "The port is closed"); hervatten en starten gingen toch door en zagen geen
        // enkele melder. Niet starten met een dode verbinding.
        if (_sim is null && (!hw.Verbonden || (hw is IVerbindingsBron vb && vb.SecondenSindsLaatsteOntvangst is double stil && stil > 10)))
        {
            MessageBox.Show(this, "De verbinding met de centrale is weg (de poort is dicht of er komt al langer dan 10 seconden niets binnen, ook geen keepalive).\n\n" +
                "Sluit de Baanverkenner af, controleer dat de centrale aan staat en de USB-kabel erin zit, start de Baanverkenner opnieuw en maak verbinding. Daarna kun je hervatten; er is niets verloren.",
                "Geen verbinding met de centrale", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        IKlok klok;
        if (_sim is not null)
        {
            var vk = new VersneldeKlok(SimTempo());
            vk.Getikt += _sim.Tik;
            klok = vk;
        }
        else klok = new EchteKlok();

        _logRegels.Clear();
        _log = new VerkenLog(klok);
        _log.NieuweRegel += r => Dispatcher.InvokeAsync(() => VoegLogToe(r));
        if (hervat is not null)
            _log.Info($"Hervat vanaf opgeslagen voortgang ({hervat.AfgerondeOpdrachten} opdrachten al afgerond).");

        // Module 2 (Marco 27-10): kiesbaar met optie 7; een hervatting gebruikt altijd de module waarmee de verkenning begon.
        // BUG #412: 'Voltooide baan nogmaals checken' van een met module 2 verkende baan gebruikt nu ook module 2 (eigen controle: alle bekende overgangen rijden
        // met de bekende wisselstanden; fouten worden meteen opgelost en daarna volgt een tweede controle). Niet gecompileerd hier (WPF).
        bool module2 = hervat is not null ? hervat.Module == 2 && (!hervat.Controle || hervat.Module2 is not null) : ins.Module2;   // BUG #622: optie 6 verwijderd
        if (module2)
        {
            _log.Info("Baanverkenner module 2 (nieuwe opzet volgens het stappenplan van 27-10).");
            _verkenner = new BaanVerkenner2(hw, ins, klok, _log, VraagGebruiker, hervat)
            {
                Referentie = KoploperReferentie.Laad(KoploperReferentiePad)
            };
        }
        else
        {
            var v1 = new BaanVerkenner(hw, ins, klok, _log, VraagGebruiker, hervat)
            {
                VraagJaNee = VraagJaNeeGebruiker,
                VraagWisselAdres = VraagAdresGebruiker
            };
            // Zelflerend: tijden uit eerdere verkenningen (of het meegeleverde beginprofiel) gebruiken en bijwerken.
            var profiel = LeerProfiel.Laad(LeerprofielPad);
            if (profiel.AantalMetingen == 0) profiel = LeerProfiel.Laad(LeerprofielZaadPad);
            // BUG #62: blokhints uit het meegeleverde zaadprofiel aanvullen voor melders die het eigen profiel nog niet kent
            foreach (var h in LeerProfiel.Laad(LeerprofielZaadPad).BlokHints)
                if (profiel.BlokHint(h.Melder) is null) profiel.BlokHints.Add(new LeerProfiel.BlokHintItem { Melder = h.Melder, Blok = h.Blok });
            v1.Leerprofiel = profiel;
            // BUG #84: Koploper-referentie (blok per melder, wisselstraatblokken 8/9); ontbreekt het bestand dan werkt alles als voorheen.
            v1.Referentie = KoploperReferentie.Laad(KoploperReferentiePad);
            v1.ProfielBijgewerkt = p => { try { p.Bewaar(LeerprofielPad); } catch { } };
            _verkenner = v1;
        }
        _verkenner.VoortgangGewijzigd += v => Dispatcher.InvokeAsync(() => ToonVoortgang(v));
        _verkenner.Bewaren = st =>
        {
            // Wordt aangeroepen op de thread van de verkenner: hier (en alleen hier) is de
            // kaart stabiel, dus hier maken we de kopie voor het scherm en het bestand.
            var json = st.AlsJson();
            var tekst = Rapport.AlsTekst(st.Kaart);
            try
            {
                Directory.CreateDirectory(Map);
                File.WriteAllText(VoortgangPad, json);
            }
            catch { /* volgende keer beter */ }
            Dispatcher.InvokeAsync(() =>
            {
                _laatsteStatusJson = json;
                ResultaatBox.Text = tekst;
            });
        };

        LiveVerkenBox.Text = ins.Verkensnelheid.ToString();
        LiveKruipBox.Text = ins.Kruipsnelheid.ToString();
        _cts = new CancellationTokenSource();
        _bezig = true;
        _verkennerKlaar670 = false;   // BUG #670
        _startTijd = DateTime.Now;
        _autoIns = ins;
        _laatsteAutoTussenstand = null;
        _tijdTimer.Start();
        PauzeKnop.Content = "Pauze";
        FaseTekst.Text = hervat is null ? "Verkenning gestart" : "Verkenning hervat";
        WerkKnoppenBij();
        Tabs.SelectedIndex = 0;

        var verkenner = _verkenner;
        var token = _cts.Token;
        bool controleRit = hervat is { Controle: true };
        try
        {
            await Task.Run(() => verkenner.VoerUit(token));
            // BUG #670 (Marco 26-12): de verkenner is klaar; vanaf nu geen "loc stilgevallen"-venster of geen-melder-alarm meer, ook niet zolang de
            // melding "Klaar" nog openstaat (die melding wacht op OK, en intussen liep de controle door en meldde na 5 minuten dat de loc stilstond).
            _verkennerKlaar670 = true;
            SluitStilgevallen558();
            StopAlarm570();
            if (controleRit)
            {
                FaseTekst.Text = "Controle voltooid";
                BezigTekst.Text = verkenner is BaanVerkenner2
                    ? "Gevonden fouten zijn meteen opgelost en daarna opnieuw gecontroleerd (BUG #412); het verslag staat in het rapport."
                    : "De bestaande kaart is ongewijzigd; het verslag staat in het rapport.";
                ToonResultaat(verkenner.Status);
                var vs = verkenner.Kaart.ControleVerslagen.LastOrDefault();
                if (vs is null) MessageBox.Show(this, "De controle is voltooid.", "Controle klaar", MessageBoxButton.OK, MessageBoxImage.Information);
                else ToonControleVerslag(vs);
                return;
            }
            // BUG #295: alleen 'voltooid' als de kaart echt voltooid is (alle Dinamo-blokken bekend)
            var zonderBlok295 = verkenner.Kaart.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer).OrderBy(x => x).ToList();
            bool af295 = verkenner.Kaart.Voltooid;
            FaseTekst.Text = af295 ? "Verkenning voltooid" : "Verkenning nog niet voltooid";
            BezigTekst.Text = af295 ? "Bekijk het resultaat of sla het rapport en de baankaart op." : $"Nog geen Dinamo-blok voor melder {string.Join(", ", zonderBlok295)}.";
            ToonResultaat(verkenner.Status);
            if (!af295)
            {
                Activate();   // BUG #642
                MessageBox.Show(this,
                    $"De verkenning is gestopt, maar nog NIET voltooid: van melder {string.Join(", ", zonderBlok295)} is het Dinamo-blok nog niet bekend.\n\n" +
                    "Zet de loc op het traject van die melders en kies 'Vorige verkenning hervatten / uitbreiden'. Pas daarna kan 'Voltooide baan nogmaals checken' gebruikt worden.",
                    "Nog niet voltooid", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            // WAT (BUG #642): duidelijk melden dat de verkenning klaar is en de loc niet meer aangestuurd wordt, met de punten die nog open staan.
            // WAAROM (Marco 23-12 16:15): na het einde om 15:43 dacht Marco dat het programma hing (loc verplaatst, Dinamo spanningsloos); er stonden
            // overgeslagen taken en een onbekende melder in de kaart, maar dat zag je alleen in het rapport.
            var punten642 = verkenner.Kaart.Waarschuwingen.Take(6).ToList();
            FaseTekst.Text = punten642.Count > 0 ? $"Verkenning klaar, met {verkenner.Kaart.Waarschuwingen.Count} punt(en) om na te kijken" : "Verkenning voltooid";
            BezigTekst.Text = "De verkenning is gestopt; de loc wordt niet meer aangestuurd. " + BezigTekst.Text;
            Activate();
            MessageBox.Show(this,
                $"De verkenning is klaar; de loc wordt niet meer aangestuurd.\n\n{verkenner.Kaart.Melders.Count} melders, {verkenner.Kaart.Wissels.Count} wissels, {verkenner.Kaart.Kopsporen.Count} doodlopende einden en {verkenner.Kaart.VoorgesteldeBlokken.Count} voorgestelde blokken gevonden." +
                (punten642.Count > 0 ? $"\n\nLet op ({verkenner.Kaart.Waarschuwingen.Count} punt(en), zie het rapport):\n- " + string.Join("\n- ", punten642) : "") +
                "\n\nMet 'Rapport bekijken' zie je het volledige overzicht.",
                "Klaar", MessageBoxButton.OK, punten642.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            FaseTekst.Text = "Verkenning gestopt";
            BezigTekst.Text = "De voortgang is bewaard. Met 'Vorige verkenning hervatten' ga je later verder.";
            ToonResultaat(verkenner.Status);
        }
        catch (Exception ex)
        {
            FaseTekst.Text = "Verkenning afgebroken door een fout";
            BezigTekst.Text = ex.Message;
            ToonResultaat(verkenner.Status);
            MessageBox.Show(this, $"De verkenning is afgebroken:\n\n{ex.Message}\n\nDe voortgang is bewaard; na het oplossen kun je hervatten.",
                "Fout", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            // BUG #226: ook bij het einde (voltooid, gestopt of fout) de laatste stand wegschrijven
            if (_autoIns is { AutoTussenstandMinuten: > 0 }) SchrijfAutoTussenstand("einde van de verkenning");
            _bezig = false;
            _tijdTimer.Stop();
            SluitStilgevallen558();
            StopAlarm570();
            _cts?.Dispose();
            _cts = null;
            WerkKnoppenBij();
        }
    }

    // ===================================================================== BUG #558: loc stilgevallen

    /// <summary>Welke melders bezet waren bij de laatste controle, en sinds wanneer dat zo is.</summary>
    private string _bezet558 = "";
    private DateTime _bezetSinds558 = DateTime.Now;
    /// <summary>Het melding-venster "loc stilgevallen" (null = niet open).</summary>
    private Window? _stilVenster558;
    /// <summary>Al getoond voor deze stand van de melders (zelf dichtgeklikt = niet elke seconde opnieuw).</summary>
    private bool _getoond558;
    private static readonly TimeSpan StilNa558 = TimeSpan.FromMinutes(5);
    /// <summary>BUG #670: de verkenner zelf is klaar (de loc wordt niet meer aangestuurd), ook al staat de eindmelding nog open.</summary>
    private bool _verkennerKlaar670;

    /// <summary>
    /// WAT (BUG #558): elke seconde tijdens een verkenning kijken welke melders bezet zijn. Is al 5 minuten precies dezelfde ene melder bezet, dan een venster
    /// "de loc is stilgevallen" tonen (zonder de verkenning te stoppen). Verandert er daarna iets aan de bezette melders (de loc rijdt weer), dan gaat het
    /// venster vanzelf dicht.
    /// WAAROM (Marco 16-12): op een vuile baan valt de loc soms stil op één melder; dan zie je dat nu meteen, in plaats van pas na lang zoeken in het log.
    /// Niet in de simulatie (daar loopt de tijd sneller).
    /// </summary>
    private void ControleerStilgevallen558()
    {
        if (!_bezig || _verkennerKlaar670 || _sim is not null) { SluitStilgevallen558(); return; }   // BUG #670
        var bezet = HuidigBezet().OrderBy(x => x).ToList();
        var sleutel = string.Join(",", bezet);
        if (sleutel != _bezet558)
        {
            _bezet558 = sleutel;
            _bezetSinds558 = DateTime.Now;
            _getoond558 = false;
            SluitStilgevallen558();   // er veranderde iets: de loc rijdt weer
            return;
        }
        if (bezet.Count != 1 || _getoond558 || DateTime.Now - _bezetSinds558 < StilNa558) return;
        var tekst = new TextBlock
        {
            // BUG #572: niet meer stellig "vuil spoor"; de loc kan ook steeds tegen een stootjuk rijden (Marco 17-12, melder 24)
            Text = $"De loc staat al {(DateTime.Now - _bezetSinds558).TotalMinutes:0} minuten op melder {bezet[0]} en komt niet verder. Kijk even bij de baan: " +
                   "staat hij tegen het einde van het spoor (stootjuk), dan stop de verkenning en meld het; is hij stilgevallen (vuil spoor of wielen), " +
                   "duw hem dan even aan.\n\nDe verkenning loopt door; dit venster verdwijnt vanzelf zodra de loc weer rijdt.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), FontSize = 14
        };
        _stilVenster558 = new Window
        {
            Title = "Loc stilgevallen", Content = tekst, Owner = this, Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize
        };
        _getoond558 = true;
        _stilVenster558.Closed += (_, _) => _stilVenster558 = null;
        _stilVenster558.Show();   // niet-modaal: de verkenning en het scherm blijven werken
    }

    private void SluitStilgevallen558()
    {
        var v = _stilVenster558;
        _stilVenster558 = null;
        v?.Close();
    }

    // ===================================================================== BUG #570: luid alarm als er geen melder bezet is

    /// <summary>Sinds wanneer er tijdens de verkenning geen enkele melder bezet is (null = er is er wel een bezet).</summary>
    private DateTime? _leegSinds570;
    /// <summary>BUG #582: sinds wanneer een melder (volgens het laatste 'bezet'-bericht van de centrale) bezet is; bij 'vrij' gaat hij eruit.</summary>
    private readonly Dictionary<int, DateTime> _bezetSinds582 = new();
    private static readonly System.Text.RegularExpressions.Regex MelderRegel582 = new(@"melder (\d+) (bezet|vrij)");
    /// <summary>De speler van de alarmtoon (null = er klinkt geen alarm).</summary>
    private System.Media.SoundPlayer? _alarm570;
    /// <summary>Het venster bij het alarm, met de knop om de toon uit te zetten.</summary>
    private Window? _alarmVenster570;
    /// <summary>Zelf uitgezet met de knop: pas weer alarm nadat er eerst weer een melder bezet is geweest.</summary>
    private bool _alarmUit570;
    private static readonly TimeSpan AlarmNa570 = TimeSpan.FromMinutes(1);

    /// <summary>
    /// WAT (BUG #570): elke seconde tijdens een verkenning kijken of er een melder bezet is. Is er al meer dan 1 minuut geen enkele melder bezet, dan klinkt
    /// een luide, steeds herhaalde alarmtoon en verschijnt een venster met een knop om hem uit te zetten. Zodra er weer een melder bezet is, stopt de toon
    /// vanzelf en gaat het venster dicht. De verkenning zelf loopt gewoon door.
    /// WAAROM (Marco 17-12): "dan hoef ik niet steeds bij de laptop te blijven". Op de vuile testbaan valt de detectie soms weg of staat de loc stil op een
    /// stuk zonder stroom; dan hoor je dat nu door de ruimte heen. Niet in de simulatie (daar loopt de tijd sneller). Nog niet getest op Marco's pc.
    /// </summary>
    private void ControleerGeenMelders570()
    {
        // (pas als de verkenner draait: tijdens het verbinden en het eerste uitlezen van de melders is er nog niets bezet)
        if (!_bezig || _verkennerKlaar670 || _sim is not null || _verkenner is null) { StopAlarm570(); _leegSinds570 = null; return; }   // BUG #670
        // WAT (BUG #582): een melder telt pas als "gezien" als hij minstens 3 tellen achter elkaar bezet is. WAAROM (Marco 17-12: "je meldt niet dat er geen
        // bezetmelding is (alarm)"): melder 24 knipperde elke halve seconde bezet/vrij terwijl de loc stil tegen het stootjuk stond; elk kort 'bezet' zette
        // de teller van het alarm weer op nul.
        var nu582 = DateTime.Now;
        if (HuidigBezet().Any(m => !_bezetSinds582.TryGetValue(m, out var sinds) || nu582 - sinds >= TimeSpan.FromSeconds(3)))
        {
            _leegSinds570 = null;
            _alarmUit570 = false;
            StopAlarm570();   // er is weer een melder bezet: toon uit
            return;
        }
        _leegSinds570 ??= DateTime.Now;
        if (_alarm570 is not null || _alarmUit570 || DateTime.Now - _leegSinds570 < AlarmNa570) return;
        try
        {
            _alarm570 = new System.Media.SoundPlayer(new System.IO.MemoryStream(MaakAlarmToon570()));
            _alarm570.PlayLooping();
        }
        catch { _alarm570 = null; }   // geen geluidskaart: dan in ieder geval het venster
        var knop = new Button { Content = "Alarm uit", Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(16, 0, 16, 16), HorizontalAlignment = HorizontalAlignment.Right };
        var paneel = new StackPanel();
        paneel.Children.Add(new TextBlock
        {
            Text = $"Al meer dan {AlarmNa570.TotalMinutes:0} minuut is er geen enkele bezetmelder gezien. De loc is waarschijnlijk stilgevallen op een stuk zonder " +
                   "stroom (vuil spoor of wielen) of ontspoord.\n\nKijk even bij de baan. Het alarm stopt vanzelf zodra er weer een melder bezet is; de verkenning loopt door.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), FontSize = 14
        });
        paneel.Children.Add(knop);
        _alarmVenster570 = new Window
        {
            Title = "Geen bezetmelder gezien", Content = paneel, Owner = this, Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize
        };
        knop.Click += (_, _) => { _alarmUit570 = true; StopAlarm570(); };
        _alarmVenster570.Closed += (_, _) => { if (_alarmVenster570 is not null) { _alarmVenster570 = null; _alarmUit570 = true; StopAlarm570(); } };
        _alarmVenster570.Show();   // niet-modaal
    }

    private void StopAlarm570()
    {
        var a = _alarm570; _alarm570 = null;
        try { a?.Stop(); a?.Dispose(); } catch { }
        var v = _alarmVenster570; _alarmVenster570 = null;
        v?.Close();
    }

    /// <summary>
    /// WAT (BUG #570): maakt de alarmtoon als WAV-bestand in het geheugen: twee hoge tonen om en om (880 en 1320 Hz, elk 0,35 s), op vol volume, zodat hij
    /// boven het geluid van de baan uit komt. WAAROM: een gewoon Windows-geluidje is kort en zacht; dit klinkt door tot er weer een melder bezet is.
    /// </summary>
    internal static byte[] MaakAlarmToon570()
    {
        const int rate = 22050;
        var monsters = new List<short>();
        void Toon(double hz, double sec) { int n = (int)(rate * sec); for (int i = 0; i < n; i++) { double v = Math.Sin(2 * Math.PI * hz * i / rate) * 1.6; monsters.Add((short)(Math.Clamp(v, -1, 1) * 30000)); } }
        void Stilte(double sec) { for (int i = 0; i < (int)(rate * sec); i++) monsters.Add(0); }
        Toon(880, 0.35); Stilte(0.05); Toon(1320, 0.35); Stilte(0.25);
        using var ms = new System.IO.MemoryStream();
        using var w = new System.IO.BinaryWriter(ms);
        int data = monsters.Count * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + data); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(data);
        foreach (var m in monsters) w.Write(m);
        w.Flush();
        return ms.ToArray();
    }

    private void ToonResultaat(VerkenStatus st)
    {
        // Alleen aanroepen als de verkenner NIET (meer) loopt, of met een losse kopie.
        _laatsteStatusJson = st.AlsJson();
        ResultaatBox.Text = Rapport.AlsTekst(st.Kaart);
        Tabs.SelectedItem = ResultaatTab;
    }

    /// <summary>Vraag van de verkenner aan de gebruiker (bijv. "zet de loc terug op melder
    /// X"). Draait op de UI-thread; de verkenner wacht zolang.</summary>
    private Task<bool> VraagGebruiker(string titel, string tekst)
    {
        return Dispatcher.InvokeAsync(() =>
        {
            var sim = _sim;
            string extra = sim is not null ? "\n\n(Simulatie: bij OK zet het programma de loc zelf terug.)" : "";
            var r = MessageBox.Show(this, tekst + extra, titel, MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (r == MessageBoxResult.OK && sim is not null)
            {
                var m = Regex.Match(tekst, @"op melder (\d+), zodat");
                if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
            }
            return r == MessageBoxResult.OK;
        }).Task;
    }

    /// <summary>BUG #79: Ja/Nee/Annuleren voor de verkenner (true = Ja, false = Nee, null = Annuleren).</summary>
    private Task<bool?> VraagJaNeeGebruiker(string titel, string tekst)
    {
        return Dispatcher.InvokeAsync(() =>
        {
            var r = MessageBox.Show(this, tekst, titel, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.No);
            return r == MessageBoxResult.Yes ? true : r == MessageBoxResult.No ? (bool?)false : null;
        }).Task;
    }

    /// <summary>BUG #79: vraagt een wisseladres met een klein invoervenster (null = geannuleerd). NIET gecompileerd/getest.</summary>
    private Task<int?> VraagAdresGebruiker(string titel, string tekst)
    {
        return Dispatcher.InvokeAsync(() =>
        {
            int? resultaat = null;
            var invoer = new TextBox { Margin = new Thickness(0, 8, 0, 8), MinWidth = 120 };
            var ok = new Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var annuleer = new Button { Content = "Annuleren", Width = 80, IsCancel = true };
            var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            knoppen.Children.Add(ok); knoppen.Children.Add(annuleer);
            var paneel = new StackPanel { Margin = new Thickness(16) };
            paneel.Children.Add(new TextBlock { Text = tekst, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
            paneel.Children.Add(invoer); paneel.Children.Add(knoppen);
            var venster = new Window
            {
                Title = titel, Content = paneel, Owner = this, SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
            };
            ok.Click += (_, _) =>
            {
                if (int.TryParse(invoer.Text.Trim(), out var a) && a > 0) { resultaat = a; venster.DialogResult = true; }
                else MessageBox.Show(venster, "Geef een geheel wisseladres op.", titel, MessageBoxButton.OK, MessageBoxImage.Information);
            };
            venster.Loaded += (_, _) => invoer.Focus();
            venster.ShowDialog();
            return resultaat;
        }).Task;
    }

    private void LiveToepassen_Click(object sender, RoutedEventArgs e)
    {
        if (_verkenner is null || !_bezig) return;
        try
        {
            int verken = Geheel(LiveVerkenBox, "Verkensnelheid", 1, 126);
            int kruip = Geheel(LiveKruipBox, "Kruipsnelheid", 1, 126);
            int stappen = _verkenner.Status.Instellingen.LocStappen;
            if (kruip > verken)
                throw new FormatException($"De kruipsnelheid ({kruip}) is hoger dan de verkensnelheid ({verken}).");
            if (stappen <= 28 && verken > stappen)
                throw new FormatException($"De decoder heeft {stappen} rijstappen; de verkensnelheid mag daar niet boven komen.");
            _verkenner.PasSnelhedenAan(verken, kruip);
            VerkensnelheidBox.Text = verken.ToString();
            KruipsnelheidBox.Text = kruip.ToString();
            BewaarKeuzes(_verkenner.Status.Instellingen);
        }
        catch (FormatException ex)
        {
            MessageBox.Show(this, ex.Message, "Snelheid aanpassen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Pauze_Click(object sender, RoutedEventArgs e)
    {
        if (_verkenner is null || !_bezig) return;
        if (_verkenner.Gepauzeerd)
        {
            _verkenner.Hervat();
            PauzeKnop.Content = "Pauze";
        }
        else
        {
            _verkenner.Pauzeer();
            PauzeKnop.Content = "Hervat";
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (!_bezig) return;
        var r = MessageBox.Show(this, "De verkenning stoppen? De voortgang blijft bewaard, je kunt later hervatten.",
            "Stoppen", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) _cts?.Cancel();
    }

    private void Noodstop_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_verkenner is not null && _bezig)
            {
                _verkenner.Noodstop();
                if (!_verkenner.Gepauzeerd)
                {
                    _verkenner.Pauzeer();
                    PauzeKnop.Content = "Hervat";
                }
                MessageBox.Show(this, "Noodstop gegeven. De verkenning staat op pauze.\n\nControleer de loc (ontspoord? staat hij nog op een melder?) en klik dan op 'Hervat', of op 'Stoppen'.",
                    "Noodstop", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else if (_hw is not null)
            {
                _hw.Noodstop();
                if (int.TryParse(LocAdresBox.Text, out int adres))
                {
                    int stappen = LocStappenCombo.SelectedItem is int s ? s : 28;
                    if (_hw.LocCommandoVereistBlok)
                    {
                        var blokken = new VerkenInstellingen { DinamoBlokken = DinamoBlokkenBox.Text }.DinamoBlokLijst();
                        foreach (var b in blokken) _hw.ZetLocSnelheid(adres, 0, true, b, stappen);
                    }
                    else _hw.ZetLocSnelheid(adres, 0, true, 0, stappen);
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Noodstop", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void WerkKnoppenBij()
    {
        bool verbonden = _hw is not null && _hw.Verbonden;
        InstellingenPaneel.IsEnabled = !_bezig;
        LivePaneel.IsEnabled = _bezig;
        VerbindenKnop.IsEnabled = !_bezig;
        OntkoppelenKnop.IsEnabled = !_bezig && verbonden;
        StartKnop.IsEnabled = !_bezig && verbonden;
        HervatVorigeKnop.IsEnabled = !_bezig;
        ControleKnop.IsEnabled = !_bezig && verbonden;
        PauzeKnop.IsEnabled = _bezig;
        StopKnop.IsEnabled = _bezig;
        NoodstopKnop.IsEnabled = verbonden;
    }

    // =====================================================================
    // Weergave
    // =====================================================================

    private void VoegLogToe(VerkenLog.Regel r)
    {
        var (kleur, gewicht) = r.Soort switch
        {
            LogSoort.Stap => (Brushes.MidnightBlue, FontWeights.SemiBold),
            LogSoort.Vondst => (Brushes.SeaGreen, FontWeights.SemiBold),
            LogSoort.Waarschuwing => (Brushes.DarkOrange, FontWeights.SemiBold),
            LogSoort.Fout => (Brushes.Firebrick, FontWeights.Bold),
            LogSoort.Rijden => (Brushes.DimGray, FontWeights.Normal),
            _ => (Brushes.Black, FontWeights.Normal)
        };
        _logRegels.Add(new LogItem { Tekst = VerkenLog.Opmaak(r), Kleur = kleur, Gewicht = gewicht });
        while (_logRegels.Count > 5000) _logRegels.RemoveAt(0);
        LogLijst.ScrollIntoView(_logRegels[^1]);
    }

    private void ToonVoortgang(VerkenVoortgang v)
    {
        FaseTekst.Text = v.Fase;
        BezigTekst.Text = v.Bezig;
        TellerMelders.Text = $"Melders: {v.GevondenMelders}";
        TellerWissels.Text = $"Wissels: {v.GevondenWissels}";
        TellerAdressen.Text = $"Nog te testen adressen: {v.TeTestenAdressen}";
        TellerOpdrachten.Text = $"Opdrachten: {v.AfgerondeOpdrachten} klaar, {v.OpenOpdrachten} open";
        TellerKortsluit.Text = $"Kortsluitingen: {v.Kortsluitingen}";
        // BUG #589 (Marco 17-12): aantal gevonden kopsporen/stootjukken bovenin
        TellerKopsporen.Text = v.Kopsporen >= 0 ? $"Kopsporen/stootjukken: {v.Kopsporen}" : "Kopsporen/stootjukken: -";
    }

    // =====================================================================
    // Exporteren
    // =====================================================================

    private static VerkenStatus? LaadVoortgang()
    {
        try
        {
            if (File.Exists(VoortgangPad)) return VerkenStatus.VanJson(File.ReadAllText(VoortgangPad));
        }
        catch { }
        return null;
    }

    /// <summary>Een veilige kopie van de huidige baankaart (ook tijdens een lopende verkenning).</summary>
    /// <summary>De melders die nu bezet zijn volgens de lopende verkenning (leeg als er geen verkenning loopt); voor de schema-vensters die automatisch verversen.</summary>
    private IReadOnlyCollection<int> HuidigBezet() => _verkenner?.BezetteMelders ?? (IReadOnlyCollection<int>)Array.Empty<int>();

    private Baankaart? HuidigeKaart()
    {
        string? json = _laatsteStatusJson;
        if (json is null && File.Exists(VoortgangPad))
        {
            try { json = File.ReadAllText(VoortgangPad); } catch { }
        }
        if (json is null) return null;
        var kaart = VerkenStatus.VanJson(json)?.Kaart;
        if (kaart is not null && !kaart.Voltooid)
        {
            kaart.VoorgesteldeBlokken = BlokVoorstel.Bereken(kaart); // tussenstand: voorstel alvast tonen
            kaart.Wisselstraatvoorstellen = WisselstraatVoorstel.Bereken(kaart);
        }
        return kaart;
    }

    private Baankaart? KaartOfMelding()
    {
        var k = HuidigeKaart();
        if (k is null)
            MessageBox.Show(this, "Er is nog geen resultaat. Start eerst een verkenning.", "Geen resultaat", MessageBoxButton.OK, MessageBoxImage.Information);
        return k;
    }

    /// <summary>BUG #112: het controleverslag in een eigen venster met alle regels, en knoppen om het op te slaan, te kopiëren of af te drukken.
    /// Nog niet getest op de baan; dit WPF-deel is niet gecompileerd.</summary>
    private void ToonControleVerslag(ControleVerslag vs)
    {
        string tekst = Rapport.ControleAlsTekst(vs) + "\nStuur bij verschillen dit verslag en het logboek, dan los ik ze op.\n";
        var venster = new Window { Title = "Controle klaar", Owner = this, Width = 820, Height = 620, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var raster = new Grid { Margin = new Thickness(12) };
        raster.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        raster.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var box = new TextBox { Text = tekst, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FontSize = 13 };
        Grid.SetRow(box, 0);
        raster.Children.Add(box);
        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        Button Knop(string t, RoutedEventHandler h) { var b = new Button { Content = t, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(6, 0, 0, 0) }; b.Click += h; knoppen.Children.Add(b); return b; }
        Knop("Opslaan als tekst", (_, _) => Schrijf(KiesBestand($"controle_{Datumstempel()}.txt", "Tekstbestand (*.txt)|*.txt"), tekst));
        Knop("Opslaan als webpagina", (_, _) => Schrijf(KiesBestand($"controle_{Datumstempel()}.html", "Webpagina (*.html)|*.html"), Rapport.ControleAlsHtml(vs)));
        Knop("Kopiëren", (_, _) => { try { Clipboard.SetText(tekst); } catch (Exception ex) { MessageBox.Show(venster, ex.Message, "Kopiëren mislukt", MessageBoxButton.OK, MessageBoxImage.Error); } });
        Knop("Afdrukken", (_, _) =>
        {
            try
            {
                var dlg = new PrintDialog();
                if (dlg.ShowDialog() != true) return;
                var doc = new System.Windows.Documents.FlowDocument(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run(tekst)))
                { FontFamily = new FontFamily("Consolas"), FontSize = 11, PagePadding = new Thickness(50), PageWidth = dlg.PrintableAreaWidth, PageHeight = dlg.PrintableAreaHeight, ColumnWidth = dlg.PrintableAreaWidth };
                dlg.PrintDocument(((System.Windows.Documents.IDocumentPaginatorSource)doc).DocumentPaginator, "Controle van de baan");
            }
            catch (Exception ex) { MessageBox.Show(venster, ex.Message, "Afdrukken mislukt", MessageBoxButton.OK, MessageBoxImage.Error); }
        });
        Knop("Sluiten", (_, _) => venster.Close());
        Grid.SetRow(knoppen, 1);
        raster.Children.Add(knoppen);
        venster.Content = raster;
        venster.ShowDialog();
    }

    private string? KiesBestand(string standaardNaam, string filter)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = standaardNaam, Filter = filter, AddExtension = true };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    /// <summary>BUG #226: schrijft rapport, logboek, hardwarelog en baankaart naar de map voor automatische tussenstanden. Een fout komt alleen in het logboek.</summary>
    private void SchrijfAutoTussenstand(string reden)
    {
        _laatsteAutoTussenstand = DateTime.Now;
        if (_autoIns is not { } ai) return;
        var map = AutoTussenstand.Map(ai.AutoTussenstandMap);   // BUG #233
        try
        {
            var hw = new System.Text.StringBuilder();
            hw.AppendLine("Baanverkenner - hardware-communicatie (zonder keepalives)");
            foreach (var r in HardwareCommunicatieLog.Regels)
                hw.AppendLine($"{r.Tijdstip:yyyy-MM-dd HH:mm:ss.fff}  {r.Richting,-4} {r.Tekst}");
            // BUG #654: het feitenboek (wat de verkenner over de baan weet, in gewone taal) gaat mee met de tussenstand
            string? feiten654 = null;
            try { if (_verkenner is BaanVerkenner2 v654 && HuidigeKaart() is { } k654) feiten654 = Feitenboek.Maak(v654.Kennis, k654, DateTime.Now); } catch { /* mag nooit storen */ }
            var bestanden = AutoTussenstand.Schrijf(map, HuidigeKaart(), _log?.AlsTekst(), hw.ToString(), DateTime.Now, reden, out var fout, feiten654);
            if (fout is not null) _log?.Waarschuwing($"Automatische tussenstand naar {map} mislukte: {fout}");
            else _log?.Info($"Automatische tussenstand ({reden}) geschreven naar {map}: {bestanden.Count} bestanden.");
        }
        catch (Exception ex) { _log?.Waarschuwing($"Automatische tussenstand mislukte: {ex.Message}"); }
    }

    private static string Datumstempel() => DateTime.Now.ToString("yyyy-MM-dd_HHmm");

    private void Schrijf(string? pad, string inhoud)
    {
        if (pad is null) return;
        try
        {
            File.WriteAllText(pad, inhoud, System.Text.Encoding.UTF8);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Opslaan mislukt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RapportOpenen_Click(object sender, RoutedEventArgs e)
    {
        var k = KaartOfMelding();
        if (k is null) return;
        try
        {
            var pad = Path.Combine(Path.GetTempPath(), "baanverkenner-rapport.html");
            File.WriteAllText(pad, Rapport.AlsHtml(k), System.Text.Encoding.UTF8);
            Process.Start(new ProcessStartInfo(pad) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Rapport openen mislukt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Importeren_Click(object sender, RoutedEventArgs e)
    {
        var k = KaartOfMelding();
        if (k is null) return;
        if (!k.Voltooid)
        {
            var r = MessageBox.Show(this, "De verkenning is nog niet voltooid. De baankaart bevat alleen wat tot nu toe gevonden is. Toch klaarzetten voor Modeltreinbesturing?",
                "Tussenstand", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        try { BaankaartOverdracht.Zet(k); }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Klaarzetten mislukt", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        string? exe = ZoekModeltreinbesturing();
        string uitleg = "De baankaart staat klaar voor Modeltreinbesturing.\n\nKies daar Beheren > Baankaart importeren (Baanverkenner)… en antwoord Ja op de vraag om de klaargezette baankaart te importeren. " +
                        "Je kunt de import daar nog terugdraaien. Niet getest op de baan.";
        if (exe is null)
        {
            MessageBox.Show(this, uitleg + "\n\nModeltreinbesturing is niet automatisch gevonden: open het zelf.", "Klaargezet", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var start = MessageBox.Show(this, uitleg + "\n\nModeltreinbesturing nu openen?", "Klaargezet", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (start != MessageBoxResult.Yes) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Openen mislukt", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    /// <summary>Zoekt Modeltreinbesturing.exe naast of vlak bij de Baanverkenner.</summary>
    private static string? ZoekModeltreinbesturing()
    {
        try
        {
            var basis = new DirectoryInfo(AppContext.BaseDirectory);
            var kandidaten = new List<string> { Path.Combine(basis.FullName, "Modeltreinbesturing.exe") };
            for (var d = basis; d is not null && kandidaten.Count < 12; d = d.Parent)
            {
                kandidaten.Add(Path.Combine(d.FullName, "Modeltreinbesturing.exe"));
                kandidaten.Add(Path.Combine(d.FullName, "Modeltreinbesturing", "Modeltreinbesturing.exe"));
                if (d.Parent is not null) break;
            }
            var ouder = basis.Parent;
            if (ouder is not null)
                foreach (var sub in ouder.GetDirectories())
                    kandidaten.Add(Path.Combine(sub.FullName, "Modeltreinbesturing.exe"));
            return kandidaten.FirstOrDefault(File.Exists);
        }
        catch { return null; }
    }

    private RijregelaarWindow? _rijregelaar;

    /// <summary>WAT: opent de rijregelaar (handbediening van één loc via alle Dinamo-blokken). Er is er maar één tegelijk open.
    /// WAAROM (Marco 29-11 08:33): een losse module om de loc zelf te laten rijden met een schuifregelaar en de locfuncties te schakelen.</summary>
    private void Rijregelaar_Click(object sender, RoutedEventArgs e)
    {
        if (_rijregelaar is { IsLoaded: true }) { _rijregelaar.Activate(); return; }
        int.TryParse(LocAdresBox.Text.Trim(), out int adres);
        int stappen = LocStappenCombo.SelectedItem is int s ? s : 28;
        var blokken = new VerkenInstellingen { DinamoBlokken = DinamoBlokkenBox.Text }.DinamoBlokLijst();
        _rijregelaar = new RijregelaarWindow(() => _hw, adres, stappen, blokken, () => _bezig || _ijkBezig) { Owner = this };
        _rijregelaar.Closed += (_, _) => _rijregelaar = null;
        _rijregelaar.Show();
    }

    private IjkenWindow? _ijken;
    private bool _ijkBezig;

    /// <summary>WAT: opent de snelheidsijking (Marco 29-11 09:19). Tijdens de ijking zijn de rijregelaar en het starten van een verkenning geblokkeerd.</summary>
    private void Ijken_Click(object sender, RoutedEventArgs e)
    {
        if (_ijken is { IsLoaded: true }) { _ijken.Activate(); return; }
        int.TryParse(LocAdresBox.Text.Trim(), out int adres);
        int stappen = LocStappenCombo.SelectedItem is int s ? s : 28;
        // BUG #455: voor de meetrit van de sectielengtes de instellingen uit het scherm en de bewaarde verkenning (voortgang.json)
        _ijken = new IjkenWindow(() => _hw, MaakIjkKlok, HuidigeKaart, adres, stappen, "", () => _bezig, b => _ijkBezig = b,
            () => { try { return LaadVoortgang() is { } st ? (LeesInstellingen(), st) : null; } catch { return null; } }, VraagGebruiker) { Owner = this };
        _ijken.Closed += (_, _) => { _ijken = null; _ijkBezig = false; };
        _ijken.Show();
    }

    /// <summary>
    /// WAT (BUG #529): leest de configuratie van het Dinamo-systeem uit (alleen lezen) en opent het rapport in de browser. Het rapport wordt ook
    /// bewaard in %AppData%\Modeltreinbesturing\Rapporten (met datum en tijd in de naam).
    /// WAAROM (Marco 13-12): alle instellingen en alle hardware van het Dinamo-systeem kunnen zien zonder DinamoConfig en zonder iets te wijzigen.
    /// </summary>
    private async void DinamoConfig_Click(object sender, RoutedEventArgs e)
    {
        if (_hw is not DinamoHardware dinamo || !dinamo.Verbonden)
        {
            MessageBox.Show(this, "Verbind eerst met de Dinamo (centrale \"Dinamo\", knop Verbinden).", "Dinamo-configuratie", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_bezig || _ijkBezig)
        {
            MessageBox.Show(this, "Er loopt nog een verkenning of ijking. Stop die eerst; het uitlezen duurt ongeveer een minuut.", "Dinamo-configuratie", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var config = new DinamoConfiguratie();
        void Antwoord(byte[] p) { lock (config) config.Verwerk(p); }
        DinamoConfigKnop.IsEnabled = false;
        dinamo.SysteemAntwoord529 += Antwoord;
        try
        {
            var voortgang = new Progress<string>(t => VerbindingStatus.Text = t);
            await config.LeesAsync(dinamo.StuurLeesverzoek529, voortgang);
            string map = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Rapporten");
            Directory.CreateDirectory(map);
            string pad = System.IO.Path.Combine(map, $"dinamo-configuratie_{DateTime.Now:yyyy-MM-dd_HHmm}.html");
            string html;
            lock (config) html = config.MaakHtml();
            File.WriteAllText(pad, html, System.Text.Encoding.UTF8);
            HardwareCommunicatieLog.Log("Info", $"Dinamo-configuratie uitgelezen (BUG #529): {SysteemNaam(config)}; rapport {pad}");
            Process.Start(new ProcessStartInfo(pad) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Uitlezen mislukt: " + ex.Message, "Dinamo-configuratie", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            dinamo.SysteemAntwoord529 -= Antwoord;
            DinamoConfigKnop.IsEnabled = true;
        }

        static string SysteemNaam(DinamoConfiguratie c) =>
            $"{DinamoConfiguratie.SysteemTypeNaam(c.SysteemType)} {c.SysteemVersie}, protocol {c.ProtocolVersie}, {c.Gevonden.Count()} module(s)";
    }

    /// <summary>BUG #549: de hardware is sinds het (laatste) verbinden al bepaald; dan niet bij elke nieuwe verkenning opnieuw.</summary>
    private bool _hardwareBepaald549;

    private async void HardwareBepalen_Click(object sender, RoutedEventArgs e) => await BepaalHardware549(true);

    /// <summary>
    /// WAT (BUG #549): leest de modules van de Dinamo uit (alleen lezen, ~20 s) en vult in het scherm in: de Dinamo-blokken, het hoogste
    /// meldernummer en het bereik van de wisseladressen, afgeleid uit de gevonden TM-H/TM44's en PM32's (DinamoConfiguratie.BepaalCapaciteit549).
    /// Daarna een melding met wat er gevonden en ingevuld is; alles blijft in het scherm aan te passen.
    /// WAAROM (Marco 15-12): "bij een nieuwe verkenning eerst de hardware bepalen/uitlezen en dan zelf de aantallen secties, blokken en wissels
    /// invullen". Op een andere baan (andere Dinamo) klopten de standaardwaarden (blok 1-16, melder 1-64, wissel 1-32) niet met de hardware.
    /// </summary>
    /// <returns>false als de gebruiker na de melding wil stoppen (bij het starten van een verkenning).</returns>
    private async Task<bool> BepaalHardware549(bool handmatig)
    {
        if (_hw is not DinamoHardware dinamo || !dinamo.Verbonden)
        {
            if (handmatig) MessageBox.Show(this, "Verbind eerst met de Dinamo (centrale \"Dinamo\", knop Verbinden).", "Hardware bepalen", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
        var config = new DinamoConfiguratie();
        void Antwoord(byte[] p) { lock (config) config.Verwerk(p); }
        HardwareBepalenKnop.IsEnabled = false;
        dinamo.SysteemAntwoord529 += Antwoord;
        try
        {
            await config.LeesModulesAsync(dinamo.StuurLeesverzoek529, new Progress<string>(t => VerbindingStatus.Text = t));
            DinamoConfiguratie.Capaciteit549? cap;
            lock (config) cap = config.BepaalCapaciteit549();
            _hardwareBepaald549 = true;
            if (cap is null)
            {
                VerbindingStatus.Text = "Hardware bepalen: geen TM-H/TM44 of PM32 gevonden; de instellingen blijven zoals ze zijn.";
                if (handmatig) MessageBox.Show(this, "De Dinamo meldde geen TM-H/TM44- of PM32-modules. De instellingen zijn niet veranderd.", "Hardware bepalen", MessageBoxButton.OK, MessageBoxImage.Information);
                return true;
            }
            var ingevuld = new List<string>();
            if (cap.AantalBlokken > 0) { DinamoBlokkenBox.Text = cap.Blokken; HoogsteMelderBox.Text = cap.HoogsteMelder.ToString(); ingevuld.Add($"Dinamo-blokken: {cap.Blokken}"); ingevuld.Add($"Hoogste meldernummer: {cap.HoogsteMelder}"); }
            if (cap.WisselTot > 0) { AdresVanBox.Text = cap.WisselVan.ToString(); AdresTotBox.Text = cap.WisselTot.ToString(); ingevuld.Add($"Wisseladressen: {cap.WisselVan} t/m {cap.WisselTot}"); }
            string tekst = "Gevonden hardware:\n- " + string.Join("\n- ", cap.Uitleg) + "\n\nIngevuld:\n- " + string.Join("\n- ", ingevuld)
                + "\n\nDit is wat deze hardware kan aansturen; u kunt het in het scherm nog aanpassen (bijv. alleen de wisseladressen die echt gebruikt worden: dat scheelt veel tijd).";
            HardwareCommunicatieLog.Log("Info", "Hardware bepaald (BUG #549): " + string.Join("; ", cap.Uitleg) + " -> " + string.Join("; ", ingevuld));
            VerbindingStatus.Text = "Hardware bepaald: " + string.Join(", ", ingevuld) + ".";
            if (handmatig)
            {
                MessageBox.Show(this, tekst, "Hardware bepalen", MessageBoxButton.OK, MessageBoxImage.Information);
                return true;
            }
            return MessageBox.Show(this, tekst + "\n\nVerkenning nu starten met deze instellingen?", "Hardware bepaald", MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK;
        }
        catch (Exception ex)
        {
            if (handmatig) MessageBox.Show(this, "Hardware bepalen mislukt: " + ex.Message, "Hardware bepalen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return true;
        }
        finally
        {
            dinamo.SysteemAntwoord529 -= Antwoord;
            HardwareBepalenKnop.IsEnabled = true;
        }
    }

    /// <summary>WAT: de klok voor de ijking: bij de simulatie de versnelde klok die de proefbaan laat bewegen, anders de gewone klok.</summary>
    private IKlok MaakIjkKlok()
    {
        if (_sim is null) return new EchteKlok();
        var vk = new VersneldeKlok(SimTempo());
        vk.Getikt += _sim.Tik;
        return vk;
    }

    private void Blokkenschema_Click(object sender, RoutedEventArgs e)
    {
        if (KaartOfMelding() is null) return;
        new BlokkenschemaWindow(HuidigeKaart, HuidigBezet) { Owner = this }.Show();
    }

    private void Melderschema_Click(object sender, RoutedEventArgs e)
    {
        if (KaartOfMelding() is null) return;
        new MelderschemaWindow(HuidigeKaart, HuidigBezet) { Owner = this }.Show();
    }

    /// <summary>BUG #658: het venster met elke sectieovergang en de wisselstand van dat moment (ververst elke 2 s).</summary>
    private void Overgangen_Click(object sender, RoutedEventArgs e)
    {
        new OvergangenWindow(() => (_verkenner as BaanVerkenner2)?.Kennis) { Owner = this }.Show();
    }

    private void RapportHtml_Click(object sender, RoutedEventArgs e)
    {
        var k = KaartOfMelding();
        if (k is null) return;
        Schrijf(KiesBestand($"baanrapport_{Datumstempel()}.html", "Webpagina (*.html)|*.html"), Rapport.AlsHtml(k));
    }

    private void RapportTekst_Click(object sender, RoutedEventArgs e)
    {
        var k = KaartOfMelding();
        if (k is null) return;
        Schrijf(KiesBestand($"baanrapport_{Datumstempel()}.txt", "Tekstbestand (*.txt)|*.txt"), Rapport.AlsTekst(k));
    }

    private void Baankaart_Click(object sender, RoutedEventArgs e)
    {
        var k = KaartOfMelding();
        if (k is null) return;
        if (!k.Voltooid)
        {
            var r = MessageBox.Show(this, "De verkenning is nog niet voltooid. De baankaart bevat alleen wat tot nu toe gevonden is. Toch opslaan?",
                "Tussenstand", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }
        Schrijf(KiesBestand($"baankaart_{Datumstempel()}.json", "Baankaart (*.json)|*.json"), k.AlsJson());
    }

    private void LogOpslaan_Click(object sender, RoutedEventArgs e)
    {
        if (_log is null)
        {
            MessageBox.Show(this, "Er is nog geen logboek in deze sessie.", "Logboek", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Schrijf(KiesBestand($"baanverkenner-log_{Datumstempel()}.txt", "Tekstbestand (*.txt)|*.txt"), _log.AlsTekst());
    }

    private void HardwareLog_Click(object sender, RoutedEventArgs e)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Baanverkenner - hardware-communicatie (zonder keepalives)");
        foreach (var r in HardwareCommunicatieLog.Regels)
            sb.AppendLine($"{r.Tijdstip:yyyy-MM-dd HH:mm:ss.fff}  {r.Richting,-4} {r.Tekst}");
        Schrijf(KiesBestand($"hardwarelog_{Datumstempel()}.txt", "Tekstbestand (*.txt)|*.txt"), sb.ToString());
    }

    // =====================================================================
    // Afsluiten
    // =====================================================================

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_bezig)
        {
            var r = MessageBox.Show(this, "Er loopt nog een verkenning. Afsluiten stopt de loc en bewaart de voortgang. Afsluiten?",
                "Afsluiten", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) { e.Cancel = true; return; }
            try { _verkenner?.Noodstop(); } catch { }
            _cts?.Cancel();
        }
        HardwareCommunicatieLog.NieuweRegel -= HardwareRegelBinnen;
        OntkoppelHuidige();
    }
}
