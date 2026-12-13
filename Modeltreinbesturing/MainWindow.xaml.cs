using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Modeltreinbesturing.Hardware;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

public partial class MainWindow : Window
{
    private readonly BlokBeheerder _beheerder = new();
    private readonly BaanOntwerpBeheerder _baanBeheerder = new();
    private readonly WisselstraatBeheerder _wisselstraatBeheerder = new();
    private readonly RichtingsverbodBeheerder _richtingsverbodBeheerder = new();
    private readonly StopverbodBeheerder _stopverbodBeheerder = new();
    private readonly StopverbodStilstandBeheerder _stopverbodStilstandBeheerder = new();
    private readonly TreinrouteBeheerder _routeBeheerder;
    private readonly TreintypeBeheerder _treintypeBeheerder = new();
    private readonly TreinBeheerder _treinBeheerder = new();
    private readonly HardwareBeheerder _hardwareBeheerder = new();
    private readonly SnelheidsMetingBeheerder _snelheidsMetingBeheerder;

    private readonly BlokgroepBeheerder _blokgroepBeheerder = new();
    private readonly GebruikersBeheerder _gebruikersBeheerder = new();
    private readonly ActieBeheerder _actieBeheerder = new();
    private readonly OnderhoudsBeheerder _onderhoudsBeheerder = new();
    private readonly SnelleKlokBeheerder _snelleKlokBeheerder = new();
    private readonly DispatcherTimer _autosaveTimer470 = new() { Interval = TimeSpan.FromSeconds(30) };
    private DateTime _laatsteHerinit503 = DateTime.MinValue;
    /// <summary>BUG #507: tijdstip van de laatste kortsluitmelding (of opheffing) van een Dinamo-blok. Melders die vlak daarna bezet melden zijn geen
    /// spookmelding: tijdens/na een kortsluiting geven de bezetmelders van die blokken vaak kort een valse bezetmelding.</summary>
    private readonly Dictionary<int, DateTime> _laatsteNoodstop509 = new();   // BUG #509: laatste volledige noodstop per Dinamo-blok
    private DateTime _laatsteHerhaalLog509 = DateTime.MinValue;
    private long _laatsteBlokAlarm507Ticks;   // via Interlocked: de Dinamo meldt op de seriële thread
    private DateTime _laatsteBlokAlarm507
    {
        get => new DateTime(System.Threading.Interlocked.Read(ref _laatsteBlokAlarm507Ticks));
        set => System.Threading.Interlocked.Exchange(ref _laatsteBlokAlarm507Ticks, value.Ticks);
    }   // BUG #503: wanneer de wissels na een foutstatus voor het laatst opnieuw gestuurd zijn
    private string? _autosaveHandtekening470;   // eerste tik bewaart altijd: dan staat de juiste stand er meteen
    private readonly DispatcherTimer _beursModusTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private Gebruiker? _ingelogdeGebruiker;
    private BaanontwerpWindow? _baanontwerpWindow;
    private BaanontwerpWindow? _baanoverzichtKijkWindow;
    private HelpWindow? _helpWindow;
    private HardwareLogDialog? _hardwareLogDialog;
    private TreinrouteWindow? _treinrouteWindow;

    private const double BlokGrootte = 50;

    // Sleep-status
    private Blok? _gesleeptBlok;
    private double _sleepStartX, _sleepStartY;
    private bool _isSlepen;

    private Blok? _geselecteerdBlok;
    private BlokRelatie? _geselecteerdRelatie;

    public MainWindow()
    {
        InitializeComponent();
        VensterInstellingen.Toepassen(this, "MainWindow");
        _snelheidsMetingBeheerder = new SnelheidsMetingBeheerder(_hardwareBeheerder);
        // BUG #458: analoge locs - de hardwarelaag vraagt live aan het project welke locs analoog zijn, welke blokken andersom aangesloten zijn en welke loc
        // in welk blok staat (zodat er nooit analoge spanning naar een blok met een DCC-loc gaat, en nooit DCC naar het blok van een analoge loc)
        _hardwareBeheerder.Analoog.IsAnaloog = adres => _treinBeheerder.Treinen.Any(t => t.IsAnaloog && t.DecoderAdres == adres);
        _hardwareBeheerder.Analoog.PolariteitOmgekeerd = nr => _beheerder.Blokken.Any(b => b.Nummer == nr && b.AnaloogPolariteitOmgekeerd);
        // BUG #533: eerst de geplaatste loc; anders de loc waarvan een lopende (of net door kortsluiting gestopte) rit dit blok gebruikt.
        _hardwareBeheerder.Analoog.LocInBlok = nr => _beheerder.Blokken.FirstOrDefault(b => b.Nummer == nr) is { } blok458 && _beheerder.LocOpBlok(blok458) is { } t458
            ? t458.DecoderAdres : _treinrouteWindow?.LocVoorBlok533(nr);
        // BUG #537: zet iemand een DCC-loc in een blok (slepen) terwijl hij niet rijdt, dan dat blok meteen DCC geven (snelheid 0). Anders kan het
        // blok "stil" staan (#535), trekt de loc geen stroom en vindt het programma hem niet (Marco 13-12 10:34, loc 5408 in blok 1).
        _beheerder.LocGeplaatst537 += (blok537, trein537) =>
        {
            if (trein537.IsAnaloog || trein537.DecoderAdres <= 0 || _treinrouteWindow?.IsTreinActief(trein537) == true) return;
            if (_hardwareBeheerder.Huidige is not DinamoHardware { Verbonden: true }) return;
            _hardwareBeheerder.StuurLocSnelheidCommando(trein537.DecoderAdres, 0, !trein537.OmgekeerdeRijrichting, blok537.Nummer, trein537.DecoderStappen);
            foreach (var m in blok537.Bezetmeldpunten.Where(m => m.MeldernNummer > 0)) _hardwareBeheerder.VraagMelderStatusOp(m.MeldernNummer);
        };
        // BUG #535: een vrij blok direct naast een blok met een DCC-loc wordt niet stil gezet (analoog 0): rolt die DCC-loc een stukje door, dan
        // overbrugt hij DCC en analoog en dat geeft kortsluiting. Dat blok houdt dus DCC zolang de DCC-loc ernaast staat of rijdt.
        _hardwareBeheerder.Analoog.GrenstAanDccLoc535 = nr =>
        {
            var blok = _beheerder.Blokken.FirstOrDefault(b => b.Nummer == nr);
            if (blok is null) return false;
            var buren = _beheerder.Relaties.Where(r => r.Van == blok).Select(r => r.Naar).Concat(_beheerder.Relaties.Where(r => r.Naar == blok).Select(r => r.Van));
            return buren.Any(b => _hardwareBeheerder.Analoog.LocInBlok(b.Nummer) is int l && !_hardwareBeheerder.Analoog.IsAnaloog(l));
        };
        _hardwareBeheerder.Analoog.AndereLocInBlok = (nr, id) => _hardwareBeheerder.Analoog.LocInBlok(nr) is int ander && ander != id;
        _beursModusTimer.Tick += (_, _) => { if (SimulatieInstellingen.BeursModusActief) StartNieuweRittenVoorStilstaandeLocs(); };
        _beursModusTimer.Start();
        // Zie _melderHerbevestigingsTimer hierboven: periodiek vangnet tegen een incidenteel
        // uitblijvend spontaan Switch-event van Dinamo zelf. Alleen zinvol (en alleen
        // verstuurd) als er daadwerkelijk met Dinamo verbonden is - VraagVolgendeMelderStatusOp
        // stuurt zelf al niets als dat niet zo is (zie HardwareBeheerder.VraagMelderStatusOp).
        // BUG #457: een fout in de navraag mag de timer nooit stilzetten en moet in het hardwarelog komen (log 29-11 19:35: na het vervangen van het
        // blokkenschema stopte de periodieke navraag zonder melding)
        _melderHerbevestigingsTimer.Tick += (_, _) =>
        {
            try { if (_hardwareBeheerder.Huidige is DinamoHardware) VraagVolgendeMelderStatusOp(); }
            catch (Exception ex) { if (!_navraagFoutGemeld457) { _navraagFoutGemeld457 = true; HardwareCommunicatieLog.Log("Fout", $"Periodieke melder-navraag mislukt (BUG #457): {ex.Message}"); } }
        };
        _melderHerbevestigingsTimer.Start();
        Closing += (_, _) => VensterInstellingen.Bewaren(this, "MainWindow");
        // BUG #45: bij afsluiten eerst alle bekende locs stoppen en de verbinding netjes sluiten.
        // Anders blijft Dinamo het laatst gegeven snelheidscommando onthouden en hervat hij dat
        // bij de volgende verbinding meteen (log 10-10-2026: "de trein begint al te rijden
        // voordat ik iets gedaan heb"). Closed (niet Closing): de backup en eventuele
        // bevestigingsvragen zijn dan al afgehandeld.
        Closed += (_, _) => StopHardwareBijAfsluiten();
        // BUG #470: elke 30 s het project tussendoor bewaren als de locposities veranderd zijn, zodat een niet-nette afsluiting (bijv. stoppen vanuit
        // Visual Studio) de locs bij de volgende start niet terugzet naar een oude backup.
        _autosaveTimer470.Tick += (_, _) =>
        {
            var handtekening = string.Join(";", _beheerder.Blokken.Select(b => _beheerder.LocOpBlok(b) is Trein t ? $"{b.Nummer}={t.DecoderAdres}:{t.Omschrijving}" : null).Where(x => x is not null));
            if (handtekening == _autosaveHandtekening470) return;
            _autosaveHandtekening470 = handtekening;
            BackupBeheerder.MaakAutosave(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
        };
        _autosaveTimer470.Start();
        Closing += (_, _) => BackupBeheerder.MaakBackup(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
        _routeBeheerder = new TreinrouteBeheerder(_richtingsverbodBeheerder);
        _beheerder.BezettingGewijzigd += Redraw;
        // Blok-acties (zie ActieBeheerder/Model.BlokActie) - reageert op elke bezet-
        // statuswijziging, ongeacht welk venster/simulatiepad die veroorzaakte.
        _beheerder.BlokBezetVeranderd += _actieBeheerder.Verwerk;
        _beheerder.BlokGereserveerdVeranderd += _actieBeheerder.VerwerkReservering;
        KoploperKleuren.SchemaGewijzigd += Redraw;

        // Bezetmeldingen die van de aangesloten hardware binnenkomen doorzetten naar het
        // bijbehorende blok - zoek het blok met een Bezetmeldpunt met dit meldernummer.
        // Bij elke wisseling van hardware (zie HardwareDialog) opnieuw abonneren, want dat
        // is een nieuw IHardwareInterface-object met een eigen event.
        _hardwareBeheerder.HardwareGewijzigd += () => _hardwareBeheerder.Huidige.BezetmeldingGewijzigd += Bezetmelding_VanHardware;
        _hardwareBeheerder.Huidige.BezetmeldingGewijzigd += Bezetmelding_VanHardware;

        // BUG #28/#29: zodra Dinamo's kortsluiting/foutstatus weer opgeheven wordt, worden
        // alle wissels opnieuw hun gewenste stand gestuurd (zie HardwareBeheerder.
        // HerinitialiseerAlleWissels) - een puls die tijdens de fout onderbroken werd, kan
        // een wissel anders fysiek in de verkeerde stand achterlaten zonder dat de software
        // dat ooit kon weten. BUG #29: dit event komt van DinamoHardware.Poort_DataReceived,
        // dat op de achtergrondthread van SerialPort.DataReceived loopt, NIET op de UI-
        // thread - HerinitialiseerAlleWissels raakt wél UI-gebonden state aan (Symbolen,
        // Redraw via WisselStandGewijzigd). Daarom hier, net als Bezetmelding_VanHardware
        // hieronder, altijd via Dispatcher.Invoke - nooit rechtstreeks vanuit de
        // hardwarelaag zelf (die heeft ook geen Dispatcher).
        _hardwareBeheerder.KortsluitingStatusGewijzigd += actief =>
        {
            if (actief) return;
            // BUG #45: BeginInvoke i.p.v. Invoke - de seriële thread mag nooit op de UI-thread wachten.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // BUG #503: alleen de gewenste stand (geen heen-en-weer: er kan een loc op een wissel staan) en hoogstens eens per minuut.
                // WAAROM: Marco 7-12 16:26-16:32 kwam de foutstatus om de paar seconden terug; elke keer gingen alle wissels heen en weer
                // (~100 datagrammen), Dinamo's buffers liepen vol en gaven zelf weer een foutstatus.
                if ((DateTime.Now - _laatsteHerinit503).TotalSeconds < 60)
                {
                    HardwareCommunicatieLog.Log("Info", "Foutstatus opgeheven - wissels deze keer NIET opnieuw gestuurd (minder dan een minuut geleden al gedaan) (BUG #503).");
                    return;
                }
                _laatsteHerinit503 = DateTime.Now;
                int aantal = _hardwareBeheerder.HerinitialiseerAlleWissels(_baanBeheerder, metTegenstand: false);
                if (aantal > 0)
                    HardwareCommunicatieLog.Log("Info", $"Kortsluiting/foutstatus opgeheven - voor de zekerheid {aantal} wissel(s)/driewegwissel(s)/kruiswissel(s) opnieuw hun stand gestuurd, alleen de gewenste stand (zie BUG #28/#503).");
            }));
        };

        // BUG #400 (Marco 11-11 08:43, log 08:38): Dinamo meldde "KORTSLUITING in blok 4", maar het programma deed er niets mee en bleef de loc 27 s lang
        // snelheid geven tot de rit vastliep. Nu: bij een kortsluiting in een blok meteen een noodstop (alle treinen stil, zoals Koploper), daarna de wissels die
        // in de laatste 3 seconden voor de rit zijn omgezet terugzetten (zo'n wissel lag meestal onder de loc). De rit start niet vanzelf weer.
        _hardwareBeheerder.BlokAlarmGewijzigd += (blok, actief) =>
        {
            _laatsteBlokAlarm507 = DateTime.Now;   // BUG #507: ook bij 'opgeheven' (melders kunnen nog even nastuiteren)
            if (!actief) { Dispatcher.BeginInvoke(new Action(() => KortsluitingOpgeheven525(blok))); return; }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                string reden = $"kortsluiting in Dinamo-blok {blok}";
                // WAT (BUG #509): blijft een kortsluiting in hetzelfde blok terugkomen terwijl er geen enkele rit actief is (de Dinamo probeert het blok
                // om de ~1,5 s opnieuw), dan niet telkens opnieuw een volledige noodstop (~30 stopcommando's) sturen: hoogstens eens per 30 s, en
                // tussendoor één logregel per minuut. WAAROM (Marco 8-12 14:44-15:32): twee locs stonden in blok 3; de kortsluiting bleef 48 minuten
                // staan en het programma stuurde 1651 noodstops, ~40.000 datagrammen. Dat overbelast de Dinamo (zoals #503).
                bool ritActief = _treinrouteWindow?.HeeftActieveTreinen == true;
                if (!ritActief && _laatsteNoodstop509.TryGetValue(blok, out var vorige) && (DateTime.Now - vorige).TotalSeconds < 30)
                {
                    if ((DateTime.Now - _laatsteHerhaalLog509).TotalSeconds >= 60)
                    {
                        _laatsteHerhaalLog509 = DateTime.Now;
                        HardwareCommunicatieLog.Log("Info", $"De kortsluiting in Dinamo-blok {blok} blijft terugkomen (er rijdt niets). Controleer blok {blok} op de baan: staat er een loc of wagon verkeerd, of liggen er twee locs? (BUG #509)");
                    }
                    return;
                }
                _laatsteNoodstop509[blok] = DateTime.Now;
                string? diagnose521 = _treinrouteWindow?.KortsluitingDiagnose521(blok);   // BUG #521: vóór de noodstop (daarna zijn de ritten weg)
                // BUG #522: alleen de loc(s) bij dat blok stoppen; alleen als geen enkele rit erbij hoort een volledige noodstop
                int gestopt522 = _treinrouteWindow?.StopTreinenBijKortsluiting522(blok, reden) ?? -1;
                if (gestopt522 >= 0)
                {
                    _baanoverzichtKijkWindow?.ToonMelding511((diagnose521 ?? $"Kortsluiting in blok {blok}.") + $" Alleen de betrokken loc(s) zijn gestopt; de rest rijdt door. Controleer blok {blok} en druk daarna op Go.");
                    return;
                }
                if (_treinrouteWindow != null) _treinrouteWindow.VoerNoodstopUit(reden);
                else { _hardwareBeheerder.StopAlleBlokken536(_beheerder.Blokken.Select(b => b.Nummer)); _hardwareBeheerder.Huidige.Noodstop(); }   // BUG #536
                var terug = _treinrouteWindow?.ZetRecenteWisselsTerug(TimeSpan.FromSeconds(3)) ?? new List<int>();
                HardwareCommunicatieLog.Log("Info", $"NOODSTOP: {reden}." + (terug.Count > 0
                    ? $" Wissel(s) {string.Join(", ", terug)} vlak daarvoor omgezet en nu teruggezet (lag waarschijnlijk onder de loc). Controleer de baan en start de rit opnieuw."
                    : " Controleer de baan en start de rit opnieuw.") + " (BUG #400)");
                _baanoverzichtKijkWindow?.ToonMelding511((diagnose521 ?? $"Kortsluiting in blok {blok}.") + $" Alle locs gestopt (noodstop). Controleer blok {blok} op de baan en druk daarna op Go.");   // BUG #511/#521
            }));
        };

        // Automatisch de meest recente backup laden bij het opstarten, zodat je nooit
        // zelf aan Opslaan hoeft te denken - puur een vangnet, dus als het laden om wat
        // voor reden dan ook mislukt (bijv. een beschadigd backup-bestand), gaat het
        // programma gewoon leeg verder in plaats van vast te lopen.
        var laatsteBackup = BackupBeheerder.LaatsteBackupPad();
        if (laatsteBackup != null)
        {
            try
            {
                // Dezelfde volledige laad-routine als bij handmatig laden - inclusief de
                // Redraw() aan het eind. Die ontbrak hier eerder: de data werd wel degelijk
                // geladen, maar het canvas werd nooit ververst om het ook te LATEN zien,
                // vandaar de blanco baan die leek alsof er niets geladen was.
                LaadBestandEnVerversAlles(laatsteBackup);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"De meest recente automatische backup kon niet geladen worden ({ex.Message}). Er is niets geladen - kies eventueel Bestand -> Oudere backup openen voor een vorige versie.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Automatisch opnieuw verbinden met de laatst gebruikte hardware-interface (zie
        // HardwareInstellingen) - zonder dit moest je na elke herstart handmatig weer naar
        // bijv. Dinamo op COM10 terugschakelen, ook al had je dat de vorige keer al
        // ingesteld. Puur een vangnet net als de backup hierboven: als het niet lukt (kabel
        // er niet in, poort bezet, ...) blijft de applicatie gewoon in Simulatie staan i.p.v.
        // vast te lopen - de reden verschijnt in de Hardware-communicatielog.
        VerbindMetOpgeslagenHardwareIndienBeschikbaar();

        // Eén scherm voor de eindgebruiker: het kijkscherm gaat automatisch open en dit
        // (technische, data-houdende) hoofdvenster verdwijnt naar de achtergrond. De andere
        // "bouwschermen" (dit blokkenschema, het gewone baanontwerp, treinroutes) blijven
        // gewoon bestaan en bereikbaar - via het kijkscherm is er vooralsnog geen eigen
        // ingang naar dit venster, dus voorlopig moet je het via Taakbeheer/Alt-Tab weer
        // tevoorschijn halen als je als "beheerder" iets wilt aanpassen. Dat hoort bij een
        // latere stap (een echte rollenscheiding) - voor nu is dit puur "verstop het
        // technische venster, toon alleen het kijkscherm".
        Loaded += (_, _) =>
        {
            OpenOfActiveerKijkscherm();
            Hide();
            StartIjkingBewaking516();
            _foutTimer518.Tick += (_, _) => RuimOpgelosteFoutmeldingenOp518();
            // BUG #535: elke 2 s: een blok dat nog DCC heeft maar waar geen loc (meer) bij hoort, stil zetten (analoog 0), zodat een ongemelde
            // analoge loc daar nooit DCC krijgt.
            _foutTimer518.Tick += (_, _) => { try { _hardwareBeheerder.MaakOnbeheerdeBlokkenStil535(); } catch (Exception ex) { HardwareCommunicatieLog.Log("Info", "Stil zetten van vrije blokken mislukt: " + ex.Message); } };
            _foutTimer518.Start();
        };
    }

    // ---------------- BUG #518: een knipperend blok (foutmelding) vanzelf weer vrijgeven als het probleem weg is ----------------
    private readonly DispatcherTimer _foutTimer518 = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<Blok, DateTime> _foutOpgelostSinds518 = new();

    /// <summary>
    /// WAT (BUG #518): elke 2 s: een blok met een foutmelding (knippert; geen enkele rit kiest het nog, IsGeblokkeerdVoorRit) wordt weer vrijgegeven als
    /// het probleem al 10 s weg is: alle melders van het blok melden vrij, er staat geen loc op en geen actieve rit staat erin of rijdt ernaartoe.
    /// WAAROM (Marco 9-12 09:31, drie locs): "blok 8 (de kruiswissel) knippert en er rijdt geen enkele trein meer naartoe". Om 09:21:11 liep de rit van de
    /// 5408 vast in blok 8 (de software dacht nog dat hij daar stond); Marco zette hem in blok 3 en startte opnieuw, maar de foutmelding van blok 8
    /// bleef staan en daarmee was de kruiswissel voor alle treinen dicht.
    /// </summary>
    private void RuimOpgelosteFoutmeldingenOp518()
    {
        var nu = DateTime.Now;
        foreach (var blok in _beheerder.Blokken.ToList())
        {
            bool opgelost = _beheerder.IsFoutmelding(blok)
                && blok.Bezetmeldpunten.Count > 0
                && blok.Bezetmeldpunten.All(m => _beheerder.MelderIsBezet(m.MeldernNummer) == false)
                && _beheerder.LocOpBlok(blok) is null
                && !_beheerder.IsStaart(blok)
                && _treinrouteWindow?.HeeftActieveRitBij518(blok) != true;
            if (!opgelost) { _foutOpgelostSinds518.Remove(blok); continue; }
            if (!_foutOpgelostSinds518.TryGetValue(blok, out var sinds)) { _foutOpgelostSinds518[blok] = nu; continue; }
            if ((nu - sinds).TotalSeconds < 10) continue;
            _foutOpgelostSinds518.Remove(blok);
            _beheerder.ZetFoutmelding(blok, false);
            if (_beheerder.IsBezet(blok)) _beheerder.ZetBezet(blok, false);
            _treinrouteWindow?.Log($"Foutmelding van blok {blok.Nummer} vanzelf opgeheven: alle melders al 10 s vrij, geen loc en geen rit in dit blok. Treinen kunnen er weer naartoe (BUG #518).");
            _baanoverzichtKijkWindow?.ToonMelding511($"Blok {blok.Nummer} knipperde (foutmelding); het probleem is weg (melders vrij, geen loc), dus het blok is weer vrijgegeven.");
        }
    }

    // ---------------- BUG #516: een nieuw geijkte, onbekende loc automatisch toevoegen ----------------
    private System.IO.FileSystemWatcher? _ijkWatcher516;
    private readonly DispatcherTimer _ijkTimer516 = new() { Interval = TimeSpan.FromSeconds(3) };

    /// <summary>WAT (BUG #516): kijkt meteen en daarna bij elke wijziging in de ijkmap (de Baanverkenner schrijft daar na het ijken) of er een ijking
    /// is van een loc die nog niet bestaat, en voegt die toe (IjkingOvername.VoegOnbekendeLocsToe516). 3 s wachten na de laatste wijziging, zodat het
    /// bestand helemaal geschreven is.</summary>
    private void StartIjkingBewaking516()
    {
        _ijkTimer516.Tick += (_, _) => { _ijkTimer516.Stop(); ControleerNieuweIjkingen516(); };
        ControleerNieuweIjkingen516();
        try
        {
            System.IO.Directory.CreateDirectory(IjkingOvername.IjkMap);
            _ijkWatcher516 = new System.IO.FileSystemWatcher(IjkingOvername.IjkMap, "snelheidsijking_loc*.json") { NotifyFilter = System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.FileName };
            System.IO.FileSystemEventHandler h = (_, _) => Dispatcher.BeginInvoke(new Action(() => { _ijkTimer516.Stop(); _ijkTimer516.Start(); }));
            _ijkWatcher516.Created += h;
            _ijkWatcher516.Changed += h;
            _ijkWatcher516.Renamed += (_, _) => Dispatcher.BeginInvoke(new Action(() => { _ijkTimer516.Stop(); _ijkTimer516.Start(); }));
            _ijkWatcher516.EnableRaisingEvents = true;
        }
        catch (Exception ex) { HardwareCommunicatieLog.Log("Info", $"Ijkmap kon niet bewaakt worden: {ex.Message} (BUG #516); nieuwe ijkingen worden bij de volgende start bekeken."); }
    }

    /// <summary>BUG #516: één controle: nieuwe locs toevoegen, melden in log en kijkscherm, en het project tussendoor bewaren (autosave).</summary>
    private void ControleerNieuweIjkingen516()
    {
        try
        {
            var nieuw = IjkingOvername.VoegOnbekendeLocsToe516(_treinBeheerder.Treinen, IjkingOvername.IjkMap, IjkingOvername.LeesVerwijderd517());
            foreach (var (loc, r) in nieuw)
            {
                string soort = r.Analoog ? "analoog" : $"digitaal (DCC, {r.LocStappen} rijstappen)";
                _treinrouteWindow?.Log($"Nieuwe loc toegevoegd uit de ijking van {r.Datum:dd-MM-yyyy HH:mm}: '{loc.Omschrijving}', {soort}, {loc.Stappentabel.Count - 1} gemeten stappen (BUG #516).");
                HardwareCommunicatieLog.Log("Info", $"Nieuwe loc toegevoegd uit de ijking: '{loc.Omschrijving}', {soort} (BUG #516).");
                _baanoverzichtKijkWindow?.ToonMelding511($"Nieuwe loc toegevoegd uit de ijking: '{loc.Omschrijving}' ({soort}). Geef hem een naam in Treinen beheren en sleep hem naar het blok waar hij staat.");
            }
            if (nieuw.Count > 0)
            {
                _autosaveHandtekening470 = null;   // bij de volgende autosave-tik ook bewaren
                BackupBeheerder.MaakAutosave(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
            }
        }
        catch (Exception ex) { HardwareCommunicatieLog.Log("Info", $"Nieuwe ijkingen bekijken mislukt: {ex.Message} (BUG #516)."); }
    }

    /// <summary>Spookmelding-detectie (echt Koploper-begrip): een bezetmelding van de
    /// hardware voor een blok waarvoor de SOFTWARE geen enkele reden heeft om bezetting te
    /// verwachten - niet al bezet, niet gereserveerd voor een actieve rit, niet handmatig
    /// bezet gezet. Dat wijst meestal op een hardware-glitch (slecht railcontact, een
    /// storende decoder) i.p.v. een echte trein. Hergebruikt bewust het bestaande
    /// Foutmelding-mechanisme (blinkend paars) i.p.v. een aparte status/kleur te verzinnen.</summary>
    /// <summary>Deze methode wordt aangeroepen vanuit HardwareBeheerder.BezetmeldingGewijzigd
    /// - bij een echte, seriële-poort-gekoppelde interface vuurt dat event op de
    /// ACHTERGRONDTHREAD van SerialPort.DataReceived (standaard .NET-gedrag), NIET de UI-
    /// thread. BUGFIX (gebruikersmelding: crash met "ItemsControl is inconsistent with its
    /// items source" tijdens het tekenen/koppelen van blokken): de blok-lookup gebeurde
    /// voorheen VÓÓR de Dispatcher.Invoke, dus op die achtergrondthread - een race
    /// condition met de UI-thread die op datzelfde moment de Blokken-lijst kan wijzigen
    /// (bijv. tijdens het tekenen). Nu gebeurt de HELE methode, inclusief de lookup, binnen
    /// Dispatcher.Invoke - dus altijd op de UI-thread, nooit gelijktijdig met een UI-
    /// wijziging aan dezelfde lijst.</summary>
    private void Bezetmelding_VanHardware(int meldernummer, bool bezet)
    {
        // BUG #45: BeginInvoke i.p.v. Invoke. Deze methode draait op de seriële-poort-thread;
        // die mocht hier op de UI-thread WACHTEN, en daarbinnen stond een modale MessageBox
        // (spookmelding). Zolang die open stond hing de hele ontvangst/verzending van de
        // hardware (log 10-10-2026: bij het opstarten een spookmelding voor blok 3, daarna
        // ~40 s vertraging in alles en stopcommando's die te laat kwamen). De volgorde van
        // meldingen blijft behouden: de Dispatcher handelt ze af in binnenkomstvolgorde.
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var blok = _beheerder.Blokken.FirstOrDefault(b => b.Bezetmeldpunten.Any(m => m.MeldernNummer == meldernummer));
            _beheerder.MeldRuweMelderStatus(meldernummer, bezet, blok); // ALTIJD, ook zonder blok - zie Meldpuntenverkenner
            if (blok is null) return;
            _beheerder.RegistreerMelderStatus(meldernummer, bezet);

            // BUG #505: tijdens de meetrit voor sectielengtes gaan de melders rechtstreeks naar de meetrit (geen gewone rit, dus ook geen spookmelding).
            if (_treinrouteWindow?.Meetrit505Actief == true)
            {
                _beheerder.ZetBezet(blok, blok.Bezetmeldpunten.Any(m => _beheerder.MelderIsBezet(m.MeldernNummer) == true));
                _treinrouteWindow.Meetrit505Melder(meldernummer, bezet);
                return;
            }

            // Zie TreinrouteWindow.ProbeerVroegeAankomstBevestiging: een trein met een
            // fysieke lengte kan, tijdens de overgang naar het volgende blok, dat blok al
            // fysiek bereiken vóórdat de software het als kandidaat gekozen/gereserveerd
            // had - dat is dan GEEN spookmelding maar een vroege, geldige bevestiging.
            // Wordt hier als eerste geprobeerd, vóór de spookmelding-check hieronder.
            if (bezet && _treinrouteWindow != null && _treinrouteWindow.ProbeerVroegeAankomstBevestiging(blok, bezet, meldernummer))
            {
                // BUG #52: een gedeelde melder (bijv. 24 van blok 3/4/7) mag het blok waar de melder
                // toevallig als EERSTE bij staat NIET bezet zetten als de trein in een ANDER blok
                // staat dat dezelfde melder heeft. Anders was blok 3 na aankomst in blok 7 "bezet",
                // viel de keuze 7 -> 3 weg en reed de loc terug naar blok 6 (log 08:58:54).
                if (!_treinrouteWindow.IsGedeeldeMelderVanAnderBlok(blok, meldernummer))
                    _beheerder.ZetBezet(blok, bezet);
                return;
            }

            // GEVONDEN, EIGEN SIGNAAL (gebruikersverzoek: "kan je de vooruit/achteruit-
            // detectie signaleren" - een loc die soms fysiek de verkeerde kant op rijdt,
            // waardoor het systeem in de war raakt): dit is een heel ANDER symptoom dan een
            // gewone spookmelding (waar de software HELEMAAL NIETS verwachtte) - hier
            // verwacht de software wél iets, namelijk vooruitgang naar een ANDER blok, en
            // meldt in plaats daarvan het blok dat net verlaten is zich weer bezet. Zie
            // TreinrouteWindow.VindTreinDieMogelijkTerugrijdt voor de volledige toelichting
            // (incl. waarom een legitieme keerbeweging hier bewust NIET in meegaat).
            //
            // GEVONDEN, DEFINITIEVE OORZAAK ("treinen rijden de verkeerde kant op" - bij
            // live-testen 3x herhaald binnen 30 sec, telkens een ANDER meldpunt van
            // hetzelfde blok (blok 5, melders 26, 25, 17)): deze check ontbrak de IsStaart-
            // uitzondering die de spookmelding-check hieronder WEL al had. Een blok met
            // meerdere meldpunten (zie StartStaartFase/multi-sensor-blok in
            // TreinrouteWindow) blijft na vertrek nog een tijdje legitiem "bezet" op zijn
            // EIGEN staart-fase: de trein passeert zijn resterende meldpunten gewoon nog
            // fysiek, één voor één, terwijl de kop al naar het volgende blok onderweg is.
            // Dat is GEEN terugrijdende trein - het is precies hetzelfde, al lang bekende
            // "staart-fase"-verschijnsel. Zonder deze uitzondering zag elke volgende
            // staart-melder van hetzelfde blok eruit als een NIEUWE terugrijd-gebeurtenis,
            // en werd de trein (en op de koop toe: de gebruiker, via de kijkscherm-knop)
            // een paar keer per minuut onnodig gekeerd. Nu wordt een bezetmelding van een
            // blok dat zelf nog in zijn eigen staart-fase zit, nooit meer als "terugrijdend"
            // aangemerkt - precies zoals het al nooit als spookmelding werd aangemerkt.
            //
            // TWEEDE, AANVULLENDE UITZONDERING (zelfde live-test, hetzelfde blok 5):
            // bovenstaande IsStaart-uitzondering alleen bleek NIET genoeg voor een blok dat
            // via de kijkscherm-Go-knop vers (zonder enig bevestigd eigen meldpunt) op de
            // baan gezet was - zie TreinrouteWindow._synthetischVrijgegevenBlokken voor de
            // volledige toelichting. Zo'n blok wordt namelijk NIET via een echte
            // vrijmelding vrijgegeven (dus IsStaart staat dan allang weer op false tegen de
            // tijd dat de trein z'n fysieke lengte nog over het blok uitrolt), maar via
            // indirect bewijs (aankomst bij het volgende blok) - precies het scenario
            // waarin melders 26, 25 en 17 van blok 5 elk apart als "terugrijdend" werden
            // aangezien terwijl de trein gewoon, met zijn volle lengte, nog over zijn eigen
            // meldpunten aan het wegrijden was.
            bool synthetischVrijgegeven = _treinrouteWindow?.IsSynthetischVrijgegeven(blok) ?? false;
            var terugrijdendeTrein = (bezet && !_beheerder.IsStaart(blok) && !synthetischVrijgegeven) ? _treinrouteWindow?.VindTreinDieMogelijkTerugrijdt(blok) : null;
            if (terugrijdendeTrein != null)
            {
                // GEBRUIKERSVERZOEK ("kan je dat herkennen en de trein dan DIRECT keren,
                // zodat ik dit niet steeds handmatig hoef te herstellen"): voorheen stopte
                // dit ALTIJD de hele sessie (NOODSTOP) en toonde een blokkerend venster dat
                // pas verder liet rijden nadat de gebruiker het zelf had opgeheven - precies
                // wat de gebruiker nu automatisch wil laten afhandelen. Hergebruikt bewust
                // dezelfde, al zorgvuldig afgebakende detectie hierboven (die een legitieme
                // keerbeweging uitsluit) - alleen de AFHANDELING verandert: in plaats van
                // stoppen+wachten op de gebruiker, wordt de rijrichting nu direct
                // omgekeerd (KeerTreinIndienActief, inclusief de eerder gevonden broadcast-
                // fix naar alle blokken) en gaat de rit gewoon door. Geen noodstop, geen
                // blokkerend venster meer - wel een duidelijke, niet-blokkerende logregel en
                // geluid, want dit wijst meestal op een omgekeerde rijrichting op de decoder
                // (CV29) of een bekabelingsfout die de moeite waard blijft om na te kijken,
                // ook al herstelt de software zichzelf.
                if (SimulatieInstellingen.GeluidenIngeschakeld)
                {
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch { /* geluid is bijzaak */ }
                }
                ZorgVoorOpenTreinrouteWindow();
                // GEVONDEN GAT (bytes-analyse: hetzelfde meldpunt kan binnen 1-2 sec meerdere
                // keren flikkeren als een trein, door zijn lengte, precies op de grens van
                // een korte, geïsoleerde sectie balanceert - elke flikkering triggerde hier
                // eerder een NIEUWE correctie, die zichzelf zo kon tegenspreken): gebruikt nu
                // de afkoelperiode-wrapper - een resultaat van null betekent "genegeerd,
                // afkoelperiode nog actief", niet "mislukt".
                string? resultaat = _treinrouteWindow!.KeerTreinAutomatischMetAfkoeling(terugrijdendeTrein);
                if (resultaat != null)
                    _treinrouteWindow.Log($"Rijrichting-correctie: blok {blok.Nummer} (melder {meldernummer}) - het blok dat '{terugrijdendeTrein.Omschrijving}' net verlaten heeft, meldde zich weer bezet terwijl de software VOORUIT naar een ander blok stuurde. Automatisch gekeerd: {resultaat} Dit wijst meestal op een omgekeerde rijrichting op de decoder (CV29) of een bekabelingsfout - de moeite waard om te controleren, ook al is er nu automatisch gecorrigeerd.");
                _beheerder.ZetBezet(blok, bezet);
                return;
            }

            // GEVONDEN GAT (gebruikerswaarneming: spookmelding op een blok dat op dat moment
            // gewoon in zijn EIGEN staart-fase zat - de trein was bezig te vertrekken, en een
            // van zijn resterende meldpunten meldde zich, geheel volgens verwachting, alsnog
            // bezet): deze check kende alleen IsBezet/IsGereserveerd/IsHandmatigBezet, maar
            // IsStaart helemaal niet - terwijl een blok in staart-fase per definitie nog
            // "actief betrokken" is (de trein passeert het nog fysiek), ongeacht of het
            // daarnaast ook nog als IsBezet staat. Een blok in staart-fase hoort hier nooit
            // als onverwacht/spookmelding gezien te worden.
            bool onverwacht = bezet && !_beheerder.IsBezet(blok) && !_beheerder.IsGereserveerd(blok) && !_beheerder.IsHandmatigBezet(blok) && !_beheerder.IsStaart(blok);
            // Alleen bij de EERSTE keer dat dit specifieke blok als spookmelding opvalt een
            // pop-up tonen - een storende sensor kan anders continu meldingen blijven geven,
            // en dan zou een venster-per-melding het scherm blokkeren. Het blinkende blok
            // (Foutmelding) blijft daarna gewoon zichtbaar totdat je 'm zelf opheft.
            // WAT (BUG #507): een onverwachte bezetmelding binnen 5 s na een kortsluitmelding van de Dinamo is geen spookmelding: de loc is dan al
            // gestopt (noodstop door de kortsluiting) en de melders van de betrokken blokken melden tijdens/na een kortsluiting vaak even 'bezet'.
            // WAAROM (Marco 8-12 09:42 en 09:26): na de kortsluiting op de overgang blok 3/9 meldden melders 5 en 6 (resp. 13) bezet; het programma
            // meldde "spookmelding blok 3" met een tweede noodstop, terwijl de loc gewoon in blok 9 stond. Alleen een logregel, geen foutmelding.
            if (onverwacht && (DateTime.Now - _laatsteBlokAlarm507).TotalSeconds < 5)
            {
                _treinrouteWindow?.Log($"Melder {meldernummer} (blok {blok.Nummer}) meldt bezet vlak na een kortsluitmelding van de Dinamo: genegeerd, geen spookmelding (BUG #507).");
                _beheerder.ZetBezet(blok, bezet);
                return;
            }
            // WAT (BUG #515): zoals Koploper: een onverwachte bezetting is alleen een spookmelding (noodstop) als er een rijdende trein in of naast dit
            // blok is. Rijdt daar niets (bijv. Marco zet een nieuwe loc op de rails), dan wordt het blok gewoon bezet getoond met een melding om de
            // loc erheen te slepen; geen noodstop, geen pop-up. WAAROM (Marco 9-12): "je geeft een spookmelding als ik een nieuwe trein op de rails zet".
            if (onverwacht && !_beheerder.IsFoutmelding(blok) && _treinrouteWindow?.RijdendeTreinBij515(blok) is null)
            {
                _beheerder.ZetBezet(blok, true);
                _treinrouteWindow?.Log($"Blok {blok.Nummer} (melder {meldernummer}) meldt bezet zonder bekende loc; er rijdt niets in of naast dit blok, dus geen spookmelding/noodstop. Sleep de loc naar blok {blok.Nummer} om hem toe te wijzen (BUG #515).");
                _baanoverzichtKijkWindow?.ToonMelding511($"Blok {blok.Nummer} is bezet, maar er is geen loc aan toegewezen. Zet je daar een loc neer? Sleep hem dan vanuit het Overzicht locomotieven naar blok {blok.Nummer}.");
                return;
            }
            if (onverwacht && !_beheerder.IsFoutmelding(blok))
            {
                _beheerder.ZetFoutmelding(blok, true);

                // Zoals het echte Koploper: "laat het programma een waarschuwend geluid
                // horen en activeert een noodstop. Alle treinen komen dan acuut tot
                // stilstand." - dit is geen puur informatieve melding maar een
                // veiligheidsmaatregel (een spookmelding kan een botsing/ontsporing
                // betekenen die al aan de gang is), dus expliciet ALLE rijdende treinen
                // stoppen, niet alleen het betrokken blok markeren.
                if (SimulatieInstellingen.GeluidenIngeschakeld)
                {
                    try { System.Media.SystemSounds.Exclamation.Play(); } catch { /* geluid is bijzaak, nooit de noodstop hierdoor laten mislukken */ }
                }
                ZorgVoorOpenTreinrouteWindow();
                _treinrouteWindow!.VoerNoodstopUit($"spookmelding blok {blok.Nummer}");

                // BUG #45: de melding zelf pas TONEN nadat deze verwerking klaar is (Background-
                // prioriteit): de modale MessageBox draait een eigen berichtenlus, en de rest
                // van deze methode (blok bezet/vrij zetten) mag daar niet op wachten.
                int spookBlokNummer = blok.Nummer;
                Dispatcher.BeginInvoke(new Action(() =>
                    MessageBox.Show(this,
                        $"Spookmelding: blok {spookBlokNummer} (melder {meldernummer}) meldt zich bezet, terwijl er geen rit of handmatige bezetting op dit blok bekend is.\n\nAlle rijdende treinen zijn direct gestopt (NOODSTOP), net als het echte Koploper bij een spookmelding doet. Meestal een hardware-glitch (railcontact/decoder) - controleer de baan. Het blok knippert nu totdat je de foutmelding zelf opheft.",
                        "Modeltreinbesturing - spookmelding", MessageBoxButton.OK, MessageBoxImage.Warning)),
                    System.Windows.Threading.DispatcherPriority.Background);
            }

            // GEVONDEN, STRUCTUREEL GAT (bytes-analyse: een blok met MEERDERE meldpunten -
            // bijv. een Voorblok- én een Stopsectie-melder - werd VRIJ verklaard zodra
            // ÉÉN van die meldpunten vrij meldde, ook als een ANDER meldpunt van datzelfde
            // blok op dat moment nog gewoon bezet stond. Zo kon een late, echte
            // bezetmelding van de "resterende" sensor daarna als spookmelding gezien
            // worden - de software had het blok immers al (te vroeg) vrij verklaard op
            // basis van een ANDERE sensor. Een blok mag pas ECHT vrij als GEEN van zijn
            // meldpunten meer bezet meldt.
            //
            // "Onbekend" telt hier BEWUST ook als "nog bezet" (dus GEEN vrijgave): een net
            // handmatig geplaatste loc claimt een blok zonder dat er ooit een echte melding
            // voor GEWEEST is - zo'n meldpunt heeft dan simpelweg nog geen enkele status in
            // _beheerder.MelderIsBezet staan. Zonder deze regel zou het EERSTE meldpunt
            // van een blok dat toevallig vrij meldt het blok alsnog voortijdig vrijgeven,
            // terwijl een ANDER meldpunt van hetzelfde blok (nog nooit gehoord, dus
            // "onbekend") in werkelijkheid nog gewoon op de loc staat.
            bool anderMeldpuntNogBezet = !bezet && blok.Bezetmeldpunten.Any(m =>
                m.MeldernNummer != meldernummer && (_beheerder.MelderIsBezet(m.MeldernNummer) ?? true));
            if (!anderMeldpuntNogBezet)
                _beheerder.ZetBezet(blok, bezet);
        }));
    }

    // --- Muis-interactie -------------------------------------------------

    private void SchemaCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var positie = e.GetPosition(SchemaCanvas);

        // Rechtermuisknop op een blok doet voorlopig niets extra's (laag 2/3 komt later);
        // rechtermuisknop op lege plek = nieuw blok, zoals in de handleiding.
        if (BlokOpPositie(positie) is null)
        {
            var blok = _beheerder.NieuwBlok(positie.X - BlokGrootte / 2, positie.Y - BlokGrootte / 2);
            _geselecteerdBlok = blok;
            Redraw();
        }
    }

    private void SchemaCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var positie = e.GetPosition(SchemaCanvas);
        var blok = BlokOpPositie(positie);

        if (blok != null && e.ClickCount == 2)
        {
            // Alleen automatisch een stootblok toevoegen als het blok NU pas Kopspoor
            // wordt - niet bij elke opslag van een blok dat al langer Kopspoor is, anders
            // komt een bewust verwijderd stootblok telkens weer terug bij de volgende keer
            // dat je iets anders aan hetzelfde blok bewerkt.
            var vorigTypeVoorDialoog = blok.Type;
            var dialoog = new BlokEigenschappenDialog(blok, _beheerder) { Owner = this };
            if (dialoog.ShowDialog() == true)
            {
                if (vorigTypeVoorDialoog != BlokType.Kopspoor && blok.Type == BlokType.Kopspoor) ZorgVoorStootblok(blok);
                Redraw();
            }
            return;
        }

        _geselecteerdBlok = blok;
        _geselecteerdRelatie = null; // klik op leeg/blok deselecteert een eventueel geselecteerde relatie

        if (blok != null)
        {
            _gesleeptBlok = blok;
            _sleepStartX = blok.SchemaX;
            _sleepStartY = blok.SchemaY;
            _isSlepen = true;
            SchemaCanvas.CaptureMouse();
        }

        Redraw();
    }

    private void SchemaCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isSlepen || _gesleeptBlok is null) return;

        // Bij Ctrl+slepen (loc verplaatsen/laten rijden, zie MouseLeftButtonUp) blijft het
        // BLOK zelf gewoon op zijn plek staan - alleen de muisaanwijzer beweegt, er is geen
        // reden om het blok tijdens het slepen zelf ook heen en weer te laten schuiven. Dat
        // schuiven was hinderlijk en had niets te maken met het daadwerkelijk verplaatsen
        // van het blok.
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;

        var positie = e.GetPosition(SchemaCanvas);
        _gesleeptBlok.SchemaX = Math.Max(0, positie.X - BlokGrootte / 2);
        _gesleeptBlok.SchemaY = Math.Max(0, positie.Y - BlokGrootte / 2);
        Redraw();
    }

    private void SchemaCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSlepen || _gesleeptBlok is null) return;

        var positie = e.GetPosition(SchemaCanvas);
        var doelBlok = BlokOpPositie(positie, uitzonderen: _gesleeptBlok);

        if (doelBlok != null)
        {
            // Losgelaten bovenop een ander blok: dit betekent "leg een relatie vast",
            // niet verplaatsen - dus positie terugzetten naar waar het slepen begon.
            _gesleeptBlok.SchemaX = _sleepStartX;
            _gesleeptBlok.SchemaY = _sleepStartY;

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                // Ctrl+sleep = "verplaats de loc" (zoals in Koploper: een loc naar een ander
                // blok slepen om 'm daar automatisch te laten rijden). Gebruikt nu dezelfde
                // pathfinding als het kijkscherm (VindPadNaarBlok) i.p.v. alleen een DIRECT
                // verbonden blok toe te staan - en geeft ALTIJD een duidelijke melding,
                // zowel bij succes als wanneer er geen toegestaan pad bestaat, i.p.v. in dat
                // laatste geval stilletjes niets te doen.
                var trein = _beheerder.LocOpBlok(_gesleeptBlok);
                if (trein is null)
                {
                    MessageBox.Show(this, "Dit blok heeft geen geplaatste loc om te verslepen.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else if (_gesleeptBlok == doelBlok)
                {
                    // Losgelaten op hetzelfde blok: niets te doen.
                }
                else
                {
                    LocNaarAnderBlokGesleept_Verwerken(trein, doelBlok);
                }
            }
            else
            {
                _beheerder.LegRelatieVast(_gesleeptBlok, doelBlok);
                ZorgVoorUitgaandSein(_gesleeptBlok);
            }
        }
        // anders: losgelaten op lege plek = gewoon verplaatst, positie staat al goed.

        _isSlepen = false;
        _gesleeptBlok = null;
        SchemaCanvas.ReleaseMouseCapture();
        Redraw();
    }

    /// <summary>
    /// Zorgt dat een blok met minstens 1 uitgaande relatie een sein heeft aan zijn
    /// uitgang, gekoppeld aan dat blok zelf - net als bij echte blokbeveiliging staat
    /// op de grens van 2 blokken een sein dat de toegang tot het volgende blok bewaakt
    /// (zie SeinLogica). Doet niets als het blok al zo'n sein heeft, of nog geen
    /// enkele uitgaande relatie. De positie wordt geschat op basis van de richting
    /// naar het (eerste bekende) vervolgblok, aan de rechterkant van die rijrichting -
    /// een benadering, want de exacte spoorgeometrie kent het systeem niet.
    /// </summary>
    private void ZorgVoorUitgaandSein(Blok van)
    {
        bool heeftAlSein = _baanBeheerder.Symbolen.OfType<Sein>().Any(s => s.GekoppeldBlok == van);
        if (heeftAlSein) return;

        var naar = _beheerder.VolgendeBlokken(van).FirstOrDefault();
        if (naar is null) return;

        var vanPos = _baanBeheerder.PositieVanBlok(van);
        var naarPos = _baanBeheerder.PositieVanBlok(naar);
        var vanCentrum = new Point(vanPos.X + BlokGrootte / 2, vanPos.Y + BlokGrootte / 2);
        var naarCentrum = new Point(naarPos.X + BlokGrootte / 2, naarPos.Y + BlokGrootte / 2);

        var richting = naarCentrum - vanCentrum;
        if (richting.Length < 0.01) richting = new Vector(1, 0);
        richting.Normalize();
        var rechtsVanRijrichting = new Vector(-richting.Y, richting.X); // rechterkant, in schermcoördinaten (Y omlaag)

        const double afstandUitBlok = 15;   // net voorbij de rand van het blok, aan de uitgang
        const double zijOffset = 16;        // een stukje naar rechts van de rijrichting

        var seinPositie = vanCentrum + richting * (BlokGrootte / 2 + afstandUitBlok) + rechtsVanRijrichting * zijOffset;

        int volgendSeinAdres = _baanBeheerder.Symbolen.OfType<Sein>().Select(s => s.Adres).DefaultIfEmpty(-1).Max() + 1;
        var sein = new Sein
        {
            X = seinPositie.X,
            Y = seinPositie.Y,
            Tabblad = _baanBeheerder.TabbladVanBlok(van),
            GekoppeldBlok = van,
            Adres = volgendSeinAdres
        };
        _baanBeheerder.VoegSymboolToe(sein);
    }

    /// <summary>
    /// Zorgt dat een Kopspoor-blok een stootblok heeft aan het einde van het spoor - het
    /// echte, fysieke einde dat een kopspoor onderscheidt van een gewoon doorgaand blok.
    /// Positie: als er een blok is waarvandaan je dit blok binnenrijdt, staat het stootblok
    /// verder in diezelfde richting (voorbij het blok, weg van waar de trein vandaan komt).
    /// Zonder bekende inkomende relatie een simpele standaardrichting.
    /// </summary>
    private void ZorgVoorStootblok(Blok blok)
    {
        bool heeftAl = _baanBeheerder.Symbolen.OfType<Stootblok>().Any(s => s.GekoppeldBlok == blok);
        if (heeftAl) return;

        // Richting bepalen op basis van de ECHTE spoor-geometrie (de lijn die aan dit blok
        // verankerd is), niet op basis van een rechte lijn tussen twee blok-middelpunten -
        // dat laatste hoeft totaal niet overeen te komen met hoe het spoor er in het
        // baanontwerp daadwerkelijk ligt (bochten, wissels ertussen, ...) en gaf daardoor
        // regelmatig een stootblok op een onlogische plek/richting.
        var (stootblokPositie, richting) = BepaalStootblokPlaatsing(blok);

        _baanBeheerder.VoegSymboolToe(new Stootblok
        {
            X = stootblokPositie.X,
            Y = stootblokPositie.Y,
            Tabblad = _baanBeheerder.TabbladVanBlok(blok),
            GekoppeldBlok = blok,
            Richting = richting
        });
    }

    /// <summary>Zie de gelijknamige methode in BaanontwerpWindow voor de volledige uitleg -
    /// gebruikt de richting van de daadwerkelijk aan dit blok verankerde lijn, valt terug op
    /// de oude blokmiddelpunt-aanpak als er nog geen lijn getekend is.</summary>
    private (Point Positie, Vector Richting) BepaalStootblokPlaatsing(Blok blok)
    {
        var lijnBijBlok = _baanBeheerder.Symbolen.OfType<Lijn>().FirstOrDefault(l => l.PuntBlokAnkers.Contains(blok));
        if (lijnBijBlok != null)
        {
            int index = lijnBijBlok.PuntBlokAnkers.IndexOf(blok);
            var ankerPunt = lijnBijBlok.Punten[index];
            int buurIndex = index == 0 ? Math.Min(1, lijnBijBlok.Punten.Count - 1) : index - 1;
            var buurPunt = lijnBijBlok.Punten[buurIndex];
            var lijnRichting = ankerPunt - buurPunt;
            if (lijnRichting.Length >= 0.01)
            {
                lijnRichting.Normalize();
                return (ankerPunt + lijnRichting * 15, lijnRichting);
            }
        }

        var blokPos = _baanBeheerder.PositieVanBlok(blok);
        var blokCentrum = new Point(blokPos.X + BlokGrootte / 2, blokPos.Y + BlokGrootte / 2);
        var inkomendeRelatie = _beheerder.Relaties.FirstOrDefault(r => r.Naar == blok);
        Vector richting;
        if (inkomendeRelatie != null)
        {
            var vanPos = _baanBeheerder.PositieVanBlok(inkomendeRelatie.Van);
            var vanCentrum = new Point(vanPos.X + BlokGrootte / 2, vanPos.Y + BlokGrootte / 2);
            richting = blokCentrum - vanCentrum;
            if (richting.Length < 0.01) richting = new Vector(1, 0);
            richting.Normalize();
        }
        else
        {
            richting = new Vector(1, 0);
        }
        return (blokCentrum + richting * (BlokGrootte / 2 + 15), richting);
    }

    /// <summary>
    /// Repareert dubbele/onbekende adressen (meestal Adres=0 bij iedereen, van vóór het
    /// adres-veld bestond in oudere baanbestanden) door elke tweede-en-verdere symbool met
    /// hetzelfde adres een nieuw, uniek adres te geven. Laat unieke adressen met rust.
    /// </summary>
    private void HerstelDubbeleAdressen()
    {
        var seinen = _baanBeheerder.Symbolen.OfType<Sein>().ToList();
        if (seinen.Count > 0)
        {
            var gezien = new HashSet<int>();
            int volgend = seinen.Max(s => s.Adres) + 1;
            // BUG #498: adres 0 betekent "geen sein op de baan" (wordt nooit naar de Dinamo gestuurd) en mag dus vaker voorkomen. Vroeger
            // kregen alle seinen met 0 hier een nummer 1, 2, 3 ... en die vielen samen met de wissels 1, 2, 3 ...
            foreach (var sein in seinen)
                if (sein.Adres > 0 && !gezien.Add(sein.Adres)) sein.Adres = volgend++;
        }

        var wissels = _baanBeheerder.Symbolen.OfType<Wissel>().ToList();
        if (wissels.Count > 0)
        {
            var gezien = new HashSet<int>();
            int volgend = wissels.Max(w => w.Adres) + 1;
            foreach (var wissel in wissels)
                if (!gezien.Add(wissel.Adres)) wissel.Adres = volgend++;
        }
    }

    /// <summary>Schuift alle blokken (in het blokkenschema) zo op dat de meest linkse/bovenste
    /// een kleine positieve marge heeft - nodig sinds SchemaCanvas een vast canvas met
    /// origine (0,0) in een ScrollViewer is: een blok met een negatieve positie ligt dan
    /// buiten het scrolbare gebied en is nooit meer te bereiken.</summary>
    private void NormaliseerBlokPosities()
    {
        if (_beheerder.Blokken.Count == 0) return;

        const double marge = 20;
        double minX = _beheerder.Blokken.Min(b => b.SchemaX);
        double minY = _beheerder.Blokken.Min(b => b.SchemaY);
        double verschuivingX = minX < marge ? marge - minX : 0;
        double verschuivingY = minY < marge ? marge - minY : 0;
        if (verschuivingX == 0 && verschuivingY == 0) return;

        foreach (var blok in _beheerder.Blokken)
        {
            blok.SchemaX += verschuivingX;
            blok.SchemaY += verschuivingY;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            Gebruiksaanwijzing_Click(sender, e);
            return;
        }
        if (e.Key == Key.Delete && _geselecteerdBlok != null)
        {
            int aantalRelaties = _beheerder.Relaties.Count(r => r.Van == _geselecteerdBlok || r.Naar == _geselecteerdBlok);
            int aantalRoutes = _routeBeheerder.Treinroutes.Count(r =>
                r.Startblok == _geselecteerdBlok || r.Keuzeblokken.Contains(_geselecteerdBlok));
            int aantalWisselstraten = _wisselstraatBeheerder.Wisselstraten.Count(w =>
                w.Van == _geselecteerdBlok || w.Naar == _geselecteerdBlok);

            var vraag = MessageBox.Show(this,
                $"Blok {_geselecteerdBlok.Nummer} verwijderen? Dit ruimt ook op: {aantalRelaties} relatie(s), " +
                $"{aantalWisselstraten} wisselstraat(straten), {aantalRoutes} route(s) die dit blok gebruiken, " +
                "plus het gekoppelde sein en eventuele stootblok in het baanontwerp. Dit kan niet ongedaan gemaakt worden.",
                "Blok verwijderen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (vraag != MessageBoxResult.Yes) return;

            _baanBeheerder.VergeetBlok(_geselecteerdBlok); // ook laag-2 positie/koppelingen opruimen
            _wisselstraatBeheerder.VergeetBlok(_geselecteerdBlok); // en laag-3 wisselstraten die dit blok gebruiken
            _routeBeheerder.VergeetBlok(_geselecteerdBlok); // en laag-4 routes die dit blok gebruiken
            _richtingsverbodBeheerder.VergeetBlok(_geselecteerdBlok);
            _stopverbodBeheerder.VergeetBlok(_geselecteerdBlok);
            _stopverbodStilstandBeheerder.VergeetBlok(_geselecteerdBlok);
            _actieBeheerder.VergeetBlok(_geselecteerdBlok);
            _beheerder.VerwijderBlok(_geselecteerdBlok);
            _geselecteerdBlok = null;
            Redraw();
        }
        else if (e.Key == Key.Delete && _geselecteerdRelatie != null)
        {
            var relatie = _geselecteerdRelatie;
            int aantalWisselstraten = _wisselstraatBeheerder.Wisselstraten.Count(w => w.Van == relatie.Van && w.Naar == relatie.Naar);

            var vraag = MessageBox.Show(this,
                $"Relatie blok {relatie.Van.Nummer} -> blok {relatie.Naar.Nummer} verwijderen?" +
                (aantalWisselstraten > 0 ? $" Let op: {aantalWisselstraten} wisselstraat(straten) gebruiken dit blokpaar en werken hierna niet meer." : "") +
                " Dit kan niet ongedaan gemaakt worden.",
                "Relatie verwijderen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (vraag != MessageBoxResult.Yes) return;

            _beheerder.Relaties.Remove(relatie);
            _geselecteerdRelatie = null;
            Redraw();
        }
        else if (e.Key == Key.K && _geselecteerdRelatie != null)
        {
            // Snelle sneltoets voor Koploper's "uit-via-naar"-keer-vinkje (zie ook
            // Beheren -> Relaties beheren voor een overzicht van alle relaties tegelijk).
            _geselecteerdRelatie.Keer = !_geselecteerdRelatie.Keer;
            Redraw();
        }
    }

    private void OpenBaanontwerp_Click(object sender, RoutedEventArgs e)
    {
        if (_baanontwerpWindow is null || !_baanontwerpWindow.IsLoaded)
        {
            _baanontwerpWindow = new BaanontwerpWindow(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _treinBeheerder, _actieBeheerder, _hardwareBeheerder, _onderhoudsBeheerder, _routeBeheerder, treinrouteWindowOpvragen: () => _treinrouteWindow)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterScreen // kan getriggerd worden terwijl MainWindow verborgen is
            };
            // Gebruikersverzoek: "in alle schermen een programma afsluiten in de menubalk" -
            // dit bouwscherm had voorheen HELEMAAL geen menubalk (puur een werkbalk), dus
            // deze afsluit-actie kon nergens naartoe gestuurd worden. Zelfde afhandeling als
            // de al bestaande kijkscherm-variant hieronder.
            _baanontwerpWindow.ProgrammaAfsluitenGevraagd += () => Close();
            _baanontwerpWindow.Show();
        }
        else
        {
            _baanontwerpWindow.Activate();
        }
    }

    /// <summary>Een tweede, schoon baanoverzicht-venster puur om te bekijken tijdens het
    /// rijden - net als het echte Koploper waar het baanoverzicht ook als kijkscherm dient.
    /// Los van _baanontwerpWindow, dus je kunt allebei tegelijk open hebben (bijv. editeren
    /// op het ene scherm, meekijken op het andere). Bevat sinds kort ook het "Overzicht
    /// locomotieven" als vast paneel (niet meer een los venster) - zo heb je als
    /// eindgebruiker aan dit ene scherm genoeg.</summary>
    private void OpenBaanoverzichtKijkModus_Click(object sender, RoutedEventArgs e) => OpenOfActiveerKijkscherm();

    /// <summary>Vereist een geslaagde login (eenmalig per sessie) voordat de meegegeven
    /// actie mag draaien - poort naar de bouwschermen. Het kijkscherm zelf gebruikt dit
    /// NERGENS, dat blijft bewust vrij toegankelijk. Als er nog helemaal geen beheerder
    /// bestaat (zou normaal niet moeten kunnen, want Nieuw_Click dwingt er één af) wordt
    /// die eerst alsnog aangemaakt.</summary>
    private void MetLoginToegang(Action actie)
    {
        if (_ingelogdeGebruiker != null)
        {
            actie();
            return;
        }

        if (!_gebruikersBeheerder.HeeftAlEenBeheerder)
        {
            var eersteBeheerderDialoog = new NieuwAccountDialog(_gebruikersBeheerder, verplichtBeheerder: true) { Owner = _baanoverzichtKijkWindow ?? (Window)this };
            if (eersteBeheerderDialoog.ShowDialog() != true) return; // geannuleerd: geen toegang
        }

        var loginDialoog = new LoginDialog(_gebruikersBeheerder) { Owner = _baanoverzichtKijkWindow ?? (Window)this };
        if (loginDialoog.ShowDialog() != true) return; // geannuleerd of mislukt: geen toegang

        _ingelogdeGebruiker = loginDialoog.IngelogdeGebruiker;
        actie();
    }

    private void OpenOfActiveerKijkscherm()
    {
        if (_baanoverzichtKijkWindow is null || !_baanoverzichtKijkWindow.IsLoaded)
        {
            _baanoverzichtKijkWindow = new BaanontwerpWindow(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _treinBeheerder, _actieBeheerder, _hardwareBeheerder, _onderhoudsBeheerder, _routeBeheerder, kijkModus: true, treinrouteWindowOpvragen: () => _treinrouteWindow)
            {
                Owner = this,
                // CenterScreen i.p.v. CenterOwner: dit venster kan ook geopend/geactiveerd
                // worden nadat MainWindow zichzelf al verborgen heeft (Hide() in de
                // constructor) - centreren op een verborgen owner kan verrassend uitpakken.
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            _baanoverzichtKijkWindow.LocNaarAnderBlokGesleept += LocNaarAnderBlokGesleept_Verwerken;
            // Vanuit kijk-modus toegang tot de bouwschermen: Blokkenschema = dit venster
            // (MainWindow) weer tevoorschijn halen, de andere twee gewoon via de bestaande
            // open-methodes. Elk van de drie vereist eerst een geslaagde login (zie
            // MetLoginToegang) - het kijkscherm zelf blijft bewust vrij van elke beveiliging.
            _baanoverzichtKijkWindow.BlokkenschemaGevraagd += () => MetLoginToegang(() => { Show(); Activate(); });
            _baanoverzichtKijkWindow.BaanontwerpBewerkenGevraagd += () => MetLoginToegang(() => OpenBaanontwerp_Click(this, new RoutedEventArgs()));
            _baanoverzichtKijkWindow.TreinroutesGevraagd += () => MetLoginToegang(() => OpenTreinroutes_Click(this, new RoutedEventArgs()));
            // Bewust GEEN MetLoginToegang hier - programma afsluiten (en dus een backup
            // laten maken) is geen bouwscherm-actie, dat moet iedereen kunnen doen.
            _baanoverzichtKijkWindow.ProgrammaAfsluitenGevraagd += () => Close();
            // Menu Account (Marco 10-11): wachtwoord wijzigen vraagt eerst de gewone login; een nieuwe baan beginnen kan bewust ZONDER login (wachtwoord vergeten:
            // anders kom je nergens meer bij). Het opgeslagen bestand van de huidige baan wordt daarbij niet aangeraakt. Via BeginInvoke, omdat Nieuw het kijkscherm
            // sluit en opnieuw opent: dat mag niet midden in de klik van dat kijkscherm zelf gebeuren.
            _baanoverzichtKijkWindow.WachtwoordWijzigenGevraagd += () => MetLoginToegang(() => WachtwoordWijzigen(_baanoverzichtKijkWindow ?? (Window)this));
            _baanoverzichtKijkWindow.NieuweBaanGevraagd += () => Dispatcher.BeginInvoke(new Action(() => NieuwProject(_baanoverzichtKijkWindow ?? (Window)this)));
            _baanoverzichtKijkWindow.AlleTreinenGaanRijdenGevraagd += AlleTreinenGaanRijden;
            _baanoverzichtKijkWindow.AlleTreinenOpstellenGevraagd += AlleTreinenOpstellen;
            _baanoverzichtKijkWindow.AlleTreinenStoppenGevraagd += AlleTreinenStoppenOpBestemming;
            _baanoverzichtKijkWindow.AlleTreinenRustigStoppenGevraagd += () => { _treinrouteWindow?.AlleTreinenRustigStoppen(); };
            _baanoverzichtKijkWindow.SectielengtesMetenGevraagd += SectielengtesMeten505;
            _baanoverzichtKijkWindow.LengteRapportGevraagd += LengteRapport506;
            _baanoverzichtKijkWindow.LocVerwijderdGevraagd += LocVerwijderdGevraagd_Verwerken;
            // Deze drie werken rechtstreeks op TreinrouteWindow (indien het al bestaat -
            // een trein kan alleen "actief" zijn als er al ooit een rit gestart is, dus
            // ZorgVoorOpenTreinrouteWindow is hier niet nodig, net als bij LocVerwijderdGevraagd).
            _baanoverzichtKijkWindow.LocPauzerenGevraagd += trein => _treinrouteWindow?.PauzeerTreinIndienActief(trein) ?? $"'{trein.Omschrijving}' rijdt op dit moment geen route.";
            _baanoverzichtKijkWindow.LocHervattenGevraagd += trein => _treinrouteWindow?.HervatTreinIndienGepauzeerd(trein) ?? $"'{trein.Omschrijving}' staat niet gepauzeerd.";
            _baanoverzichtKijkWindow.LocKerenGevraagd += trein => _treinrouteWindow?.KeerTreinIndienActief(trein) ?? $"'{trein.Omschrijving}' rijdt op dit moment geen route.";
            _baanoverzichtKijkWindow.LocReserveringOpheffenGevraagd += trein => _treinrouteWindow?.HefReserveringOpIndienActief(trein) ?? $"'{trein.Omschrijving}' rijdt op dit moment geen route.";
            _baanoverzichtKijkWindow.Show();
        }
        else
        {
            _baanoverzichtKijkWindow.Activate();
        }
    }

    /// <summary>Een loc is in het kijkscherm naar een ANDER blok gesleept dan waar hij al
    /// stond - zoek zelf een pad daarnaartoe (rekening houdend met richtingsverboden en
    /// andere beperkingen, zie TreinrouteBeheerder.VindPadNaarBlok) en start daar
    /// automatisch een rit voor, net zoals de bestaande Ctrl+sleep-functie in het
    /// blokkenschema dat al deed voor een DIRECT verbonden blok - nu voor een willekeurig
    /// blok ergens verderop in de baan.</summary>
    /// <summary>Kijkscherm-knop "Opstellen" (parkeerbord): stuurt ELKE geplaatste loc naar
    /// het dichtstbijzijnde vrije Opstelspoor-blok (zoekt zelf het pad, net als bij
    /// slepen). Een loc die al ergens op een Opstelspoor-blok staat wordt overgeslagen.</summary>
    public void AlleTreinenOpstellen()
    {
        var opstelsporen = _beheerder.Blokken.Where(b => b.Type == BlokType.Opstelspoor).ToList();
        if (opstelsporen.Count == 0)
        {
            MessageBox.Show(this, "Er is geen enkel blok van het type 'Opstelspoor' op deze baan.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int aantalGestart = 0;
        foreach (var trein in _treinBeheerder.Treinen)
        {
            var huidigBlok = _beheerder.BlokVanLoc(trein);
            if (huidigBlok is null || huidigBlok.Type == BlokType.Opstelspoor) continue;

            // Kortste pad naar elk opstelspoor-blok berekenen en het dichtstbijzijnde
            // (in aantal blokken) toegestane pad kiezen.
            Treinroute? kortsteRoute = null;
            int kortstePadLengte = int.MaxValue;
            foreach (var opstelspoor in opstelsporen)
            {
                var kandidaatRoute = _routeBeheerder.VindPadNaarBlok(huidigBlok, opstelspoor, _beheerder, trein.Treintype);
                if (kandidaatRoute is null) continue;
                int padLengte = _routeBeheerder.BerekenVolledigPad(kandidaatRoute, _beheerder).Count;
                if (padLengte < kortstePadLengte)
                {
                    kortstePadLengte = padLengte;
                    kortsteRoute = kandidaatRoute;
                }
            }
            if (kortsteRoute is null) continue; // geen enkel opstelspoor bereikbaar voor deze loc

            kortsteRoute.Omschrijving = $"Opstellen: {trein.Omschrijving} -> blok {kortsteRoute.Bestemmingsblok?.Nummer}";
            kortsteRoute.Treintype = trein.Treintype;
            _routeBeheerder.Treinroutes.Add(kortsteRoute);
            ZorgVoorOpenTreinrouteWindow();
            _treinrouteWindow!.StartAutomatischeRoute(kortsteRoute, trein);
            aantalGestart++;
        }
        MessageBox.Show(this, $"{aantalGestart} loc(s) gestuurd naar een opstelspoor.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Kijkscherm-knop "Go" (groen): laat alle rijdende treinen tegelijk vertrekken
    /// (wachttijd overslaan). Kijkscherm-knop "Stop" (stopbord): stopt alle treinen die al
    /// op hun bestemming zijn aangekomen (stilstaan). Beide doen niets als er nog geen
    /// enkele trein rijdt (TreinrouteWindow nog niet open).</summary>
    /// <summary>Kijkscherm-knop "Go" (groen): "alle treinen laten rijden en dan continu
    /// blijven rijden, afhankelijk van wachttijden en restricties" - dus TWEE dingen:
    /// (1) elke geplaatste loc die nog NIET rijdt krijgt een nieuwe, doelloze automatische
    /// rit (Automatisch=true, geen Bestemmingsblok - blijft daardoor voor altijd zelf een
    /// vervolgblok kiezen, precies zoals "automatisch rijden" dat al doet, tot een
    /// noodstop/handmatige stop), en (2) elke trein die al reed maar op dit moment wacht
    /// (bijv. bij een station) mag zijn wachttijd overslaan.</summary>
    /// <summary>
    /// WAT (BUG #505): menu "Sectielengtes meten..." in het kijkscherm. Loopt er een meetrit, dan vragen of hij moet stoppen. Anders een klein venster:
    /// welke (geijkte, geplaatste) loc, welke stap en welke rijrichting; daarna start de meetrit in het rijvenster (TreinrouteWindow.StartMeetrit505).
    /// WAAROM (Marco 7-12 16:37): "de loc op 1 vaste snelheid in 1 richting laten doorrijden tot je alle secties van het (deel)traject hebt gemeten".
    /// </summary>
    private void SectielengtesMeten505()
    {
        Window eigenaar = _baanoverzichtKijkWindow ?? (Window)this;
        if (_treinrouteWindow?.Meetrit505Actief == true)
        {
            if (MessageBox.Show(eigenaar, "Er loopt een meetrit. Stoppen?", "Sectielengtes meten", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                _treinrouteWindow.StopMeetrit505("gestopt door de gebruiker");
            return;
        }
        var kandidaten = _treinBeheerder.Treinen.Where(t => t.DecoderAdres > 0 && _beheerder.BlokVanLoc(t) != null).ToList();
        if (kandidaten.Count == 0)
        {
            MessageBox.Show(eigenaar, "Er staat geen loc met een decoderadres op de baan. Zet eerst een (geijkte) loc in een blok.", "Sectielengtes meten", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var keuze = Meetrit505Dialoog.Vraag(eigenaar, kandidaten, t => _beheerder.BlokVanLoc(t)!);
        if (keuze is null) return;
        ZorgVoorOpenTreinrouteWindow();
        var tw = _treinrouteWindow!;
        tw.Meetrit505Klaar -= Meetrit505Klaar;
        tw.Meetrit505Klaar += Meetrit505Klaar;
        string? fout = tw.StartMeetrit505(keuze.Value.Loc, _beheerder.BlokVanLoc(keuze.Value.Loc)!, keuze.Value.Stap, keuze.Value.Vooruit);
        if (fout != null) MessageBox.Show(eigenaar, fout, "Sectielengtes meten", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>BUG #505: de meetrit is klaar: samenvatting tonen (niet-blokkerend voor de melderverwerking: via BeginInvoke).</summary>
    private void Meetrit505Klaar(string samenvatting) => Dispatcher.BeginInvoke(new Action(() =>
    {
        Redraw();
        MessageBox.Show(_baanoverzichtKijkWindow ?? (Window)this, samenvatting, "Sectielengtes meten", MessageBoxButton.OK, MessageBoxImage.Information);
    }));

    /// <summary>
    /// WAT (BUG #506): maakt het rapport met alle sectie- en bloklengtes (LengteRapport506), bewaart het in %AppData%\Modeltreinbesturing\Rapporten
    /// (met datum en tijd in de naam, zodat oudere rapporten blijven staan) en opent het in de browser; daar staat een knop "Afdrukken".
    /// WAAROM (Marco 8-12 08:43): "een rapport dat ik kan printen met alle sectielengtes en bloklengtes zodat ik dat kan bewaren".
    /// </summary>
    private void LengteRapport506()
    {
        Window eigenaar = _baanoverzichtKijkWindow ?? (Window)this;
        try
        {
            string map = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Rapporten");
            System.IO.Directory.CreateDirectory(map);
            string pad = System.IO.Path.Combine(map, $"lengtes_{DateTime.Now:yyyy-MM-dd_HHmm}.html");
            string naam = HuidigProject.Pad != null ? System.IO.Path.GetFileNameWithoutExtension(HuidigProject.Pad) : "baan";
            System.IO.File.WriteAllText(pad, Modeltreinbesturing.LengteRapport506.Maak(_beheerder.Blokken, naam, DateTime.Now), System.Text.Encoding.UTF8);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pad) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(eigenaar, $"Het rapport kon niet gemaakt of geopend worden: {ex.Message}", "Rapport lengtes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void AlleTreinenGaanRijden()
    {
        if (_treinrouteWindow?.Meetrit505Actief == true)   // BUG #505: tijdens de meetrit rijdt alleen de meetloc
        {
            MessageBox.Show(_baanoverzichtKijkWindow ?? (Window)this, "Er loopt een meetrit voor de sectielengtes. Stop die eerst (menu 'Sectielengtes meten...').", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _goWeigeringen481.Clear();
        int nieuweRitten = StartNieuweRittenVoorStilstaandeLocs();
        // WAT (BUG #519): kon een loc niet starten omdat zijn EIGEN blok nog een foutmelding heeft (bijv. van een rit die daar vastliep, of een
        // noodstop), dan is Go precies de vraag om hem weer te laten rijden: die foutmelding opheffen en hem nog een keer proberen. Andere locs die niet
        // konden starten komen in de melding bovenin het kijkscherm (ook als andere locs wel vertrokken).
        // WAAROM (Marco 9-12 09:46): "trein 362 staat al een tijdje stil maar ik kan hem niet opnieuw laten rijden": om 09:33:51 liep zijn rit vast in
        // blok 1 (analoog, op kruipsnelheid melder 1 niet gehaald), blok 1 kreeg een foutmelding; Go om 09:37 startte de andere twee locs en sloeg de
        // 362 stil over (de reden werd alleen gemeld als GEEN enkele loc kon starten).
        var eigenFout = _goWeigeringen481.Where(w => _beheerder.IsFoutmelding(w.Blok) && _beheerder.LocOpBlok(w.Blok) == w.Trein).ToList();
        foreach (var w in eigenFout)
        {
            _beheerder.ZetFoutmelding(w.Blok, false);
            _goWeigeringen481.Remove(w);
            if (HervatEenTrein(w.Trein)) nieuweRitten++;
            HardwareCommunicatieLog.Log("Info", $"Go: foutmelding van blok {w.Blok.Nummer} opgeheven, daar staat '{w.Trein.Omschrijving}' zelf; die rijdt weer (BUG #519).");
        }
        if (nieuweRitten > 0 && _goWeigeringen481.Count > 0)
            foreach (var w in _goWeigeringen481)
                _baanoverzichtKijkWindow?.ToonMelding511($"'{w.Trein.Omschrijving}' in blok {w.Blok.Nummer} kon niet starten: {w.Reden}");
        int hervat = _treinrouteWindow != null ? _treinrouteWindow.GaAlleTreinen() : 0;

        if (nieuweRitten == 0 && hervat == 0 && _goWeigeringen481.Count > 0)
        {
            // WAT (BUG #481): er staan wel locs, maar geen enkele kon starten: zeggen waarom. Staat een loc op een blok met een foutmelding (paars,
            // bijv. na een spookmelding of kortsluiting), dan aanbieden die op te heffen en het opnieuw te proberen.
            // WAAROM (Marco 1-12 16:34): "Er zijn geen geplaatste locs om te laten rijden" terwijl de loc in blok 3 stond; blok 3 had nog een
            // foutmelding van de spookmelding/kortsluiting van 16:32. Pas na opnieuw opstarten (foutmeldingen weg) werkte het weer.
            var regels = _goWeigeringen481.Select(w => $"- '{w.Trein.Omschrijving}' in blok {w.Blok.Nummer}: {w.Reden}").ToList();
            var fout = _goWeigeringen481.Where(w => _beheerder.IsFoutmelding(w.Blok)).Select(w => w.Blok).Distinct().ToList();
            foreach (var r in regels) HardwareCommunicatieLog.Log("Info", "Go: kon niet starten " + r[2..] + " (BUG #481)");
            if (fout.Count > 0)
            {
                string vraag = "Geen enkele loc kon starten:" + Environment.NewLine + string.Join(Environment.NewLine, regels) + Environment.NewLine + Environment.NewLine +
                               $"Blok {string.Join(", ", fout.Select(b => b.Nummer))} heeft nog een foutmelding (paars knipperend, bijv. na een spookmelding of kortsluiting). " +
                               "Controleer de baan. Foutmelding opheffen en de loc(s) laten rijden?";
                if (MessageBox.Show(this, vraag, "Modeltreinbesturing", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                foreach (var b in fout) _beheerder.ZetFoutmelding(b, false);
                HardwareCommunicatieLog.Log("Info", $"Go: foutmelding op blok {string.Join(", ", fout.Select(b => b.Nummer))} opgeheven door de gebruiker (BUG #481).");
                Redraw();
                _goWeigeringen481.Clear();
                nieuweRitten = StartNieuweRittenVoorStilstaandeLocs();
                if (nieuweRitten == 0)
                {
                    MessageBox.Show(this, "Nog steeds kon geen enkele loc starten:" + Environment.NewLine + string.Join(Environment.NewLine, _goWeigeringen481.Select(w => $"- '{w.Trein.Omschrijving}' in blok {w.Blok.Nummer}: {w.Reden}")),
                        "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }
            else
            {
                MessageBox.Show(this, "Geen enkele loc kon starten:" + Environment.NewLine + string.Join(Environment.NewLine, regels), "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        // BUG #501: een loc met een vastgelopen (gepauzeerde) rit telt als "rijdend": aanbieden die rit te stoppen en opnieuw te laten rijden.
        if (nieuweRitten == 0 && hervat == 0 && _treinrouteWindow?.VastgelopenTreinen501() is { Count: > 0 } vast)
        {
            string lijst = string.Join(Environment.NewLine, vast.Select(v => $"- '{v.Trein.Omschrijving}' in blok {v.Blok?.Nummer.ToString() ?? "?"} (melder {v.Melder} niet ontvangen)"));
            if (MessageBox.Show(this, "Deze loc(s) staan stil omdat hun rit vastliep:" + Environment.NewLine + lijst + Environment.NewLine + Environment.NewLine +
                    "Controleer of de loc echt in dat blok staat. Rit stoppen en de loc(s) opnieuw laten rijden vanaf dat blok?", "Modeltreinbesturing",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (var v in vast) _treinrouteWindow!.StopVastgelopenTrein501(v.Trein);
            HardwareCommunicatieLog.Log("Info", $"Go: vastgelopen rit(ten) gestopt en opnieuw gestart door de gebruiker: {lijst.Replace(Environment.NewLine, " ")} (BUG #501).");
            Redraw();
            _goWeigeringen481.Clear();
            nieuweRitten = StartNieuweRittenVoorStilstaandeLocs();
            if (nieuweRitten > 0) return;
            if (_goWeigeringen481.Count > 0)
            {
                MessageBox.Show(this, "Nog steeds kon geen enkele loc starten:" + Environment.NewLine + string.Join(Environment.NewLine, _goWeigeringen481.Select(w => $"- '{w.Trein.Omschrijving}' in blok {w.Blok.Nummer}: {w.Reden}")),
                    "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        if (nieuweRitten == 0 && hervat == 0)
            MessageBox.Show(this, "Er zijn geen geplaatste locs om te laten rijden.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(this, $"{nieuweRitten} nieuwe rit(ten) gestart, {hervat} trein(en) lieten hun wachttijd overslaan.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>De kern van "Go", zonder popup - elke geplaatste loc die nog niet rijdt
    /// krijgt een nieuwe, doelloze automatische rit. Herbruikt door zowel de interactieve
    /// Go-knop hierboven als de stille, periodieke Beursmodus hieronder (die anders om de
    /// paar seconden ongevraagd een popup zou tonen).</summary>
    /// <summary>Start automatisch rijden voor precies één, al geplaatste (stilstaande) loc -
    /// gebruikt door zowel StartNieuweRittenVoorStilstaandeLocs (alle locs tegelijk) als
    /// TreinActieVerwerken (kijkscherm: één specifieke trein "hervatten").</summary>
    private bool HervatEenTrein(Trein trein)
    {
        var huidigBlok = _beheerder.BlokVanLoc(trein);
        if (huidigBlok is null) return false; // niet geplaatst, niets te doen
        if (_treinrouteWindow != null && _treinrouteWindow.IsTreinActief(trein)) return false; // rijdt al
        if (ControleerLocPositie470(trein, huidigBlok) is not Blok gecontroleerd)
        {
            // BUG #537 (Marco 13-12 10:34: "loc 5408 staat duidelijk in blok 1, waarom vind je hem niet?"): het blok kan stil staan (#535: geen
            // spanning, geen DCC), en dan trekt ook een DCC-loc geen stroom en meldt geen melder iets. Eerst het blok voor deze loc onder DCC zetten
            // (snelheid 0), de melders opvragen en het na 2 s nog één keer proberen. Pas als hij dan nog niet gemeld wordt, de melding.
            if (!_wekPoging537.Contains(trein) && trein.DecoderAdres > 0 && !trein.IsAnaloog)
            {
                _wekPoging537.Add(trein);
                _hardwareBeheerder.StuurLocSnelheidCommando(trein.DecoderAdres, 0, !trein.OmgekeerdeRijrichting, huidigBlok.Nummer, trein.DecoderStappen);
                foreach (var m in huidigBlok.Bezetmeldpunten.Where(m => m.MeldernNummer > 0)) _hardwareBeheerder.VraagMelderStatusOp(m.MeldernNummer);
                HardwareCommunicatieLog.Log("Info", $"'{trein.Omschrijving}': geen melder van blok {huidigBlok.Nummer} bezet; het blok krijgt eerst DCC (snelheid 0) zodat de loc stroom trekt en gemeld wordt; over 2 s opnieuw proberen (BUG #537).");
                var timer537 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                timer537.Tick += (_, _) => { timer537.Stop(); HervatEenTrein(trein); _wekPoging537.Remove(trein); };
                timer537.Start();
                return false;
            }
            // BUG #534: een DCC-loc waarvan niet bekend is waar hij staat, start niet (zie ControleerLocPositie470)
            string reden = $"geen melder van blok {huidigBlok.Nummer} is bezet en ook niet in een ander vrij blok: waar staat hij? Sleep hem naar het blok waar hij staat en druk op Go";
            _goWeigeringen481.Add((trein, huidigBlok, reden));
            _baanoverzichtKijkWindow?.ToonMelding511($"'{trein.Omschrijving}' start niet: {reden} (BUG #534).");
            return false;
        }
        huidigBlok = gecontroleerd;

        var route = new Treinroute
        {
            Omschrijving = $"Automatisch rijden: {trein.Omschrijving} vanaf blok {huidigBlok.Nummer}",
            Startblok = huidigBlok,
            Automatisch = true,
            Treintype = trein.Treintype
        };
        _routeBeheerder.Treinroutes.Add(route);
        ZorgVoorOpenTreinrouteWindow();
        bool ok = _treinrouteWindow!.StartAutomatischeRoute(route, trein);
        if (!ok)
        {
            if (_goWeigeringen481.Count > 50) _goWeigeringen481.Clear();
            _goWeigeringen481.Add((trein, huidigBlok, _treinrouteWindow.LaatsteWeigering ?? "onbekende reden"));   // BUG #481
            _routeBeheerder.Treinroutes.Remove(route);   // BUG #481: een route die niet startte, niet laten staan (bij elke Go kwam er anders een bij)
        }
        return ok;
    }

    /// <summary>BUG #525: locs die door een kortsluiting gestopt zijn en wachten tot die vanzelf weg is (met de betrokken Dinamo-blokken).</summary>
    private readonly Dictionary<Trein, (HashSet<int> Blokken, DateTime Tijd)> _wachtOpOpheffen525 = new();
    /// <summary>BUG #525: wanneer een loc voor het laatst automatisch hervat is na een kortsluiting.</summary>
    private readonly Dictionary<Trein, DateTime> _laatsteAutoHervat525 = new();

    /// <summary>
    /// WAT (BUG #525): een loc die door een kortsluiting gestopt is (#522), rijdt vanzelf verder als de Dinamo de kortsluiting in alle betrokken blokken
    /// binnen 15 s opheft en ze daarna 4 s weg blijft. Dat gebeurt hoogstens één keer per 2 minuten per loc: komt de kortsluiting terug, dan blijft de
    /// loc staan en drukt Marco op Go.
    /// WAAROM (Marco 25-10 "zelf oplossen", 10-12 09:07): een korte kortsluiting op de blokscheiding (14|129) was na 1,5 s al weg; de loc stond toch
    /// stil tot iemand op Go drukte. Bij een ontsporing blijft de kortsluiting staan (de Dinamo meldt hem om de ~1,5 s opnieuw), dan gebeurt er niets.
    /// </summary>
    private void KortsluitingOpgeheven525(int blok)
    {
        if (_hardwareBeheerder.Huidige is not IBlokAlarmBron bron) return;
        foreach (var (trein, info) in _wachtOpOpheffen525.ToList())
        {
            if ((DateTime.Now - info.Tijd).TotalSeconds > 15) { _wachtOpOpheffen525.Remove(trein); continue; }
            if (!info.Blokken.Contains(blok) || info.Blokken.Any(b => bron.ActieveAlarmBlokken.Contains(b))) continue;
            _wachtOpOpheffen525.Remove(trein);
            var t = trein; var blokken = info.Blokken;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (blokken.Any(b => bron.ActieveAlarmBlokken.Contains(b)))
                {
                    _treinrouteWindow?.Log($"[Kortsluiting] De kortsluiting bij '{t.Omschrijving}' is teruggekomen: de loc blijft staan, controleer de baan en druk op Go (BUG #525).");
                    return;
                }
                if (_treinrouteWindow?.IsTreinActief(t) == true) return;
                _treinrouteWindow?.HefFoutmeldingenOp525(blokken);
                _laatsteAutoHervat525[t] = DateTime.Now;
                bool ok = HervatEenTrein(t);
                string tekst = ok
                    ? $"De kortsluiting bij '{t.Omschrijving}' was na korte tijd vanzelf weg: de loc rijdt automatisch verder (BUG #525, nog niet getest op de baan)."
                    : $"De kortsluiting bij '{t.Omschrijving}' is weg, maar automatisch verder rijden lukte niet: {_treinrouteWindow?.LaatsteWeigering ?? "onbekend"}. Druk op Go.";
                _treinrouteWindow?.Log("[Kortsluiting] " + tekst);
                HardwareCommunicatieLog.Log("Info", tekst);
                _baanoverzichtKijkWindow?.ToonMelding511(tekst);
            };
            timer.Start();
        }
    }

    /// <summary>BUG #525: aangeroepen als een loc door een kortsluiting gestopt is (TreinrouteWindow.KortsluitStop525).</summary>
    private void KortsluitStop525(Trein trein, HashSet<int> blokken)
    {
        if (_laatsteAutoHervat525.TryGetValue(trein, out var vorige) && (DateTime.Now - vorige).TotalMinutes < 2)
        {
            _treinrouteWindow?.Log($"[Kortsluiting] '{trein.Omschrijving}' gaf binnen 2 minuten na het automatisch verder rijden opnieuw kortsluiting: hij blijft nu staan tot Go (BUG #525).");
            return;
        }
        _wachtOpOpheffen525[trein] = (blokken, DateTime.Now);
    }

    /// <summary>BUG #537: locs waarvoor het blok al een keer onder DCC gezet is om ze te vinden (één poging per Go).</summary>
    private readonly HashSet<Trein> _wekPoging537 = new();

    /// <summary>BUG #481: per loc waarom "Go" hem niet kon laten starten (alleen locs die wel geplaatst zijn en nog niet rijden).</summary>
    private readonly List<(Trein Trein, Blok Blok, string Reden)> _goWeigeringen481 = new();

    /// <summary>
    /// WAT (BUG #470, Marco 30-11 16:35 "ik druk op Go, ik zie een reservering maar de loc gaat niet rijden"): klopt het blok waar het programma de loc
    /// denkt, met de melders? Is in dat blok geen enkele melder bezet, maar wel in precies één ander blok waar geen loc staat, dan staat de loc daar:
    /// de loc wordt verplaatst (met een regel in het log). Anders blijft alles zoals het was (met een waarschuwing als er niets bezet is).
    /// WAAROM: de loc stond in blok 12 (melder 143), het project zei blok 10 (oude backup); "Go" gaf rijstroom aan blok 10 en 11, de loc kreeg niets.
    /// Alleen bij Dinamo (die kent de stand van alle melders uit de statusvraag bij het verbinden).
    /// </summary>
    private Blok? ControleerLocPositie470(Trein trein, Blok huidigBlok)
    {
        if (_hardwareBeheerder.Huidige is not DinamoHardware { Verbonden: true } dinamo) return huidigBlok;
        var bezet = dinamo.BekendBezet().ToHashSet();
        // BUG #537: ook de laatst ontvangen meldingen (de bekende stand uit de Dinamo-laag miste melder 13, die wel bezet was)
        foreach (var m in _beheerder.Blokken.SelectMany(b => b.Bezetmeldpunten).Select(m => m.MeldernNummer).Distinct())
            if (_beheerder.MelderIsBezet(m) == true) bezet.Add(m);
        if (huidigBlok.Bezetmeldpunten.Count == 0 || huidigBlok.Bezetmeldpunten.Any(m => bezet.Contains(m.MeldernNummer))) return huidigBlok;
        var kandidaten = _beheerder.Blokken.Where(b => b != huidigBlok && _beheerder.LocOpBlok(b) is null && b.Bezetmeldpunten.Any(m => bezet.Contains(m.MeldernNummer))).ToList();
        if (kandidaten.Count == 1)
        {
            var nieuw = kandidaten[0];
            _beheerder.VerwijderLoc(huidigBlok);
            _beheerder.ZetHandmatigBezet(huidigBlok, false);
            _beheerder.PlaatsLoc(nieuw, trein);
            _beheerder.ZetHandmatigBezet(nieuw, true);   // zoals bij Loc plaatsen: voorkomt een spookmelding
            HardwareCommunicatieLog.Log("Info", $"'{trein.Omschrijving}' stond volgens het project in blok {huidigBlok.Nummer}, maar daar is geen melder bezet; in blok {nieuw.Nummer} wel (melder {string.Join(", ", nieuw.Bezetmeldpunten.Where(m => bezet.Contains(m.MeldernNummer)).Select(m => m.MeldernNummer))}) en daar staat geen andere loc: loc verplaatst naar blok {nieuw.Nummer} (BUG #470, nog niet getest op de baan).");
            Redraw();
            return nieuw;
        }
        HardwareCommunicatieLog.Log("Info", $"Let op: '{trein.Omschrijving}' staat volgens het project in blok {huidigBlok.Nummer}, maar geen melder van dat blok is bezet" +
            (kandidaten.Count > 1 ? $" (wel in blok {string.Join(", ", kandidaten.Select(b => b.Nummer))}: niet zeker welke)." : bezet.Count == 0 ? " (en nergens anders: staat er rijspanning op de baan?)." : ".") +
            (trein.IsAnaloog ? " De rit start toch vanuit blok " + huidigBlok.Nummer + " (BUG #470; een stilstaande analoge loc trekt geen stroom en wordt dus niet gemeld)." : " De rit start NIET (BUG #534)."));
        // WAT (BUG #534): een DCC-loc trekt ook stilstaand stroom en wordt dus altijd gemeld. Is in zijn blok niets bezet (en ook niet in precies één
        // ander vrij blok), dan weet het programma niet waar hij staat: niet starten. WAAROM (log 13-12 09:50-09:52): de 5408 stond volgens het
        // project in blok 9, maar daar was niets bezet; de rit startte toch, reed 30 s zonder één melder ("staat stil in blok 9"), na Go nog een keer,
        // en eindigde in een kortsluiting in blok 9 en 2 (vlak ervoor meldden melders 137 en 138, die in geen enkel blok zitten).
        return trein.IsAnaloog ? huidigBlok : null;
    }

    private int StartNieuweRittenVoorStilstaandeLocs()
    {
        int nieuweRitten = 0;
        _goWeigeringen481.Clear();   // BUG #481: alleen de redenen van deze ronde
        foreach (var trein in _treinBeheerder.Treinen)
            if (HervatEenTrein(trein)) nieuweRitten++;
        return nieuweRitten;
    }

    /// <summary>GEVONDEN GAT (gebruikersmelding: "de stop knop werkt niet, hij laat de
    /// trein gewoon doorrijden"): deze knop deed voorheen ALLEEN StopAlleTreinenOpBestemming
    /// (dat FILTERT op t.Timer==null - dus juist NIET de treinen die actief onderweg zijn
    /// of op een melding wachten, wat nu net de enige treinen zijn die je met een
    /// "Stop"-knop wilt kunnen afbreken). De naam "OpBestemming" is intern gebleven om niet
    /// overal de event-bedrading te hoeven aanpassen, maar het GEDRAG is nu een echte,
    /// volledige stop: VoerNoodstopUit (stopt alle actieve ritten DIRECT, plus een
    /// expliciet snelheid=0-commando naar elke bekende, geplaatste loc - ook een die
    /// buiten de software om nog doorreed op een resterend commando).</summary>
    public void AlleTreinenStoppenOpBestemming()
    {
        if (_treinrouteWindow is null)
        {
            StopAlleBekendeGeplaatsteLocs("bij de Stop-knop (nog geen enkele rit gestart deze sessie)");
            MessageBox.Show(this, "Er is deze sessie nog geen enkele automatische rit gestart - voor de zekerheid is er wel een expliciet stopcommando naar elke bekende, geplaatste loc gestuurd.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _treinrouteWindow.VoerNoodstopUit("gebruiker: Stop-knop (kijkscherm)");
        MessageBox.Show(this, "Alle rijdende treinen zijn direct gestopt (inclusief een expliciet stopcommando naar elke bekende, geplaatste loc, ook als die buiten de software om nog doorreed).", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>GEVONDEN, FUNDAMENTELER GAT (bytes-analyse: een hele testsessie zonder
    /// enig verstuurd snelheidscommando, en toch bleef een loc kilometers doorrijden en
    /// spookmelding na spookmelding veroorzaken): Dinamo blijft het LAATST gegeven
    /// snelheidscommando per blok/decoder voor ALTIJD herhalen naar de rails, ongeacht of
    /// dat commando uit deze sessie komt of uit een sessie geleden (bijv. omdat de
    /// software toen afsloot zonder ooit expliciet snelheid=0 te sturen). Daarom hier, bij
    /// elke (opnieuw) verbinding met echte hardware, een expliciet snelheid=0-commando naar
    /// ELKE bekende, GEPLAATSTE loc - zodat een "vergeten" commando van een vorige sessie
    /// nooit zomaar kan blijven doorlopen. Zie ook TreinrouteWindow.VoerNoodstopUit, die
    /// exact dezelfde aanpak gebruikt (hier bewust GEEN kopie via TreinrouteWindow, want die
    /// hoeft nog niet eens te bestaan/open te zijn op het moment dat er verbonden wordt).</summary>
    /// <summary>GEVONDEN VEILIGHEIDSGAT (gebruikerswaarneming: trein bleef fysiek pendelen
    /// tussen blok3/4 terwijl de software dacht dat hij in blok5 stond, en het "stop
    /// bekende geplaatste locs"-commando dus he verkeerde bloadres (5) kreeg - een oud
    /// commando van vóór deze sessie bleef op blok3/4 se adres gewoon actief): dit stuurde
    /// tot nu toe het stopcommando ALLEEN naar het blok waar de software DENKT dat de loc
    /// staat (BlokVanLoc) - staat die onthouden positie om wat voor reden dan ook niet meer
    /// (goed), dan bereikt het stopcommando de loc domweg niet, en blijft hij ongezien
    /// doorrijden. Nu wordt het stopcommando voor élke bekende loc naar ÉLK blok in het
    /// hele project gestuurd - ongeacht waar de software denkt dat de loc staat. Dat is
    /// onschadelijk voor blokken waar de loc niet is (de Dinamo-decoder luistert toch
    /// alleen naar het bloadres waar hij fysiek op staat), maar garandeert dat de loc
    /// hoe dan ook een stopcommando krijgt op het bloadres waar hij WEL op reageert.</summary>
    private void StopAlleBekendeGeplaatsteLocs(string reden)
    {
        int aantal = 0;
        var alleBlokken = _beheerder.Blokken.ToList();
        // Zie TreinrouteWindow.AlleKruiswisselRijAdressen voor de volledige toelichting
        // (Model.Kruiswissel.RijAdres) - een kruiswissel-sectie die elektrisch los van alle
        // aangrenzende blokken staat, heeft dit stopcommando ook nodig.
        var kruiswisselAdressen = _baanBeheerder.Symbolen.OfType<Kruiswissel>().Select(k => k.RijAdres).Where(a => a > 0).Distinct().ToList();
        // BUG #523: na het verbinden weten we niet of een blok nog "positief analoog" staat van een vorige sessie; elk blok krijgt dan vóór zijn
        // eerste DCC-commando eenmalig analoog 0 met polariteit 0 (zie AnaloogSturing.HerstelBlokVoorDcc523).
        if (reden.Contains("verbind"))
            _hardwareBeheerder.Analoog.MarkeerOnbekendNaVerbinden523(alleBlokken.Select(b => b.Nummer).Concat(kruiswisselAdressen));
        foreach (var trein in _treinBeheerder.Treinen)
        {
            if (trein.DecoderAdres <= 0) continue;
            // BUGFIX: zie HardwareBeheerder.StuurLocSnelheidCommandoGepauzeerd - deze
            // eenmalige, niet-urgente veiligheidsbroadcast (10-30+ commando's ineens) ging
            // voorheen ongepauzeerd de deur uit en verdrong daarmee de wissel-initialisatie
            // die hier vlak voor plaatsvindt.
            // BUG #45: NIET meer via de gepauzeerde wachtrij (die zette de stopcommando's
            // ACHTER de hele wissel-initialisatie: bij 8 wissels x 2 x 600 ms bijna 10 s, in
            // het log van 10-10-2026 zelfs 40 s) maar via de voorrangs-wachtrij van de hardware.
            // Een stopcommando is veiligheidskritisch; de wissel-initialisatie mag wachten.
            _hardwareBeheerder.StuurStopNaarAlleBlokken(trein.DecoderAdres, true,
                alleBlokken.Select(b => b.Nummer).Concat(kruiswisselAdressen), trein.DecoderStappen);
            aantal++;
        }
        if (aantal > 0)
            HardwareCommunicatieLog.Log("Info", $"Expliciet snelheid=0 gestuurd naar {aantal} bekende loc(s), naar ALLE {alleBlokken.Count} blokken in het project (niet alleen de onthouden positie) {reden} - voorkomt dat een 'vergeten' commando van een vorige sessie blijft doorlopen, ook als de onthouden positie niet meer klopt.");
    }

    /// <summary>BUG #45: zie de aanroep (Closed) in de constructor.</summary>
    private void StopHardwareBijAfsluiten()
    {
        try
        {
            if (!_hardwareBeheerder.Huidige.Verbonden) return;
            if (_hardwareBeheerder.Huidige is SimulatieHardware) return;
            StopAlleBekendeGeplaatsteLocs("bij het afsluiten");
            _hardwareBeheerder.Huidige.Ontkoppelen(); // Dinamo: verstuurt eerst nog de klaarstaande stopcommando's
        }
        catch { /* afsluiten mag hier nooit op stuklopen */ }
    }

    /// <summary>Zie de aanroep in de constructor hierboven - probeert eenmalig, bij het
    /// opstarten, opnieuw te verbinden met de laatst BEWAARDE hardware-keuze
    /// (HardwareInstellingen). "async void" is hier bewust (net als HardwareDialog.
    /// Verbinden_Click): dit wordt vanuit de constructor aangeroepen, dus er is geen Task
    /// om op te wachten - fouten worden zelf afgevangen en gelogd i.p.v. de constructor te
    /// laten crashen.</summary>
    private async void VerbindMetOpgeslagenHardwareIndienBeschikbaar()
    {
        var keuze = HardwareInstellingen.Laad();
        if (keuze is null || keuze.InterfaceType == "Simulatie" || string.IsNullOrEmpty(keuze.ComPoort)) return;
        var nieuw = HardwareInstellingen.MaakInterface(keuze.InterfaceType);
        if (nieuw is null) return; // onbekend/verouderd type-label, gewoon in Simulatie blijven

        // BUG #45: BeginInvoke - de seriële thread mag nooit op de UI-thread wachten.
        nieuw.StatusBericht += bericht => Dispatcher.BeginInvoke(new Action(() => HardwareCommunicatieLog.Log("Info", bericht)));
        try
        {
            await nieuw.VerbindenAsync(keuze.ComPoort);
            _hardwareBeheerder.WisselHardware(nieuw);
            HardwareCommunicatieLog.Log("Info", $"Automatisch opnieuw verbonden met de laatst gebruikte hardware: {nieuw.Naam} op {keuze.ComPoort}.");
            // GEBRUIKERSVERZOEK ("er blijken bij het opstarten wissels in de verkeerde
            // stand te staan, kan je bij het opstarten alle wissels even initialiseren?"):
            // voorheen alleen de wissels met AltijdInitialiseren aangevinkt (een bewuste
            // per-wissel keuze voor iets anders - zie Model.Wissel.AltijdInitialiseren).
            // Nu ALTIJD alle wissels, driewegwissels én (Engelse) kruiswissels, ongeacht die
            // vlag - de software se eigen Stand-waarde is de enige bron van waarheid die ze
            // heeft, dus opnieuw versturen bij elke (her)verbinding kan nooit kwaad en
            // herstelt precies dit soort afwijkingen (bijv. een wissel die tussen sessies
            // door handmatig is versteld).
            // GEBRUIKERSVERZOEK ("ik hoorde bij het starten geen enkele wissel omgaan,
            // misschien handig om ze bij het opstarten 2x te schakelen zodat ze hoorbaar
            // om zijn gegaan - dat is nu tijdens het testen wel handig"): stuur eerst
            // bewust de TEGENOVERGESTELDE stand, en pas daarna de echte gewenste stand -
            // dat garandeert ALTIJD hoorbare beweging tijdens het testen, ongeacht of de
            // wissel toevallig al in de juiste stand stond (wat bij "gewoon opnieuw dezelfde
            // stand sturen" natuurlijk geen enkele beweging geeft, en dus niets bewijst).
            // BUG #28: deze drie foreach-lussen stonden hier EN (apart onderhouden, dus
            // vatbaar voor uit-elkaar-lopen) in HardwareDialog.InitialiseerWisselsMetVlag -
            // nu één gedeelde implementatie, zie HardwareBeheerder.HerinitialiseerAlleWissels.
            // BUG #45: EERST de stopcommando's (Dinamo hervat na Reset Fault meteen de oude
            // snelheid van de vorige sessie), pas daarna de wissels en de melderopvraag.
            StopAlleBekendeGeplaatsteLocs("bij het (opnieuw) verbinden");

            int totaalGeinitialiseerd = _hardwareBeheerder.HerinitialiseerAlleWissels(_baanBeheerder);
            if (totaalGeinitialiseerd > 0)
                HardwareCommunicatieLog.Log("Info", $"{totaalGeinitialiseerd} wissel(s)/driewegwissel(s)/kruiswissel(s) geïnitialiseerd (opnieuw hun stand verstuurd) bij het verbinden.");

            // GEBRUIKERSVRAAG ("lees je bij opstarten alle bezetmelders uit?") - TERECHT
            // PUNT, tot nu toe NIET: de software vroeg de status van een melder alleen op
            // het moment dat ze er specifiek op ging wachten (VraagMelderStatusOp, zie
            // TreinrouteWindow) - de WARE status van elke andere sensor bleef tot dan toe
            // volledig onbekend. Dat is precies waarom een vers geplaatste loc op een
            // sensor kon staan zonder dat de software dat wist (zie StartStaartFase: "geen
            // enkel meldpunt bevestigd bezet" - de oorzaak van het permanent-bezet-blok-
            // gat van hiervoor). Nu wordt bij elke (opnieuw) verbinding de ACTUELE status
            // van ELK bekend meldpunt in het hele project meteen opgevraagd - feiten
            // verzamelen zodra dat kan, in plaats van pas als er toevallig naar gevraagd
            // wordt.
            if (_hardwareBeheerder.Huidige.KanMelderStatusOpvragen)
                VraagAlleMelderStatusOp("bij het verbinden");
        }
        catch (Exception ex)
        {
            // BEWUST de opgeslagen keuze niet overschrijven/wissen bij een mislukte poging -
            // de kabel zit er nu misschien even niet in, maar morgen weer wel. Gewoon in
            // Simulatie blijven en de reden loggen i.p.v. een blokkerend dialoogvenster tonen
            // (dit gebeurt immers ongevraagd bij het opstarten).
            HardwareCommunicatieLog.Log("Info", $"Automatisch verbinden met de laatst gebruikte hardware ({keuze.InterfaceType} op {keuze.ComPoort}) is mislukt: {ex.Message}. Blijft in simulatiemodus - kies handmatig een andere poort via Beheren -> Hardware-interface als dat nodig is.");
        }
    }

    /// <summary>Vraagt de ACTUELE status van elk bekend meldpunt in het hele project op bij
    /// Dinamo (zie HardwareBeheerder.VraagMelderStatusOp). Voorheen alleen aangeroepen
    /// vanuit VerbindMetOpgeslagenHardwareIndienBeschikbaar/HardwareDialog, één keer per
    /// (opnieuw) verbinden - zie _melderHerbevestigingsTimer hieronder voor waarom dit nu
    /// ook PERIODIEK gebeurt.</summary>
    private void VraagAlleMelderStatusOp(string reden)
    {
        var alleMelders = _beheerder.Blokken.SelectMany(b => b.Bezetmeldpunten).Select(m => m.MeldernNummer).Where(m => m > 0).Distinct().ToList();
        foreach (var meldernummer in alleMelders)
            _hardwareBeheerder.VraagMelderStatusOp(meldernummer);
        if (alleMelders.Count > 0)
            HardwareCommunicatieLog.Log("Info", $"Status van alle {alleMelders.Count} bekende bezetmelder(s) opgevraagd {reden}.");
    }

    /// <summary>GEBRUIKERSCORRECTIE ("deze baan rijdt al jaren perfect met Koploper, dus de
    /// bekabeling/sensoren zijn niet het probleem"): terecht - en dat betekent dat een
    /// incidenteel UITBLIJVEND spontaan Switch-event (bijv. melder 15, eerder ook melder 8)
    /// niet aan onze kant hoeft te liggen om toch nooit bij onze software aan te komen. Een
    /// recente fix (zie DinamoHardware.Poort_DataReceived) loste al een ECHTE bug op waarbij
    /// WIJ zelf af en toe een binnengekomen event verloren door onvolledige berichten niet
    /// over meerdere .Read()-aanroepen heen te bewaren - maar dat verklaart niet elk geval:
    /// als Dinamo zelf (in zijn eigen firmware, door ruis op de bus, of simpelweg omdat het
    /// toevallige moment van wisselen van bezet-status niet overeenkomt met een stabiele
    /// meetwaarde) een spontane melding een enkele keer NIET verstuurt, dan was er nooit
    /// iets om te missen - geen hoeveelheid eigen bugfixes kan dat herstellen. Koploper
    /// overleeft dit soort incidentele gaten vermoedelijk (mede) doordat het periodiek,
    /// actief de status van elk bekend meldpunt blijft navragen in plaats van louter te
    /// wachten op spontane meldingen - zo'n gemiste melding wordt dan vanzelf binnen enkele
    /// seconden alsnog rechtgezet via het eerstvolgende antwoord op zo'n navraag.
    ///
    /// GEVONDEN, STRUCTUREEL GAT IN DEZE HELE AANPAK (gebruikersverzoek: "controleer alle
    /// wachtrijen heel goed en simuleer het zelf" - naar aanleiding van "trein valt stil"/
    /// "staat stil, melder niet ontvangen binnen 30 sec" die bleven terugkomen ondanks de
    /// eerdere wachtrij-fixes): een simulatie van de volledige keten (HardwareBeheerder se
    /// twee wachtrijen + DinamoHardware se eigen _teVersturen/_teVersturenPrioriteit +
    /// _stuurTimer) legt een FUNDAMENTELER capaciteitsprobleem bloot, los van welke
    /// wachtrij-volgorde er ook gekozen wordt: Dinamo se eigen seriële zendcyclus verwerkt
    /// hooguit 1 datagram per 200ms (5/sec, zie DinamoHardware._stuurTimer) - dat is de
    /// HARDE bovengrens voor ALLES samen (melderstatus, snelheid, wissels). Deze timer
    /// vroeg tot nu toe ALLE (vaak 30) bekende meldpunten in ÉÉN keer op, elke 4 seconden -
    /// dat is op zichzelf al 30/4=7,5 aanvragen/sec, DUS MEER dan die 5/sec-bovengrens, HEEL
    /// ANDER VERKEER AL BUITEN BESCHOUWING GELATEN. Met een simulatie bevestigd: zelfs met
    /// een rijdende trein en wisselverkeer volledig weggedacht, loopt de wachtrij bij déze
    /// herhaalfrequentie en dit aantal meldpunten ALTIJD, onvermijdelijk, onbeperkt op -
    /// een rustpauze/prioriteitswissel verplaatst dat probleem dan ook alleen maar, lost het
    /// nooit op. Fix: in plaats van alle meldpunten in één klap, nu één meldpunt per tik,
    /// ROUND-ROBIN door de hele lijst. EERSTE POGING (300ms/melder) bleek bij simulatie
    /// (zie scratchpad queue_sim2.py, tot 3600 sec gesimuleerd met een volgehouden,
    /// worst-case snelheidsramp + deze melderstatus-navraag samen) ZELF ALWEER boven de
    /// 5/sec-bovengrens uit te komen zodra er ook een snelheidsramp liep (3,33/sec melder +
    /// 3,5/sec ramp-budget die toen bij StuurSnelheidNaarHardware hoorde = 6,83/sec, dus
    /// structureel te veel) - de simulatie liet de wachtrij dan alsnog onbeperkt oplopen.
    /// Deze 600ms/melder nu WEL, samen met het 2,2/sec-rambudget hieronder (zie
    /// StuurSnelheidNaarHardware), getest tot en met 1 uur volgehouden worst-case belasting
    /// (continu een kort blok met veel stappen nemen, geen enkele pauze) zonder dat de
    /// wachtrij ooit meer dan een paar items lang wordt: 600ms komt overeen met zo'n 1,67
    /// aanvragen/sec, en een volledige cyclus van 30 meldpunten duurt zo'n 18 seconden -
    /// trager dan de oorspronkelijke "binnen enkele seconden"-doelstelling hierboven, maar
    /// dat is de bewust aanvaarde prijs voor een harde garantie dat deze navraag nooit meer,
    /// in combinatie met rijdend verkeer, een onbeperkt groeiende achterstand veroorzaakt.</summary>
    private readonly DispatcherTimer _melderHerbevestigingsTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };

    /// <summary>Ronde-robin-index voor VraagVolgendeMelderStatusOp hieronder - onthoudt welk
    /// meldpunt bij de VOLGENDE tik aan de beurt is, zodat elke tik maar één aanvraag
    /// verstuurt in plaats van de hele lijst in één keer (zie _melderHerbevestigingsTimer
    /// hierboven voor de volledige toelichting).</summary>
    private int _melderHerbevestigingsIndex;
    /// <summary>BUG #457: de fout van de periodieke navraag maar één keer in het log zetten.</summary>
    private bool _navraagFoutGemeld457;

    /// <summary>Vervangt de oude "alle meldpunten in één klap elke 4 seconden"-aanpak (zie
    /// _melderHerbevestigingsTimer hierboven) - stuurt bij elke tik (nu elke 600ms) precies
    /// ÉÉN meldpunt-aanvraag, round-robin door de volledige, actuele lijst van bekende
    /// meldpunten. Logt bewust alleen bij het ROND-ZIJN van een volledige cyclus (niet bij
    /// elke individuele aanvraag) - anders zou de hardware-communicatielog bij 30 meldpunten
    /// elke 18 seconden een aparte regel per meldpunt krijgen, puur ruis voor wie de log leest
    /// op zoek naar daadwerkelijke gebeurtenissen.</summary>
    private void VraagVolgendeMelderStatusOp()
    {
        var alleMelders = _beheerder.Blokken.SelectMany(b => b.Bezetmeldpunten).Select(m => m.MeldernNummer).Where(m => m > 0).Distinct().ToList();
        if (alleMelders.Count == 0) return;
        if (_melderHerbevestigingsIndex >= alleMelders.Count) _melderHerbevestigingsIndex = 0;
        _hardwareBeheerder.VraagMelderStatusOp(alleMelders[_melderHerbevestigingsIndex]);
        _melderHerbevestigingsIndex++;
        if (_melderHerbevestigingsIndex >= alleMelders.Count)
        {
            _melderHerbevestigingsIndex = 0;
            HardwareCommunicatieLog.Log("Info", $"Status van alle {alleMelders.Count} bekende bezetmelder(s) opgevraagd periodieke herbevestiging (round-robin cyclus afgerond).");
        }
    }

    /// <summary>Loc verwijderen vanuit het kijkscherm - stopt eerst een eventueel lopende
    /// rit (anders zou de simulator de loc bij de volgende stap gewoon weer ergens neer-
    /// zetten), en haalt 'm dan pas echt van de baan. TreinrouteWindow hoeft hiervoor niet
    /// zichtbaar te worden - dit werkt net als de andere kijkscherm-acties, ook al bestaat
    /// het venster mogelijk (onzichtbaar) al op de achtergrond, zie ZorgVoorOpenTreinrouteWindow.</summary>
    private void LocVerwijderdGevraagd_Verwerken(Trein trein)
    {
        if (_treinrouteWindow != null)
            _treinrouteWindow.StopTreinIndienActief(trein);

        var huidigBlok = _beheerder.BlokVanLoc(trein);
        if (huidigBlok != null)
        {
            _beheerder.VerwijderLoc(huidigBlok);
            _beheerder.ZetHandmatigBezet(huidigBlok, false); // zie BaanCanvas_Drop (BaanontwerpWindow) - symmetrisch weer opheffen
        }
        // Zelfde reden als bij LocWeghalen_Click hieronder: VerwijderLoc vuurt geen event
        // af, dus zonder dit blijft het gele decodernummer op MainWindow's eigen
        // blokkenschema-canvas staan als dat venster toevallig (door een beheerder) open is.
        Redraw();
    }

    /// <summary>Zorgt dat TreinrouteWindow BESTAAT (nodig zodat de simulatie/timers achter
    /// de schermen kunnen draaien wanneer het kijkscherm een rit start), maar toont het
    /// venster NIET - anders zou elke kijkscherm-actie (loc slepen, Go, Opstellen) het
    /// bouwscherm alsnog zichtbaar en dus bewerkbaar maken, zonder dat daar ooit voor
    /// ingelogd is. Alleen de expliciete, login-gated OpenTreinroutes_Click mag het venster
    /// écht laten zien.</summary>
    /// <summary>Zorgt dat TreinrouteWindow BESTAAT (nodig zodat de simulatie/timers achter
    /// de schermen kunnen draaien wanneer het kijkscherm een rit start), maar toont het
    /// venster NIET - anders zou elke kijkscherm-actie (loc slepen, Go, Opstellen) het
    /// bouwscherm alsnog zichtbaar en dus bewerkbaar maken, zonder dat daar ooit voor
    /// ingelogd is. Alleen de expliciete, login-gated OpenTreinroutes_Click mag het venster
    /// écht laten zien.
    /// BELANGRIJK: bestaan wordt hier bewust alleen op "is het veld null" gecontroleerd,
    /// NIET op .IsLoaded - een venster dat nooit .Show() heeft gekregen blijft IsLoaded=false
    /// voor altijd, dus die check zou hier bij ELKE aanroep een compleet NIEUW venster
    /// aanmaken en de lopende simulatie daarin weggooien (precies de bug die dit veroorzaakte:
    /// meerdere treinen bleven op "Handmatig" staan na Go, omdat elke volgende trein in
    /// dezelfde bulk-actie het venster van de vorige trein alweer verving).</summary>
    private void ZorgVoorOpenTreinrouteWindow()
    {
        if (_treinrouteWindow is null)
        {
            _treinrouteWindow = new TreinrouteWindow(_beheerder, _routeBeheerder, _baanBeheerder, _wisselstraatBeheerder, _treintypeBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _hardwareBeheerder, _blokgroepBeheerder, _snelleKlokBeheerder)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            // Bewust GEEN .Show() hier - zie de uitleg hierboven.
            // Als het venster later ALSNOG écht gesloten wordt (via de expliciete
            // bouwscherm-route, waar het venster wél zichtbaar is en dus een sluitknop
            // heeft), moet het veld weer op null - anders denkt de rest van de code dat er
            // nog een bruikbaar venster bestaat terwijl het al weg is.
            _treinrouteWindow.Closed += (_, _) => _treinrouteWindow = null;
            // BUG #511: meldingen van het (onzichtbare) rijvenster in het kijkscherm tonen
            _treinrouteWindow.TreinVastgelopen511 += tekst => Dispatcher.BeginInvoke(new Action(() => _baanoverzichtKijkWindow?.ToonMelding511(tekst)));
            _treinrouteWindow.ProgrammaAfsluitenGevraagd += () => Close();
        }
    }

    private void LocNaarAnderBlokGesleept_Verwerken(Trein trein, Blok doelBlok)
    {
        var huidigBlok = _beheerder.BlokVanLoc(trein);
        if (huidigBlok is null) return;
        Window eigenaar510 = _baanoverzichtKijkWindow ?? (Window)this;

        // BUG #510 (Marco 8-12): "als ik een loc sleep naar een volgend blok dat hij daar automatisch naartoe rijdt en daarna weer volledig
        // automatisch verder gaat rijden". Heeft de loc al een rit: staat hij stil in zijn blok, dan die rit stoppen en de gesleepte rit starten;
        // is hij onderweg tussen twee blokken, dan niet onderbreken (dat kan een wissel onder de loc of twee locs in één blok geven).
        if (_treinrouteWindow?.IsTreinActief(trein) == true)
        {
            if (_treinrouteWindow.IsOnderweg510(trein))
            {
                MessageBox.Show(eigenaar510, $"'{trein.Omschrijving}' is onderweg. Sleep hem opnieuw als hij in een blok stilstaat, of pauzeer hem eerst.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _treinrouteWindow.StopTreinIndienActief(trein);
        }

        var route = _routeBeheerder.VindPadNaarBlok(huidigBlok, doelBlok, _beheerder, trein.Treintype);
        if (route is null)
        {
            MessageBox.Show(this, $"Er is geen toegestaan pad gevonden van blok {huidigBlok.Nummer} naar blok {doelBlok.Nummer} (bijv. door een richtingsverbod).", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        route.Omschrijving = $"Loc {trein.Omschrijving}: blok {huidigBlok.Nummer} -> blok {doelBlok.Nummer}";
        route.Treintype = trein.Treintype;
        route.DaarnaAutomatisch510 = true;   // BUG #510: na aankomst automatisch verder
        _routeBeheerder.Treinroutes.Add(route);

        // WindowStartupLocation.CenterOwner NIET gebruiken hier: dit kan ook vanuit het
        // kijkscherm getriggerd worden terwijl MainWindow zelf verborgen is (Hide(), zie de
        // constructor) - een venster centreren op een VERBORGEN owner kan op een onverwachte
        // plek terechtkomen, waardoor het lijkt of er niets gebeurt. CenterScreen is hier
        // veiliger.
        ZorgVoorOpenTreinrouteWindow();
        // GEEN .Activate() hier - dat zou het (bewust onzichtbare) TreinrouteWindow alsnog
        // op het scherm laten verschijnen. De simulatie draait prima door zonder dat het
        // venster ooit zichtbaar wordt; alleen de expliciete, login-gated
        // OpenTreinroutes_Click mag het venster echt tonen.
        _treinrouteWindow!.GesleeptAangekomen510 -= GesleeptAangekomen510;
        _treinrouteWindow.GesleeptAangekomen510 += GesleeptAangekomen510;
        _treinrouteWindow.KortsluitStop525 -= KortsluitStop525;   // BUG #525
        _treinrouteWindow.KortsluitStop525 += KortsluitStop525;
        if (!_treinrouteWindow.StartAutomatischeRoute(route, trein))
        {
            _routeBeheerder.Treinroutes.Remove(route);
            MessageBox.Show(eigenaar510, $"'{trein.Omschrijving}' kan nu niet naar blok {doelBlok.Nummer} rijden: {_treinrouteWindow.LaatsteWeigering ?? "onbekende reden"}.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>WAT (BUG #510): de gesleepte loc is aangekomen: de eenmalige sleeproute opruimen en na 2 s een gewone automatische rit starten
    /// (dezelfde als Go voor één loc, HervatEenTrein). De 2 s: de rit is net gestopt; eerst de afremming en de staart van het vorige blok laten afronden.</summary>
    private void GesleeptAangekomen510(Trein trein, Treinroute route)
    {
        _routeBeheerder.Treinroutes.Remove(route);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            bool ok = HervatEenTrein(trein);
            _treinrouteWindow?.Log($"[Slepen] '{trein.Omschrijving}' is op het gesleepte blok aangekomen; {(ok ? "rijdt nu weer automatisch verder" : "automatisch verder rijden lukte niet: " + (_treinrouteWindow?.LaatsteWeigering ?? "onbekend"))} (BUG #510, nog niet getest op de baan).");
        };
        timer.Start();
    }

    /// <summary>Één gedeeld Help-venster - net als bij Baanontwerp/Treinroutes wordt een
    /// al openstaand venster gewoon naar voren gehaald i.p.v. een tweede exemplaar te
    /// openen. Owner=this zorgt dat het Help-venster met MainWindow meegaat (bijv. bij
    /// minimaliseren), maar het is bewust GEEN modaal venster - je kunt gewoon verder
    /// klikken in de rest van het programma terwijl de gebruiksaanwijzing open staat.</summary>
    private void Gebruiksaanwijzing_Click(object sender, RoutedEventArgs e)
    {
        if (_helpWindow is null || !_helpWindow.IsLoaded)
        {
            _helpWindow = new HelpWindow { Owner = this };
            _helpWindow.Show();
        }
        else
        {
            _helpWindow.Activate();
        }
    }

    private void OverProgramma_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new AboutDialog { Owner = this };
        dialoog.ShowDialog();
    }

    private RijregelaarWindow? _rijregelaar468;

    /// <summary>WAT (BUG #468): opent de rijregelaar vanuit het blokkenschema (Vensters -> Rijregelaar).</summary>
    private void Rijregelaar_Click(object sender, RoutedEventArgs e)
    {
        if (_rijregelaar468 is { IsLoaded: true }) { _rijregelaar468.Activate(); return; }
        _rijregelaar468 = new RijregelaarWindow(_hardwareBeheerder, _treinBeheerder, _beheerder, t => _treinrouteWindow?.RijdtAutomatisch(t) == true) { Owner = this };
        _rijregelaar468.Closed += (_, _) => _rijregelaar468 = null;
        _rijregelaar468.Show();
    }

    private void OpenTreinroutes_Click(object sender, RoutedEventArgs e)
    {
        if (_treinrouteWindow is null)
        {
            _treinrouteWindow = new TreinrouteWindow(_beheerder, _routeBeheerder, _baanBeheerder, _wisselstraatBeheerder, _treintypeBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _hardwareBeheerder, _blokgroepBeheerder, _snelleKlokBeheerder)
            {
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterScreen // kan getriggerd worden terwijl MainWindow verborgen is
            };
            _treinrouteWindow.Closed += (_, _) => _treinrouteWindow = null;
            _treinrouteWindow.ProgrammaAfsluitenGevraagd += () => Close();
        }
        // Altijd expliciet .Show() aanroepen (niet alleen bij een nieuw venster): het
        // venster kan al ONZICHTBAAR bestaan doordat het kijkscherm het op de achtergrond
        // liet draaien (zie ZorgVoorOpenTreinrouteWindow) - .Activate() alleen zou zo'n
        // nog-nooit-getoond venster niet zichtbaar maken. Show() op een al zichtbaar
        // venster is onschadelijk.
        _treinrouteWindow.Show();
        _treinrouteWindow.Activate();
    }

    private void Exporteren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG-afbeelding (*.png)|*.png",
            FileName = "blokkenschema.png"
        };
        if (dialoog.ShowDialog() != true) return;

        try
        {
            double breedte = Math.Max(SchemaCanvas.ActualWidth, 800);
            double hoogte = Math.Max(SchemaCanvas.ActualHeight, 600);

            var bitmap = new RenderTargetBitmap((int)breedte, (int)hoogte, 96, 96, PixelFormats.Pbgra32);
            var achtergrond = new Rectangle { Width = breedte, Height = hoogte, Fill = Brushes.White };
            achtergrond.Measure(new Size(breedte, hoogte));
            achtergrond.Arrange(new Rect(0, 0, breedte, hoogte));
            bitmap.Render(achtergrond);
            bitmap.Render(SchemaCanvas);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = System.IO.File.Create(dialoog.FileName))
                encoder.Save(stream);

            MessageBox.Show(this, $"Blokkenschema geëxporteerd naar {dialoog.FileName}.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Exporteren mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void GaNaarBlok_Click(object sender, RoutedEventArgs e) => GaNaarBlok();

    private void GaNaarBlokBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) GaNaarBlok();
    }

    /// <summary>Scrolt het blokkenschema zodat het opgegeven bloknummer gecentreerd in
    /// beeld komt, en selecteert het (zelfde blauwe markering als een gewone klik) zodat
    /// je meteen ziet welk blok het is - handig nu baanindelingen honderden blokken
    /// groot kunnen zijn en je niet steeds handmatig hoeft rond te scrollen.</summary>
    private void GaNaarBlok()
    {
        if (!int.TryParse(GaNaarBlokBox.Text, out int nummer))
        {
            MessageBox.Show(this, "Vul een geldig bloknummer in.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var blok = _beheerder.Blokken.FirstOrDefault(b => b.Nummer == nummer);
        if (blok is null)
        {
            MessageBox.Show(this, $"Blok {nummer} bestaat niet.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _geselecteerdBlok = blok;
        double doelX = Math.Max(0, blok.SchemaX + BlokGrootte / 2 - SchemaScrollViewer.ViewportWidth / 2);
        double doelY = Math.Max(0, blok.SchemaY + BlokGrootte / 2 - SchemaScrollViewer.ViewportHeight / 2);
        SchemaScrollViewer.ScrollToHorizontalOffset(doelX);
        SchemaScrollViewer.ScrollToVerticalOffset(doelY);
        Redraw();
    }

    private void HardwareInterface_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new HardwareDialog(_hardwareBeheerder, _baanBeheerder, _beheerder, () => StopAlleBekendeGeplaatsteLocs("bij het handmatig verbinden")) { Owner = this };
        dialoog.ShowDialog();
    }

    /// <summary>GEBRUIKERSVERZOEK: het rijstroom-adres van een elektrisch geïsoleerde
    /// sectie (bijv. een kruiswissel) waarvan het adres onbekend is, empirisch vinden
    /// door een reeks kandidaat-adressen af te lopen en te kijken welke een bezetmelder
    /// laat wisselen. Niet-modaal, net als het Help-venster - blijft open terwijl je
    /// tegelijk de baan in de gaten houdt.</summary>
    private void AdresZoeken_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new AdresZoekenDialog(_hardwareBeheerder, _beheerder, _treinBeheerder) { Owner = this };
        dialoog.Show();
    }

    /// <summary>GEBRUIKERSVERZOEK ("kan je ook zoiets maken als we voor de rijstroom-
    /// nummering hebben gemaakt, voor het opzoeken van de wisselnummers") - het
    /// wissel-equivalent van AdresZoeken_Click hierboven. Zie WisselAdresZoekenDialog voor
    /// het belangrijkste verschil: hier is geen automatische herkenning mogelijk (geen
    /// terugmelding van een wisselstand), dus dit scherm doorloopt alleen de adressen -
    /// zelf kijken/luisteren welke fysieke wissel beweegt blijft nodig.</summary>
    private void WisselAdresZoeken_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new WisselAdresZoekenDialog(_hardwareBeheerder) { Owner = this };
        dialoog.Show();
    }

    /// <summary>GEBRUIKERSVERZOEK: live zien welke bezetmelder oplicht terwijl je de loc met
    /// de hand over de baan duwt - vooral bedoeld om melders die nog aan geen enkel blok
    /// gekoppeld zijn (zoals melder 8 eerder) aan een fysieke plek te koppelen. Niet-modaal,
    /// zodat het scherm open kan blijven terwijl je met de baan bezig bent.</summary>
    private void MeldpuntenVerkenner_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new MeldpuntenVerkennerDialog(_beheerder) { Owner = this };
        dialoog.Show();
    }

    /// <summary>Niet-modaal (zoals de Help-gebruiksaanwijzing) - zodat je 'm open kunt
    /// laten staan terwijl je ondertussen andere schermen bedient/test.</summary>
    private void HardwareLogTonen_Click(object sender, RoutedEventArgs e)
    {
        if (_hardwareLogDialog is null || !_hardwareLogDialog.IsLoaded)
        {
            _hardwareLogDialog = new HardwareLogDialog { Owner = this };
            _hardwareLogDialog.Show();
        }
        else
        {
            _hardwareLogDialog.Activate();
        }
    }

    /// <summary>Gebruikersvraag: "hoe bereken je de gemiddelde tijd... kan ik dat ook ergens
    /// inzichtelijk maken" - dit venster laat precies zien wat BlokBeheerder.
    /// RegistreerGeleerdeReistijd tot nu toe geleerd heeft, per blok.</summary>
    private void GeleerdeReistijdenBekijken_Click(object sender, RoutedEventArgs e)
    {
        new GeleerdeReistijdenDialog(_beheerder, _treinBeheerder) { Owner = this }.ShowDialog();
    }

    /// <summary>Gebruikerscorrectie tijdens uitgebreid hardware-testen: een blok kan een
    /// GELEERDE reistijd (Blok.GeleerdeReistijden) hebben overgehouden aan een
    /// afwijkende, te snelle meting uit een eerdere testsessie (bijv. van vóór een
    /// software-fix die het gedrag inmiddels beter maakt) - dat zorgt dan voor een te
    /// korte veiligheidsdrempel (MeldTreinVastgelopen/StartStaartFase), met een voortijdig
    /// gestopte loc tot gevolg terwijl hij feitelijk nog gewoon goed onderweg was. Dit wist
    /// die geleerde waarden voor ALLE blokken/richtingen/locs - de eerstvolgende rit naar
    /// elk blok begint dan weer met de generieke, ruime standaardwaarde en leert vanaf daar
    /// opnieuw op.</summary>
    private void GeleerdeReistijdenWissen_Click(object sender, RoutedEventArgs e)
    {
        int aantal = _beheerder.Blokken.Sum(b => b.GeleerdeReistijden.Count);
        if (aantal == 0)
        {
            MessageBox.Show(this, "Er staan nog nergens geleerde reistijden geregistreerd.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(this, $"Geleerde reistijden ({aantal} combinatie(s) van blok/richting/loc) wissen? De eerstvolgende rit naar zo'n blok gebruikt dan weer de ruime standaard-veiligheidsdrempel en leert vanaf daar opnieuw op.",
            "Modeltreinbesturing", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var blok in _beheerder.Blokken) blok.GeleerdeReistijden.Clear();
        MessageBox.Show(this, $"Geleerde reistijden ({aantal} combinatie(s)) gewist.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Alleen een BEHEERDER (niet elke ingelogde bouwscherm-gebruiker) mag hier
    /// komen - vereist dus eerst een login (als er nog geen actieve sessie is), en
    /// controleert daarna expliciet IsAdmin.</summary>
    private void WachtwoordWijzigen_Click(object sender, RoutedEventArgs e) => MetLoginToegang(() => WachtwoordWijzigen(this));

    /// <summary>WAT: laat de ingelogde gebruiker zijn eigen wachtwoord wijzigen (huidig wachtwoord + twee keer het nieuwe).
    /// WAAROM (Marco 10-11): er was geen menu om het wachtwoord te wijzigen. Vergeten wachtwoord: zie het menu Account in het kijkscherm (nieuwe baan).</summary>
    private void WachtwoordWijzigen(Window eigenaar)
    {
        if (_ingelogdeGebruiker is null) return;
        var dialoog = new WachtwoordWijzigenDialog(_gebruikersBeheerder, _ingelogdeGebruiker) { Owner = eigenaar };
        if (dialoog.ShowDialog() == true)
            MessageBox.Show(eigenaar, "Het wachtwoord is gewijzigd. Sla de baan op (Bestand -> Opslaan in het blokkenschema), anders geldt na het herstarten weer het oude wachtwoord.",
                "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void GebruikersBeheren_Click(object sender, RoutedEventArgs e)
    {
        MetLoginToegang(() =>
        {
            if (_ingelogdeGebruiker?.IsAdmin != true)
            {
                MessageBox.Show(this, "Alleen een beheerder mag gebruikers beheren.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var dialoog = new GebruikersBeherenDialog(_gebruikersBeheerder, _ingelogdeGebruiker) { Owner = this };
            dialoog.ShowDialog();
        });
    }

    private void TreintypesBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new TreintypeDialog(_treintypeBeheerder, _treinBeheerder, _routeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void TreinenBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new TreinDialog(_treinBeheerder, _treintypeBeheerder, _snelheidsMetingBeheerder, () => _beheerder.Blokken) { Owner = this };
        dialoog.ShowDialog();
    }

    private void KleurenschemaAanpassen_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new KleurenschemaDialog { Owner = this };
        dialoog.ShowDialog();
    }

    private void LocPlaatsen_Click(object sender, RoutedEventArgs e)
    {
        if (_geselecteerdBlok is null)
        {
            MessageBox.Show(this, "Selecteer eerst een blok door het aan te klikken.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_treinBeheerder.Treinen.Count == 0)
        {
            MessageBox.Show(this, "Er zijn nog geen treinen om te plaatsen - maak er eerst een aan via 'Treinen beheren'.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dialoog = new LocKiezenDialog(_treinBeheerder, _geselecteerdBlok) { Owner = this };
        if (dialoog.ShowDialog() == true && dialoog.GekozenTrein != null)
        {
            _beheerder.PlaatsLoc(_geselecteerdBlok, dialoog.GekozenTrein);
            _beheerder.ZetHandmatigBezet(_geselecteerdBlok, true); // zie BaanCanvas_Drop (BaanontwerpWindow) - voorkomt een spookmelding bij de eerstvolgende echte bezetmelding
            Redraw();
        }
    }

    private void LocWeghalen_Click(object sender, RoutedEventArgs e)
    {
        if (_geselecteerdBlok is null)
        {
            MessageBox.Show(this, "Selecteer eerst een blok door het aan te klikken.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _beheerder.VerwijderLoc(_geselecteerdBlok);
        _beheerder.ZetHandmatigBezet(_geselecteerdBlok, false); // zie LocPlaatsen_Click - symmetrisch weer opheffen
        Redraw();
    }

    private void RichtingsverbodenBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new RichtingsverbodDialog(_beheerder, _richtingsverbodBeheerder, _treintypeBeheerder) { Owner = this };
        dialoog.ShowDialog();
        Redraw();
    }

    private void StopverbodenBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new StopverbodDialog(_beheerder, _stopverbodBeheerder, _treintypeBeheerder) { Owner = this };
        dialoog.ShowDialog();
        Redraw();
    }

    private void StopverbodStilstandBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new StopverbodStilstandDialog(_beheerder, _stopverbodStilstandBeheerder, _treintypeBeheerder) { Owner = this };
        dialoog.ShowDialog();
        Redraw();
    }

    private void OverzichtBeperkingen_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new BeperkingenOverzichtDialog(_richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _routeBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void BlokgroepenBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new BlokgroepenDialog(_blokgroepBeheerder, _beheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void RelatiesBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new RelatiesDialog(_beheerder) { Owner = this };
        dialoog.ShowDialog();
        Redraw();
    }

    private void ActiesBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new ActiesDialog(_beheerder, _baanBeheerder, _actieBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void AlgemeneInstellingenBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new AlgemeneInstellingenDialog(_beheerder, _snelheidsMetingBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void OnderhoudBeheren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new OnderhoudsDialog(_onderhoudsBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void DashboardTonen_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new DashboardDialog(_beheerder, _baanBeheerder, _treinBeheerder, _routeBeheerder, _onderhoudsBeheerder, _treinrouteWindow) { Owner = this };
        dialoog.ShowDialog();
    }

    private void BaanControleren_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new BaanControleDialog(_beheerder, _baanBeheerder, _routeBeheerder, _wisselstraatBeheerder) { Owner = this };
        dialoog.ShowDialog();
    }

    private void BaankaartVergelijken_Click(object sender, RoutedEventArgs e)
    {
        var kies = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Kies een baankaart van de Baanverkenner",
            Filter = "Baankaart (*.json)|*.json|Alle bestanden (*.*)|*.*"
        };
        if (kies.ShowDialog(this) != true) return;

        Baanverkenner.Kern.Baankaart? kaart;
        try
        {
            kaart = Baanverkenner.Kern.Baankaart.VanJson(System.IO.File.ReadAllText(kies.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Dit bestand is geen geldige baankaart:\n{ex.Message}", "Baankaart vergelijken", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (kaart is null)
        {
            MessageBox.Show(this, "Het bestand is leeg.", "Baankaart vergelijken", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var meldingen = new BaankaartVergelijker().Vergelijk(kaart, _beheerder, _baanBeheerder);
        meldingen.AddRange(TekeningKaartControle.Controleer(_beheerder, _baanBeheerder, kaart, _wisselstraatBeheerder.Wisselstraten));   // BUG #485
        // BUG #53: rijrichting per blokrelatie uit de verkenner (alleen leeg invullen, nooit overschrijven).
        var richtingen = new RijrichtingImporter().Bepaal(kaart, _beheerder);
        meldingen.AddRange(richtingen.Meldingen);
        if (richtingen.Invullen.Count > 0)
        {
            var lijst = string.Join("\n", richtingen.Invullen.Select(v => $"  {v.Relatie.Van.Nummer} -> {v.Relatie.Naar.Nummer}: {(v.Vooruit ? "vooruit" : "achteruit")} ({v.Aantal}x gemeten)"));
            var antw = MessageBox.Show(this, $"De verkenner heeft de rijrichting gemeten voor {richtingen.Invullen.Count} relatie(s) waar die nog niet was vastgelegd:\n\n{lijst}\n\nInvullen? Reeds vastgelegde richtingen worden NOOIT overschreven. Daarna Opslaan, en controleer ze (Relaties beheren). NIET getest op de baan.",
                "Baankaart: rijrichting invullen", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (antw == MessageBoxResult.Yes)
            {
                RijrichtingImporter.Toepassen(richtingen);
                meldingen.Add(new BaanControleMelding("Info", $"{richtingen.Invullen.Count} rijrichting(en) ingevuld - vergeet niet op te slaan."));
            }
        }
        var dialoog = new BaanControleDialog(
            "Baankaart vergelijken",
            $"Vergelijking van '{System.IO.Path.GetFileName(kies.FileName)}' ({kaart.Melders.Count} melders, {kaart.Wissels.Count} wissels met effect) met dit project. Puur signalerend - er wordt niets aangepast.",
            meldingen) { Owner = this };
        dialoog.ShowDialog();
    }

    /// <summary>BUG #56: laadt een door de Baanverkenner geleerde baankaart in dit project: blokken met
    /// melders, relaties en rijrichting per relatie. Bestaande gegevens worden nooit overschreven; na
    /// het tonen van het verslag kan alles ongedaan gemaakt worden (Nee = herstel).</summary>
    /// <summary>BUG #491: herkent een projectbestand van Modeltreinbesturing (heeft "Symbolen" of "BlokPosities" bovenaan), zodat het niet als baankaart
    /// geïmporteerd wordt.</summary>
    private static bool IsProjectbestand491(string pad)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(pad));
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                   (doc.RootElement.TryGetProperty("Symbolen", out _) || doc.RootElement.TryGetProperty("BlokPosities", out _));
        }
        catch { return false; }
    }

        private void BaankaartImporteren_Click(object sender, RoutedEventArgs e)
    {
        // De Baanverkenner zet via "Importeren in Modeltreinbesturing" een baankaart klaar: die eerst aanbieden.
        string? bestand = null;
        bool uitOverdracht = false;
        if (Baanverkenner.Kern.BaankaartOverdracht.Klaar() is DateTime klaarOm)
        {
            var aanbod = MessageBox.Show(this,
                $"De Baanverkenner heeft een baankaart klaargezet ({klaarOm:dd-MM-yyyy HH:mm}).\n\nJa = deze importeren\nNee = zelf een bestand kiezen",
                "Baankaart importeren", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (aanbod == MessageBoxResult.Cancel) return;
            if (aanbod == MessageBoxResult.Yes) { bestand = Baanverkenner.Kern.BaankaartOverdracht.Pad; uitOverdracht = true; }
        }
        if (bestand is null)
        {
            var kies = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Kies een baankaart van de Baanverkenner",
                Filter = "Baankaart (*.json)|*.json|Alle bestanden (*.*)|*.*"
            };
            if (kies.ShowDialog(this) != true) return;
            bestand = kies.FileName;
        }

        // WAT (BUG #491): is het gekozen bestand een PROJECT (tekening, blokken) in plaats van een baankaart, dan niet importeren maar aanbieden het
        // als project te openen. Een baankaart zonder melders wordt geweigerd.
        // WAAROM (Marco 7-12 08:39): het gecorrigeerde projectbestand werd via "Baankaart importeren" -> Vervangen ingelezen. Dat las als een lege
        // baankaart (0 melders) en haalde alle 12 blokken, 28 relaties, 10 wisselstraten en 37 routes weg; daarna "geen geplaatste locs".
        if (IsProjectbestand491(bestand))
        {
            if (MessageBox.Show(this, "Dit bestand is een projectbestand van Modeltreinbesturing (met tekening en blokken), geen baankaart van de Baanverkenner.\n\n" +
                    "Importeren zou je blokkenschema leeg maken. Wil je het in plaats daarvan als project OPENEN (zoals Bestand > Laden)?",
                    "Baankaart importeren", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try { LaadBestandEnVerversAlles(bestand); }
                catch (Exception ex) { MessageBox.Show(this, $"Laden mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
            return;
        }
        Baanverkenner.Kern.Baankaart? kaart;
        try
        {
            kaart = Baanverkenner.Kern.Baankaart.VanJson(System.IO.File.ReadAllText(bestand));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Dit bestand is geen geldige baankaart:\n{ex.Message}", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (kaart is null)
        {
            MessageBox.Show(this, "Het bestand is leeg.", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (kaart.Melders.Count == 0)   // BUG #491: niets om te importeren; Vervangen zou alles weghalen
        {
            MessageBox.Show(this, "Dit bestand bevat geen enkele melder: het is geen (bruikbare) baankaart van de Baanverkenner. Er is niets geïmporteerd.", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // WAT (BUG #450, Marco 29-11 19:11): "als ik importeer kies verwacht ik dat hij het hele blokkenschema vanuit de baanverkenner importeert en alle oude
        // zooi verwijdert". Vervangen = de blokken, relaties, meldervolgordes, wisselstraten, routes en verboden van het project weg, en alles opnieuw uit de
        // baankaart. De tekening van de baan (wissels, lijnen, seinen) en de locs/treintypes blijven; wat aan een blok hing gaat naar het nieuwe blok met hetzelfde
        // nummer (Blok.Nummer = Dinamo-blok). Vooraf wordt automatisch een backup gemaakt. Aanvullen = de oude werkwijze.
        var wijze = MessageBox.Show(this,
            "Hoe importeren?\n\nJa = het blokkenschema VERVANGEN door dat van de baanverkenner (aanbevolen): alle blokken, relaties, meldervolgordes, wisselstraten, routes en verboden worden opnieuw gemaakt uit de baankaart. De tekening van de baan en je locs blijven. Vooraf komt er een backup in de map Backups.\n\nNee = aanvullen: het bestaande blokkenschema houden en alleen ontbrekende blokken/melders/relaties toevoegen (zoals tot nu toe).",
            "Baankaart importeren", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (wijze == MessageBoxResult.Cancel) return;
        bool vervangen = wijze == MessageBoxResult.Yes;

        var beide = MessageBox.Show(this,
            "Moeten voor elke gereden overgang relaties in BEIDE richtingen worden aangemaakt?\n\n" +
            "Ja = ook de weg terug (nodig voor een lijn met kopsporen waar treinen heen en weer rijden).\n" +
            "Nee = alleen de richting die de testloc 'vooruit' reed, plus de weg terug uit een kopspoor (bij een lus zonder terugrijden).",
            "Baankaart importeren", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (beide == MessageBoxResult.Cancel) return;

        if (vervangen) { VervangBlokkenschema450(kaart, bestand, uitOverdracht, beide == MessageBoxResult.Yes); return; }

        var momentopname = BaankaartImporter.Momentopname.Maak(_beheerder);
        BaankaartImporter.Resultaat res;
        try
        {
            res = new BaankaartImporter { BeideRichtingen = beide == MessageBoxResult.Yes }.Importeer(kaart, _beheerder);
        }
        catch (Exception ex)
        {
            momentopname.Herstel(_beheerder);
            Redraw();
            MessageBox.Show(this, $"De import is mislukt en is teruggedraaid:\n{ex.Message}", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        string samenvatting = $"{res.NieuweBlokken.Count} nieuw(e) blok(ken), {res.ToegevoegdeMelders.Count} melder(s) toegevoegd, {res.NieuweRelaties.Count} nieuwe relatie(s), {res.IngevuldeRichtingen} rijrichting(en) ingevuld.";
        // BUG #449 (Marco 29-11 18:59 "hopelijk heb je ook een log gemaakt van het importeren"): alles van de import ook in een logbestand
        // (Logs\importlog_...txt), zodat achteraf te zien is welk bestand in welk project geïmporteerd is en wat er veranderd is.
        ImportLog449($"Baankaart: {bestand} (bijgewerkt {kaart.Bijgewerkt:dd-MM-yyyy HH:mm}, {(kaart.Voltooid ? "voltooid" : "NIET voltooid")}, {kaart.Melders.Count} melders, {kaart.Wissels.Count} wissels){(uitOverdracht ? " - klaargezet door de Baanverkenner" : "")}");
        ImportLog449($"Project: {HuidigProject.Pad ?? "(niet opgeslagen)"}; beide richtingen: {(beide == MessageBoxResult.Yes ? "ja" : "nee")}");
        ImportLog449($"Resultaat: {samenvatting}");
        foreach (var b in res.NieuweBlokken) ImportLog449($"  nieuw blok {b.Nummer}: melders {string.Join(", ", b.Bezetmeldpunten.Select(p => p.MeldernNummer))}");
        // BUG #449: de vergelijking van kaart en project (anders een aparte knop) meteen meenemen, in het venster en in het log
        try { res.Meldingen.AddRange(new BaankaartVergelijker().Vergelijk(kaart, _beheerder, _baanBeheerder).Select(m => m with { Omschrijving = "Vergelijking: " + m.Omschrijving })); }
        catch (Exception ex) { ImportLog449("Vergelijking mislukt: " + ex.Message); }
        foreach (var m in res.Meldingen) ImportLog449($"  [{m.Ernst}] {m.Omschrijving}");
        ImportLog449("Blokken na de import:");
        foreach (var b in _beheerder.Blokken.OrderBy(x => x.Nummer))
            ImportLog449($"  blok {b.Nummer} ({b.Type}): melders {string.Join(", ", b.Bezetmeldpunten.Select(p => p.MeldernNummer))}; volgorde per ingang: {string.Join("; ", b.RichtingsBezetmeldingen.Select(r => $"van {r.VanBlok?.Nummer.ToString() ?? "?"}: {string.Join("-", r.MeldernNummers)}"))}");
        foreach (var r in _beheerder.Relaties) ImportLog449($"  relatie {r.Van.Nummer} -> {r.Naar.Nummer}: {(r.RijrichtingVooruit is bool v ? (v ? "vooruit" : "achteruit") : "richting onbekend")}{(r.Keer ? ", keren" : "")}");
        var dialoog = new BaanControleDialog("Baankaart importeren",
            $"Resultaat voor '{System.IO.Path.GetFileName(bestand)}': {samenvatting} Hierna kun je kiezen of je dit wilt behouden.",
            res.Meldingen) { Owner = this };
        dialoog.ShowDialog();

        if (res.IsLeeg)
        {
            MessageBox.Show(this, "Er was niets toe te voegen aan blokken en relaties: alles uit deze baankaart staat al in het project.", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Information);
            WisselstratenImporteren(kaart);
            return;
        }

        var antw = MessageBox.Show(this, $"{samenvatting}\n\nDeze wijzigingen behouden? (Nee = alles terugdraaien.)\nDaarna: automatische routes en wissel-markeringen worden toegevoegd. Opslaan en rijrichtingen controleren (Relaties beheren). NIET getest op de baan.",
            "Baankaart importeren", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (antw != MessageBoxResult.Yes)
        {
            ImportLog449("De gebruiker koos Nee: alles teruggedraaid.");
            momentopname.Herstel(_beheerder);
            Redraw();
            return;
        }
        ImportLog449("De gebruiker koos Ja: de wijzigingen zijn behouden (nog niet opgeslagen; daarvoor Opslaan).");

        if (uitOverdracht) Baanverkenner.Kern.BaankaartOverdracht.MarkeerVerwerkt();

        // Nieuwe blokken netjes onder het bestaande schema plaatsen (geen overlap).
        double startY = _beheerder.Blokken.Except(res.NieuweBlokken).Select(b => b.SchemaY + BlokGrootte * 2).DefaultIfEmpty(20).Max();
        int i = 0;
        foreach (var blok in res.NieuweBlokken.OrderBy(b => b.Nummer))
        {
            blok.SchemaX = 20 + (i % 8) * (BlokGrootte + 30);
            blok.SchemaY = startY + (i / 8) * (BlokGrootte + 30);
            i++;
        }
        // Seinen en stootblokken, zoals bij het handmatig aanmaken van een blok (nieuwe afspraak: in dezelfde ronde).
        foreach (var blok in res.NieuweBlokken)
            if (blok.Type == BlokType.Kopspoor) ZorgVoorStootblok(blok);
        foreach (var van in res.NieuweRelaties.Select(r => r.Van).Distinct().ToList())
            ZorgVoorUitgaandSein(van);

        // Automatische route per nieuw blok (geen verzonnen vertrektijden) - zie DienstAanvuller.
        var dienst = new DienstAanvuller().Vul(res.NieuweBlokken, _routeBeheerder, _beheerder);

        // Wisseladressen uit de verkenning die nog niet op het baanontwerp staan: als losse wissels in een
        // rij onderaan zetten, zodat ze bestaan en je ze op de goede plek kunt slepen. Standen en
        // wisselstraten worden NIET aangemaakt (jouw vastgestelde standen blijven leidend).
        var bekendeAdressen = _baanBeheerder.Symbolen.OfType<Wissel>().Select(w => w.Adres)
            .Concat(_baanBeheerder.Symbolen.OfType<Kruiswissel>().SelectMany(k => new[] { k.Adres, k.Adres2 })).ToHashSet();
        var teZetten = kaart.Wissels.Select(w => w.Adres).Distinct().Where(a => a > 0 && !bekendeAdressen.Contains(a)).OrderBy(a => a).ToList();
        int tab = res.NieuweBlokken.Select(b => _baanBeheerder.TabbladVanBlok(b)).DefaultIfEmpty(1).First();
        double wisselY = _baanBeheerder.Symbolen.Where(x => x.Tabblad == tab).Select(x => x.Y + 80).DefaultIfEmpty(40).Max();
        for (int wi = 0; wi < teZetten.Count; wi++)
            _baanBeheerder.VoegSymboolToe(new Wissel { X = 40 + wi * 60, Y = wisselY, Tabblad = tab, Adres = teZetten[wi] });

        Redraw();
        var slot = new List<string>();
        if (dienst.Toegevoegd.Count > 0) slot.Add($"{dienst.Toegevoegd.Count} automatische route(s) aangemaakt (zonder vertrektijd).");
        if (teZetten.Count > 0) slot.Add($"{teZetten.Count} wissel(s) (adres {string.Join(", ", teZetten)}) onderaan het baanontwerp gezet; sleep ze naar de goede plek en leg de wisselstanden zelf vast.");
        if (slot.Count > 0) MessageBox.Show(this, string.Join("\n\n", slot) + "\n\nNIET getest op de baan.", "Baankaart importeren", MessageBoxButton.OK, MessageBoxImage.Information);
        WisselstratenImporteren(kaart);
        WisselstratenCorrigeren(kaart);
    }

    /// <summary>WAT: vervangt het hele blokkenschema door dat van de baankaart (zie BaankaartImporteren_Click, BUG #450). Volgorde: backup, onthouden wat
    /// bewaard blijft (blokgegevens die de gebruiker invulde, locs), alles wat aan blokken hangt leegmaken, importeren in een leeg schema, de tekening en de
    /// locs overkoppelen, seinen/stootblokken/routes aanmaken, en daarna de wisselstraten uit de verkenning.</summary>
    private void VervangBlokkenschema450(Baanverkenner.Kern.Baankaart kaart, string bestand, bool uitOverdracht, bool beide)
    {
        var bevestig = MessageBox.Show(this,
            $"Het blokkenschema wordt vervangen door dat van '{System.IO.Path.GetFileName(bestand)}'.\n\nWeg: {_beheerder.Blokken.Count} blokken, {_beheerder.Relaties.Count} relaties, {_wisselstraatBeheerder.Wisselstraten.Count} wisselstraten, {_routeBeheerder.Treinroutes.Count} routes en alle rij- en stopverboden.\nBlijft: de tekening van de baan, locs, treintypes, gebruikers.\n\nEr wordt eerst een backup gemaakt (map Backups); daarmee kun je via Openen terug. Doorgaan?",
            "Blokkenschema vervangen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (bevestig != MessageBoxResult.Yes) { ImportLog449("Vervangen afgebroken door de gebruiker."); return; }
        if (_treinrouteWindow is { IsLoaded: true } && _treinrouteWindow.HeeftActieveTreinen)
        {
            MessageBox.Show(this, "Er rijden nog treinen. Stop eerst alle ritten en importeer dan opnieuw.", "Blokkenschema vervangen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        BackupBeheerder.MaakBackup(_beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
        ImportLog449($"VERVANGEN: baankaart {bestand} (bijgewerkt {kaart.Bijgewerkt:dd-MM-yyyy HH:mm}, {(kaart.Voltooid ? "voltooid" : "NIET voltooid")}, {kaart.Melders.Count} melders); project {HuidigProject.Pad ?? "(niet opgeslagen)"}; backup gemaakt in de map Backups.");
        ImportLog449($"Weg: {_beheerder.Blokken.Count} blokken, {_beheerder.Relaties.Count} relaties, {_wisselstraatBeheerder.Wisselstraten.Count} wisselstraten, {_routeBeheerder.Treinroutes.Count} routes.");

        // wat de gebruiker per blok invulde en waar de locs staan, per bloknummer onthouden
        var oud = _beheerder.Blokken.GroupBy(b => b.Nummer).ToDictionary(g => g.Key, g => g.First());
        var locs = _beheerder.AlleLocPosities().Select(x => (Nummer: x.Blok.Nummer, x.Trein)).ToList();
        var oudeBlokken = _beheerder.Blokken.ToList();

        _beheerder.Reset();
        _wisselstraatBeheerder.Reset();
        _routeBeheerder.Reset();
        _richtingsverbodBeheerder.Reset();
        _stopverbodBeheerder.Reset();
        _stopverbodStilstandBeheerder.Reset();
        _treinrouteWindow?.Close();
        _treinrouteWindow = null;

        BaankaartImporter.Resultaat res;
        try { res = new BaankaartImporter { BeideRichtingen = beide }.Importeer(kaart, _beheerder); }
        catch (Exception ex)
        {
            ImportLog449("Vervangen mislukt: " + ex);
            MessageBox.Show(this, $"Het vervangen is mislukt:\n{ex.Message}\n\nOpen de laatste backup in de map Backups om terug te gaan.", "Blokkenschema vervangen", MessageBoxButton.OK, MessageBoxImage.Error);
            Redraw();
            return;
        }
        foreach (var b in _beheerder.Blokken)
            if (oud.TryGetValue(b.Nummer, out var o))
            {
                b.Omschrijving = o.Omschrijving; b.SchemaX = o.SchemaX; b.SchemaY = o.SchemaY;
                b.MaxSnelheid = o.MaxSnelheid; b.LengteCm = o.LengteCm; b.MaxTreinlengte = o.MaxTreinlengte;
                if (b.Type == BlokType.Normaal && o.Type == BlokType.Station) b.Type = BlokType.Station;   // een station blijft een station (de kaart kent alleen kopsporen)
            }
        // BUG #464: de sectielengtes (per meldernummer) blijven bij het vervangen bewaard, net als de bloklengte
        var oudeLengtes464 = oud.Values.SelectMany(o => o.Bezetmeldpunten).Where(m => m.LengteCm > 0 || m.LengteMetingen.Count > 0).GroupBy(m => m.MeldernNummer).ToDictionary(g => g.Key, g => g.First());
        foreach (var m in _beheerder.Blokken.SelectMany(x => x.Bezetmeldpunten))
            if (m.LengteCm <= 0 && oudeLengtes464.TryGetValue(m.MeldernNummer, out var o464))
            {
                m.LengteCm = o464.LengteCm; m.LengteGeleerd = o464.LengteGeleerd; m.LengteMetingen = o464.LengteMetingen.ToList();   // BUG #469: ook de geleerde metingen
            }
        _baanBeheerder.KoppelOverNaarNieuweBlokken(o => _beheerder.Blokken.FirstOrDefault(n => n.Nummer == o.Nummer));
        foreach (var (nummer, trein) in locs)
            if (_beheerder.Blokken.FirstOrDefault(n => n.Nummer == nummer) is Blok nb) _beheerder.PlaatsLoc(nb, trein);

        ImportLog449($"Nieuw: {_beheerder.Blokken.Count} blokken, {_beheerder.Relaties.Count} relaties, {res.IngevuldeRichtingen} rijrichtingen.");
        foreach (var m in res.Meldingen) ImportLog449($"  [{m.Ernst}] {m.Omschrijving}");
        foreach (var b in _beheerder.Blokken.OrderBy(x => x.Nummer))
            ImportLog449($"  blok {b.Nummer} ({b.Type}): melders {string.Join(", ", b.Bezetmeldpunten.Select(p => p.MeldernNummer))}; volgorde per ingang: {string.Join("; ", b.RichtingsBezetmeldingen.Select(r => $"van {r.VanBlok.Nummer}: {string.Join("-", r.MeldernNummers)}"))}");
        foreach (var r in _beheerder.Relaties) ImportLog449($"  relatie {r.Van.Nummer} -> {r.Naar.Nummer}: {(r.RijrichtingVooruit is bool v ? (v ? "vooruit" : "achteruit") : "richting onbekend")}");
        if (uitOverdracht) Baanverkenner.Kern.BaankaartOverdracht.MarkeerVerwerkt();

        // blokken zonder oude plek netjes onder elkaar; seinen, stootblokken en automatische routes zoals bij aanvullen
        int i = 0;
        double startY = _beheerder.Blokken.Where(b => oud.ContainsKey(b.Nummer)).Select(b => b.SchemaY + BlokGrootte * 2).DefaultIfEmpty(20).Max();
        foreach (var blok in _beheerder.Blokken.Where(b => !oud.ContainsKey(b.Nummer)).OrderBy(b => b.Nummer))
        {
            blok.SchemaX = 20 + (i % 8) * (BlokGrootte + 30);
            blok.SchemaY = startY + (i / 8) * (BlokGrootte + 30);
            i++;
        }
        foreach (var blok in _beheerder.Blokken)
            if (blok.Type == BlokType.Kopspoor) ZorgVoorStootblok(blok);
        foreach (var van in _beheerder.Relaties.Select(r => r.Van).Distinct().ToList())
            ZorgVoorUitgaandSein(van);
        var dienst = new DienstAanvuller().Vul(_beheerder.Blokken.ToList(), _routeBeheerder, _beheerder);
        ImportLog449($"{dienst.Toegevoegd.Count} automatische route(s) aangemaakt.");

        Redraw();
        new BaanControleDialog("Blokkenschema vervangen",
            $"Nieuw blokkenschema uit '{System.IO.Path.GetFileName(bestand)}': {_beheerder.Blokken.Count} blokken, {_beheerder.Relaties.Count} relaties, {res.IngevuldeRichtingen} rijrichtingen, {dienst.Toegevoegd.Count} automatische routes. De wisselstraten komen hierna uit de verkenning.",
            res.Meldingen) { Owner = this }.ShowDialog();
        WisselstratenImporteren(kaart);
        ImportLog449($"Wisselstraten na de import: {_wisselstraatBeheerder.Wisselstraten.Count}.");
        // BUG #457: de periodieke melder-navraag opnieuw beginnen met de nieuwe melderlijst (log 29-11: na het vervangen kwam er geen navraag meer)
        _melderHerbevestigingsIndex = 0;
        if (!_melderHerbevestigingsTimer.IsEnabled) _melderHerbevestigingsTimer.Start();
        HardwareCommunicatieLog.Log("Info", $"Na het vervangen van het blokkenschema: periodieke navraag van {_beheerder.Blokken.SelectMany(b => b.Bezetmeldpunten).Select(m => m.MeldernNummer).Where(m => m > 0).Distinct().Count()} melders gaat verder (BUG #457).");
        MessageBox.Show(this, "Het blokkenschema is vervangen. Sla het project op (Bestand -> Opslaan) om het te bewaren. Het importlog staat in de map Logs.\n\nNIET getest op de baan.",
            "Blokkenschema vervangen", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private string? _importLogPad449;
    /// <summary>WAT: schrijft een regel in het importlogboek (Logs\importlog_datum_tijd.txt, één bestand per import).
    /// WAAROM (BUG #449): de import toonde alleen dialogen; achteraf was niet te zien wat er gebeurd was.</summary>
    private void ImportLog449(string regel)
    {
        try
        {
            if (_importLogPad449 is null || !System.IO.File.Exists(_importLogPad449) || (DateTime.Now - System.IO.File.GetCreationTime(_importLogPad449)).TotalMinutes > 30)
            {
                string map = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Modeltreinbesturing", "Logs");
                System.IO.Directory.CreateDirectory(map);
                _importLogPad449 = System.IO.Path.Combine(map, $"importlog_{DateTime.Now:yyyy-MM-dd_HHmmss}.txt");
            }
            System.IO.File.AppendAllText(_importLogPad449, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {regel}{Environment.NewLine}");
        }
        catch { /* een log mag de import nooit laten mislukken */ }
    }

    /// <summary>BUG #163: bestaande wisselstraten naast de kaart leggen. Alleen bewezen kortsluitstanden worden omgezet en ontbrekende
    /// verplichte wissels toegevoegd; kruiswissel-motoren blijven onaangeroerd. Na afloop kan alles ongedaan gemaakt worden.</summary>
    private void WisselstratenCorrigeren(Baanverkenner.Kern.Baankaart kaart)
    {
        var correctie = new WisselstraatCorrectie();
        var res = correctie.Bereken(kaart, _beheerder, _baanBeheerder.Symbolen.OfType<Wissel>().ToList(),
            _baanBeheerder.Symbolen.OfType<Kruiswissel>().ToList(), _wisselstraatBeheerder.Wisselstraten);
        if (res.Wijzigingen.Count == 0 && res.Meldingen.Count == 0) return;
        correctie.Pas(res);
        new BaanControleDialog("Wisselstraten gecorrigeerd met de kaart",
            $"{res.Wijzigingen.Count} wijziging(en) in bestaande wisselstraten toegepast. Hierna kun je ze behouden of ongedaan maken.", res.Meldingen) { Owner = this }.ShowDialog();
        if (res.Wijzigingen.Count == 0) return;
        var antw = MessageBox.Show(this, $"{res.Wijzigingen.Count} wijziging(en) behouden?\n\nAlleen standen die de verkenning als kortsluiting bewezen heeft zijn omgezet of ontbrekende verplichte wissels toegevoegd; kruiswissel-motoren zijn niet aangeraakt. NIET getest op de baan. (Nee = alles ongedaan maken.)",
            "Wisselstraten corrigeren", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (antw != MessageBoxResult.Yes) correctie.Herstel(res);
        Redraw();
    }

    /// <summary>BUG #78 (B): wisselstraten uit de voorstellen van de verkenning. Eerst een voorbeeld; pas na "Ja" worden ze toegevoegd
    /// (Nee = er is niets veranderd). Bestaande wisselstraten blijven ongemoeid.</summary>
    private void WisselstratenImporteren(Baanverkenner.Kern.Baankaart kaart)
    {
        if (kaart.Wisselstraatvoorstellen.Count == 0) return;
        var res = new WisselstraatImporter().Importeer(kaart, _beheerder,
            _baanBeheerder.Symbolen.OfType<Wissel>().ToList(), _baanBeheerder.Symbolen.OfType<Kruiswissel>().ToList(),
            _wisselstraatBeheerder.Wisselstraten, _baanBeheerder);   // BUG #488: aanvullen met de wissels uit de tekening
        new BaanControleDialog("Wisselstraten uit de verkenning",
            $"{res.Nieuw.Count} nieuwe wisselstra(a)t(en) mogelijk. Hierna kun je kiezen of je ze wilt toevoegen.", res.Meldingen) { Owner = this }.ShowDialog();
        if (res.IsLeeg)
        {
            MessageBox.Show(this, "Er zijn geen nieuwe wisselstraten toe te voegen (zie de meldingen).", "Wisselstraten importeren", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var antw = MessageBox.Show(this, $"{res.Nieuw.Count} wisselstra(a)t(en) toevoegen?\n\nAlleen wat de verkenning gezien heeft; bestaande wisselstraten en jouw wisselstanden blijven onaangeroerd. NIET getest op de baan. (Nee = niets toevoegen.)",
            "Wisselstraten importeren", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (antw != MessageBoxResult.Yes) return;
        _wisselstraatBeheerder.Wisselstraten.AddRange(res.Nieuw);
        Redraw();
        MessageBox.Show(this, $"{res.Nieuw.Count} wisselstra(a)t(en) toegevoegd. Opslaan en controleren bij Wisselstraten.", "Wisselstraten importeren", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void HandmatigBezet_Click(object sender, RoutedEventArgs e)
    {
        if (_geselecteerdBlok is null)
        {
            MessageBox.Show(this, "Selecteer eerst een blok door het aan te klikken.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        bool nieuweStatus = !_beheerder.IsHandmatigBezet(_geselecteerdBlok);
        _beheerder.ZetHandmatigBezet(_geselecteerdBlok, nieuweStatus);
        Redraw();
    }

    private void Foutmelding_Click(object sender, RoutedEventArgs e)
    {
        if (_geselecteerdBlok is null)
        {
            MessageBox.Show(this, "Selecteer eerst een blok door het aan te klikken.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        bool nieuweStatus = !_beheerder.IsFoutmelding(_geselecteerdBlok);
        _beheerder.ZetFoutmelding(_geselecteerdBlok, nieuweStatus);
        Redraw();
    }

    private void Opslaan_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Modeltreinbesturing baan (*.json)|*.json",
            FileName = "baan.json"
        };
        if (dialoog.ShowDialog() == true)
        {
            try
            {
                ProjectOpslag.SlaOp(dialoog.FileName, _beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
                RecenteProjecten.Vermeld(dialoog.FileName);
                // Zie HuidigProject: na "Opslaan als" is DIT bestand vanaf nu het geladen
                // project (bijv. bij een naam-wijziging) - titelbalk gelijk mee bijwerken.
                HuidigProject.Zet(dialoog.FileName);
                Title = $"Modeltreinbesturing - Onderhouden blokken — {HuidigProject.Bestandsnaam}";
                MessageBox.Show(this, "Baan opgeslagen.", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Opslaan mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Nieuw_Click(object sender, RoutedEventArgs e) => NieuwProject(this);

    /// <summary>WAT: begint een nieuwe, lege baan en vraagt meteen om de eerste beheerder (naam en wachtwoord).
    /// WAAROM: vanuit het blokkenschema (Bestand -> Nieuw) en sinds Marco 10-11 ook vanuit het kijkscherm (menu Account) zonder in te loggen, voor als het
    /// wachtwoord vergeten is. Het opgeslagen bestand van de huidige baan blijft op schijf staan; pas bij Opslaan kies je waar de nieuwe baan komt.</summary>
    private void NieuwProject(Window eigenaar)
    {
        bool vanuitKijkscherm = !ReferenceEquals(eigenaar, this);
        var vraag = MessageBox.Show(eigenaar,
            "Nieuw project beginnen? Alles wat nu open staat (blokken, baanontwerp, wisselstraten, routes) gaat verloren als je het nog niet hebt opgeslagen."
            + (vanuitKijkscherm ? "\n\nHet opgeslagen bestand van de huidige baan blijft gewoon op schijf staan. Je maakt hierna meteen een nieuwe beheerder met een nieuw wachtwoord aan." : ""),
            "Nieuw project", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (vraag != MessageBoxResult.Yes) return;

        _beheerder.Reset();
        _baanBeheerder.Reset();
        _wisselstraatBeheerder.Reset();
        _routeBeheerder.Reset();
        _richtingsverbodBeheerder.Reset();
        _stopverbodBeheerder.Reset();
        _stopverbodStilstandBeheerder.Reset();
        _treintypeBeheerder.Reset();
        _treinBeheerder.Reset();
        _gebruikersBeheerder.Reset();
        _actieBeheerder.Reset();
        _onderhoudsBeheerder.Reset();
        _snelleKlokBeheerder.Reset();
        var nieuweMeetinstellingen = new SnelheidsMetingInstellingen();
        _snelheidsMetingBeheerder.Instellingen.MeldernNummer1 = nieuweMeetinstellingen.MeldernNummer1;
        _snelheidsMetingBeheerder.Instellingen.MeldernNummer2 = nieuweMeetinstellingen.MeldernNummer2;
        _snelheidsMetingBeheerder.Instellingen.LengteTrajectMm = nieuweMeetinstellingen.LengteTrajectMm;
        _snelheidsMetingBeheerder.Instellingen.Modelschaal = nieuweMeetinstellingen.Modelschaal;
        _snelheidsMetingBeheerder.Instellingen.ManierVanMeten = nieuweMeetinstellingen.ManierVanMeten;
        SimulatieInstellingen.StandaardUitrolSeconden = 1.0;
        SimulatieInstellingen.WisselRustpauzeMilliseconden = 100;
        _ingelogdeGebruiker = null;
        _geselecteerdBlok = null;

        // Zie HuidigProject: een vers, nog niet opgeslagen project heeft nog geen pad - de
        // titelbalk/log moeten dat ook zo tonen, i.p.v. het pad van het vorige project te
        // blijven claimen.
        HuidigProject.Wis();
        Title = $"Modeltreinbesturing - Onderhouden blokken — {HuidigProject.Bestandsnaam}";

        _baanontwerpWindow?.Close();
        _baanontwerpWindow = null;
        _treinrouteWindow?.Close();
        _treinrouteWindow = null;
        // BUGFIX (gebruikersmelding: kijkscherm bleef de OUDE database tonen na "Nieuw"):
        // dit venster werd hier nooit meegenomen - alleen de twee bouwschermen. Zoals bij
        // de andere twee: sluiten zodat een verse aanmaak de nieuwe data pakt - maar
        // ANDERS dan de andere twee, meteen weer automatisch openen als het al open
        // stond, want het kijkscherm is voor de eindgebruiker (zonder login) vaak het
        // ENIGE zichtbare venster - simpelweg laten verdwijnen zou hem zonder scherm zetten.
        bool kijkschermStondOpen = _baanoverzichtKijkWindow is { IsLoaded: true };
        _baanoverzichtKijkWindow?.Close();
        _baanoverzichtKijkWindow = null;

        Redraw();
        if (kijkschermStondOpen) OpenOfActiveerKijkscherm();

        // Een nieuwe database moet altijd meteen zijn eerste (echte) beheerder krijgen -
        // anders is er straks helemaal geen account meer dat toegang tot de bouwschermen
        // kan geven. Het kijkscherm zelf heeft hier niets mee te maken, dat blijft vrij
        // toegankelijk.
        // Eigenaar: vanuit het kijkscherm het (opnieuw geopende) kijkscherm, want dit venster (blokkenschema) is dan verborgen.
        Window dialoogEigenaar = vanuitKijkscherm ? (_baanoverzichtKijkWindow ?? (Window)this) : this;
        var eersteBeheerderDialoog = new NieuwAccountDialog(_gebruikersBeheerder, verplichtBeheerder: true) { Owner = dialoogEigenaar };
        if (eersteBeheerderDialoog.ShowDialog() == true && vanuitKijkscherm)
            MessageBox.Show(dialoogEigenaar, "De nieuwe baan is klaar en de beheerder is aangemaakt. Log in via Bouwschermen en sla de baan op onder een nieuwe naam (Bestand -> Opslaan).",
                "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Laden_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Modeltreinbesturing baan (*.json)|*.json"
        };
        if (dialoog.ShowDialog() == true)
        {
            try
            {
                LaadBestandEnVerversAlles(dialoog.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Laden mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    /// <summary>Vult "Recent geopend" met de laatst gebruikte projecten, telkens opnieuw
    /// zodra het submenu geopend wordt (zodat een net-toegevoegd bestand ook meteen
    /// verschijnt, zonder het hele venster te hoeven herstarten).</summary>
    private void RecenteProjectenMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        RecenteProjectenMenu.Items.Clear();
        var recente = RecenteProjecten.Lijst();
        if (recente.Count == 0)
        {
            RecenteProjectenMenu.Items.Add(new MenuItem { Header = "(nog geen recente projecten)", IsEnabled = false });
            return;
        }
        foreach (var pad in recente)
        {
            var item = new MenuItem { Header = pad };
            item.Click += (_, _) =>
            {
                try { LaadBestandEnVerversAlles(pad); }
                catch (Exception ex) { MessageBox.Show(this, $"Laden mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            RecenteProjectenMenu.Items.Add(item);
        }
    }

    /// <summary>Kiezen uit een eerdere automatische backup - zelfde nazorg als gewoon laden
    /// (seinen aanvullen, adressen uniek maken, blokposities normaliseren, open vensters
    /// verversen), zodat een backup net zo betrouwbaar opent als een handmatig bestand.</summary>
    /// <summary>Sluit het programma expliciet netjes af (via Close(), dus met het normale
    /// Closing-event dat de backup maakt en de vensterpositie onthoudt). Belangrijk om dit
    /// te gebruiken i.p.v. bijv. Visual Studio's rode stopknop tijdens het debuggen: die
    /// breekt het proces hard af, waardoor GEEN opruimcode meer draait - dus ook geen
    /// backup wordt gemaakt. Deze knop garandeert dat de procedure altijd wordt gevolgd.</summary>
    private void ProgrammaAfsluiten_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Verbergt dit venster weer (i.p.v. het te sluiten) - voor als een beheerder
    /// het blokkenschema via het kijkscherm-menu heeft geopend om iets aan te passen, en
    /// daarna gewoon weer terug wil naar het kijkscherm zonder meteen het HELE programma af
    /// te sluiten (dat zou Close() wél doen, want dat vuurt de volledige afsluit-procedure
    /// inclusief backup af). Dit venster blijft gewoon bestaan op de achtergrond, precies
    /// zoals het standaard al doet sinds het opstarten.</summary>
    private void VerbergBlokkenschema_Click(object sender, RoutedEventArgs e) => Hide();

    private void OudereBackupOpenen_Click(object sender, RoutedEventArgs e)
    {
        var dialoog = new OudereBackupDialog { Owner = this };
        if (dialoog.ShowDialog() != true || dialoog.GekozenPad is null) return;
        try
        {
            LaadBestandEnVerversAlles(dialoog.GekozenPad);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Backup laden mislukt: {ex.Message}", "Modeltreinbesturing", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LaadBestandEnVerversAlles(string pad)
    {
        ProjectOpslag.Laad(pad, _beheerder, _baanBeheerder, _wisselstraatBeheerder, _routeBeheerder, _treintypeBeheerder, _richtingsverbodBeheerder, _stopverbodBeheerder, _stopverbodStilstandBeheerder, _treinBeheerder, _gebruikersBeheerder, _actieBeheerder, _snelheidsMetingBeheerder, _onderhoudsBeheerder, _snelleKlokBeheerder);
        RecenteProjecten.Vermeld(pad);
        if (_ijkWatcher516 != null) Dispatcher.BeginInvoke(new Action(ControleerNieuweIjkingen516));   // BUG #516/#517: ook na het laden van een ander project
        // GEBRUIKERSVERZOEK ("kan je ook ergens in het scherm vermelden welke JSON er geladen
        // is, en ook in de log, dan kan daar nooit twijfel over zijn"): zie HuidigProject - dit
        // is de ENE, centrale plek waar elke manier van laden (opstarten, Openen, Recent
        // geopend, Oudere backup openen) doorheen loopt, dus hier zetten volstaat voor alle
        // vensters. Titelbalk van dit venster meteen mee bijwerken.
        HuidigProject.Zet(pad);
        Title = $"Modeltreinbesturing - Onderhouden blokken — {HuidigProject.Bestandsnaam}";
        // Een geladen database heeft zijn eigen gebruikerslijst - een sessie-login van
        // vóór het laden hoort daar niet meer bij, dus opnieuw inloggen bij de eerstvolgende
        // bouwscherm-poging.
        _ingelogdeGebruiker = null;
        _geselecteerdBlok = null;

        // Oudere baanbestanden aanvullen met ontbrekende uitgaande seinen.
        foreach (var blok in _beheerder.Blokken) ZorgVoorUitgaandSein(blok);

        // Oudere baanbestanden van vóór het adres-veld hadden overal Adres=0 -
        // die dubbele adressen hier uniek maken.
        HerstelDubbeleAdressen();

        // Blokken kunnen een (licht) negatieve positie hebben van vóór het
        // blokkenschema een vast, scrollbaar canvas met origine (0,0) kreeg - daar kan
        // niet naartoe gescrold worden, dus zulke blokken terugschuiven binnen beeld.
        NormaliseerBlokPosities();

        // Oudere baanbestanden kennen sommige, later toegevoegde ankerlijsten op Lijn nog
        // niet (bijv. PuntKruiswisselAnkers) - die blijven na het inlezen leeg terwijl
        // Punten al wél gevuld is, wat een crash gaf bij het eerstvolgende verslepen van
        // zo'n lijnpunt (ArgumentOutOfRangeException). Trek dit voor ELKE lijn recht.
        foreach (var lijn in _baanBeheerder.Symbolen.OfType<Lijn>()) lijn.HerstelAnkerLijstenLengte();

        // WAT (BUG #497): is er al verbinding met de Dinamo, dan na het laden alle wissels opnieuw hun stand uit het project sturen.
        // WAAROM (Marco 7-12 14:35, "na wissel 6 sta je ineens in blok 3 in plaats van blok 1"): het project werd geladen terwijl de Dinamo al
        // verbonden was. Het programma nam de standen uit het bestand over (wissel 5 en 6 rechtdoor), maar op de baan lagen ze nog afbuigend
        // van een eerdere rit. Voor 9 -> 1 leek wissel 6 al goed te staan, dus er ging geen commando uit: de loc reed over de overloop naar blok 3.
        // Bij het verbinden gebeurde dit al (#28); bij het laden niet.
        if (_hardwareBeheerder.Huidige.Verbonden)
        {
            int aantal497 = _hardwareBeheerder.HerinitialiseerAlleWissels(_baanBeheerder);
            if (aantal497 > 0)
                HardwareCommunicatieLog.Log("Info", $"Project geladen terwijl de Dinamo verbonden is: {aantal497} wissel(s)/kruiswissel(s) opnieuw hun stand uit het project gestuurd (BUG #497).");
        }

        // Als een van de andere vensters al open staat, laat de geladen gegevens correct
        // meekomen door ze opnieuw te openen in plaats van de oude stand te tonen.
        _baanontwerpWindow?.Close();
        _baanontwerpWindow = null;
        _treinrouteWindow?.Close();
        _treinrouteWindow = null;
        // BUGFIX (gebruikersmelding: kijkscherm bleef de OUDE database tonen na het laden
        // van een ander bestand): dit venster werd hier nooit meegenomen - alleen de twee
        // bouwschermen. Zoals bij de andere twee: sluiten zodat een verse aanmaak de
        // nieuwe data pakt - maar ANDERS dan de andere twee, meteen weer automatisch
        // openen als het al open stond, want het kijkscherm is voor de eindgebruiker
        // (zonder login) vaak het ENIGE zichtbare venster - simpelweg laten verdwijnen
        // zou hem zonder scherm zetten.
        bool kijkschermStondOpen = _baanoverzichtKijkWindow is { IsLoaded: true };
        _baanoverzichtKijkWindow?.Close();
        _baanoverzichtKijkWindow = null;

        Redraw();
        if (kijkschermStondOpen) OpenOfActiveerKijkscherm();
    }

    // --- Hit-testing -------------------------------------------------------

    private Blok? BlokOpPositie(Point positie, Blok? uitzonderen = null)
    {
        foreach (var blok in _beheerder.Blokken)
        {
            if (blok == uitzonderen) continue;
            bool binnenX = positie.X >= blok.SchemaX && positie.X <= blok.SchemaX + BlokGrootte;
            bool binnenY = positie.Y >= blok.SchemaY && positie.Y <= blok.SchemaY + BlokGrootte;
            if (binnenX && binnenY) return blok;
        }
        return null;
    }

    // --- Tekenen -------------------------------------------------------

    private void Redraw()
    {
        SchemaCanvas.Children.Clear();

        foreach (var relatie in _beheerder.Relaties)
        {
            try { TekenRelatie(relatie); }
            catch (Exception ex)
            {
                // Eén probleem-relatie mag niet het hele scherm blanco maken - de rest
                // moet gewoon zichtbaar blijven, en de fout moet zichtbaar zijn i.p.v. stil
                // te verdwijnen (dat gaf eerder een compleet leeg blokkenschema-venster).
                System.Diagnostics.Debug.WriteLine($"Fout bij tekenen relatie {relatie.Van?.Nummer}->{relatie.Naar?.Nummer}: {ex}");
            }
        }

        foreach (var blok in _beheerder.Blokken)
        {
            try { TekenBlok(blok, blok == _geselecteerdBlok); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Fout bij tekenen blok {blok.Nummer}: {ex}");
                MessageBox.Show(this, $"Kon blok {blok.Nummer} niet tekenen: {ex.Message}\n\nDe rest van het schema wordt wel getoond. Meld deze foutmelding.", "Modeltreinbesturing - tekenfout", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void TekenBlok(Blok blok, bool geselecteerd)
    {
        bool bezet = _beheerder.IsBezet(blok);
        bool handmatig = _beheerder.IsHandmatigBezet(blok);
        bool staart = _beheerder.IsStaart(blok);
        bool gereserveerd = _beheerder.IsGereserveerd(blok);
        bool foutmelding = _beheerder.IsFoutmelding(blok) && _beheerder.FoutmeldingKnipperAan;
        bool netVrijgegeven = _beheerder.IsNetVrijgegeven(blok) && !bezet && !gereserveerd;
        var rechthoek = new Rectangle
        {
            Width = BlokGrootte,
            Height = BlokGrootte,
            Fill = foutmelding ? KoploperKleuren.Foutmelding : handmatig ? KoploperKleuren.HandmatigBezet : staart ? KoploperKleuren.Staartindicatie : bezet ? KoploperKleuren.Bezet : gereserveerd ? KoploperKleuren.Gereserveerd : netVrijgegeven ? KoploperKleuren.NetVrijgegeven : blok.Vergrendeld ? KoploperKleuren.Vergrendeld : KoploperKleuren.Vrij,
            Stroke = geselecteerd ? KoploperKleuren.Geselecteerd : Brushes.Black,
            StrokeThickness = geselecteerd ? 3 : 1
        };
        Canvas.SetLeft(rechthoek, blok.SchemaX);
        Canvas.SetTop(rechthoek, blok.SchemaY);
        SchemaCanvas.Children.Add(rechthoek);

        var tekst = new TextBlock
        {
            Text = blok.Nummer.ToString(),
            FontWeight = FontWeights.Bold,
            Foreground = bezet || gereserveerd ? KoploperKleuren.TekstOpDonkereAchtergrond : KoploperKleuren.TekstOpLichteAchtergrond,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(tekst, blok.SchemaX + BlokGrootte / 2 - 6);
        Canvas.SetTop(tekst, blok.SchemaY + BlokGrootte / 2 - 8);
        SchemaCanvas.Children.Add(tekst);

        if (blok.Type != BlokType.Normaal)
        {
            var typeLabel = new TextBlock
            {
                Text = blok.Type switch { BlokType.Kopspoor => "K", BlokType.Station => "S", _ => "O" },
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.DarkSlateBlue,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(typeLabel, blok.SchemaX + 2);
            Canvas.SetTop(typeLabel, blok.SchemaY + 2);
            SchemaCanvas.Children.Add(typeLabel);
        }

        var locOpBlok = _beheerder.LocOpBlok(blok);
        if (locOpBlok != null)
        {
            // Koploper toont bewust GEEN treinnaam/-nummer in het blokje, alleen het
            // locdecoder-nummer (zie de bevestiging uit een echte Koploper-gebruikers-
            // beschrijving). Zonder ingesteld decoderadres valt dit terug op de naam, zodat
            // een nog niet volledig ingevulde trein niet gewoon leeg in beeld komt.
            string locWeergave = locOpBlok.DecoderAdres > 0 ? locOpBlok.DecoderAdres.ToString() : locOpBlok.Omschrijving;
            var locIcoon = new Ellipse
            {
                Width = 16,
                Height = 16,
                Fill = Brushes.Gold,
                Stroke = Brushes.Black,
                StrokeThickness = 1,
                ToolTip = $"Loc: {locOpBlok.Omschrijving}" + (locOpBlok.DecoderAdres > 0 ? $" (decoder {locOpBlok.DecoderAdres})" : ""),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(locIcoon, blok.SchemaX + BlokGrootte - 12);
            Canvas.SetTop(locIcoon, blok.SchemaY - 8);
            SchemaCanvas.Children.Add(locIcoon);

            var locLabel = new TextBlock
            {
                Text = locWeergave,
                FontSize = 8,
                Foreground = Brushes.DarkGoldenrod,
                FontWeight = FontWeights.Bold,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(locLabel, blok.SchemaX);
            Canvas.SetTop(locLabel, blok.SchemaY - 14);
            SchemaCanvas.Children.Add(locLabel);
        }
    }

    private void TekenRelatie(BlokRelatie relatie)
    {
        var van = MiddenpuntVan(relatie.Van);
        var naar = MiddenpuntVan(relatie.Naar);
        bool geselecteerd = relatie == _geselecteerdRelatie;

        var lijn = new Line
        {
            X1 = van.X,
            Y1 = van.Y,
            X2 = naar.X,
            Y2 = naar.Y,
            Stroke = geselecteerd ? Brushes.Red : Brushes.SteelBlue,
            StrokeThickness = geselecteerd ? 4 : 2,
            IsHitTestVisible = true,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        lijn.MouseLeftButtonDown += (_, e) =>
        {
            _geselecteerdRelatie = relatie;
            _geselecteerdBlok = null;
            Redraw();
            e.Handled = true; // niet laten doorvallen naar de lege-plek-klik van het canvas
        };
        SchemaCanvas.Children.Add(lijn);

        TekenPijlpunt(van, naar);
    }

    private Point MiddenpuntVan(Blok blok) =>
        new(blok.SchemaX + BlokGrootte / 2, blok.SchemaY + BlokGrootte / 2);

    /// <summary>Tekent een klein driehoekje op 70% van de lijn, wijzend naar "naar" - geeft de rijrichting aan.</summary>
    private void TekenPijlpunt(Point van, Point naar)
    {
        var richting = naar - van;
        if (richting.Length < 1) return;
        richting.Normalize();

        var basis = new Point(van.X + (naar.X - van.X) * 0.7, van.Y + (naar.Y - van.Y) * 0.7); // punt op 70% van de lijn

        var loodrecht = new Vector(-richting.Y, richting.X);
        const double pijlLengte = 10, pijlBreedte = 6;

        var punt1 = basis + richting * pijlLengte / 2;
        var punt2 = basis - richting * pijlLengte / 2 + loodrecht * pijlBreedte / 2;
        var punt3 = basis - richting * pijlLengte / 2 - loodrecht * pijlBreedte / 2;

        var pijl = new Polygon
        {
            Points = new PointCollection { punt1, punt2, punt3 },
            Fill = Brushes.SteelBlue,
            IsHitTestVisible = false
        };
        SchemaCanvas.Children.Add(pijl);
    }
}
