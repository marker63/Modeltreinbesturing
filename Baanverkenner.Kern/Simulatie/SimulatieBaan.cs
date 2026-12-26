using Modeltreinbesturing.Hardware;

namespace Baanverkenner.Kern.Simulatie;

/// <summary>
/// Een gesimuleerde modelbaan die zich gedraagt als echte hardware (IHardwareInterface):
/// secties met bezetmelders en lengte, wissels met adres en (on)gepolariseerd puntstuk,
/// stootjukken, een loc met decoder die zijn snelheid onthoudt. Optioneel gedraagt hij
/// zich als een Dinamo: rijcommando's komen alleen aan via het blok waar de loc staat,
/// commando's gaan één per 200 ms de deur uit, en de noodstop (F-bit) houdt alles stil.
///
/// Gebruik: om de Baanverkenner zonder echte baan uit te proberen, en voor de
/// geautomatiseerde test van het verkenalgoritme.
/// </summary>
public class SimulatieBaan : IHardwareInterface, IBlokAlarmBron
{
    // ---------------- Opbouw ----------------

    public enum Eind { A, B }
    public enum Poort { Stam, Recht, Af, KA1, KA2, KB1, KB2 }

    public class Sectie
    {
        public int Melder;          // 0 = geen bezetmelder
        public double Lengte;       // cm
        public int Blok;            // Dinamo-blok dat deze sectie voedt
        public Aansluiting?[] Einden = new Aansluiting?[2];
    }

    public class Wissel
    {
        public int Adres;
        public bool Gepolariseerd;
        public bool Afbuigend;
        public double Lengte = 12;
        public int Blok;
        public Aansluiting?[] Poorten = new Aansluiting?[7];
        /// <summary>Engelse wissel (BUG #150): vier benen KA1/KA2 (kant A) en KB1/KB2 (kant B) en twee motoren (<see cref="Adres"/> voor KA1, <see cref="Adres2"/> voor KA2).
        /// Een loc van kant A kiest zijn been op de motor van het been waar hij vandaan komt; van kant B naar A wordt de wissel van achteren bereden.</summary>
        public bool Kruis;
        public int Adres2;
        public bool Afbuigend2;
        /// <summary>Melder die de wissel zelf bewaakt (0 = geen; de kruiswissel is zelf een melder-sectie).</summary>
        public int Melder;
    }

    /// <summary>Waar een uiteinde op aansluit: een sectie-einde of een wisselpoort.</summary>
    public record Aansluiting(Sectie? Sectie, Eind SectieEind, Wissel? Wissel, Poort WisselPoort);

    private readonly List<Sectie> _secties = new();
    private readonly List<Wissel> _wissels = new();

    public Sectie NieuweSectie(int melder, double lengte, int blok)
    {
        var s = new Sectie { Melder = melder, Lengte = lengte, Blok = blok };
        _secties.Add(s);
        return s;
    }

    public Wissel NieuweWissel(int adres, bool gepolariseerd, int blok)
    {
        var w = new Wissel { Adres = adres, Gepolariseerd = gepolariseerd, Blok = blok };
        _wissels.Add(w);
        return w;
    }

    public void Verbind(Sectie a, Eind ea, Sectie b, Eind eb)
    {
        a.Einden[(int)ea] = new Aansluiting(b, eb, null, Poort.Stam);
        b.Einden[(int)eb] = new Aansluiting(a, ea, null, Poort.Stam);
    }

    public void Verbind(Wissel w, Poort p, Sectie s, Eind e)
    {
        w.Poorten[(int)p] = new Aansluiting(s, e, null, Poort.Stam);
        s.Einden[(int)e] = new Aansluiting(null, Eind.A, w, p);
    }

    /// <summary>Twee wissels direct aan elkaar (geen sectie ertussen).</summary>
    public void Verbind(Wissel a, Poort pa, Wissel b, Poort pb)
    {
        a.Poorten[(int)pa] = new Aansluiting(null, Eind.A, b, pb);
        b.Poorten[(int)pb] = new Aansluiting(null, Eind.A, a, pa);
    }

    /// <summary>BUG #150: Engelse wissel (kruiswissel) met eigen melder.</summary>
    public Wissel NieuweKruis(int adres, int adres2, int melder, int blok, double lengte)
    {
        var w = new Wissel { Adres = adres, Adres2 = adres2, Gepolariseerd = true, Blok = blok, Kruis = true, Melder = melder, Lengte = lengte };
        _wissels.Add(w);
        return w;
    }

    /// <summary>BUG #150: een wissel omzetten terwijl de loc er (deels) op staat geeft kortsluiting/ontsporing (zoals op de echte baan).</summary>
    public bool OmzettenOnderLocGeeftKortsluiting { get; set; }
    /// <summary>Meting (BUG #188): hoe vaak een wissel werd omgezet terwijl de loc er (deels) op stond.</summary>
    public int OnderLocOmgezet { get; private set; }
    private List<(Wissel W, bool Stand1, bool Stand2)>? _omzetOud;
    /// <summary>Echte Dinamo (logs 14-10): bij een kortsluiting blijven de melders staan zoals ze waren ("Ook bezet op dat moment: melder X"). Standaard aan.</summary>
    public bool MeldersBevrorenBijKortsluiting { get; set; }
    /// <summary>BUG #181: strenger/realistischer: een loc die op de kruiswissel kortgesloten zit omdat de BUURWISSEL (bv. wissel 9 na melder 129) tegen hem in staat, komt vrij zodra die
    /// buurwissel wordt omgezet (gesplitste tak richting de samenvoeging, BUG #169). Standaard uit: de herstelroutes van de verkenner zijn er nog niet allemaal op berekend
    /// (zie BUGS.md #181, <c>STAP_STRENG=1</c> in de tests).</summary>
    public bool BuurwisselHeftKruisKortsluitingOp { get; set; } = true;
    private HashSet<int>? _bevroren;

    /// <summary>De uitgang van een Engelse wissel voor een loc die via <paramref name="inn"/> binnenkomt, en of dat een kortsluiting geeft.</summary>
    internal static (Poort Uit, bool Kort) KruisUit(Wissel w, Poort inn)
    {
        bool m1 = w.Afbuigend, m2 = w.Afbuigend2;   // motor 13 (KA1) en motor 10 (KA2)
        Poort uit; bool kort = false;
        switch (inn)
        {
            case Poort.KA1: uit = m1 ? Poort.KB2 : Poort.KB1; break;
            case Poort.KA2: uit = m2 ? Poort.KB1 : Poort.KB2; break;
            case Poort.KB1: uit = m2 ? Poort.KA2 : Poort.KA1; kort = uit == Poort.KA1 && m1; break;
            default: uit = m1 ? Poort.KA1 : Poort.KA2; kort = uit == Poort.KA2 && m2; break;
        }
        // De kruiswissel is klein en grenst direct aan de volgende wissel: staat die tegen de ingang van de loc in (van achteren bereden), dan
        // ontstaat de kortsluiting al zodra de loc op de kruiswissel staat (zoals op de echte baan: log 14:38, opgeheven door de motor terug te zetten).
        if (!kort && w.Poorten[(int)uit] is { Wissel: { Kruis: false, Gepolariseerd: true } buur, WisselPoort: var bp } && bp != Poort.Stam && (bp == Poort.Af) != buur.Afbuigend)
            kort = true;
        return (uit, kort);
    }

    // ---------------- Instellingen van het gedrag ----------------

    /// <summary>Gedrag als Dinamo (blokgebonden rijcommando's, 200 ms-cyclus, F-bit).</summary>
    public bool DinamoGedrag { get; set; }
    /// <summary>Gedrag van de echte baan (BUG #34/#57): zodra de loc helemaal uit het blok is waarnaar het laatste rijcommando ging, blijft hij stilstaan. Standaard uit, zodat de DemoBaan (wissels zonder eigen melder) ongewijzigd werkt.</summary>
    public bool StaatStilZonderBlokcommando { get; set; }
    /// <summary>Gedrag van de echte baan (11:38-rit, BUG #61): een loc die vanuit stilstand met een deel in twee blokken staat, gaat alleen rijden als het rijcommando naar ALLE die blokken gaat (een voedend blok naast een onbekrachtigd blok remt de loc af). Een rijdende loc rolt gewoon door. Standaard uit.</summary>
    public bool StilstaanRemtOpGrens { get; set; }
    private readonly HashSet<int> _aangestuurd = new();
    /// <summary>Alleen voor tests (BUG #62): het N-de rijcommando (snelheid > 0) naar dit blok doet niets en veroorzaakt een kortsluitmelding (zoals een loc met een poot tegen een verkeerd staande wisseltong).</summary>
    public (int Blok, int Nummer)? KortsluitBijCommando { get; set; }
    private int _kortCommandoTeller;
    private DateTime? _kortMeldTijd;
    private bool _bewegend;
    /// <summary>BUG #410 (Marco 12-11 16:21: "daar zit ook een sectiescheiding waardoor hij vaak in 2 secties staat"): blokparen (klein, groot) met een
    /// sectiescheiding waarop de loc kan vastlopen. Komt de loc daar tot stilstand met de wielen in beide blokken, dan ziet (met kans
    /// <see cref="KansVastOpGrens"/>) geen melder hem meer en rijdt hij alleen weer weg als de twee blokken TEGENGESTELDE rijcommando's krijgen
    /// (zo gezien op de baan: met hetzelfde commando naar beide blokken, of naar alle blokken, bleef hij staan). Nagebootst gedrag, niet de natuurkunde.</summary>
    public HashSet<(int, int)> Sectiescheidingen { get; } = new();
    public double KansVastOpGrens { get; set; } = 0.35;
    public int KeerVastOpGrens { get; private set; }
    private readonly Dictionary<int, (int Stap, bool Vooruit)> _perBlok = new();
    private bool _vastOpGrens, _stondStilOpGrens;
    private (int, int)? GrensOnderLoc()
    {
        if (Sectiescheidingen.Count == 0) return null;
        var bl = BlokkenVanLoc();
        foreach (var p in Sectiescheidingen) if (bl.Contains(p.Item1) && bl.Contains(p.Item2)) return p;
        return null;
    }
    /// <summary>Alleen voor tests (BUG #57): (melder waar het midden van de loc staat, blok, vooruit)-combinaties waarvoor een rijcommando met snelheid > 0 niets doet (waarde = hoe vaak het commando verloren gaat; daarna werkt het weer).</summary>
    public Dictionary<(int Melder, int Blok, bool Vooruit), int> GeblokkeerdeCommandos { get; } = new();
    /// <summary>Meldt kortsluiting via KortsluitingStatusGewijzigd (zoals Dinamo's F-bit).</summary>
    public bool MeldtKortsluiting { get; set; } = true;
    public double LocLengte { get; set; } = 20;
    /// <summary>Test: zoveel korte spookpulsen (120 ms) per minuut op willekeurige melders.</summary>
    public double SpookpulsenPerMinuut { get; set; }
    /// <summary>Test: kan de simulatie de melderstand opvragen (zoals Dinamo)?</summary>
    public bool StatusOpvraagbaar { get; set; } = true;
    /// <summary>
    /// Test (BUG #421, nabootsen van de hardwarelogs van 4-14 nov): kans dat bij het overgaan naar een andere sectie kort
    /// (300 ms) een melder meldt die niet op de baan bestaat (in de logs: 268 tussen 25-17, 29-30, ...).
    /// </summary>
    public double KansNietBestaandeMelder { get; set; }
    /// <summary>BUG #575: kans per overgang dat in plaats van de echte melder kort een andere (bestaande) melder meldt.</summary>
    public double KansVerkeerdeMelder { get; set; }
    public int NietBestaandeMelder { get; set; } = 268;
    /// <summary>
    /// Test (BUG #421): melders die af en toe niet melden als de loc er overheen rijdt (in de logs: 24 en 129),
    /// met de kans per keer dat de loc de sectie binnenrijdt.
    /// </summary>
    public Dictionary<int, double> GemisteMelders { get; } = new();
    /// <summary>BUG #592 (Marco 17-12: "op sommige punten zit er kennelijk een probleempje, vuil/defect/los contact"): melder -> kans dat de loc bij het
    /// binnenrijden van die sectie zijn stroom verliest. Hij blijft dan staan, de melder ziet hem niet meer; alleen achteruit (de kant waar hij vandaan kwam)
    /// komt hij weer los.</summary>
    public Dictionary<int, double> DodePlekken { get; } = new();
    /// <summary>BUG #592: hoe vaak de loc op een dode plek bleef staan.</summary>
    public int DodePlekGeraakt { get; private set; }
    private Sectie? _dood592; private int _doodV592;
    /// <summary>BUG #675: melder -> (van, tot) in minuten simulatietijd: zolang de loc op die melder staat, komt hij in geen enkele richting weg
    /// (vuile loc/vuil spoor, zoals Marco 26-12 bij melder 25). Leeggemaakt als 'Marco' het nakijkt (de vraag van #675 met OK beantwoordt).</summary>
    public Dictionary<int, (double Van, double Tot)> VastePlekken675 { get; } = new();
    private DateTime? _start675;
    public int VastGeraakt675 { get; private set; }
    /// <summary>BUG #681: stroomloos hartstuk op de kruiswissel (Engelse wissel). Rijdt de loc de kruiswissel op met een stand waarbij hij er niet door kan,
    /// dan GEEN kortsluiting maar valt hij stil (het hartstuk krijgt bij die stand geen stroom), op de grens van de vorige melder en de kruiswissel. Zodra een
    /// motor zo omgezet wordt dat de route klopt, krijgt hij weer stroom en rijdt hij verder (zoals Marco 26-12: "hij reed vanzelf weer verder").</summary>
    public bool KruisStroomloos681 { get; set; }
    private Wissel? _stroomloos681; private Poort _stroomloosIn681; private int _stroomloosV681;
    public int StroomloosGeraakt681 { get; private set; }
    private Random _toeval592 = new(592);
    private object? _vorigElement421;
    private readonly HashSet<int> _gemistNu421 = new();
    private Random _toeval421 = new(421);
    private Random _toeval = new(12345);
    /// <summary>Simulatie (meten): andere toevalsreeks voor ruis/vuil/spook, zodat een wijziging over meerdere reeksen vergeleken kan worden (MARCO2_ZAAD).</summary>
    public void Zaai(int zaad) { _toeval592 = new(592 + zaad * 7919); _toeval421 = new(421 + zaad * 7919); _toeval = new(12345 + zaad * 7919); _toeval631 = new(631 + zaad * 7919); }
    /// <summary>BUG #631 (test): kans dat Dinamo bij het oversteken van een blokgrens een korte kortsluiting meldt (0,8 s) die vanzelf verdwijnt
    /// (hardwarelog Marco 22-12 15:42:14 en 15:50:51: kortsluiting in blok 9 bij 14 -> 129 en 129 -> 4, na 0,8-1,0 s weg, kwam niet terug). 0 = uit.</summary>
    public double KortsluitPiekKans631 { get; set; }
    public int KortsluitPiekenGemeld631 { get; private set; }
    /// <summary>BUG #640 (test): melder (bestaat niet, zoals 138 op de baan) die tijdens een kortsluitpiek even bezet wordt. 0 = uit.</summary>
    public int KortsluitPiekMelder640 { get; set; }
    private DateTime? _piekMelderTot640;
    private (DateTime, int)? _piekAlarm640;
    private Random _toeval631 = new(631);
    private int _vorigBlok631;
    private DateTime? _piekUit631;
    private DateTime? _spookTot;
    private int _spookMelder;
    /// <summary>
    /// Test (BUG #459, hardwarelog Marco 30-11 08:23/08:33/08:49): Dinamo meldt melder 268 (bestaat niet) bezet kort nadat het programma rijstroom naar
    /// (bijna) alle blokken stuurt; Marco 30-11 09:07: "het lijkt voor te komen als er kortsluitmeldingen zijn of hoge stroomafname". 0 = uit.
    /// Krijgen minstens <see cref="StroompiekBlokken"/> blokken tegelijk rijstroom, dan wordt deze melder na 0,3 s bezet en blijft dat tot
    /// <see cref="StroompiekHoudSeconden"/> na de laatste stroompiek (op de baan bleef 268 na 08:49:46 bezet).
    /// </summary>
    public int StroompiekMelder { get; set; }
    public int StroompiekBlokken { get; set; } = 6;
    public double StroompiekHoudSeconden { get; set; } = 60;
    /// <summary>BUG #459: hoe vaak de simulatie de stroompiekmelder bezet meldde.</summary>
    public int StroompiekenGemeld { get; private set; }
    private readonly Dictionary<int, bool> _gevoed459 = new();
    private DateTime? _piekSinds459, _piekTot459;

    /// <summary>cm/s per snelheidsstap.</summary>
    public double CmPerSecondePerStap { get; set; } = 2.0;

    /// <summary>Snelheidsijking (Marco 29-11): optionele snelheidscurve (cm/s bij een rijstap). Null = lineair met <see cref="CmPerSecondePerStap"/>.</summary>
    public Func<int, double>? SnelheidBijStap { get; set; }
    /// <summary>Snelheidsijking: optrek- en remvertraging van de decoder in cm/s². 0 = de loc heeft meteen de nieuwe snelheid (zoals alle oudere tests).</summary>
    public double TraagheidCmPerS2 { get; set; }
    /// <summary>Snelheidsijking: hoe vaak de loc tegen een stootjuk reed (bewoog terwijl er geen spoor meer was).</summary>
    public int StootjukGeraakt { get; private set; }
    private double _vHuidig;
    private bool _tegenStootjuk;
    private double DoelSnelheid(int stap) => stap <= 0 ? 0 : SnelheidBijStap?.Invoke(stap) ?? stap * CmPerSecondePerStap;

    // ---------------- Toestand van de loc ----------------

    private object? _element;            // Sectie of Wissel
    private double _pos;                 // positie in het element (0..lengte)
    /// <summary>Alleen voor tests: positie van de loc in zijn huidige element.</summary>
    public double LocPositieTest() => _pos;
    private int _orientatie = 1;         // baanrichting (+1/-1 in het frame van het element) bij "vooruit"
    private Poort _wisselIn, _wisselUit; // frame binnen een wissel: 0 = ingang, lengte = uitgang
    private int _decoderStap;
    private bool _decoderVooruit = true;
    // De loc heeft een lengte: het spoor dat hij onder zich heeft wordt bijgehouden in een
    // eigen coördinaat _x (neemt toe bij vooruit rijden, af bij achteruit). Elk element dat
    // de loc (het midden) passeert krijgt een interval op die as; bezet = alle melders
    // waarvan het interval overlapt met [_x - lengte/2, _x + lengte/2]. Klopt ook na omkeren.
    private double _x;
    private readonly List<(double Van, double Tot, object Element)> _spoor = new();
    private readonly Dictionary<Sectie, int> _orientatieIn = new();   // laatste oriëntatie van de loc per sectie
    private bool _kortsluiting;
    /// <summary>Nachtwerk 25/26-10: is er nu een kortsluiting (voor de uitvalsimulatie: Dinamo voert dan vaak geen wisselcommando's uit).</summary>
    public bool HeeftKortsluiting => _kortsluiting || _alarmBlokken.Count > 0;
    private DateTime _volgendeHerstelpoging;
    private DateTime _fBitTot = DateTime.MinValue;
    private DateTime? _vorigeTik;
    private readonly Queue<Action> _wachtrij = new();
    private DateTime _volgendeCyclus = DateTime.MinValue;
    private readonly Dictionary<int, bool> _gemeld = new();
    private int _locAdres = 3;
    private int? _commandoBlok;
    /// <summary>Alleen voor tests (BUG #58): melder die tijdens het neerzetten kort vrij meldt terwijl de loc er nog op staat (en ook op een andere melder).</summary>
    public int FlikkerMelder { get; set; }
    public int FlikkerKeer { get; set; } = 1;
    private int _geflikkerd;
    private bool _flikkerTotActief() => _vorigeTik is DateTime t && t < _flikkerTot;
    private DateTime _flikkerTot = DateTime.MinValue;
    private DateTime _flikkerVolgende = DateTime.MinValue;
    private bool VerliesCommando((int, int, bool) sleutel)
    {
        if (!GeblokkeerdeCommandos.TryGetValue(sleutel, out var n) || n <= 0) return false;
        GeblokkeerdeCommandos[sleutel] = n - 1;
        return true;
    }

    public int LocAdres { get => _locAdres; set => _locAdres = value; }

    public void PlaatsLoc(Sectie s, double pos, int orientatie)
    {
        _element = s;
        _pos = Math.Clamp(pos, 0, s.Lengte);
        _orientatie = orientatie >= 0 ? 1 : -1;
        _kortsluiting = false; _omzetOud = null; AlarmUit();
        _x = 0;
        _spoor.Clear();
        // Interval van het huidige element: element-positie p = _pos + oriëntatie * (x - 0)
        double van = _orientatie > 0 ? -_pos : -(s.Lengte - _pos);
        double tot = _orientatie > 0 ? s.Lengte - _pos : _pos;
        _spoor.Add((van, tot, s));
    }

    /// <summary>BUG #142 (test): zet de loc op <paramref name="s"/> en laat hem met de kop al op de aansluitende sectie
    /// <paramref name="volgende"/> staan (de loc is langer dan de melder en staat dus op twee secties tegelijk).</summary>
    public void PlaatsLocOpGrens(Sectie s, double pos, int orientatie, Sectie volgende)
    {
        PlaatsLoc(s, pos, orientatie);
        var eerste = _spoor[0];
        if (_orientatie > 0) _spoor.Add((eerste.Tot, eerste.Tot + volgende.Lengte, volgende));
        else _spoor.Add((eerste.Van - volgende.Lengte, eerste.Van, volgende));
    }

    /// <summary>"De gebruiker zet de loc met de hand terug": midden op de sectie met deze
    /// melder, zelfde rijrichting van de loc t.o.v. de sectie als voorheen (best effort).</summary>
    public bool ZetLocOpMelder(int melder)
    {
        var s = _secties.FirstOrDefault(x => x.Melder == melder);
        if (s is null) return false;
        _stroomloos681 = null;   // BUG #681
        PlaatsLoc(s, s.Lengte / 2, _orientatieIn.TryGetValue(s, out var o) ? o : 1);
        _decoderStap = 0;
        StatusBericht?.Invoke($"[Simulatie] Loc met de hand op melder {melder} gezet.");
        BijwerkenMelders(forceer: true);
        return true;
    }

    public IReadOnlyList<Wissel> Wissels => _wissels;

    /// <summary>BUG #455 (alleen voor tests): de lengte van een melder die uit precies één gewone sectie bestaat (geen wissel); anders null.</summary>
    public double? EnkeleSectieLengte(int melder)
    {
        var s = _secties.Where(x => x.Melder == melder).ToList();
        if (s.Count != 1 || _wissels.Any(w => w.Melder == melder)) return null;
        return s[0].Lengte;
    }

    /// <summary>De tijd van de simulatie (laatste tik).</summary>
    protected DateTime SimTijd => _vorigeTik ?? DateTime.Now;
    public DateTime HuidigeSimTijd => SimTijd;

    /// <summary>Alleen voor tests/foutzoeken: waar staat de loc nu?</summary>
    public string ToestandTest() => (_element switch { Sectie s => $"sectie {s.Melder}", Wissel w => w.Kruis ? $"kruis {w.Melder} in {_wisselIn} uit {_wisselUit}" : $"wissel {w.Adres} in {_wisselIn} uit {_wisselUit}", _ => "geen" })
        + $" pos {_pos:0.0} orient {_orientatie} stap {_decoderStap} {(_decoderVooruit ? "vooruit" : "achteruit")} kortsluiting {_kortsluiting} bezet [{string.Join(",", BezetteMelders().OrderBy(x => x))}]";


    // ---------------- IHardwareInterface ----------------

    public bool Verbonden { get; private set; }
    public string Naam => DinamoGedrag ? "Simulatie-proefbaan (gedraagt zich als Dinamo)" : "Simulatie-proefbaan";
    public bool LocCommandoVereistBlok => DinamoGedrag;
    public bool KanMelderStatusOpvragen => StatusOpvraagbaar;
    public bool KlaarVoorVolgendeWisselCommando => true;

    public event Action<int, bool>? BezetmeldingGewijzigd;
    /// <summary>Dinamo meldt een kortsluiting per blok (BUG #43). Alleen als <see cref="MeldBlokAlarm"/> aan staat.</summary>
    public event Action<int, bool>? BlokAlarmGewijzigd;
    public bool MeldBlokAlarm { get; set; }
    public IReadOnlyCollection<int> ActieveAlarmBlokken => _alarmBlokken.ToList();   // BUG #330
    private readonly HashSet<int> _alarmBlokken = new();
    private void AlarmAan(params int[] blokken) { if (!MeldBlokAlarm) return; foreach (var b in blokken) if (_alarmBlokken.Add(b)) BlokAlarmGewijzigd?.Invoke(b, true); }
    /// <summary>Echte Dinamo: de kortsluiting wordt een fractie van een seconde NA het ontstaan gemeld (eerst zie je de melder bezet worden).</summary>
    public double KortsluitMeldVertraging { get; set; } = 0.8;
    /// <summary>BUG #164 (hardwarelog 16-10 09:00-09:01): Dinamo meldt de kortsluiting van een vastzittende loc alleen zolang er een rijcommando naar de blokken
    /// staat; zodra de loc gestopt is verdwijnt het alarm (0,8 s na de stop) en bij het volgende rijcommando komt het meteen terug. De kortsluiting zelf blijft
    /// bestaan (de loc staat klem tot de wissel goed staat). Standaard uit.</summary>
    public bool AlarmAlleenBijRijstroom { get; set; }
    private DateTime? _stilSinds;
    private DateTime? _meldKortOp;
    private int _meldKortBlok;
    /// <summary>BUG #268: melders die Dinamo kort bezet meldt rond een kortsluiting (op de baan 137 en 138: 0,4 s vóór de kortsluitmelding bezet, 0,4 s erna weer vrij). 0 = uit.</summary>
    public int[] KortsluitEchoMelders { get; set; } = Array.Empty<int>();
    public int KortsluitEchosGemeld { get; private set; }
    private DateTime? _echoAanOp, _echoUitOp;
    /// <summary>BUG #268 (test): elke zoveel seconden meldt de simulatie de <see cref="KortsluitEchoMelders"/> 0,8 s bezet, ook zonder kortsluiting. 0 = uit.</summary>
    public double EchoElkeSeconden { get; set; }
    /// <summary>BUG #314 (test): de eerste keer dat deze melder bezet raakt, meldt de simulatie één keer een korte kortsluiting (een ontsporing die meteen hersteld is). 0 = uit.</summary>
    public int EenmaligeKortsluitingBijMelder { get; set; }
    private bool _eenmaligGedaan;
    private DateTime? _eenmaligUitOp;
    private DateTime _volgendeEcho = DateTime.MinValue;
    private void MeldKortsluitingStraks(int blok, DateTime nu)
    {
        _meldKortBlok = blok;
        if (KortsluitEchoMelders.Length > 0 && _echoUitOp is null)
        {
            _echoAanOp = nu + TimeSpan.FromSeconds(Math.Max(0, KortsluitMeldVertraging - 0.4));
            _echoUitOp = nu + TimeSpan.FromSeconds(KortsluitMeldVertraging + 0.4);
        }
        if (KortsluitMeldVertraging <= 0) { AlarmAan(blok); if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true); }
        else _meldKortOp = nu + TimeSpan.FromSeconds(KortsluitMeldVertraging);
    }
    private void AlarmUit() { _meldKortOp = null; if (!MeldBlokAlarm) return; foreach (var b in _alarmBlokken.ToList()) { _alarmBlokken.Remove(b); BlokAlarmGewijzigd?.Invoke(b, false); } }
    public event Action<string>? StatusBericht;
    public event Action<bool>? KortsluitingStatusGewijzigd;

    public Task VerbindenAsync(string comPoort)
    {
        Verbonden = true;
        StatusBericht?.Invoke($"[Simulatie] {Naam} actief.");
        // Zonder statusopvraag meldt de centrale alleen WIJZIGINGEN: de beginstand is
        // dan onbekend voor de verkenner (zoals bij een echte centrale).
        if (!StatusOpvraagbaar)
            foreach (var m in BezetteMelders()) _gemeld[m] = true;
        return Task.CompletedTask;
    }

    public void Ontkoppelen() => Verbonden = false;

    /// <summary>Nachtwerk 25/26-10: wisseladressen waarvan de motor omgekeerd is aangesloten (zoals wissel 6 bij Marco): Dinamo 'afbuigend' = op de baan rechtdoor.</summary>
    public HashSet<int> OmgekeerdeAdressen { get; set; } = new();

    /// <summary>WAT (BUG #644): staat de loc in een kortsluiting en wordt een wissel ONDER de loc (niet die waar hij tegenaan staat) in een andere stand
    /// gezet dan waarmee de loc eroverheen reed, dan blijft de kortsluiting staan tot die wissel weer goed staat. WAAROM (Marco 24-12 10:27): de loc stond
    /// klem in de overloop tussen wissel 1 en 2; de verkenner zette wissel 1 terug (beide rechtdoor) en daarna loste geen enkele losse wissel het op.
    /// In de oude simulatie hief wissel 2 alleen het al op. Standaard uit (MARCO2_STRENG644=1).</summary>
    public bool OnderLocBlijftKort644 { get; set; }
    private readonly Dictionary<Wissel, bool> _doorgereden644 = new();

    public virtual void ZetWissel(int adres, bool dinamoAfbuigend) => InWachtrij(() =>
    {
        bool afbuigend = OmgekeerdeAdressen.Contains(adres) ? !dinamoAfbuigend : dinamoAfbuigend;
        foreach (var w in _wissels.Where(w => w.Adres == adres || (w.Kruis && w.Adres2 == adres)))
        {
            bool tweede = w.Kruis && w.Adres2 == adres && w.Adres != adres;
            bool oud1 = w.Afbuigend, oud2 = w.Afbuigend2;
            if (tweede) w.Afbuigend2 = afbuigend; else w.Afbuigend = afbuigend;
            bool veranderd = oud1 != w.Afbuigend || oud2 != w.Afbuigend2;
            // BUG #150: omzetten terwijl de loc er (deels) op staat = kortsluiting/ontsporing
            if (veranderd && OmzettenOnderLocGeeftKortsluiting && !_kortsluiting && _element is not null
                && (ReferenceEquals(_element, w) || ElementenOnderLoc().Any(e => ReferenceEquals(e, w))))
            {
                OnderLocOmgezet++;
                _bevroren = BezetteMelders();
                _kortsluiting = true;
                BijwerkenMelders(false);
                _omzetOud = new() { (w, oud1, oud2) };
                _volgendeHerstelpoging = (_vorigeTik ?? DateTime.Now) + TimeSpan.FromSeconds(2);
                StatusBericht?.Invoke($"[Simulatie] KORTSLUITING: wissel {adres} omgezet terwijl de loc erop stond.");
                MeldKortsluitingStraks(w.Blok, _vorigeTik ?? DateTime.Now);
                continue;
            }
            // Terugzetten van de wissel die onder de loc is omgezet haalt de kortsluiting weg
            if (_kortsluiting && _omzetOud is { } oudeLijst && oudeLijst.All(o => o.W.Afbuigend == o.Stand1 && o.W.Afbuigend2 == o.Stand2) && !VerkeerdOnderLoc644())
            {
                _kortsluiting = false; _omzetOud = null; AlarmUit();
                if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
            }
            // Zoals op de echte baan (log 09:24:50): een loc die van achteren tegen een verkeerd staande wissel kortgesloten zit, is vrij zodra de
            // wissel naar de tak wordt gezet waar de loc vandaan komt.
            else if (_kortsluiting && _omzetOud is null && (ReferenceEquals(_element, w) || (OnderLocBlijftKort644 && _element is Wissel { Kruis: false })))
            {
                // BUG #644: ook een wissel onder de loc terugzetten kan de kortsluiting (van de wissel vooraan) opheffen, als alles daarna klopt
                var ew = (Wissel)_element!;
                bool vrij = (ew.Kruis ? !KruisUit(ew, _wisselIn).Kort : (_wisselIn == Poort.Af) == ew.Afbuigend) && !VerkeerdOnderLoc644();
                if (vrij)
                {
                    _kortsluiting = false; AlarmUit();
                    if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
                }
            }
        }
        // BUG #181: de kortsluiting van een loc die van achteren tegen een verkeerd staande BUURWISSEL van de kruiswissel aan zit (8 -> kruiswissel -> wissel 9 afbuigend, van de
        // tak af) gaat ook weg als die buurwissel wordt omgezet, niet alleen als de kruismotoren omgaan (gesplitste tak richting de samenvoeging: BUG #169). Zonder dit bleef de
        // simulator na zo'n kortsluiting voorgoed vastzitten, terwijl de echte baan dan weer vrij is.
        if (BuurwisselHeftKruisKortsluitingOp && _kortsluiting && _omzetOud is null && _element is Wissel { Kruis: true } kw)
        {
            var (kUit, kort) = KruisUit(kw, _wisselIn);
            if (!kort)
            {
                _wisselUit = kUit;
                _kortsluiting = false; AlarmUit();
                if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
            }
        }
        HardwareCommunicatieLog.Log("Uit", $"[Simulatie] wissel {adres} -> {(afbuigend ? "afbuigend" : "rechtdoor")}");
    });

    /// <summary>BUG #644: is er een wissel onder de loc (niet het element vooraan) die anders staat dan toen de loc eroverheen reed?</summary>
    private bool VerkeerdOnderLoc644()
    {
        if (!OnderLocBlijftKort644) return false;
        foreach (var e in ElementenOnderLoc())
            if (e is Wissel w && !w.Kruis && !ReferenceEquals(w, _element) && _doorgereden644.TryGetValue(w, out var st) && st != w.Afbuigend) return true;
        return false;
    }

    public void ZetSein(int adres, bool onveiligRood) { }

    public void ZetLocSnelheid(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126)
    {
        if (AnaloogLoc) return;   // een analoge loc heeft geen decoder
        RijIntern(decoderAdres, stap, vooruit, blokNummer);
    }

    private void RijIntern(int decoderAdres, int stap, bool vooruit, int blokNummer) => InWachtrij(() =>
    {
        if (decoderAdres != _locAdres) return;
        _gevoed459[blokNummer] = stap > 0;   // BUG #459: hoeveel blokken hebben nu rijstroom (ook blokken zonder loc)
        if (DinamoGedrag && !BlokkenVanLoc().Contains(blokNummer)) return; // komt niet aan
        if (DinamoGedrag && _element is Sectie huidig && stap > 0 && VerliesCommando((huidig.Melder, blokNummer, vooruit))) return; // test: dit commando gaat verloren
        _perBlok[blokNummer] = (Math.Max(0, stap), vooruit);   // BUG #410
        if (KortsluitBijCommando is { } kc && stap > 0 && blokNummer == kc.Blok && ++_kortCommandoTeller == kc.Nummer)
        {
            _kortMeldTijd = (_vorigeTik ?? DateTime.Now) + TimeSpan.FromMilliseconds(600);
            return;
        }
        _commandoBlok = blokNummer;
        if (stap > 0 && _decoderStap > 0 && _decoderVooruit == vooruit) _aangestuurd.Add(blokNummer);
        else { _aangestuurd.Clear(); if (stap > 0) _aangestuurd.Add(blokNummer); }
        _decoderStap = Math.Max(0, stap);
        _decoderVooruit = vooruit;
    });

    public void ZetFunctie(int decoderAdres, int functieNummer, bool aan, int blokNummer = 0) { }

    // ---------------- BUG #559: polariteit (keerdriehoek / keerlus) ----------------
    /// <summary>Test: de simulatie houdt per blok de polariteit bij (Dinamo 'Blokbesturing' PP). Standaard uit, zodat de bestaande tests gelijk blijven.</summary>
    public bool PolariteitsModel { get; set; }
    public bool OndersteuntPolariteit => PolariteitsModel;
    /// <summary>Test: verbindingen (element-paren) waar de linker rail van het ene element aan de rechter rail van het andere grenst (keerlus/keerdriehoek).
    /// Zijn de blokken aan weerszijden dan gelijk van polariteit, of bij een gewone verbinding tussen twee blokken juist tegengesteld, dan geeft het
    /// oversteken kortsluiting.</summary>
    public HashSet<(object, object)> OmgekeerdeVerbindingen { get; } = new();
    private readonly Dictionary<int, bool> _pol559 = new();
    private (int BlokOud, int BlokNieuw, bool Tegen)? _polKort559;
    public int PolariteitsKortsluitingen { get; private set; }
    /// <summary>BUG #593 (log Marco 17-12, melder 153): na het terugdraaien van de polariteit (de loc stil op de scheiding) meldt Dinamo de kortsluiting pas
    /// na de gewone meldvertraging (ongeveer een seconde), niet meteen.</summary>
    public bool PolAlarmVertraagd593 { get; set; }
    private bool Pol559(int blok) => !_pol559.TryGetValue(blok, out var p) || p;
    private static int BlokVanElement559(object e) => e is Sectie s ? s.Blok : ((Wissel)e).Blok;

    public void ZetBlokPolariteit(int blokNummer, bool positief) => InWachtrij(() =>
    {
        _pol559[blokNummer] = positief;
        // de loc staat (stil) op de scheiding: de polariteit bepaalt meteen of er kortsluiting is (op de echte baan overbruggen de wielen de scheiding)
        if (_polKort559 is not { } pk) return;
        bool goed = (Pol559(pk.BlokOud) != Pol559(pk.BlokNieuw)) == pk.Tegen;
        if (goed && _kortsluiting)
        {
            _kortsluiting = false; AlarmUit();
            if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
        }
        else if (!goed && !_kortsluiting)
        {
            PolariteitsKortsluitingen++;
            _kortsluiting = true;
            BijwerkenMelders(false);
            _volgendeHerstelpoging = (_vorigeTik ?? DateTime.Now) + TimeSpan.FromSeconds(2);
            if (!PolAlarmVertraagd593) AlarmAan(pk.BlokOud);   // BUG #593: echte Dinamo meldt ook dit pas na de meldvertraging
            MeldKortsluitingStraks(pk.BlokNieuw, _vorigeTik ?? DateTime.Now);
        }
    });

    /// <summary>BUG #559: geeft het oversteken van het huidige element naar <paramref name="volgend"/> kortsluiting door de polariteit? Zo ja: kortsluiting
    /// zoals op de echte baan (de loc staat op de scheiding, beide blokken in alarm, beide melders bezet).</summary>
    private bool PolariteitsKortsluiting559(object volgend, DateTime nu)
    {
        if (!PolariteitsModel || _element is null) return false;
        int bOud = BlokVanElement559(_element), bNieuw = BlokVanElement559(volgend);
        bool tegen = OmgekeerdeVerbindingen.Contains((_element, volgend)) || OmgekeerdeVerbindingen.Contains((volgend, _element));
        if (bOud == bNieuw || (Pol559(bOud) != Pol559(bNieuw)) == tegen) return false;
        PolariteitsKortsluitingen++;
        var bev = BezetteMelders();
        int mNieuw = volgend is Sectie vs ? vs.Melder : ((Wissel)volgend).Melder;
        if (mNieuw > 0) bev.Add(mNieuw);
        _bevroren = bev;
        _omzetOud = null;
        _kortsluiting = true;
        _polKort559 = (bOud, bNieuw, tegen);
        BijwerkenMelders(false);
        _volgendeHerstelpoging = nu + TimeSpan.FromSeconds(2);
        StatusBericht?.Invoke($"[Simulatie] KORTSLUITING op de blokscheiding {bOud}|{bNieuw} (polariteit).");
        AlarmAan(bOud);
        MeldKortsluitingStraks(bNieuw, nu);
        return true;
    }

    // ---------------- Analoge loc (ijking van een analoge loc, Marco 30-11 09:47) ----------------
    /// <summary>Test: de loc in de simulatie is een analoge loc. Dan rijdt hij op de analoge spanning van het blok (stap 0..63, polariteit = richting) en
    /// reageert hij niet op DCC-commando's voor zijn adres. De snelheid volgt <see cref="SnelheidBijStap"/> met de analoge stap.</summary>
    public bool AnaloogLoc { get; set; }
    /// <summary>Test: blokken die andersom aangesloten zijn (positieve polariteit = achteruit).</summary>
    public HashSet<int> AnaloogOmgekeerd { get; } = new();
    /// <summary>Test: alle analoge commando's (blok, stap, polariteit) en de blokken waar HFI-licht aan ging.</summary>
    public List<(int Blok, int Stap, bool Positief)> AnaloogCommandos { get; } = new();
    public HashSet<int> AnaloogLichtAan { get; } = new();
    public bool OndersteuntAnaloog => true;
    public void ZetAnaloogSnelheid(int blokNummer, int snelheid, bool polariteitPositief, bool urgent = false)
    {
        lock (AnaloogCommandos) AnaloogCommandos.Add((blokNummer, snelheid, polariteitPositief));
        if (!AnaloogLoc) return;
        bool vooruit = polariteitPositief ^ AnaloogOmgekeerd.Contains(blokNummer);
        RijIntern(_locAdres, snelheid, vooruit, blokNummer);
    }
    public void ZetAnaloogLicht(int blokNummer, bool aan) { lock (AnaloogLichtAan) { if (aan) AnaloogLichtAan.Add(blokNummer); else AnaloogLichtAan.Remove(blokNummer); } }

    public void Noodstop()
    {
        if (DinamoGedrag)
        {
            _fBitTot = (_vorigeTik ?? DateTime.MinValue) + TimeSpan.FromSeconds(1);
            // Een echte Dinamo kaatst de foutstatus terug - de verkenner moet dat negeren.
            if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true);
        }
        else _decoderStap = 0;
    }

    /// <summary>BUG #448 (hardwarelog Marco 29-11 18:03): Dinamo beantwoordt de standvraag niet (128 vragen, geen antwoord), maar zegt wel dat het kan.</summary>
    public bool BeantwoordtStandvraagNiet { get; set; }

    public void VraagMelderStatusOp(int meldernummer) => InWachtrij(() =>
    {
        if (BeantwoordtStandvraagNiet) return;
        var bezet = BezetteMelders();
        BezetmeldingGewijzigd?.Invoke(meldernummer, bezet.Contains(meldernummer));
    });

    private void InWachtrij(Action a)
    {
        if (DinamoGedrag) _wachtrij.Enqueue(a);
        else a();
    }

    // ---------------- Tijd laten verstrijken ----------------

    /// <summary>Koppel aan IKlok.Getikt.</summary>
    public void Tik(DateTime nu)
    {
        if (_vorigeTik is null) { _vorigeTik = nu; return; }
        double dt = (nu - _vorigeTik.Value).TotalSeconds;
        _vorigeTik = nu;
        if (dt <= 0) return;

        // Dinamo-cyclus: één commando per 200 ms
        if (DinamoGedrag)
        {
            if (_volgendeCyclus == DateTime.MinValue) _volgendeCyclus = nu;
            while (nu >= _volgendeCyclus)
            {
                if (_wachtrij.Count > 0) _wachtrij.Dequeue()();
                _volgendeCyclus += TimeSpan.FromMilliseconds(200);
            }
            if (nu >= _fBitTot && _fBitTot != DateTime.MinValue)
            {
                _fBitTot = DateTime.MinValue;
                if (MeldtKortsluiting && !_kortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
            }
        }

        if (EchoElkeSeconden > 0 && _echoUitOp is null)
        {
            if (_volgendeEcho == DateTime.MinValue) _volgendeEcho = nu + TimeSpan.FromSeconds(EchoElkeSeconden);
            else if (nu >= _volgendeEcho) { _volgendeEcho = nu + TimeSpan.FromSeconds(EchoElkeSeconden); _echoAanOp = nu; _echoUitOp = nu + TimeSpan.FromSeconds(0.8); }
        }
        if (_echoAanOp is DateTime ea && nu >= ea) { _echoAanOp = null; KortsluitEchosGemeld++; foreach (var m in KortsluitEchoMelders) BezetmeldingGewijzigd?.Invoke(m, true); }
        if (_echoUitOp is DateTime eu && nu >= eu && _echoAanOp is null) { _echoUitOp = null; foreach (var m in KortsluitEchoMelders) BezetmeldingGewijzigd?.Invoke(m, false); }
        if (_meldKortOp is DateTime mk && nu >= mk)
        {
            _meldKortOp = null;
            if (_kortsluiting) { AlarmAan(_meldKortBlok); if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true); }
        }
        if (AlarmAlleenBijRijstroom && _kortsluiting && DinamoGedrag)
        {
            if (_decoderStap == 0)
            {
                _stilSinds ??= nu;
                if (_alarmBlokken.Count > 0 && _meldKortOp is null && (nu - _stilSinds.Value).TotalSeconds >= 0.8) AlarmUit();
            }
            else
            {
                _stilSinds = null;
                if (_alarmBlokken.Count == 0 && _meldKortOp is null) MeldKortsluitingStraks(_meldKortBlok, nu);
            }
        }
        else _stilSinds = null;
        if (_kortMeldTijd is DateTime km && nu >= km) { _kortMeldTijd = null; KortsluitingStatusGewijzigd?.Invoke(true); }
        if (EenmaligeKortsluitingBijMelder > 0 && !_eenmaligGedaan && BezetteMelders().Contains(EenmaligeKortsluitingBijMelder))
        {
            _eenmaligGedaan = true;
            _eenmaligUitOp = nu + TimeSpan.FromSeconds(1.5);
            AlarmAan(_element is Sectie es ? es.Blok : 1);
            if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true);
        }
        if (_eenmaligUitOp is DateTime eu314 && nu >= eu314) { _eenmaligUitOp = null; AlarmUit(); }
        Beweeg(nu, dt);
        // BUG #631: korte kortsluitpiek bij het oversteken van een blokgrens (verdwijnt na 0,8 s vanzelf)
        if (KortsluitPiekKans631 > 0)
        {
            int blokNu = _element is Sectie s631 ? s631.Blok : 0;
            if (blokNu != 0 && _vorigBlok631 != 0 && blokNu != _vorigBlok631 && !_kortsluiting && _piekUit631 is null && _piekAlarm640 is null && _toeval631.NextDouble() < KortsluitPiekKans631)
            {
                KortsluitPiekenGemeld631++;
                StatusBericht?.Invoke($"KORTSLUITING-piek (BUG #631) bij de blokgrens {_vorigBlok631} -> {blokNu}");
                if (KortsluitPiekMelder640 > 0)
                {
                    // BUG #640: de piek-melder wordt eerst bezet, de kortsluiting volgt 0,3 s later (hardwarelog 22-12 15:50:50: 138 bezet 0,4 s vóór de kortsluiting)
                    _piekMelderTot640 = nu + TimeSpan.FromSeconds(1.1);
                    _piekAlarm640 = (nu + TimeSpan.FromSeconds(0.3), blokNu);
                }
                else
                {
                    AlarmAan(blokNu);
                    if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true);
                    _piekUit631 = nu + TimeSpan.FromSeconds(0.8);
                }
            }
            if (blokNu != 0) _vorigBlok631 = blokNu;
        }
        if (_piekAlarm640 is (DateTime pa640, int pb640) && nu >= pa640)
        {
            _piekAlarm640 = null;
            if (!_kortsluiting) { AlarmAan(pb640); if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(true); _piekUit631 = nu + TimeSpan.FromSeconds(0.8); }
        }
        if (_piekMelderTot640 is DateTime pm640 && nu >= pm640) _piekMelderTot640 = null;
        if (_piekUit631 is DateTime pu631 && nu >= pu631)
        {
            _piekUit631 = null;
            if (!_kortsluiting) { AlarmUit(); if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false); }
        }
        if (FlikkerMelder > 0 && _geflikkerd < FlikkerKeer && nu >= _flikkerVolgende && nu >= _flikkerTot)
        {
            var echt = BezetteMelders();
            if (echt.Contains(FlikkerMelder) && echt.Count > 1)
            {
                _flikkerTot = nu + TimeSpan.FromMilliseconds(900);
                _flikkerVolgende = _flikkerTot;
                _geflikkerd++;
            }
        }
        // BUG #421: ruis zoals in de hardwarelogs. Bij elke overgang naar een ander element: kans op een korte melding
        // van een melder die niet bestaat, en kans dat de melder van het nieuwe element deze keer niet meldt.
        if (!ReferenceEquals(_element, _vorigElement421))
        {
            _vorigElement421 = _element;
            int nieuwM = _element is Sectie ns421 ? ns421.Melder : _element is Wissel nw421 ? nw421.Melder : 0;
            _gemistNu421.RemoveWhere(m => m != nieuwM && !BezetteMeldersRuw().Contains(m));
            if (nieuwM > 0 && GemisteMelders.TryGetValue(nieuwM, out var kans421) && _toeval421.NextDouble() < kans421) _gemistNu421.Add(nieuwM);
            // BUG #575: verkeerde melder (zoals "melder 27 in plaats van 30" op de baan, 17-12): de echte melder meldt even niet, een andere bestaande melder wel
            if (KansVerkeerdeMelder > 0 && nieuwM > 0 && _spookTot is null && _toeval421.NextDouble() < KansVerkeerdeMelder)
            {
                var andere = _secties.Where(x => x.Melder > 0 && x.Melder != nieuwM).Select(x => x.Melder).Distinct().ToList();
                _gemistNu421.Add(nieuwM); _verborgen575 = nieuwM;
                _spookMelder = andere[_toeval421.Next(andere.Count)];
                _spookTot = nu + TimeSpan.FromMilliseconds(1500);
            }
            if (KansNietBestaandeMelder > 0 && _spookTot is null && _toeval421.NextDouble() < KansNietBestaandeMelder)
            {
                _spookMelder = NietBestaandeMelder;
                _spookTot = nu + TimeSpan.FromMilliseconds(300);
            }
        }
        if (_spookTot is DateTime st421 && nu >= st421 && SpookpulsenPerMinuut <= 0)
        {
            _spookTot = null;
            // BUG #583: de echte melder was alleen verborgen zolang de verkeerde melder meldde (anders bleef een loc op een kopspoor voor altijd onzichtbaar)
            if (_verborgen575 > 0) { _gemistNu421.Remove(_verborgen575); _verborgen575 = 0; }
        }
        if (SpookpulsenPerMinuut > 0)
        {
            if (_spookTot is DateTime tot && nu >= tot) _spookTot = null;
            else if (_spookTot is null && _toeval.NextDouble() < SpookpulsenPerMinuut * dt / 60)
            {
                var kandidaten = _secties.Where(x => x.Melder > 0).ToList();
                _spookMelder = kandidaten[_toeval.Next(kandidaten.Count)].Melder;
                _spookTot = nu + TimeSpan.FromMilliseconds(120);
            }
        }
        // BUG #459: stroompiek bij rijstroom op (bijna) alle blokken
        if (StroompiekMelder > 0)
        {
            if (_gevoed459.Count(kv => kv.Value) >= StroompiekBlokken)
            {
                _piekSinds459 ??= nu;
                if (nu - _piekSinds459.Value >= TimeSpan.FromMilliseconds(300))
                {
                    if (_piekTot459 is null || nu >= _piekTot459) StroompiekenGemeld++;
                    _piekTot459 = nu + TimeSpan.FromSeconds(StroompiekHoudSeconden);
                }
            }
            else _piekSinds459 = null;
            if (_piekTot459 is DateTime pt && nu >= pt) _piekTot459 = null;
        }
        BijwerkenMelders(forceer: false);
        NaTik(nu);
    }

    /// <summary>BUG #352: voor afgeleide simulaties (Dinamo-wachtrij met pulsen), na elke tik.</summary>
    protected virtual void NaTik(DateTime nu) { }

    private void Beweeg(DateTime nu, double dt)
    {
        if (_element is null) return;
        bool fBit = DinamoGedrag && nu < _fBitTot;
        // BUG #410: vastlopen op een sectiescheiding (zie Sectiescheidingen)
        if (Sectiescheidingen.Count > 0)
        {
            var g = GrensOnderLoc();
            if (g is null) { _vastOpGrens = false; _stondStilOpGrens = false; }
            else
            {
                if (fBit || _decoderStap == 0)
                {
                    if (!_stondStilOpGrens && !_vastOpGrens && _toeval.NextDouble() < KansVastOpGrens) { _vastOpGrens = true; KeerVastOpGrens++; BijwerkenMelders(false); }
                    _stondStilOpGrens = true;
                }
                if (_vastOpGrens)
                {
                    var a = _perBlok.GetValueOrDefault(g.Value.Item1); var b = _perBlok.GetValueOrDefault(g.Value.Item2);
                    if (fBit || !(a.Stap > 0 && b.Stap > 0 && a.Vooruit != b.Vooruit)) { _bewegend = false; return; }
                    int eb = _element is Sectie es ? es.Blok : ((Wissel)_element).Blok;
                    var c = eb == g.Value.Item2 ? b : a;
                    _decoderVooruit = c.Vooruit; _decoderStap = Math.Max(1, c.Stap);
                    _aangestuurd.Clear(); foreach (var ob in BlokkenVanLoc()) _aangestuurd.Add(ob);   // beide kanten krijgen rijstroom
                }
            }
        }
        // Snelheidsijking: met traagheid rolt de loc na een stopcommando nog uit.
        if (TraagheidCmPerS2 > 0 && !fBit && _decoderStap == 0 && _vHuidig > 1e-6)
        {
            _vHuidig = Math.Max(0, _vHuidig - TraagheidCmPerS2 * dt);
            BeweegAfstand(_vHuidig * dt, _decoderVooruit ? 1 : -1, nu);
            return;
        }
        if (fBit || _decoderStap == 0) { _bewegend = false; _vHuidig = 0; return; }
        // Echte Dinamo (gezien op de baan, BUG #34/#57): een rijcommando gaat via een blok. Zodra de loc
        // helemaal uit dat blok is, komt er geen commando meer aan en blijft hij stilstaan.
        if (DinamoGedrag && StaatStilZonderBlokcommando && _commandoBlok is not null && !(_aangestuurd.Count > 0 ? _aangestuurd.Any(b => BlokkenVanLoc().Contains(b)) : BlokkenVanLoc().Contains(_commandoBlok.Value))) { _decoderStap = 0; _bewegend = false; return; }
        if (DinamoGedrag && StilstaanRemtOpGrens && !_bewegend)
        {
            var onder = BlokkenVanLoc();
            if (onder.Count > 1 && !onder.All(_aangestuurd.Contains)) return;
        }
        _bewegend = true;
        int v = _decoderVooruit ? 1 : -1;

        if (_kortsluiting)
        {
            if (nu < _volgendeHerstelpoging) return;
            _volgendeHerstelpoging = nu + TimeSpan.FromSeconds(2);
            // Booster probeert opnieuw: alleen als de loc van het puntstuk af rijdt (terug
            // naar de ingang van de wissel) verdwijnt de kortsluiting.
            if (_orientatie * v < 0)
            {
                _kortsluiting = false; _omzetOud = null; AlarmUit();
                if (MeldtKortsluiting) KortsluitingStatusGewijzigd?.Invoke(false);
            }
            else return;
        }

        double doelV = DoelSnelheid(_decoderStap);
        if (TraagheidCmPerS2 > 0) _vHuidig = _vHuidig < doelV ? Math.Min(doelV, _vHuidig + TraagheidCmPerS2 * dt) : Math.Max(doelV, _vHuidig - TraagheidCmPerS2 * dt);
        else _vHuidig = doelV;
        // BUG #675: vaste plek (beide richtingen) in een tijdvenster
        _start675 ??= nu;
        if (VastePlekken675.Count > 0 && _element is Sectie vs675 && vs675.Melder > 0 && VastePlekken675.TryGetValue(vs675.Melder, out var vv675)
            && (nu - _start675.Value).TotalMinutes is double mn675 && mn675 >= vv675.Van && mn675 < vv675.Tot && doelV > 0)
        { if (_bewegend) VastGeraakt675++; _bewegend = false; return; }
        // BUG #681: met de voorste wielen op een stroomloos hartstuk van de kruiswissel: in die richting geen beweging tot de stand klopt; terug kan wel
        // (de achterste wielen staan nog op een stuk met stroom). Daarna gaat het rijden gewoon verder (de loc rijdt de kruiswissel dan normaal op).
        if (_stroomloos681 is Wissel sw681)
        {
            if (v != _stroomloosV681 || !KruisUit(sw681, _stroomloosIn681).Item2) _stroomloos681 = null;
            else { _bewegend = false; return; }
        }
        // BUG #592: op een dode plek staat de loc vast in de richting waarin hij binnenkwam
        if (_dood592 is not null)
        {
            if (!ReferenceEquals(_element, _dood592)) _dood592 = null;
            else if (v == _doodV592) { _bewegend = false; return; }
            else _dood592 = null;
        }
        bool tegenVoor583 = _tegenStootjuk;
        BeweegAfstand(_vHuidig * dt, v, nu);
        // BUG #583: hoe lang de loc in totaal met rijstroom tegen een stootjuk stond (de eerste tik van een aanrijding telt niet: dan reed hij er net tegenaan)
        if (_tegenStootjuk && tegenVoor583) StootjukSeconden += dt;
    }

    /// <summary>BUG #583 (Marco 17-12 "je blijft tegen de stootjukken knallen"): totaal aantal seconden dat de loc met rijstroom tegen een stootjuk duwde.
    /// Dit kerngetal ontbrak in de simulaties, daarom zagen die het rammen nooit.</summary>
    public double StootjukSeconden { get; private set; }

    private void BeweegAfstand(double afstand, int v, DateTime nu)
    {
        if (afstand > 1e-9 && !_kortsluiting) _polKort559 = null;   // BUG #559: de loc rijdt weer: niet meer (stil) op de scheiding
        while (afstand > 1e-9 && !_kortsluiting)
        {
            int t = _orientatie * v;
            double lengte = ElementLengte(_element);
            double ruimte = t > 0 ? lengte - _pos : _pos;
            if (afstand <= ruimte)
            {
                if (afstand > 1e-6) _tegenStootjuk = false;   // BUG #583: de loc rijdt (weer) over het spoor, dus niet (meer) tegen het stootjuk
                _pos += t * afstand;
                _x += v * afstand;
                break;
            }
            _pos = t > 0 ? lengte : 0;
            _x += v * ruimte;
            afstand -= ruimte;
            if (!Overgang(t, v, nu)) break; // stootjuk of kortsluiting
        }
    }

    /// <summary>De loc verlaat het huidige element aan de kant van baanrichting t.</summary>
    private bool Overgang(int t, int v, DateTime nu)
    {
        Aansluiting? volgende;
        if (_element is Sectie s)
        {
            volgende = s.Einden[t > 0 ? (int)Eind.B : (int)Eind.A];
            _orientatieIn[s] = _orientatie;
        }
        else
        {
            var w = (Wissel)_element!;
            volgende = w.Poorten[(int)(t > 0 ? _wisselUit : _wisselIn)];
        }
        if (volgende is null)
        {
            // stootjuk: loc blijft duwen (snelheidsijking: telt één keer per aanrijding)
            if (!_tegenStootjuk && _element is Sectie) { StootjukGeraakt++; _tegenStootjuk = true; }
            return false;
        }
        _tegenStootjuk = false;
        if (PolariteitsKortsluiting559((object?)volgende.Sectie ?? volgende.Wissel!, nu)) return false;   // BUG #559

        if (volgende.Sectie is { } ns)
        {
            _element = ns;
            bool bijA = volgende.SectieEind == Eind.A;
            _pos = bijA ? 0 : ns.Lengte;
            int tNieuw = bijA ? 1 : -1;
            _orientatie = tNieuw * v;
            Registreer(ns, ns.Lengte, v);
            if (ns.Melder > 0 && DodePlekken.TryGetValue(ns.Melder, out var kans592) && _toeval592.NextDouble() < kans592)
            {
                _dood592 = ns; _doodV592 = v; DodePlekGeraakt++;
                _pos = bijA ? Math.Min(ns.Lengte / 2, 3) : Math.Max(ns.Lengte / 2, ns.Lengte - 3);   // net binnen de sectie
                return false;
            }
            return true;
        }

        var nw = volgende.Wissel!;
        var inPoort = volgende.WisselPoort;
        Poort uit;
        if (nw.Kruis)
        {
            var (kUit, kort) = KruisUit(nw, inPoort);
            if (kort && KruisStroomloos681)
            {
                // de loc blijft aan het eind van het vorige stuk staan, met de voorste wielen op het stroomloze hartstuk: vorige melder én kruiswissel bezet
                if (_stroomloos681 is null) StroomloosGeraakt681++;
                _stroomloos681 = nw; _stroomloosIn681 = inPoort; _stroomloosV681 = v;
                BijwerkenMelders(false);
                return false;
            }
            if (kort)
            {
                _element = nw; _wisselIn = inPoort; _wisselUit = inPoort; _pos = 0.5;
                _orientatie = 1 * v;
                _omzetOud = null;
                _bevroren = BezetteMelders();
                _kortsluiting = true;
                BijwerkenMelders(false);
                _volgendeHerstelpoging = nu + TimeSpan.FromSeconds(2);
                StatusBericht?.Invoke($"[Simulatie] KORTSLUITING op de kruiswissel (melder {nw.Melder}).");
                MeldKortsluitingStraks(nw.Blok, nu);
                return false;
            }
            uit = kUit;
        }
        else if (inPoort == Poort.Stam) uit = nw.Afbuigend ? Poort.Af : Poort.Recht;
        else
        {
            bool klopt = (inPoort == Poort.Af) == nw.Afbuigend;
            if (!klopt && nw.Gepolariseerd)
            {
                // Van achteren tegen een verkeerd staande wissel: kortsluiting op het puntstuk
                _element = nw; _wisselIn = inPoort; _wisselUit = Poort.Stam; _pos = 0.5;
                _orientatie = 1 * v;
                _omzetOud = null;
                _bevroren = BezetteMelders();
                _kortsluiting = true;
                BijwerkenMelders(false);
                _volgendeHerstelpoging = nu + TimeSpan.FromSeconds(2);
                StatusBericht?.Invoke($"[Simulatie] KORTSLUITING op wissel {nw.Adres}.");
                MeldKortsluitingStraks(nw.Blok, nu);
                return false;
            }
            uit = Poort.Stam; // ongepolariseerd: wordt opengereden
        }
        _element = nw;
        _wisselIn = inPoort;
        _wisselUit = uit;
        _pos = 0;
        _orientatie = 1 * v;
        if (!nw.Kruis) _doorgereden644[nw] = inPoort == Poort.Stam ? nw.Afbuigend : inPoort == Poort.Af;   // BUG #644: met welke stand de loc eroverheen reed
        Registreer(nw, nw.Lengte, v);
        return true;
    }

    /// <summary>Legt het zojuist binnengereden element vast op de _x-as.</summary>
    private void Registreer(object element, double lengte, int v)
    {
        double a = _x, b = _x + v * lengte;
        // Alles wat vóór de loc ligt (in rijrichting) is van een eerdere rit en kan door
        // omgezette wissels niet meer kloppen: weg ermee.
        _spoor.RemoveAll(i => v > 0 ? i.Tot > a + 1e-6 : i.Van < a - 1e-6);
        _spoor.Add((Math.Min(a, b), Math.Max(a, b), element));
        _spoor.RemoveAll(i => Math.Abs(i.Van - _x) > 1000 && Math.Abs(i.Tot - _x) > 1000);
    }

    private static double Overlap(double a1, double b1, double a2, double b2) => Math.Min(b1, b2) - Math.Max(a1, a2);

    private IEnumerable<object> ElementenOnderLoc()
    {
        double a = _x - LocLengte / 2, b = _x + LocLengte / 2;
        return _spoor.Where(i => Overlap(i.Van, i.Tot, a, b) > 0).Select(i => i.Element);
    }

    private static double ElementLengte(object e) => e is Sectie s ? s.Lengte : ((Wissel)e).Lengte;

    // ---------------- Melders ----------------

    private HashSet<int> BezetteMelders()
    {
        var res = new HashSet<int>();
        if (_kortsluiting && MeldersBevrorenBijKortsluiting && _bevroren is not null) return new HashSet<int>(_bevroren);
        if (_kortsluiting || _element is null) return res; // geen spanning = geen stroomdetectie
        if (_vastOpGrens) return res;   // BUG #410: vast op de sectiescheiding, geen stroom = geen detectie
        if (_dood592 is not null && ReferenceEquals(_element, _dood592)) return res;   // BUG #592: geen stroom op de dode plek = geen detectie
        if (_element is Sectie s && s.Melder > 0) res.Add(s.Melder);
        if (_element is Wissel kw && kw.Melder > 0) res.Add(kw.Melder);
        if (_stroomloos681 is Wissel sl681 && sl681.Melder > 0) res.Add(sl681.Melder);   // BUG #681: voorste wielen op de kruiswissel
        if (_spookTot is not null) res.Add(_spookMelder);
        if (_piekTot459 is not null) res.Add(StroompiekMelder);   // BUG #459
        if (KortsluitPiekMelder640 > 0 && _piekMelderTot640 is not null) res.Add(KortsluitPiekMelder640);   // BUG #640
        foreach (var e in ElementenOnderLoc())
        {
            if (e is Sectie sec && sec.Melder > 0) res.Add(sec.Melder);
            else if (e is Wissel wk && wk.Melder > 0) res.Add(wk.Melder);
        }
        // BUG #421: melders die deze keer gemist worden (alleen als er nog een andere melder bezet is, anders is de loc 'weg')
        if (_gemistNu421.Count > 0 && res.Count > 1) res.ExceptWith(_gemistNu421);
        if (FlikkerMelder > 0 && _flikkerTotActief()) res.Remove(FlikkerMelder);
        // BUG #583: staat de loc met rijstroom tegen een stootjuk, dan knippert de melder van dat stuk (slecht contact op de rand; hardwarelog Marco 17-12 11:37)
        if (StootjukKnippert && _tegenStootjuk && _decoderStap > 0 && _element is Sectie ks && ks.Melder > 0 && ((long)(SimTijd.TimeOfDay.TotalMilliseconds / 500)) % 2 == 1) res.Remove(ks.Melder);
        // BUG #601: een melder die de loc net verlaten heeft, meldt 0,6 tot 1,2 s later nog één keer kort bezet (knipperen bij het wegrijden; hardwarelog Marco
        // 20-12 08:58:36: melder 14 vrij, 0,6 s later bezet, 0,6 s later weer vrij)
        if (KnipperBijVerlaten601)
        {
            foreach (var m in _vorigeBezet601) if (!res.Contains(m) && !_verlatenOp601.ContainsKey(m)) _verlatenOp601[m] = SimTijd;
            foreach (var m in res) _verlatenOp601.Remove(m);
            var echt = new HashSet<int>(res);
            foreach (var (m, t) in _verlatenOp601.ToList())
            {
                double na = (SimTijd - t).TotalSeconds;
                if (na >= 0.6 && na < 1.2 && res.Count > 0) res.Add(m);
                else if (na >= 1.2) _verlatenOp601.Remove(m);
            }
            _vorigeBezet601 = echt;
        }
        return res;
    }

    /// <summary>BUG #601 (simulatie): melder knippert bij het wegrijden nog één keer bezet.</summary>
    public bool KnipperBijVerlaten601 { get; set; }
    private HashSet<int> _vorigeBezet601 = new();
    private readonly Dictionary<int, DateTime> _verlatenOp601 = new();

    /// <summary>BUG #583: de melder knippert (bezet/vrij elke halve seconde) zolang de loc met rijstroom tegen een stootjuk staat.</summary>
    public bool StootjukKnippert { get; set; }
    private int _verborgen575;

    /// <summary>BUG #421: melders onder de loc zonder ruis (om te bepalen of een gemiste melder nog onder de loc is).</summary>
    private HashSet<int> BezetteMeldersRuw()
    {
        var res = new HashSet<int>();
        if (_element is Sectie s && s.Melder > 0) res.Add(s.Melder);
        if (_element is Wissel kw && kw.Melder > 0) res.Add(kw.Melder);
        foreach (var e in ElementenOnderLoc())
        {
            if (e is Sectie sec && sec.Melder > 0) res.Add(sec.Melder);
            else if (e is Wissel wk && wk.Melder > 0) res.Add(wk.Melder);
        }
        return res;
    }

    private HashSet<int> BlokkenVanLoc()
    {
        var res = new HashSet<int>();
        if (_element is Sectie s) res.Add(s.Blok);
        else if (_element is Wissel w) res.Add(w.Blok);
        foreach (var e in ElementenOnderLoc())
            res.Add(e is Sectie sec ? sec.Blok : ((Wissel)e).Blok);
        return res;
    }

    /// <summary>
    /// Test (BUG #471, treinlengte meten): Dinamo meldt een melder pas vrij als hij zo lang vrij is (afvalvertraging van de melder, TM44). Wordt hij binnen
    /// die tijd weer bezet, dan komt er geen vrij-melding. 0 = meteen (zoals alle oudere tests).
    /// </summary>
    public double VrijmeldVertragingSeconden { get; set; }
    private readonly Dictionary<int, DateTime> _vrijSinds471 = new();

    private void BijwerkenMelders(bool forceer)
    {
        var bezet = BezetteMelders();
        // BUG #471: vrij pas melden na de afvalvertraging; is de melder in die tijd weer bezet, dan geen vrij-melding
        if (VrijmeldVertragingSeconden > 0 && _vorigeTik is DateTime nuV)
        {
            foreach (var (m, g) in _gemeld.ToList())
            {
                if (!g) continue;
                if (bezet.Contains(m)) { _vrijSinds471.Remove(m); continue; }
                if (!_vrijSinds471.TryGetValue(m, out var sinds)) _vrijSinds471[m] = sinds = nuV;
                if ((nuV - sinds).TotalSeconds < VrijmeldVertragingSeconden) bezet.Add(m);   // nog even 'bezet' houden
                else _vrijSinds471.Remove(m);
            }
        }
        // BUG #459: ook melders die niet op de baan bestaan (268 uit KansNietBestaandeMelder en StroompiekMelder) melden. Vóór #459 werden die nooit
        // doorgegeven, omdat alleen de melders van secties en wissels werden langsgelopen: de ruis-meting (MARCO2_RUIS) testte 268 dus nooit.
        foreach (var m in _secties.Where(x => x.Melder > 0).Select(x => x.Melder).Concat(_wissels.Where(x => x.Melder > 0).Select(x => x.Melder))
                     .Concat(bezet).Concat(_gemeld.Where(kv => kv.Value).Select(kv => kv.Key)).Distinct().ToList())
        {
            bool b = bezet.Contains(m);
            bool oud = _gemeld.TryGetValue(m, out var g) && g;
            if (b != oud || (forceer && b))
            {
                _gemeld[m] = b;
                BezetmeldingGewijzigd?.Invoke(m, b);
            }
        }
    }
}
