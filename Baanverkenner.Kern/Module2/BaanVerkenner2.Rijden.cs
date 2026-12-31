using Modeltreinbesturing.Hardware;

namespace Baanverkenner.Kern;

// =====================================================================================================================
//  MODULE 2 - rijden, stoppen, parkeren, wissels zetten, kortsluiting oplossen
//
//  Vaste regels (uit 357 bugs van module 1 en de afspraken met Marco):
//   - Een wissel gaat alleen om als de loc stilstaat, NIET op een melder van het wisselgebied van die wissel (Zone), en een nog niet
//     gevonden adres alleen als de loc netjes op één melder geparkeerd staat.
//   - Elk wisselcommando gaat één keer naar Dinamo; daarna wachten op de terugmelding (= de puls is gegeven, BUG #352). Geen
//     terugmelding = niet uitgevoerd: later opnieuw sturen.
//   - Rijcommando's gaan naar het Dinamo-blok van elke melder waar de loc op komt (of naar alle blokken zolang dat blok onbekend is),
//     anders blijft de loc op de blokgrens staan (BUG #34/#57/#140).
//   - Parkeren = doorrijden tot de loc alleen nog op de nieuwe melder staat en dan nog een stukje (het midden als de lengte bekend is).
//   - Kortsluiting: eerst de wissels terugzetten die voor deze proef zijn omgezet (Marco BUG #169: van de gesplitste kant bereden lost
//     omzetten de kortsluiting op), anders langzaam terugrijden; pas na 10 minuten iets aan Marco vragen (BUG #305).
// =====================================================================================================================

public partial class BaanVerkenner2
{
    internal enum RitEinde2 { Geparkeerd, Afwijking, Kortsluiting, Doodlopend, Maximum }

    /// <summary>Wat een rit moet doen.</summary>
    internal sealed class RitOpdracht2
    {
        public Richting Richting;
        /// <summary>De melders die na elkaar verwacht worden (zonder de melder waar de loc nu staat).</summary>
        public List<int> Verwacht = new();
        /// <summary>Bij een andere melder dan verwacht: daar parkeren en stoppen (anders doorrijden).</summary>
        public bool StopBijAfwijking = true;
        /// <summary>Na de verwachte melders doorrijden zolang wat volgt nog onbekend is (verkennen).</summary>
        public bool Verkennen;
        /// <summary>Na de verwachte melders nog zoveel (onbekende) stappen rijden en dan parkeren (een proef).</summary>
        public int ExtraStappen;
        /// <summary>Meteen parkeren op de melder waar de loc nu staat (alleen netjes op één melder gaan staan).</summary>
        public bool ParkeerMeteen;
        public bool AlleBlokken;
        /// <summary>Niets vastleggen (bijv. alleen netjes gaan staan na een kortsluiting).</summary>
        public bool NietVastleggen;
        public int Max = 60;
        public string Reden = "";
        /// <summary>Bij kortsluiting eerst deze wissels zo zetten (de stand die bewezen goed ging), zie <see cref="HerstelKortsluiting"/>.</summary>
        public Dictionary<int, bool>? Herstel;
        /// <summary>BUG #591 (werkwijze van Marco, 17-12): een rondrit. Doorrijden zonder te stoppen bij nieuwe of bekende melders, tot de loc weer op de
        /// startmelder komt, een stuk van deze rit opnieuw tegenkomt (een ander rondje) of op een stootjuk/kortsluiting stuit.</summary>
        public bool Rondrit591;
    }

    internal sealed class RitUitslag2
    {
        public List<int> Reeks = new();
        public RitEinde2 Einde;
        public int? AfwijkingIndex;
        public List<double> Seconden = new();
        /// <summary>BUG #386: de eerste stap paste niet bij de kaart en de plek van de loc aan het begin was niet zeker: die stap niet vastleggen.</summary>
        public bool EersteStapOnzeker;
        /// <summary>BUG #422: vanaf deze index in Reeks paste de rit niet bij de kaartrichting; die stappen niet vastleggen.</summary>
        public int? NietVastleggenVanaf;

        /// <summary>BUG #455 (sectielengtes): per melder in Reeks het moment dat hij bezet werd en de rijstap die direct daarna gold. Index 0 = de start.</summary>
        public List<(DateTime Tijd, int Stap)> Binnen455 = new();
        /// <summary>BUG #455: de rit werd gepauzeerd (de loc stond even stil): niet gebruiken voor sectielengtes.</summary>
        public bool Gepauzeerd455;
        /// <summary>BUG #471 (treinlengte): alle vrij-meldingen in deze rit, met de tijd waarop Dinamo ze meldde.</summary>
        public List<(int Melder, DateTime Tijd)> Vrij471 = new();
    }

    private bool _kortStatus;
    private DateTime _negeerKortTot = DateTime.MinValue;
    private readonly HashSet<int> _gestuurd = new();
    private bool _decoderVooruit = true;
    private int _huidigeStap;

    private void KortsluitStatus(bool actief) { _kortStatus = actief; if (actief) _piek459 = _klok.Nu; }

    // =================================================================================================================================================
    //  BUG #459 (Marco 30-11 09:07: "weer melder 268 gevonden die echt niet bestaat, het lijkt voor te komen als er kortsluitmeldingen zijn of hoge
    //  stroomafname"). In het hardwarelog van 30-11 kwam melder 268 elke keer 0,2 tot 8 s nadat de verkenner rijstroom naar ALLE blokken stuurde
    //  (08:23:26, 08:33:44, 08:49:46), terwijl de loc gewoon op zijn eigen melder bleef staan (139 bleef bezet). De verkenner nam 268 dan als buurmelder
    //  aan (139 -> 268 achteruit), en daarna geloofde hij niet dat 139 achteruit doodlopend is: tien minuten rijstroom per blok proberen, blok 10 tegen elk
    //  ander blok (snelheid 7 naar blok 1 t/m 12).
    //  WAT nu: een melder waarvan het blok nog onbekend is en waar de loc nog nooit alleen op stond, en die bezet raakt binnen 10 s na zo'n stroompiek
    //  (alle blokken of een kortsluitmelding), telt pas als de loc de melder waar hij op stond ook echt verlaat. Gebeurt dat niet binnen 8 s, dan is het een
    //  stroompiek-melding: die melder telt niet als bezet (tot Dinamo hem vrij meldt) en wordt geteld; bij de tweede keer is het geen echte melder (spook,
    //  zoals #382) en verdwijnt hij uit de kennis. Niets hard gecodeerd: elke melder kan zo herkend worden, en een echte melder (loc rijdt erheen en verlaat
    //  de vorige) wordt gewoon geaccepteerd.
    // =================================================================================================================================================
    private DateTime? _piek459;
    private static bool Uit459 => Environment.GetEnvironmentVariable("MARCO2_ZONDER459") == "1";
    /// <summary>Wachttijd: zo lang mag de loc erover doen om de vorige melder te verlaten (de loc is niet langer dan een melder).</summary>
    private static readonly TimeSpan PiekWacht459 = TimeSpan.FromSeconds(8);

    /// <summary>WAT: kan deze nieuwe melding een stroompiek-melding zijn? Alleen bij Dinamo, alleen voor een melder zonder bekend blok waar de loc nooit
    /// alleen op stond, en alleen vlak na rijstroom op alle blokken of een kortsluitmelding.</summary>
    private bool PiekKandidaat459(int m, DateTime t) =>
        !Uit459 && _hw.LocCommandoVereistBlok && !_k.Blokken.ContainsKey(m) && !_k.Echt.Contains(m)
        && _piek459 is DateTime p && t >= p - TimeSpan.FromMilliseconds(500) && t - p <= TimeSpan.FromSeconds(10);

    /// <summary>Heeft deze melder al eens als stroompiek-melding gegolden (dan geen echte buurmelder om op te vertrouwen)?</summary>
    private bool Verdacht459(int m) => !Uit459 && _k.Stroompiek459.ContainsKey(m) && !_k.Echt.Contains(m) && !_k.Blokken.ContainsKey(m);

    /// <summary>WAT: deze melder raakte bezet bij een stroompiek terwijl de loc op melder <paramref name="loc"/> bleef: niet meetellen, tellen, en bij de tweede
    /// keer als spook uit de kennis halen.</summary>
    private void VerwerpPiek459(int m, int loc, string waarom)
    {
        int n = _k.Stroompiek459[m] = _k.Stroompiek459.GetValueOrDefault(m) + 1;
        _monitor.NegeerTotVrij(m);
        _log.Waarschuwing($"Melder {m} werd bezet vlak na rijstroom op alle blokken of een kortsluitmelding, maar {waarom}: geen loc, maar een stroompiek-melding " +
                          $"({n}e keer). Melder {m} telt niet als bezet tot Dinamo hem vrij meldt (BUG #459, nog niet getest op de baan).");
        if (n >= 2 && !_k.Spookmelders.Contains(m))
        {
            _log.Vondst($"Melder {m} is geen echte melder: hij werd al {n} keer alleen bij een stroompiek bezet. Hij wordt uit de kennis gehaald en voortaan genegeerd (BUG #459, nog niet getest op de baan).");
            _k.VerwijderSpook(m);
            _monitor.MarkeerSpook(m);
            _status.Kaart.Melders.RemoveAll(x => x.Nummer == m);
            if (_k.LocMelder == m) _k.LocMelder = loc;
            if (_k.LocVia == m) _k.LocVia = 0;
        }
    }

    /// <summary>WAT: is er nu kortsluiting? Bij Dinamo het blokalarm (de eigen noodstop geeft geen blokalarm); anders de algemene foutmelding,
    /// behalve vlak na een eigen noodstop (Dinamo kaatst die terug).</summary>
    private bool Kortsluiting()
    {
        if (_hw is IBlokAlarmBron b) return b.ActieveAlarmBlokken.Count > 0;
        return _kortStatus && _klok.Nu > _negeerKortTot;
    }

    private List<int> AlleBlokken() => _hw.LocCommandoVereistBlok ? _ins.DinamoBlokLijst() : new List<int> { 0 };

    /// <summary>De Dinamo-blokken voor de melders <paramref name="melders"/>: bekende blokken eerst; is er één onbekend, dan daarna alle andere blokken.</summary>
    private List<int> BlokkenVoor(IEnumerable<int> melders, bool alles = false)
    {
        if (!_hw.LocCommandoVereistBlok) return new List<int> { 0 };
        var res = new List<int>();
        bool onbekend = alles;
        foreach (var m in melders)
        {
            if (_k.Blokken.TryGetValue(m, out var b)) { if (!res.Contains(b)) res.Add(b); }
            else onbekend = true;
        }
        if (onbekend || res.Count == 0) foreach (var b in AlleBlokken()) if (!res.Contains(b)) res.Add(b);
        return res;
    }

    private string _laatsteVoeding385 = "";

    private bool DecoderVooruit(Richting r) => (r == Richting.Vooruit) ^ _k.Omgedraaid;

    /// <summary>
    /// BUG #473 (Marco 1-12 13:35: "Is het niet handiger om alle blokken ineens van spanning te voorzien en de test te rijden met de genoemde stappen"):
    /// tijdens de treinlengte-meetrit krijgen ALLE blokken steeds dezelfde rijstroom. Per blok wordt onthouden wat het laatst kreeg; een blok dat al de goede
    /// stap en richting heeft, krijgt geen nieuw commando. Zo gaan er onderweg geen commando's naar Dinamo (geen achterstand, geen stroompiek bij elke melder)
    /// en kan de loc nergens op een blokgrens blijven staan. Null = gewoon rijden (alleen de blokken van de loc).
    /// </summary>
    private Dictionary<int, (int Stap, bool Vooruit)>? _alleBlokken473;
    /// <summary>BUG #473: het rijcommando komt van een nieuwe melder onderweg (de loc rijdt al): dan hoeven blokken die al goed staan niets te krijgen.</summary>
    private bool _onderweg473;

    /// <summary>
    /// WAT (BUG #563): de adressen in dezelfde groepen van 32 (1-32, 33-64, ...) als de al gevonden wissels, zodra er minstens 3 wissels gevonden zijn en die
    /// samen niet alle groepen beslaan; anders leeg. Wordt alleen gebruikt om die adressen EERST te proberen; de andere worden nooit overgeslagen.
    /// WAAROM (tweede testbaan 16-12): de Dinamo meldt ook adressen terug waar niets op zit, dus de verkenner testte steeds 1-96. Alle 7 gevonden wissels
    /// (5, 6, 9, 23, 24, 31) zitten in 1-32; bij een willekeurige verdeling over 1-96 is die kans kleiner dan 1 op 2000.
    /// </summary>
    private HashSet<int> KansrijkeAdressen563()
    {
        if (Environment.GetEnvironmentVariable("ZONDER563") == "1") return new HashSet<int>();
        var gevonden = _k.Vondsten.Select(v => v.Adres).Distinct().ToList();
        if (gevonden.Count < 3) return new HashSet<int>();
        var groepen = gevonden.Select(a => (a - 1) / 32).ToHashSet();
        var alle = _adressen.Select(a => (a - 1) / 32).ToHashSet();
        if (groepen.Count >= alle.Count) return new HashSet<int>();
        return _adressen.Where(a => groepen.Contains((a - 1) / 32)).ToHashSet();
    }

    // ================================================================ BUG #559: polariteit (keerdriehoek / keerlus)

    /// <summary>De polariteit die blok <paramref name="blok"/> nu heeft volgens de laatst gestuurde commando's (standaard positief).</summary>
    private bool Pol559(int blok) => !_k.Polariteit559.TryGetValue(blok, out var p) || p;

    /// <summary>WAT: de polariteit van één blok zetten (alleen als die anders is dan de laatst gestuurde, of met <paramref name="altijd"/>).</summary>
    private void ZetPol559(int blok, bool positief, string waarom, bool altijd = false)
    {
        if (!_hw.OndersteuntPolariteit || blok <= 0) return;
        if (!altijd && Pol559(blok) == positief && _k.Polariteit559.ContainsKey(blok)) return;
        _hw.ZetBlokPolariteit(blok, positief);
        _k.Polariteit559[blok] = positief;
        if (!altijd) _log.Rijden($"  Polariteit blok {blok}: {(positief ? "positief" : "negatief")} ({waarom}, BUG #559).");
    }

    /// <summary>
    /// WAT (BUG #564): staat de loc bij het begin van een rit stil op één melder, dan krijgen alle blokken weer de standaardpolariteit (positief), ook het
    /// blok van de loc zelf (hij overbrugt dan geen scheiding, dus dat kan veilig; een DCC-loc merkt er niets van). Alleen tijdens een rit wordt een blok
    /// omgedraaid, vlak vóór een tegengestelde scheiding.
    /// WAAROM (log 16-12 09:13-10:35): na de eerste geleerde tegengestelde scheiding (394|395) bleven omgedraaide blokken omgedraaid staan. Daarna gaven
    /// gewone scheidingen (398|401, 410|385, 399|401) kortsluiting zodra de loc er vanaf een niet-omgedraaid blok overheen reed: elke keer een kortsluiting
    /// plus een polariteitsproef die er niets nieuws uit haalde.
    /// </summary>
    private bool _polVrij564;

    private void NormaliseerPol564(int start)
    {
        if (!_hw.OndersteuntPolariteit || !_k.KeerlusBewezen559 || Environment.GetEnvironmentVariable("ZONDER564") == "1") return;
        var bezet = _monitor.Bezet.ToList();
        if (!_polVrij564 || bezet.Count != 1 || bezet[0] != start) return;   // de loc overbrugt (misschien) een scheiding: niets omzetten
        foreach (var b in _k.Polariteit559.Where(kv => !kv.Value).Select(kv => kv.Key).ToList())
            ZetPol559(b, true, "terug naar de standaard: de loc staat stil op één melder (BUG #564)");
    }

    /// <summary>
    /// WAT (BUG #559): vóór de loc vanaf melder <paramref name="cur"/> een geleerde polariteits-scheiding oversteekt, krijgt het blok aan de andere kant de
    /// polariteit die daar hoort (gelijk aan het blok van de loc, of juist tegengesteld). Is de volgende melder bekend (<paramref name="volgende"/>), dan alleen
    /// voor die overgang; anders voor de scheidingen aan de kant waar de loc in richting <paramref name="r"/> heen rijdt (als die eenduidig zijn).
    /// Een blok waar de loc zelf (ook) op staat, wordt nooit omgezet.
    /// WAAROM (Marco 16-12: "waarschijnlijk stond je op een keerdriehoek, en daar moet je goed op polariteit van secties/blokken letten"): op een keerlus of
    /// keerdriehoek ligt ergens een scheiding waar de linker rail van het ene blok aan de rechter rail van het andere blok grenst. Hebben beide blokken dezelfde
    /// polariteit, dan is die scheiding een kortsluiting zodra de loc eroverheen rijdt. Dat lost geen enkele wisselstand op; alleen de polariteit van het blok
    /// waar de loc naartoe rijdt (op tijd) omzetten.
    /// </summary>
    private void PolVoorOvergang559(int cur, int? volgende, Richting r)
    {
        if (!_hw.OndersteuntPolariteit || !_k.KeerlusBewezen559 || cur <= 0) return;
        var locBlokken = _monitor.Bezet.Where(_k.Blokken.ContainsKey).Select(m => _k.Blokken[m]).ToHashSet();
        if (_k.Blokken.TryGetValue(cur, out var bc)) locBlokken.Add(bc);
        var gewenst = new Dictionary<int, List<(bool Pos, string Waarom)>>();
        // de mogelijke volgende melders: de opgegeven, anders de bekende buren aan de kant waar de loc heen rijdt
        var naarLijst = volgende is int v ? new HashSet<int> { v } : _k.KantBuren(cur, r);
        var geleerd = _k.PolGrenzenLijst559.ToList();
        foreach (var naar in naarLijst)
        {
            // een geleerde scheiding (gelijk of tegengesteld); anders een gewone scheiding (gelijke polariteit), als beide blokken bekend zijn
            var g = geleerd.FirstOrDefault(x => (x.A == cur && x.B == naar) || (x.B == cur && x.A == naar));
            int bVan, bNaar; bool tegen;
            if (g.A > 0) { (bVan, bNaar) = g.A == cur ? (g.BlokA, g.BlokB) : (g.BlokB, g.BlokA); tegen = g.Tegen; }
            else if (_k.Blokken.TryGetValue(cur, out var b1) && _k.Blokken.TryGetValue(naar, out var b2)) { (bVan, bNaar) = (b1, b2); tegen = false; }
            else continue;
            if (locBlokken.Contains(bNaar) || bVan == bNaar) continue;
            if (!gewenst.TryGetValue(bNaar, out var l)) gewenst[bNaar] = l = new();
            l.Add((Pol559(bVan) ^ tegen, $"overgang {cur} -> {naar}{(tegen ? ", tegengesteld" : "")}"));
        }
        foreach (var (blok, l) in gewenst)
            if (l.Select(x => x.Pos).Distinct().Count() == 1) ZetPol559(blok, l[0].Pos, l[0].Waarom);
    }

    /// <summary>WAT: stuurt het rijcommando naar de blokken (zonder te wachten; Dinamo verwerkt ze één per 200 ms).</summary>
    private void StuurSnelheid(int stap, Richting r, IEnumerable<int> blokken)
    {
        _decoderVooruit = DecoderVooruit(r);
        _huidigeStap = stap;
        var lijst385 = blokken.ToList();
        if (_alleBlokken473 is { } per)
        {
            // BUG #473: de blokken van de loc krijgen het commando altijd (zoals gewoon rijden, en als eerste: bijv. kruipen vlak voor het stootjuk);
            // de andere blokken alleen als ze deze stap en richting nog niet hebben. Zo staat de hele baan op dezelfde rijstroom, zonder dat er bij elke
            // melder 12 commando's naar Dinamo gaan (2,4 s achterstand) of een stroompiek komt.
            int naarAndere = 0;
            foreach (var b in lijst385)
            {
                _hw.ZetLocSnelheid(_ins.LocAdres, stap, _decoderVooruit, b, _ins.LocStappen);
                per[b] = (stap, _decoderVooruit);
                if (stap > 0) _gestuurd.Add(b);
            }
            foreach (var b in AlleBlokken())
            {
                // alleen overslaan bij een nieuwe melder onderweg met dezelfde stap; bij het wegrijden altijd alle blokken (een loc die stilstaat op de grens
                // van twee blokken rijdt pas weg als beide blokken het commando krijgen, BUG #61)
                if (lijst385.Contains(b) || (_onderweg473 && per.TryGetValue(b, out var oud) && oud == (stap, _decoderVooruit))) continue;
                _hw.ZetLocSnelheid(_ins.LocAdres, stap, _decoderVooruit, b, _ins.LocStappen);
                per[b] = (stap, _decoderVooruit);
                if (stap > 0) _gestuurd.Add(b);
                naarAndere++;
            }
            if (stap > 0 && naarAndere > 1) _piek459 = _klok.Nu;   // BUG #459: rijstroom op (bijna) alle blokken tegelijk kan een stroompiek-melding geven
            string tekst473 = $"snelheid {stap} {r.Tekst()} naar alle blokken";
            if (tekst473 != _laatsteVoeding385) { _laatsteVoeding385 = tekst473; _log.Rijden($"  Rijstroom: {tekst473}."); }
            return;
        }
        // BUG #385 (Marco 08-11 09:31: "ik zie niet in de logfile welk blok van spanning voorzien wordt"): zoals module 1 in het logboek zetten naar welke blokken het rijcommando
        // gaat, alleen als dat verandert (anders bij elke herhaling dezelfde regel).
        string tekst385 = $"snelheid {stap} {r.Tekst()} naar blok {(lijst385.Count == AlleBlokken().Count() && lijst385.Count > 1 ? "alle (" + string.Join(", ", lijst385.OrderBy(x => x)) + ")" : string.Join(", ", lijst385.OrderBy(x => x)))}";
        if (tekst385 != _laatsteVoeding385) { _laatsteVoeding385 = tekst385; _log.Rijden($"  Rijstroom: {tekst385}."); }
        if (stap > 0 && lijst385.Count > 1 && lijst385.Count >= AlleBlokken().Count) _piek459 = _klok.Nu;   // BUG #459: stroompiek
        foreach (var b in lijst385)
        {
            _hw.ZetLocSnelheid(_ins.LocAdres, stap, _decoderVooruit, b, _ins.LocStappen);
            if (stap > 0) _gestuurd.Add(b);
        }
    }

    /// <summary>WAT: de loc stoppen. Snelheid 0 met voorrang naar de blokken waar de loc staat; zijn dat er veel of onbekend, dan houdt de Dinamo-noodstop
    /// (F-bit) de loc meteen vast tot alle stopcommando's verstuurd zijn. Daarna controleren dat er niets meer beweegt.</summary>
    private async Task Stop()
    {
        _hw.VerwijderWachtendeSnelheidscommandosVoor(_ins.LocAdres);
        var bezet = _monitor.Bezet.ToList();
        var blokken = BlokkenVoor(bezet);
        foreach (var b in _gestuurd) if (!blokken.Contains(b)) blokken.Add(b);
        bool hard = blokken.Count > 2;
        // BUG #473: bij rijstroom op alle blokken (treinlengte) krijgen alle blokken stop (zoals hierboven); daarna weet de verkenner niet meer wat elk
        // blok heeft, dus bij het wegrijden gaat het commando weer naar alle blokken. (Een zachte stop zonder Dinamo-noodstop liet in de simulatie een
        // lange loc nog doorrollen over de volgende melder.)
        _alleBlokken473?.Clear();
        for (int pas = 0; pas < 3; pas++)
        {
            if (hard) { _hw.Noodstop(); _negeerKortTot = _klok.Nu + TimeSpan.FromSeconds(4); }
            foreach (var b in blokken) _hw.ZetLocSnelheidUrgent(_ins.LocAdres, 0, _decoderVooruit, b, _ins.LocStappen);
            var eind = _klok.Nu + DinamoCyclus * blokken.Count + TimeSpan.FromMilliseconds(300);
            var volgendeF = _klok.Nu + TimeSpan.FromMilliseconds(400);
            while (_klok.Nu < eind)
            {
                await _klok.Wacht(TimeSpan.FromMilliseconds(100));
                if (hard && _klok.Nu >= volgendeF) { _hw.Noodstop(); volgendeF = _klok.Nu + TimeSpan.FromMilliseconds(400); _negeerKortTot = _klok.Nu + TimeSpan.FromSeconds(4); }
            }
            _gestuurd.Clear();
            _huidigeStap = 0;
            await _klok.Wacht(TimeSpan.FromMilliseconds(hard ? 1200 : 600));
            _monitor.Bijwerken();
            await _klok.Wacht(TimeSpan.FromMilliseconds(800));
            if (_monitor.Bijwerken().Count == 0 || Kortsluiting()) return;
            _log.Waarschuwing("Na het stoppen veranderden er nog melders: stop opnieuw, nu naar alle blokken.");
            blokken = AlleBlokken();
            hard = true;
        }
    }

    /// <summary>Stop zonder wachten (bij afbreken).</summary>
    private void NoodstopZonderWachten()
    {
        _hw.Noodstop();
        foreach (var b in BlokkenVoor(_monitor.Bezet, alles: true)) _hw.ZetLocSnelheidUrgent(_ins.LocAdres, 0, _decoderVooruit, b, _ins.LocStappen);
    }

    /// <summary>WAT: hoe lang de loc na het vrijkomen van de vorige melder nog doorrijdt (op kruipsnelheid) om te parkeren. Is bekend hoe lang hij alleen op
    /// deze melder staat, dan de helft daarvan (het midden); anders de instelling 'doorrijden na een melder'.</summary>
    private double Doorrij(int m)
    {
        if (_k.SoloTijd.TryGetValue(m, out var t) && t > 0) return Math.Clamp(t / 2, 0.4, 8);
        return Math.Max(0.5, _ins.StapDoorrijSeconden);
    }

    /// <summary>De stand die nu op de baan staat (Dinamo-commando's), als lijst van afbuigende adressen (met volgers).</summary>
    /// <summary>
    /// WAT (BUG #584, centrale stootjukbeveiliging): zit er na melder <paramref name="m"/> in richting <paramref name="h"/> een bekend stootjuk? Ja als daar
    /// minstens 2 keer echt "doodlopend" is gezien, of 1 keer met precies de huidige wisselstand. Nee als de rit nog een volgende melder verwacht en die stap
    /// (m -> volgende, in deze richting) echt gereden is met precies de huidige wisselstand.
    /// WAAROM (Marco 17-12: "je blijft tegen de stootjukken knallen"): de planning kon door verkeerde kennis telkens weer een rit voorbij een bekend
    /// stootjuk sturen (24, 153, 25, 29, 30). Deze controle zit in het rijden zelf, dus ook een planningsfout laat de loc niet meer tegen een bekend stootjuk
    /// rijden. In de simulatie met kopsporen (MARCO2_STOOTJUK=1) gemeten.
    /// </summary>
    private bool BekendStootjuk584(int m, Richting h, int volgende)
    {
        if (m <= 0 || Environment.GetEnvironmentVariable("ZONDER584") == "1") return false;
        var dood = _k.Stappen.Where(x => x.Melder == m && x.Richting == h && x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid).ToList();
        if (dood.Count == 0) return false;
        var stand = HuidigeStand();
        bool zelfdeStand = dood.Any(x => x.Stand.SequenceEqual(stand));
        if (dood.Sum(x => x.Aantal) < 2 && !zelfdeStand) return false;
        // WAT (BUG #685): is vanaf deze melder in deze richting al eens echt doorgereden (andere melder bereikt), dan loopt het spoor daar door en is een
        // 'doodlopend' met een andere wisselstand geen stootjuk voor élke stand: alleen blokkeren als precies deze stand doodlopend gaf.
        // WAAROM (simulatie stroomloos hartstuk, start 8): stilvallen op de Engelse wissel gaf twee keer "na 24 (vooruit) doodlopend"; daarna gold 24 vooruit
        // als bekend stootjuk, terwijl 24 -> 21 en 24 -> 8 al gereden waren. Alle taken via 24 faalden. Standaard UIT (MET685=1): op de voorbeeldbaan
        // ovaal gaf het een lus en "NIET af"; met #686 is het voor de Engelse wissel niet meer nodig.
        if (!zelfdeStand && Environment.GetEnvironmentVariable("MET685") == "1" && _k.Stappen.Any(x => x.Melder == m && x.Richting == h && x.Uitkomst > 0 && !x.Afgeleid)) return false;
        if (volgende > 0 && _k.Stappen.Any(x => x.Melder == m && x.Richting == h && x.Uitkomst == volgende && !x.Afgeleid && x.Stand.SequenceEqual(stand))) return false;
        return true;
    }

    /// <summary>BUG #586: melders die de monitor weer als echt ziet (de loc stond er alleen op), ook uit de spooklijst van de kennis halen.</summary>
    private void VerwerkHersteld586()
    {
        foreach (var m in _monitor.HaalHersteld586())
        {
            _k.Spookmelders.Remove(m);
            _log.Vondst($"Melder {m} is toch een echte melder: de loc stond er minstens 2 s alleen op. Hij telt weer mee (BUG #586, nog niet getest op de baan).");
        }
    }

    private List<int> HuidigeStand() => _k.Standen.Where(kv => kv.Value).Select(kv => kv.Key).OrderBy(a => a).ToList();
    private bool Fysiek(int a) => _k.Standen.TryGetValue(a, out var s) && s;

    // ================================================================ de rit zelf

    /// <summary>
    /// WAT: één rit: optrekken, melders volgen, op tijd naar kruipsnelheid, parkeren of stoppen. Legt alle gereden stappen vast. Bij kortsluiting wordt die
    /// meteen zelf opgelost (zie <see cref="HerstelKortsluiting"/>, met de wissels uit <see cref="RitOpdracht2.Herstel"/>) en gaat de loc netjes terug op de
    /// laatste melder vóór de kortsluiting staan.
    /// WAAROM: alle soorten ritten (navigeren, verkennen, proef, terug) gebruiken dezelfde regels; dat voorkomt dat het ene soort rit iets anders doet dan
    /// het andere (bij module 1 een bron van veel fouten).
    /// </summary>
    /// <summary>WAT: de werkwijze van Marco (09-11 17:23): bij verkennen na elke nieuwe melder meteen stoppen en daar de blokproef doen, dan pas verder.
    /// Met MARCO2_OUD=1 (alleen in de simulatie) de oude werkwijze, om te vergelijken. (Ook geprobeerd: de wisseltest over 1-2 secties en eerst alles bij de nieuwe sectie
    /// uitzoeken; dat maakte de simulatie veel slechter (11/23 melders of 113 min) en is daarom niet overgenomen.)</summary>
    internal static bool W3a => Environment.GetEnvironmentVariable("MARCO2_OUD") != "1";

    internal async Task<RitUitslag2> Rijd(RitOpdracht2 op)
    {
        var bekendVoor394 = _k.Melders.ToHashSet();
        var h = op.Richting;
        bool omgedraaidInRit = false;
        int draaiIndex = -1;
        var res = new RitUitslag2();
        _grens605 = null;   // BUG #605: alleen de grens van de laatste rit telt
        // BUG #432: de eerste rit nadat de loc gezocht moest worden: waar hij precies begon is onzeker, dus de eerste stap niet vastleggen.
        if (_startOnzeker432 && !op.NietVastleggen) { res.EersteStapOnzeker = true; _startOnzeker432 = false; }
        _monitor.Bijwerken();
        var bezet = new HashSet<int>(_monitor.Bezet);
        int start = _k.LocMelder;
        if (!bezet.Contains(start) && bezet.Count > 0) start = bezet.First();
        res.Reeks.Add(start);
        int startVia = _k.LocVia;
        bool startViaBezet601 = startVia > 0 && bezet.Contains(startVia);   // BUG #601: de loc staat bij de start op de grens met de vorige melder
        bool terug = h != _k.LocRichting && !op.ParkeerMeteen && startVia > 0;
        var stand = HuidigeStand();
        var verwacht = op.Verwacht.ToList();
        while (verwacht.Count > 0 && verwacht[0] == start) verwacht.RemoveAt(0);   // daar staat de loc al
        bool parkeren = op.ParkeerMeteen || (op.Verwacht.Count > 0 && verwacht.Count == 0 && !op.Verkennen && op.ExtraStappen == 0);
        DateTime? soloSinds = parkeren && bezet.Count == 1 ? _klok.Nu : null;
        // BUG #455: bij de sectiemeting rijdt de loc op de vaste meetstap in plaats van de verkensnelheid
        int verken = Math.Max(1, _meetStap455 ?? _ins.Verkensnelheid), kruip = Math.Max(1, Math.Min(_ins.Kruipsnelheid, verken));
        int snelheid = parkeren ? kruip : verken;
        var laatsteWijziging = _klok.Nu;
        var binnenTijd = _klok.Nu;
        DateTime? soloStart = null; int soloSnelheid = 0;
        int stilPogingen = 0;
        // BUG #459: een mogelijke stroompiek-melding die nog niet geteld is (zie PiekKandidaat459)
        int piekM = 0, piekVan = 0; DateTime piekTijd = default;
        // BUG #652: een onverwachte nieuwe melder die bezet werd terwijl de loc nog op zijn melder stond, wacht op bevestiging (zie hieronder)
        int knipM = 0; DateTime knipTijd = default;
        // (de wachtende bevestiging gaf in de simulatie met vuil spoor valse wissels: standaard uit, MET652B=1 = aan; zie de buurregel van #652 in Binnen)
        bool Uit652() => Environment.GetEnvironmentVariable("MET652B") != "1";

        // Een nieuwe melder is bezet geworden: vastleggen, vergelijken met wat verwacht werd, en beslissen of de loc hier gaat parkeren.
        void Binnen(int n, DateTime tijd)
        {
            // WAT: wordt de melder waar de loc al op staat opnieuw bezet (even vrij en weer bezet), dan is dat geen nieuwe stap.
            // WAAROM (BUG #416, Marco 14-11 10:35): op de sectiescheiding 4/129 meldde melder 4 zich twee keer ("129, 4, 4"); dat werd de stap "4 -> 4", en
            // daaruit volgde de valse vondst "wissel 3 na melder 4: rechtdoor -> melder 4, afbuigend -> melder 129" (wissel 3 bestaat op de baan niet).
            if (res.Reeks.Count > 0 && res.Reeks[^1] == n) return;
            // WAT (BUG #601): stond de loc bij het begin van de rit op de grens met de melder waar hij vandaan kwam (startVia ook bezet), en rijdt hij nu
            // van die melder af, dan is het opnieuw bezet worden van startVia het knipperen bij het wegrijden: geen nieuwe melder, niet in de rit opnemen.
            // WAAROM (log Marco 20-12 08:58-09:01): na elke blokproef ("terug na blokproef") knipperde de vorige melder (14 vrij/bezet/vrij). Die telde als
            // nieuwe melder, de rit stopte daardoor niet op melder 13 maar reed door naar 5, en 14 werd als 'via' onthouden. Melders 5 en 16 werden zo
            // overgeslagen en daarna klopte de 'via' steeds niet.
            // WAT (BUG #652): de eerste nieuwe melder van een rit is een bekende buur van de startmelder AAN DE ANDERE KANT (achter de loc, de loc rijdt er
            // juist vandaan): dan is het knipperen (wielen op de grens, of een melder die de loc nog net raakte), geen stap. WAAROM (log Marco 24-12 14:19:53):
            // melder 4 was 0,4 s bezet bij de rit 129 -> 14 achteruit; 4 ligt aan de andere kant van 129. Dat werd de stap "129 -> 4 -> 14", die later de echte
            // stap 11 -> 4 -> 129 blokkeerde (#422) en tot een eindeloze lus leidde. ZONDER652=1 = uit.
            if (Environment.GetEnvironmentVariable("ZONDER652") != "1" && res.Reeks.Count == 1 && n != startVia
                && _k.Stappen.Any(x => !x.Afgeleid && x.Uitkomst > 0 && ((x.Melder == res.Reeks[0] && x.Richting == h.Om() && x.Uitkomst == n) || (x.Melder == n && x.Richting == h && x.Uitkomst == res.Reeks[0])))
                && !_k.KeerlusBewezen559
                && !_k.Stappen.Any(x => !x.Afgeleid && ((x.Melder == res.Reeks[0] && x.Richting == h && x.Uitkomst == n) || (x.Melder == n && x.Richting == h.Om() && x.Uitkomst == res.Reeks[0]))))
            {
                _log.Info($"Melder {n} ligt achter de loc (aan de andere kant van melder {res.Reeks[0]}, de loc rijdt {h.Tekst()} er vandaan): knipperen, telt niet als nieuwe melder (BUG #652, nog niet getest op de baan).");
                return;
            }
            if (Environment.GetEnvironmentVariable("ZONDER601") != "1" && res.Reeks.Count == 1 && n == startVia && h == _k.LocRichting
                && (startViaBezet601 || (Environment.GetEnvironmentVariable("ZONDER625") != "1" && (tijd - binnenTijd).TotalSeconds < 3)))
                // BUG #625 (log Marco 22-12 07:50:33): na de blokproef voor 8 was melder 17 bij de start al vrij en knipperde 1,0 s later nog één keer bezet;
                // dat werd niet herkend (alleen 'bij de start bezet' telde). Nu telt ook: de vorige melder binnen 3 s na de start opnieuw bezet.
            {
                _log.Info($"Melder {n} (waar de loc vandaan kwam) knippert bij het wegrijden; telt niet als nieuwe melder (BUG #601, nog niet getest op de baan).");
                return;
            }
            // BUG #585: de langste gemeten tijd van melder tot melder (tijd x snelheid, een maat voor de lengte), alleen tussen twee melders die de loc
            // allebei rijdend binnenkwam (niet vanuit stilstand)
            if (res.Reeks.Count >= 2 && snelheid > 0)
            {
                double stuk = (tijd - binnenTijd).TotalSeconds * snelheid;
                if (stuk > _k.LangsteStuk585) _k.LangsteStuk585 = stuk;
                _k.StukMetingen585++;
            }
            if (soloStart is DateTime ss && soloSnelheid > 0 && res.Reeks.Count >= 2)
            {
                // hoe lang stond de loc alleen op de vorige melder? (om later netjes in het midden te parkeren)
                double t = (tijd - ss).TotalSeconds * soloSnelheid / kruip;
                int vorige = res.Reeks[^1];
                _k.SoloTijd[vorige] = _k.SoloTijd.TryGetValue(vorige, out var oud) && oud > 0 ? (oud + t) / 2 : t;
            }
            soloStart = null;
            soloSinds = null;   // het doorrijstuk telt pas vanaf het moment dat de loc alleen op de NIEUWE melder staat
            // Rijdt de loc andersom dan gedacht? Komt hij melder n binnen vanaf de kant waar volgens de kaart juist de andere richting heen gaat, dan is de
            // loc omgedraaid (keerlus, of met de hand andersom neergezet): vanaf nu geldt decoder 'vooruit' als de andere kaartrichting.
            int vorigeM = res.Reeks[^1];
            bool tegen = _k.Stappen.Any(x => !x.Terug && x.Melder == n && x.Richting == h && x.Uitkomst == vorigeM)
                         || _k.Stappen.Any(x => !x.Terug && x.Melder == vorigeM && x.Richting == h.Om() && x.Uitkomst == n);
            // BUG #379 (Marco 04-11 10:17-10:20): de route 4 -> 11 -> 12 werd achteruit gereden; daarna reed de proef vooruit van 12 naar 11, precies zoals de planning dacht
            // (die stap was bekend uit een terugrit). Omdat terugritten hier niet meetelden, zag de verkenner een "omgedraaide loc" en draaide alle richtingen om; drie keer heen en
            // weer, tot de taak werd overgeslagen. Een stap die al eens zo gereden is (ook als terugrit), bevestigt de richting.
            bool mee = _k.Stappen.Any(x => x.Melder == vorigeM && x.Richting == h && x.Uitkomst == n);
            // BUG #386 (Marco 08-11 10:01: "je blijft maar problemen rapporteren met de rijrichting"; log 09:49-09:56): elke keer was het de EERSTE melder van een rit, direct na
            // een kortsluitherstel, "netjes op één melder"-kruipen of 30 s stilstaan. Dan staat de loc op een grens en is niet zeker op welke melder hij echt begon; de afwijkende
            // eerste melder zegt dan niets over de rijrichting. Alleen een stap tussen twee melders die de loc in DEZE rit zelf bereikte, telt nog als bewijs van een omgedraaide loc.
            if (tegen && !mee && res.Reeks.Count == 1)
            {
                res.EersteStapOnzeker = true;
                _log.Info($"Melder {n} paste niet bij de rijrichting vanaf melder {vorigeM}; de loc stond waarschijnlijk niet (alleen) op melder {vorigeM}. Rijrichting blijft zoals hij was; deze stap wordt niet vastgelegd (BUG #386, nog niet getest op de baan).");
                tegen = false;
            }
            // WAT (BUG #581): de kaartrichting alleen spiegelen ("keerlus gereden") als de loc in deze rit al minstens twee melders na elkaar netjes gereden
            // heeft. Anders is de tegenstrijdige melder meestal een knipperende of gemiste melder bij de start van de rit. WAAROM (log 17-12 10:29, 11:21 en
            // 11:37): drie keer "keerlus gereden" op de tweede melder van een rit (32 -> 17, 154 -> 24, 24 -> 31); daarna reed de loc met omgedraaide richting
            // de verkeerde kant op, tegen het stootjuk bij 24, en volgde een kortsluiting die niet zelf op te lossen was.
            if (tegen && !mee && _k.KeerlusBewezen559 && res.Reeks.Count < 3 && Environment.GetEnvironmentVariable("ZONDER581") != "1")
            {
                _log.Info($"Melder {n} na melder {vorigeM} past niet bij de rijrichting; te vroeg in de rit om een keerlus aan te nemen: de rit stopt hier, de richting blijft (BUG #581, nog niet getest op de baan).");
                res.NietVastleggenVanaf ??= res.Reeks.Count;
                omgedraaidInRit = true;
                tegen = false;
            }
            if (tegen && !mee && _k.KeerlusBewezen559)
            {
                // WAT (BUG #559): is er een polariteits-scheiding met tegengestelde blokken gevonden, dan heeft deze baan een keerdriehoek of keerlus. Dan kan
                // de loc na een rondje echt andersom over de baan rijden: de kaartrichting wordt vanaf hier gespiegeld (zoals vóór #422).
                // WAAROM: #422 ging uit van de Miniworld-baan (geen keerlus, Marco 17-11). Op Marco's tweede testbaan zit wel een keerdriehoek (16-12); daar
                // stopte elke rit door de driehoek anders met "past niet bij de rijrichting".
                _k.Omgedraaid = !_k.Omgedraaid;
                h = h.Om();
                _log.Vondst($"Keerdriehoek/keerlus gereden: van melder {vorigeM} naar {n} is volgens de kaart {h.Tekst()}. De loc rijdt door in dezelfde decoderrichting; de kaartrichting wordt vanaf nu gespiegeld (BUG #559, nog niet getest op de baan).");
                omgedraaidInRit = true;
                draaiIndex = res.Reeks.Count;   // index die n zo krijgt
                tegen = false;
            }
            // WAT (BUG #655): spreekt de kaart deze stap tegen, maar zag de loc hem nu al vaker dan de tegenstrijdige waarneming(en) ooit gezien zijn, dan
            // was die oude waarneming fout (bijvoorbeeld een melder die 0,4 s knipperde) en wordt hij vergeten: de kaart herstelt zichzelf.
            // WAAROM (Marco 24-12 14:58-15:01, "je zit weer in een loop"): om 14:19 knipperde melder 4 even bij de rit 129 -> 14; dat werd de stap "129 -> 4 -> 14".
            // Daarna weigerde #422 elke keer de echte stap 11 -> 4 -> 129, en de taak "na de kortsluitproef: 11 -> 4 met wissel 9 afbuigend" herhaalde zich
            // eindeloos (elke 34 s dezelfde rit).
            if (tegen && !mee && Environment.GetEnvironmentVariable("ZONDER655") != "1")
            {
                var oud655 = _k.Stappen.Where(x => !x.Terug && ((x.Melder == n && x.Richting == h && x.Uitkomst == vorigeM) || (x.Melder == vorigeM && x.Richting == h.Om() && x.Uitkomst == n))).ToList();
                string sl655 = $"{vorigeM}|{n}|{h}";
                int nu655 = _k.Tegen655[sl655] = _k.Tegen655.GetValueOrDefault(sl655) + 1;
                int oudAantal = oud655.Sum(x => Math.Max(1, x.Aantal));
                if (oud655.Count > 0 && nu655 >= 2 && nu655 > oudAantal)
                {
                    foreach (var x in oud655) _k.Stappen.Remove(x);
                    _k.Tegen655.Remove(sl655);
                    _log.Vondst($"De stap {vorigeM} -> {n} ({h.Tekst()}) is nu {nu655} keer gezien; de tegenstrijdige waarneming{(oud655.Count > 1 ? "en" : "")} ({string.Join("; ", oud655)}, samen {oudAantal}x) was fout en wordt vergeten (BUG #655, nog niet getest op de baan).");
                    tegen = false;
                }
            }
            if (tegen && !mee)
            {
                // WAT: de loc kwam melder n binnen vanaf de kant waar volgens de kaart de andere richting heen gaat. De rit stopt hier en deze stap (en wat
                // erna komt) wordt niet vastgelegd; de kaartrichting blijft zoals hij was.
                // WAAROM (BUG #422, Marco 17-11 08:15: "er zit geen keerlus in de baan"; ook #390: "de loc zelf draait nooit om"): vroeger werd hier de kaartrichting
                // gespiegeld ("keerlus gereden"). Zonder keerlus kan dat niet kloppen: dan was de plek van de loc of een eerdere waarneming fout (bijv. een gemiste
                // melder). In de simulatie met ruis gaf het spiegelen tientallen verkeerde ritten na elkaar.
                _log.Waarschuwing($"Melder {n} na melder {vorigeM} past niet bij de rijrichting ({h.Tekst()}) in de kaart. Er is geen keerlus, dus de loc is niet omgedraaid: de rit stopt hier en deze stap wordt niet vastgelegd (BUG #422, nog niet getest op de baan).");
                res.NietVastleggenVanaf ??= res.Reeks.Count;   // index die n zo krijgt
                omgedraaidInRit = true;   // zelfde afhandeling: afwijking, loc parkeren
            }
            double naSec = (tijd - binnenTijd).TotalSeconds;
            res.Seconden.Add(naSec * snelheid / verken);
            binnenTijd = tijd;
            res.Reeks.Add(n);
            // BUG #384 (Marco 08-11 09:29): net als in module 1 elke nieuwe melder in het logboek, met blok en tijd sinds de vorige melder.
            int? blok384 = _status.Kaart.Melders.FirstOrDefault(x => x.Nummer == n)?.DinamoBlok;
            _log.Rijden($"  melder {n}{(blok384 is int b384 ? $" (blok {b384})" : "")} bezet (na {naSec:0.0} s)");
            // BUG #384: ook het melderschema meteen laten zien wat er gereden wordt (de kaart wordt na de rit weer netjes uit de kennis opgebouwd).
            try
            {
                var kaart384 = _status.Kaart;
                kaart384.Melder(n);
                if (res.Reeks.Count >= 2 && res.Reeks[^2] > 0)
                    kaart384.RegistreerOvergang(res.Reeks[^2], n, h, new Configuratie(_k.Standen.Where(kv => kv.Value).Select(kv => kv.Key).ToArray()), null);
                if (_klok.Nu - _laatsteLiveBewaard > TimeSpan.FromSeconds(5))
                {
                    _laatsteLiveBewaard = _klok.Nu;
                    kaart384.Bijgewerkt = _klok.Nu;
                    Bewaren?.Invoke(_status);
                }
            }
            catch (Exception ex) { _log.Waarschuwing($"Kaart tijdens de rit bijwerken mislukte: {ex.Message}"); }
            if (omgedraaidInRit) { res.AfwijkingIndex ??= res.Reeks.Count - 1; parkeren = true; }
            int idx = res.Reeks.Count - 2;   // index in 'verwacht'
            if (idx < verwacht.Count)
            {
                if (n != verwacht[idx])
                {
                    res.AfwijkingIndex ??= res.Reeks.Count - 1;
                    _log.Rijden($"Melder {n} bezet, verwacht was melder {verwacht[idx]}.");
                    if (op.StopBijAfwijking) parkeren = true;
                }
                else if (idx == verwacht.Count - 1 && !op.Verkennen && op.ExtraStappen == 0) parkeren = true;
            }
            else
            {
                int extra = idx - verwacht.Count + 1;
                if (op.ExtraStappen > 0 && extra >= op.ExtraStappen) parkeren = true;
                if (op.Rondrit591) { if (n == start || LusGesloten(res.Reeks) || res.Reeks.Take(res.Reeks.Count - 1).Contains(n)) parkeren = true; }
                else if (op.Verkennen && (_k.Voorspel(res.Reeks[^2], n, h, Fysiek) is not null || LusGesloten(res.Reeks))) parkeren = true;
                // BUG #394 (werkwijze van Marco, 09-11 17:23): bij verkennen stoppen op de eerste nieuwe melder (of een melder waarvan het blok nog onbekend is). Daar volgt
                // meteen de blokproef (begin van de takenlus); daarna rijdt de verkenning verder.
                if (op.Verkennen && !op.Rondrit591 && W3a && (!bekendVoor394.Contains(n) || (_hw.LocCommandoVereistBlok && !_k.Blokken.ContainsKey(n)))) parkeren = true;
                if (!op.Verkennen && op.ExtraStappen == 0) parkeren = true;
            }
            if (res.Reeks.Count > op.Max) parkeren = true;
            if (!parkeren && BekendStootjuk584(n, h, idx + 1 < verwacht.Count ? verwacht[idx + 1] : 0))
            {
                _log.Rijden($"Na melder {n} ({h.Tekst()}) zit een bekend stootjuk: de loc parkeert hier en rijdt niet verder (BUG #584).");
                parkeren = true;
            }
            if (parkeren) snelheid = kruip;
            // BUG #559: polariteit van het blok voorbij een geleerde scheiding op tijd goed zetten
            PolVoorOvergang559(n, idx + 1 >= 0 && idx + 1 < verwacht.Count ? verwacht[idx + 1] : null, h);
            // rijstroom ook naar het blok van de nieuwe melder (anders blijft de loc op de blokgrens staan)
            _onderweg473 = true;
            StuurSnelheid(snelheid, h, BlokkenVoor(new[] { n }.Concat(bezet)));
            _onderweg473 = false;
            res.Binnen455.Add((tijd, snelheid));   // BUG #455
        }

        _log.Rijden($"Rit {(op.Reden.Length > 0 ? "(" + op.Reden + ") " : "")}{h.Tekst()} vanaf melder {start}" + (verwacht.Count > 0 ? $", verwacht: {string.Join(", ", verwacht)}" : "") +
                    (op.Verkennen ? ", daarna verkennen" : "") + (op.ExtraStappen > 0 ? $", daarna {op.ExtraStappen} onbekende stap(pen)" : "") + $" (wissels afbuigend: {(stand.Count == 0 ? "geen" : string.Join(",", stand))}).");
        if (!op.NietVastleggen) _k.Ritten++;
        NormaliseerPol564(start);
        PolVoorOvergang559(start, verwacht.Count > 0 ? verwacht[0] : null, h);   // BUG #559
        StuurSnelheid(snelheid, h, BlokkenVoor(bezet, op.AlleBlokken));
        res.Binnen455.Add((_klok.Nu, snelheid));   // BUG #455: de start (index 0 in Reeks)
        // staat de loc al op de grens met de eerste verwachte melder, dan telt die als binnengekomen
        if (verwacht.Count > 0 && bezet.Contains(verwacht[0])) Binnen(verwacht[0], _klok.Nu);
        // WAT (BUG #634): staat de loc bij de start ook nog op een andere melder die niet de vorige melder is en ook niet de verwachte volgende (de loc stond
        // op een grens die de rit niet kende), dan is de eerste stap van deze rit onzeker en wordt hij niet vastgelegd: die andere melder wordt niet opnieuw
        // 'bezet' gemeld als de loc erdoor rijdt. WAAROM (log Marco 22-12 16:51:04-16:51:46): na een kortsluitpiek stond de loc op 129 en 10; de terugrit
        // verwachtte 9 en reed 129 -> 10 -> 9, maar melder 10 was al bezet en werd dus niet gezien. Zo kwam de valse overgang 129 -> 9 (achteruit) in de
        // kaart, en daardoor bleven alle adressen 'nog niet getest op 9>129' (het rapport van 23-12 08:16 gaf 0 adressen zonder effect).
        if (Environment.GetEnvironmentVariable("ZONDER634") != "1" && !op.NietVastleggen && res.Reeks.Count == 1
            && bezet.Any(y => y != start && y != startVia && (verwacht.Count == 0 || y != verwacht[0]) && !_k.Spookmelders.Contains(y)))
        {
            res.EersteStapOnzeker = true;
            _log.Info($"Bij de start staat de loc ook op melder {string.Join(", ", bezet.Where(y => y != start && y != startVia))} (niet verwacht): de eerste stap van deze rit wordt niet vastgelegd (BUG #634, nog niet getest op de baan).");
        }

        // BUG #584: start de rit op een melder waarna in deze richting een bekend stootjuk zit (en de rit verwacht daar niets voorbij), dan alleen parkeren
        if (!parkeren && res.Reeks.Count == 1 && BekendStootjuk584(res.Reeks[0], h, verwacht.Count > 0 ? verwacht[0] : 0))
        {
            _log.Rijden($"Na melder {res.Reeks[0]} ({h.Tekst()}) zit een bekend stootjuk: de loc rijdt die kant niet op, alleen netjes parkeren (BUG #584).");
            parkeren = true; snelheid = kruip;
        }
        var opLaatste585 = _klok.Nu;
        int piek631 = 0, piekMelder631 = -1;   // BUG #631: aantal korte kortsluitpieken in deze rit waarna de loc verder reed, en waar de laatste was
        RitEinde2? einde = null;
        while (einde is null)
        {
            await _klok.Wacht(Poll);
            if (_token.IsCancellationRequested) { NoodstopZonderWachten(); _token.ThrowIfCancellationRequested(); }
            if (_gepauzeerd)
            {
                res.Gepauzeerd455 = true;
                await Stop();
                while (_gepauzeerd) { _token.ThrowIfCancellationRequested(); await _klok.Wacht(TimeSpan.FromMilliseconds(200)); }
                StuurSnelheid(snelheid, h, BlokkenVoor(_monitor.Bezet, op.AlleBlokken));
                laatsteWijziging = _klok.Nu;
            }
            if (Kortsluiting())
            {
                // BUG #640: kandidaat = de laatste melder als die net (hoogstens 2,5 s) bezet werd, nog onbekend is en de loc er nooit alleen op stond
                int kand640 = Environment.GetEnvironmentVariable("ZONDER640") != "1" && res.Reeks.Count >= 2 && res.NietVastleggenVanaf is null && _hw.LocCommandoVereistBlok
                    && !_k.Blokken.ContainsKey(res.Reeks[^1]) && !_k.Echt.Contains(res.Reeks[^1]) && (_klok.Nu - binnenTijd).TotalSeconds <= 2.5 ? res.Reeks[^1] : 0;
                // WAT (BUG #631): eerst kijken of het een korte kortsluitpiek is: de loc stopt, en verdwijnt de kortsluiting binnen 5 s vanzelf (zonder dat er
                // een wissel omgaat) en komt hij daarna 6 s lang niet terug, dan was het geen echte kortsluiting en rijdt de loc gewoon verder (één keer per rit).
                // WAAROM (hardwarelog Marco 22-12 15:42:14 en 15:50:51): bij 14 -> 129 en 129 -> 4 meldde Dinamo kortsluiting in blok 9, na 0,8-1,0 s vanzelf weg
                // en daarna niet terug. De verkenner legde 'kortsluiting' vast; bij herhalen kwam er gewoon een melder, en de proeven daarna (13 -> 14, en de
                // 'combinatie' bij 129 -> 4) kostten samen zo'n 9 minuten. Een echte kortsluiting blijft staan (08:58:53: 4 minuten) of komt binnen een paar
                // seconden terug (Dinamo probeert het blok opnieuw, 07:53:28 -> 07:53:34), en komt anders terug zodra de loc weer rijstroom krijgt.
                // (hoogstens 3 keer per rit, en niet twee keer op dezelfde melder: daar is het dan een echte kortsluiting die bij stilstand even wegvalt)
                int hier631 = res.Reeks.Count > 0 ? res.Reeks[^1] : 0;
                if (Environment.GetEnvironmentVariable("ZONDER631") != "1" && piek631 < 3 && hier631 != piekMelder631 && await KortsluitPiek631(hier631, h))
                {
                    piek631++; piekMelder631 = hier631;
                    // WAT (BUG #640): was het een kortsluitpiek en kwam de loc er vlak voor op een nog onbekende melder, dan worden de stap naar die melder en de
                    // rest van deze rit niet vastgelegd: zo'n melder flikkert vaak alleen mee met de piek. Alleen bij een piek (niet bij een echte kortsluiting),
                    // want bij het begin van een verkenning is elke nieuwe melder onbekend. WAAROM (log Marco 23-12 08:41 en 13:31, 22-12 15:50): bij elke piek op
                    // de blokgrens 9/2 werden melders 138 en 137 (bestaan niet) even bezet; om 08:41 kwam zo "129 -> 4 -> 138 -> 11" in de kaart en stond 138 als
                    // 24e melder (blok onbekend) in het rapport. Een echte melder wordt in een volgende rit gewoon gevonden.
                    if (kand640 > 0 && res.Reeks.Count >= 2 && res.Reeks[^1] == kand640)
                    {
                        res.NietVastleggenVanaf = res.Reeks.Count - 1;
                        _log.Info($"Melder {kand640} werd bezet vlak voor de kortsluitpiek en is nog onbekend: vanaf de stap {res.Reeks[^2]} -> {kand640} wordt deze rit niet vastgelegd (BUG #640, nog niet getest op de baan).");
                    }
                    res.Gepauzeerd455 = true;   // de loc stond even stil: niet gebruiken voor sectielengtes
                    // Het stoppen (Stop) leest de melderwijzigingen al uit; een melder waar de loc in die tijd op kwam (vaak precies de nieuwe melder achter de
                    // blokgrens) zou anders gemist worden (simulatie: 5 -> 16, piek op de grens, daarna "5, 15"). Daarom de rit bijwerken met wat nu bezet is.
                    if (Environment.GetEnvironmentVariable("ZONDER631C") != "1")
                    {
                        var nu631 = _monitor.Bezet.ToList();
                        foreach (var m631 in bezet.Where(x => !nu631.Contains(x)).ToList()) bezet.Remove(m631);
                        foreach (var m631 in nu631.Where(x => !bezet.Contains(x)).ToList())
                        {
                            bezet.Add(m631);
                            if (res.Reeks.Count >= 2 && m631 == res.Reeks[^2]) continue;
                            if (res.Reeks.Contains(m631)) continue;
                            Binnen(m631, _klok.Nu);
                        }
                    }
                    StuurSnelheid(snelheid, h, BlokkenVoor(_monitor.Bezet, op.AlleBlokken));
                    laatsteWijziging = _klok.Nu;
                    continue;
                }
                // BUG #459: kortsluiting terwijl een nieuwe melder nog op bevestiging wachtte: dan stond de loc echt op de grens (zoals 4/129 in de simulatie,
                // start 17); de melder telt dus gewoon mee en de kortsluiting wordt als gewoonlijk afgehandeld.
                if (piekM > 0) { int k459 = piekM; piekM = 0; if (bezet.Add(k459)) Binnen(k459, piekTijd); }
                einde = RitEinde2.Kortsluiting; break;
            }
            var wijzigingen586 = _monitor.Bijwerken();
            VerwerkHersteld586();
            foreach (var w in wijzigingen586.OrderBy(x => x.Tijd))
            {
                // WAT (BUG #580): alleen een echte verandering telt als "de loc beweegt": een nieuwe melder, of een melder achter de loc die vrij komt.
                // Gaat de melder waar de loc nu op staat steeds bezet/vrij (slecht contact, de loc staat met de wielen op de rand vlak voor een stootjuk),
                // dan is dat geen beweging. WAAROM (Marco 17-12 11:4x: "de loc beweegt helemaal niet, hij staat stil voor een stootjuk" en "je meldt dat
                // bezetmelders veranderen terwijl de loc niet beweegt"; hardwarelog 11:37: melder 24 elke halve seconde bezet/vrij): door dat knipperen
                // begon de stilstand-teller steeds opnieuw, dus bleef de rijstroom aan en duwde de loc tegen het stootjuk.
                bool knipper580 = Environment.GetEnvironmentVariable("ZONDER580") != "1" && res.Reeks.Count > 0 && w.Melder == res.Reeks[^1];
                if (!knipper580) laatsteWijziging = _klok.Nu;
                if (w.Bezet)
                {
                    // BUG #459: kan dit een stroompiek-melding zijn, dan pas meetellen als de loc de melder waar hij op staat verlaat
                    if (piekM == 0 && !bezet.Contains(w.Melder) && res.Reeks.Count > 0 && bezet.Contains(res.Reeks[^1]) && PiekKandidaat459(w.Melder, w.Tijd))
                    {
                        piekM = w.Melder; piekVan = res.Reeks[^1]; piekTijd = w.Tijd;
                        continue;
                    }
                    if (piekM > 0 && w.Melder != piekM)
                    {
                        // de loc kwam op een andere melder: de kandidaat was het niet
                        VerwerpPiek459(piekM, piekVan, $"de loc reed van melder {piekVan} naar melder {w.Melder}");
                        piekM = 0;
                    }
                    // WAT (BUG #652): een nieuwe, NIET verwachte melder die bezet wordt terwijl de loc nog op zijn melder staat, telt pas als hij langer dan
                    // 1,2 s bezet blijft, de loc zijn melder verlaat of er nog een nieuwe melder komt. Gaat hij binnen 1,2 s weer vrij, dan was het knipperen
                    // (de loc is korter dan een melder, dus bij een echte doorgang komt eerst de vorige melder vrij).
                    // WAAROM (log Marco 24-12 14:19:53): melder 4 was 0,4 s bezet bij de rit 129 -> 14; dat werd de stap "129 -> 4 -> 14". Die valse stap
                    // blokkeerde daarna de echte stap 11 -> 4 -> 129 (#422) en gaf om 14:58 een eindeloze lus.
                    if (knipM > 0 && w.Melder != knipM)
                    {
                        int k652 = knipM; knipM = 0;
                        if (bezet.Add(k652)) Binnen(k652, knipTijd);   // er komt nog een melder: de vorige was echt
                    }
                    if (!Uit652() && knipM == 0 && !bezet.Contains(w.Melder) && res.Reeks.Count > 0 && bezet.Contains(res.Reeks[^1])
                        && !(res.Reeks.Count >= 2 && w.Melder == res.Reeks[^2])
                        && !(res.Reeks.Count - 1 < verwacht.Count && verwacht[res.Reeks.Count - 1] == w.Melder))
                    {
                        knipM = w.Melder; knipTijd = w.Tijd;
                        continue;
                    }
                    if (!bezet.Add(w.Melder)) continue;
                    if (res.Reeks.Count >= 2 && w.Melder == res.Reeks[^2]) continue;   // even terug op de melder waar de loc net vandaan kwam (flikkering of uitrollen)
                    Binnen(w.Melder, w.Tijd);
                }
                else
                {
                    if (piekM > 0 && w.Melder == piekM)
                    {
                        // weer vrij voordat de loc van zijn melder af was: geen loc
                        VerwerpPiek459(piekM, piekVan, $"hij was weer vrij terwijl de loc nog op melder {piekVan} stond");
                        piekM = 0;
                        continue;
                    }
                    if (piekM > 0 && w.Melder == piekVan)
                    {
                        // de loc verliet zijn melder: de kandidaat was echt de volgende melder
                        int echt459 = piekM; piekM = 0;
                        if (bezet.Add(echt459)) Binnen(echt459, piekTijd);
                    }
                    if (knipM > 0 && w.Melder == knipM)
                    {
                        knipM = 0;
                        if ((w.Tijd - knipTijd).TotalSeconds < 1.2)
                        {
                            _log.Info($"Melder {w.Melder} was maar {(w.Tijd - knipTijd).TotalSeconds:0.0} s bezet terwijl de loc op melder {res.Reeks[^1]} bleef: knipperen, telt niet als nieuwe melder (BUG #652, nog niet getest op de baan).");
                            continue;
                        }
                        bezet.Add(w.Melder); Binnen(w.Melder, knipTijd);
                    }
                    else if (knipM > 0 && res.Reeks.Count > 0 && w.Melder == res.Reeks[^1])
                    {
                        int k652 = knipM; knipM = 0;
                        if (bezet.Add(k652)) Binnen(k652, knipTijd);   // de loc verlaat zijn melder: de nieuwe melder is echt
                    }
                    bezet.Remove(w.Melder);
                    res.Vrij471.Add((w.Melder, w.Tijd));   // BUG #471
                    if (bezet.Count == 1 && bezet.Contains(res.Reeks[^1]))
                    {
                        if (parkeren) soloSinds ??= _klok.Nu;
                        soloStart = _klok.Nu; soloSnelheid = snelheid;
                    }
                }
            }
            if (piekM > 0 && _klok.Nu - piekTijd > PiekWacht459)
            {
                VerwerpPiek459(piekM, piekVan, $"de loc bleef op melder {piekVan} staan");
                piekM = 0;
                laatsteWijziging = _klok.Nu;
            }
            if (knipM > 0 && (_klok.Nu - knipTijd).TotalSeconds >= 1.2)
            {
                int k652 = knipM; knipM = 0;
                if (bezet.Add(k652)) Binnen(k652, knipTijd);   // BUG #652: lang genoeg bezet: echt
                laatsteWijziging = _klok.Nu;
            }
            if (parkeren && soloSinds is null && bezet.Count == 1 && bezet.Contains(res.Reeks[^1])) soloSinds = _klok.Nu;
            // (BUG #459: niet parkeren zolang een nieuwe melder nog op bevestiging wacht; de loc kan op de grens staan, zoals 4/129 vlak voor een kortsluiting)
            if (parkeren && piekM == 0 && soloSinds is DateTime s0 && bezet.Count == 1 && (_klok.Nu - s0).TotalSeconds >= Doorrij(res.Reeks[^1]))
            {
                einde = res.AfwijkingIndex is null ? RitEinde2.Geparkeerd : RitEinde2.Afwijking;
                break;
            }
            if (res.Reeks.Count > 0 && bezet.Contains(res.Reeks[^1])) opLaatste585 = _klok.Nu;   // BUG #585b
            // ---- staat de loc stil?
            double grens = parkeren ? 12 : Math.Max(10, _ins.MaxSecondenTussenMelders);
            // WAT (BUG #585, zoals de slimme wachttijd van module 1): zijn er al genoeg melders gemeten, dan wacht de loc niet 30 s maar 3x zo lang als het
            // langste gemeten stuk bij deze snelheid duurt (minimaal MinSecondenTussenMelders). WAAROM: bij een nog onbekend stootjuk duwde de loc 30 s
            // ertegen voordat "doodlopend" werd vastgesteld (simulatie kopsporen: 5 stootjukken, samen 212 s duwen).
            if (!parkeren && _ins.SlimmeTimeout && Environment.GetEnvironmentVariable("ZONDER585") != "1" && _k.SoloTijd.Count(kv => kv.Value > 0) >= 5 && snelheid > 0)
            {
                double langste585 = _k.SoloTijd.Values.Where(x => x > 0).Max() * kruip / snelheid;
                grens = Math.Min(grens, Math.Max(_ins.MinSecondenTussenMelders, 3 * langste585 + 4));
            }
            // BUG #585b: staat de loc nog op de laatste melder (die is net nog bezet gezien), dan hoeft er niet langer gewacht te worden dan 1,5x de langste
            // gemeten tijd van melder tot melder (bij deze snelheid) + 3 s: rijdt hij er dan nog niet af, dan staat hij ergens tegenaan (stootjuk). Rijdt de
            // loc van de melder af (een stuk zonder melder), dan geldt weer de gewone wachttijd.
            // (BUG #596: al vanaf de eerste gemeten overgang in plaats van pas na drie; kopsporenbaan start 26: het eerste stootjuk kwam na twee metingen en
            // de loc duwde 30 s + 17 s; totaal duwen 120 -> 97 s, andere simulaties gelijk. ZONDER596=1 = oud)
            if (!parkeren && Environment.GetEnvironmentVariable("ZONDER585") != "1" && res.Reeks.Count > 0 && snelheid > 0 && (_klok.Nu - opLaatste585).TotalSeconds < 1.5
                && _k.StukMetingen585 >= (Environment.GetEnvironmentVariable("ZONDER596") == "1" ? 3 : 1) && _k.LangsteStuk585 > 0)   // BUG #596: al vanaf de eerste meting
                grens = Math.Min(grens, Math.Max(8, 1.5 * _k.LangsteStuk585 / snelheid + 3));
            // BUG #473: bij de treinlengte is de snelheid bekend (ijking): wacht zo lang als 4 m baan duurt (op de baan duurde melder 144, 280 cm, op stap 8 al 52 s)
            if (!parkeren && _stilGrens473 is double sg) grens = Math.Max(grens, sg);
            if ((_klok.Nu - laatsteWijziging).TotalSeconds > grens)
            {
                // WAT (BUG #577): staat de loc stil op een melder waarvan in deze richting al bekend is dat het spoor daar doodloopt (stootjuk), dan meteen
                // stoppen: niet nog eens met rijstroom op alle blokken doorduwen. (Ook bij een onbekend einde op kruipsnelheid doorduwen is geprobeerd: in de
                // simulatie met vuil spoor bleef de loc dan vaker hangen, 83 -> 87 min.)
                // WAAROM (Marco 17-12 11:23 "je reed net weer meerdere keren tegen een stootjuk aan"; log 11:18-11:21): na melder 24 en 153 stond de loc
                // tegen het stootjuk; na 30 s ging de rijstroom met snelheid 20 naar alle blokken en duwde de loc nog bijna een halve minuut door.
                int laatste577 = res.Reeks.Count > 0 ? res.Reeks[^1] : 0;
                bool bekendEinde577 = (Environment.GetEnvironmentVariable("ZONDER577") != "1" && Environment.GetEnvironmentVariable("ZONDER577C") != "1") && laatste577 > 0
                    && _k.Stappen.Any(x => x.Melder == laatste577 && x.Richting == h && x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid)
                    // BUG #682: staat de loc op de grens van twee melders, dan staat hij niet tegen een stootjuk (dat staat altijd binnen één melder) maar is hij
                    // stilgevallen op een scheiding of hartstuk: wel doorduwen met rijstroom op alle blokken. (Log Marco 26-12 17:33: achteruit van 24/21 werd niet
                    // geduwd door een 'doodlopend' dat eerder bij zo'n stilval was vastgelegd.) ZONDER682=1 = oud.
                    && (Environment.GetEnvironmentVariable("ZONDER682") == "1" || bezet.Count <= 1);
                if (stilPogingen++ == 0 && !bekendEinde577)
                {
                    _log.Rijden("De loc lijkt stil te staan: rijcommando naar alle blokken.");
                    StuurSnelheid(snelheid, h, AlleBlokken());
                    // BUG #584: na het commando naar alle blokken hooguit 8 s wachten (was de helft van 30 s): rijdt de loc dan nog niet, dan staat hij niet
                    // stil door een blok zonder rijstroom maar ergens tegenaan
                    laatsteWijziging = _klok.Nu - TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("ZONDER584") == "1" ? grens / 2 : Math.Max(grens / 2, grens - 8));
                    continue;
                }
                if (bekendEinde577) _log.Rijden($"De loc staat stil na melder {laatste577}: daar loopt het spoor in deze richting dood (stootjuk); niet verder duwen (BUG #577).");
                einde = parkeren ? (res.AfwijkingIndex is null ? RitEinde2.Geparkeerd : RitEinde2.Afwijking) : RitEinde2.Doodlopend;
                break;
            }
        }
        await Stop();
        if (piekM > 0) { VerwerpPiek459(piekM, piekVan, $"de loc bleef op melder {piekVan} staan"); piekM = 0; }   // BUG #459
        // WAT (BUG #679): eindigde een rit als 'doodlopend', maar raakt vlak na het stoppen een nieuwe melder bezet terwijl de loc nog op de laatste melder
        // staat, dan is de loc op de grens van die twee melders gekomen: de nieuwe melder telt als bereikt (na de laatste melder komt deze melder).
        // WAAROM (Marco 26-12 16:20 "je roept steeds na melder 29 komt niets, maar je stopt gewoon op de scheiding van 30 en ziet het niet, of te laat"):
        // de loc kroop pas na het rijcommando naar alle blokken net op melder 30; de rit was toen al als doodlopend afgesloten, daarna zag de verkenner
        // "29 en 30 bezet" en zette hij de loc netjes terug op 29. Zo ging het steeds opnieuw (lus). ZONDER679=1 = uit.
        if (einde == RitEinde2.Doodlopend && !parkeren && res.Reeks.Count > 0 && Environment.GetEnvironmentVariable("ZONDER679") != "1")
        {
            await _klok.Wacht(TimeSpan.FromMilliseconds(1500));
            _monitor.Bijwerken();
            int laatste679 = res.Reeks[^1];
            var nieuw679 = _monitor.Bezet.Where(m => m != laatste679 && !res.Reeks.Contains(m) && m > 0 && m <= _ins.HoogsteMelder && !Verdacht459(m)).ToList();
            if (_monitor.Bezet.Contains(laatste679) && nieuw679.Count == 1 && !Kortsluiting())
            {
                _log.Rijden($"Vlak na het stoppen werd melder {nieuw679[0]} bezet terwijl de loc nog op melder {laatste679} staat: de loc staat op de grens, melder {nieuw679[0]} telt als bereikt (BUG #679, nog niet getest op de baan).");
                Binnen(nieuw679[0], _klok.Nu);
                einde = RitEinde2.Geparkeerd;
            }
        }
        res.Einde = einde.Value;
        // BUG #652: wachtte er nog een nieuwe melder op bevestiging en eindigde de rit met kortsluiting, dan staat de loc op de grens: wel meetellen
        // (zodat de grens-afhandeling hieronder, #605/#644/#647, hem ziet)
        if (knipM > 0 && res.Einde == RitEinde2.Kortsluiting && bezet.Add(knipM)) Binnen(knipM, knipTijd);
        knipM = 0;
        if (res.Einde == RitEinde2.Kortsluiting && res.Reeks.Count >= 2 && bezet.Contains(res.Reeks[^1]) && bezet.Contains(res.Reeks[^2]))
        {
            // De loc stond nog op beide melders: de kortsluiting zit in de knoop tussen die twee (de wisseltong ligt al in het gebied van de nieuwe melder,
            // zoals 16 -> 5 bij wissel 2). De nieuwe melder is dus niet echt bereikt.
            _log.Rijden($"Kortsluiting op de grens van melder {res.Reeks[^2]} en {res.Reeks[^1]}: telt als kortsluiting na melder {res.Reeks[^2]}.");
            _grensMelder599 = res.Reeks[^1];   // BUG #599
            _grens605 = (res.Reeks[^2], res.Reeks[^1]);   // BUG #605: voor de kortsluitproef die hierna komt
            res.Reeks.RemoveAt(res.Reeks.Count - 1);
            if (res.Seconden.Count > res.Reeks.Count - 1) res.Seconden.RemoveAt(res.Seconden.Count - 1);
            if (res.AfwijkingIndex >= res.Reeks.Count) res.AfwijkingIndex = null;
        }
        if (res.Einde == RitEinde2.Geparkeerd && res.Reeks.Count > op.Max) res.Einde = RitEinde2.Maximum;
        _log.Rijden($"Rit klaar ({res.Einde}): {string.Join(", ", res.Reeks)}.");
        // BUG #564: alleen na een rit die gewoon eindigde met de loc op één melder staat hij zeker helemaal in één blok
        _polVrij564 = res.Einde == RitEinde2.Geparkeerd && _monitor.Bezet.Count == 1 && !Kortsluiting();
        if (_doorgangen455 is not null) VerzamelDoorgangen455(res, h);
        // BUG #384 (Marco 08-11 09:29: "het melderschema wordt niet gevuld in de eerste rit"): de kaart (waar het melderschema en het blokkenschema uit tekenen) werd alleen bij
        // het bewaren na een hele taak opgebouwd, en de eerste ronde is één lange taak. Nu na elke rit bewaren (zoals module 1 na elke opdracht).
        BewaarNu();
        if (!op.NietVastleggen) LegRitVast(op, res, startVia, terug, stand, h, draaiIndex);
        // waar staat de loc nu?
        bool gewisseld = h != _k.LocRichting;
        _k.LocRichting = h;
        if (res.Reeks.Count >= 2) { _k.LocMelder = res.Reeks[^1]; _k.LocVia = res.Reeks[^2]; }
        else { _k.LocMelder = res.Reeks[0]; _k.LocVia = gewisseld ? 0 : startVia; }
        if (res.Einde == RitEinde2.Kortsluiting)
        {
            await HerstelKortsluiting(op.Herstel ?? new Dictionary<int, bool>(), h);
            // Netjes terug op de laatste melder vóór de kortsluiting. Voor de planner blijft de toestand 'op melder m, gekomen van Via, rijrichting h':
            // de volgende rit de andere kant op is dan een gewone omkeer naar Via (zeker, ook in een Engelse wissel: de loc rijdt zijn eigen spoor terug).
            int m = _k.LocMelder, via = _k.LocVia;
            await Herparkeer(h.Om());
            // WAT: waar de parkeerrit de loc het laatst zag (de rit zelf werkt de plaats bij). WAAROM (BUG #406, Marco 12-11 13:00): de parkeerrit na de
            // kortsluiting bij melder 24 eindigde op melder 10 ("24, 10"), daarna was even geen melder bezet. Dan werd de plaats teruggezet op 24 en plande
            // de verkenner vanaf 24 terwijl de loc bij 10 stond: de volgende rit liep vast en de loc raakte kwijt.
            int naPark = _k.LocMelder, naParkVia = _k.LocVia;
            _monitor.Bijwerken();
            var na = _monitor.Bezet.ToList();
            if (na.Count == 1 && na[0] == via && via > 0) { _k.LocMelder = via; _k.LocVia = m; _k.LocRichting = h.Om(); }
            else if (na.Count == 0 && naPark != m && naPark > 0)
            {
                _k.LocMelder = naPark; _k.LocVia = naParkVia == naPark ? m : naParkVia; _k.LocRichting = h.Om();
                _log.Info($"Na de kortsluiting reed de loc bij het netjes parkeren door naar melder {naPark}; daar staat hij nu (BUG #406, nog niet getest op de baan).");
            }
            else { _k.LocMelder = m; _k.LocVia = via; _k.LocRichting = h; }
            return res;
        }
        _monitor.Bijwerken();
        if (res.Einde is RitEinde2.Geparkeerd or RitEinde2.Afwijking or RitEinde2.Maximum && _monitor.Bezet.Count == 1) await BlokProefAlsNodig();
        return res;
    }

    /// <summary>Is de lus rond (de laatste overgang is in deze rit al eens gereden)?</summary>
    private static bool LusGesloten(List<int> reeks)
    {
        if (reeks.Count < 3) return false;
        int a = reeks[^2], b = reeks[^1];
        for (int i = 1; i < reeks.Count - 1; i++) if (reeks[i - 1] == a && reeks[i] == b) return true;
        return false;
    }

    /// <summary>WAT: legt alle stappen van een rit vast als <see cref="StapWaarneming"/>. WAAROM: elke rit is bewijs; ook een navigatierit.</summary>
    private void LegRitVast(RitOpdracht2 op, RitUitslag2 res, int startVia, bool terug, List<int> stand, Richting h, int draaiIndex)
    {
        var r = res.Reeks;
        // BUG #391: bij een onzekere eerste stap is ook de tweede melder twijfelachtig (log 14:45:55: rit 129, 10, 24 gaf de stap "10 -> 24", terwijl de loc van 129
        // naar 24 reed en 10 alleen even aanraakte). Daarom pas vastleggen vanaf de derde melder, zonder herkomst.
        for (int i = res.EersteStapOnzeker ? 3 : 1; i < r.Count; i++)
        {
            if (res.NietVastleggenVanaf is int nv422 && i >= nv422) break;   // BUG #422
            // bleek de loc halverwege andersom te rijden (keerlus), dan hebben de stappen daarvóór nog de oude kaartrichting; bij de eerste stap is alles de nieuwe
            // BUG #559: de stap die de nieuwe melder binnenkomt (i == draaiIndex) is ook nog in de oude richting gereden (de loc reed op de vorige melder nog 'oud')
            var hi = draaiIndex > 1 && i <= draaiIndex ? h.Om() : h;
            bool eersteTerug = i == 1 && terug && draaiIndex != 1, omkeer661 = false;
            // WAT (BUG #661): keerde de loc om op een melder waar het spoor achter hem doodloopt (stootjuk), dan is er maar één ingang: de eerste stap is dan
            // een gewone waarneming (via 0), geen terugrit. WAAROM (voorbeeldbaan Inglenook): op een baan met alleen kopsporen is bijna elke rit een terugrit;
            // "31 -> 32" en "31 -> 34" (met alle adressen afbuigend) werden dan nooit als tegenspraak uitgezocht en er werd geen enkele wissel gevonden.
            if (eersteTerug && Environment.GetEnvironmentVariable("ZONDER661") != "1"
                && _k.Stappen.Any(x => x.Melder == r[0] && x.Richting == hi.Om() && x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid)) { eersteTerug = false; omkeer661 = true; }
            int via = res.EersteStapOnzeker && i == 3 ? 0 : i >= 2 ? r[i - 2] : (eersteTerug || omkeer661 || draaiIndex == 1 ? 0 : startVia);
            // WAT (BUG #688): bij de eerste stap van een rit komt 'via' uit de vorige rit. Het stuk via -> eerste melder is dus met de wisselstand van de VORIGE
            // rit gereden; de omgekeerde stap (terug over dat stuk) mag dan niet met de stand van deze rit afgeleid worden.
            // WAAROM (log Marco 29-12 08:06-08:22): de rit "24 -> 21" (wissel 13 rechtdoor) werd gevolgd door een rit vanaf 21 met alle adressen afbuigend. Daaruit
            // werd afgeleid "29 -> 21 -> 24 kan met wissel 13 afbuigend". Dat spreekt de echte kortsluiting tegen; nadat wissel 13 gevonden was, begon daardoor
            // meteen weer "uitzoeken welk adres de stap 29 -> 21 verandert", en die reed twee keer opnieuw de bekende kortsluiting.
            // STANDAARD UIT (MET688=1): gemeten 29-12 veel slechter (op de kopsporenbaan zijn die afgeleide eerste stappen juist nodig: 12 i.p.v. 22 melders).
            bool afleiden688 = !(i == 1 && via > 0 && via == startVia) || Environment.GetEnvironmentVariable("MET688") != "1";
            _k.Leg(via, r[i - 1], hi, stand, r[i], _klok.Nu, terug: eersteTerug, seconden: i - 1 < res.Seconden.Count ? res.Seconden[i - 1] : 0, afleiden: afleiden688);
            _gereden412?.Add((r[i - 1], r[i], hi));   // BUG #412: voor de controle (welke overgangen zijn gereden)
        }
        // BUG #402: "doodlopend" alleen vastleggen als de loc nog op de laatste melder staat; is geen enkele melder meer bezet, dan is de loc kwijt (ontspoord,
        // stuk zonder stroom, of een stuk zonder melder) en zegt dat niets over het spoor.
        _monitor.Bijwerken();
        bool locKwijt = res.Einde == RitEinde2.Doodlopend && _monitor.Bezet.Count == 0;
        if (locKwijt)
        {
            _log.Waarschuwing($"Na melder {r[^1]} ({h.Tekst()}) is geen enkele melder meer bezet: de loc is kwijt, dit wordt NIET als doodlopend vastgelegd (BUG #402).");
            Kwijt592(r[^1], h);   // BUG #592
        }
        // WAT: is de loc in deze rit geen melder verder gekomen, terwijl al bekend is waar hij met deze wisselstand uitkomt, dan is het geen doodlopend spoor
        // maar kon de loc niet weg. Niet vastleggen; daarna probeert de verkenner de rijstroom per blok (#408).
        // WAAROM (BUG #410, Marco 12-11 16:24): "na melder 129 (vooruit) komt geen nieuwe melder: doodlopend", terwijl 129 vooruit met wissel 9 rechtdoor al vaak
        // naar 24 was gereden. De loc stond op de sectiescheiding en kreeg alleen rijstroom van blok 9.
        if (!locKwijt && res.Einde == RitEinde2.Doodlopend && r.Count == 1)
        {
            int viaD = terug ? 0 : startVia;
            var bekend = _k.Voorspel(viaD, r[0], h, a => stand.Contains(a));
            if (bekend is { Uitkomst: > 0 } vb0 && Verdacht459(vb0.Uitkomst))
                _log.Info($"Na melder {r[0]} ({h.Tekst()}) was eerder melder {vb0.Uitkomst} gezien, maar dat was een stroompiek-melding: dat telt niet als bewijs dat het spoor doorloopt (BUG #459).");
            else if (bekend is { Uitkomst: > 0 } vb2 && Environment.GetEnvironmentVariable("ZONDER572") != "1"
                     && (_nietWeg572[$"{r[0]}|{h}"] = _nietWeg572.GetValueOrDefault($"{r[0]}|{h}") + 1) >= 2
                     && _k.Stappen.Where(x => x.Melder == r[0] && x.Richting == h && x.Uitkomst == vb2.Uitkomst && !x.Afgeleid).Sum(x => x.Aantal) <= 1)
            {
                // WAT (BUG #572): kwam de loc al twee keer niet weg van deze melder in deze richting, terwijl de 'andere uitkomst' maar één keer gezien is, dan
                // is het een doodlopend spoor (stootjuk) en was die ene waarneming ruis. Die waarneming wordt vergeten en het einde wordt vastgelegd, zodat de
                // planner er niet meer heen rijdt.
                // WAAROM (Marco 17-12: "je sloopt nu de hele loc door steeds tegen het stootjuk aan te blijven rijden"): na melder 24 (vooruit) was één keer
                // melder 154 gezien (vuil spoor/ruis). Daardoor gold elke rit tegen het stootjuk als "de loc kwam niet weg" (#410) en werd het einde nooit
                // vastgelegd: 16-12 15:34-15:41 zes keer achter elkaar, 17-12 opnieuw in een lus.
                foreach (var ruis in _k.Stappen.Where(x => x.Melder == r[0] && x.Richting == h && x.Uitkomst == vb2.Uitkomst).ToList()) _k.Stappen.Remove(ruis);
                _log.Vondst($"De loc kwam al {_nietWeg572[$"{r[0]}|{h}"]} keer niet verder dan melder {r[0]} ({h.Tekst()}); de ene keer dat daarna melder {vb2.Uitkomst} gezien werd, was ruis. Na melder {r[0]} ({h.Tekst()}) is het spoor hier doodlopend (BUG #572, nog niet getest op de baan).");
            }
            else if (bekend is { Uitkomst: > 0 } vb)
            {
                locKwijt = true;
                _nietWeg410 = r[0];
                _log.Waarschuwing($"De loc kwam niet weg van melder {r[0]} ({h.Tekst()}), terwijl hij met deze wisselstand al eens naar melder {vb.Uitkomst} reed: niet als doodlopend vastgelegd, eerst rijstroom per blok proberen (BUG #410, nog niet getest op de baan).");
            }
            // WAT (BUG #650): de loc kwam niet van melder X weg, maar er is al eens gereden van een melder Y naar X in de andere richting. Dan loopt het spoor
            // vanaf X in deze richting gewoon door naar Y: het is geen stootjuk, de loc kon niet weg (vuil spoor, slecht contact, dode plek). Niet vastleggen.
            // Was vlak daarvoor (zonder dat de loc bewoog) ook de andere richting als doodlopend vastgelegd, dan klopt dat evenmin: weer vergeten.
            // WAAROM (Marco 24-12 14:29): de loc bleef op melder 25 staan. "Na melder 25 (achteruit) doodlopend", daarna "na melder 25 (vooruit) doodlopend"
            // (terwijl hij net van 17 naar 25 gereden was) en de verkenning stopte als "NIET af: taken konden vanaf melder 25 niet gepland worden"; om 14:41
            // gebeurde dat nog eens. Een melder die in beide richtingen doodloopt bestaat op een aangesloten baan niet.
            // (alleen als vlak daarvoor, zonder dat de loc bewoog, ook de andere richting 'doodlopend' gaf: in beide richtingen doodlopend kan niet. Ruimer
            // (bij elke bekende stap in de andere richting) gaf op de kopsporenbaan met vuil spoor 4 valse wissels.)
            else if (Environment.GetEnvironmentVariable("ZONDER650") != "1" && _stil650 is (int sm0, Richting sr0) && sm0 == r[0] && sr0 == h.Om()
                     && _k.Stappen.FirstOrDefault(x => x.Richting == h.Om() && x.Uitkomst == r[0] && x.Melder > 0 && x.Melder != r[0]) is { } terug650)
            {
                locKwijt = true;
                _nietWeg410 = r[0];
                _k.NietWeg650[$"{r[0]}|{h}"] = _k.NietWeg650.GetValueOrDefault($"{r[0]}|{h}") + 1;
                _log.Waarschuwing($"De loc kwam niet weg van melder {r[0]} ({h.Tekst()}), en net daarvoor ook niet in de andere richting; er is al gereden van melder {terug650.Melder} naar {r[0]}: het spoor loopt hier door. Geen doodlopend spoor (vuil spoor of slecht contact?); niet vastgelegd, eerst rijstroom per blok proberen (BUG #650, nog niet getest op de baan).");
            }
            if (locKwijt && _stil650 is (int sm650, Richting sr650) && sm650 == r[0] && sr650 == h.Om() && Environment.GetEnvironmentVariable("ZONDER650") != "1")
            {
                int weg650 = _k.Stappen.RemoveAll(x => x.Melder == sm650 && x.Richting == sr650 && x.Uitkomst == StapUitkomst.Doodlopend);
                if (weg650 > 0) _log.Waarschuwing($"Ook 'na melder {sm650} ({sr650.Tekst()}) doodlopend' was vastgelegd terwijl de loc niet van zijn plek kwam; dat wordt weer vergeten (BUG #650, nog niet getest op de baan).");
                _stil650 = null;
            }
        }
        // WAT (BUG #683): eindigt een rit als 'doodlopend' terwijl de loc op de grens van twee melders staat (de laatste melder en nog een), dan staat hij niet
        // tegen een stootjuk (dat staat binnen één melder) maar is hij stilgevallen op een scheiding of een stroomloos hartstuk: niet als doodlopend vastleggen.
        // WAAROM (simulatie MARCO2_KRUISDOOD, start 25): een stilval op de kruiswissel werd "na melder 24 doodlopend"; daarna gold dat als bekend stootjuk
        // (#584), de loc reed die kant nooit meer op en de verkenning eindigde als 'voltooid' met 16 van de 23 melders. Op de baan (Marco 26-12) leerde de
        // verkenner zo bij 24/21 ook een vals stootjuk. ZONDER683=1 = oud.
        bool grens683 = false; _grens686 = false;
        if (!locKwijt && res.Einde == RitEinde2.Doodlopend && Environment.GetEnvironmentVariable("ZONDER683") != "1"
            && _monitor.Bezet.Count == 2 && _monitor.Bezet.Contains(r[^1]))
        {
            locKwijt = true; grens683 = true;
            // BUG #686 (standaard aan, ZONDER686=1 = uit): stilvallen op een grens behandelen als 'deze wisselstand werkt hier niet', net als een kortsluiting (een stroomloos hartstuk
            // is het zusje van een kortsluiting: de stand van de wissel past niet bij de route). Dan wordt het als kortsluiting-uitkomst vastgelegd en uitgezocht.
            if (Environment.GetEnvironmentVariable("ZONDER686") != "1")
            {
                _grens686 = true;
                int via686 = r.Count >= 2 ? r[^2] : (terug ? 0 : startVia);
                _k.Leg(via686, r[^1], h, stand, StapUitkomst.Kortsluiting, _klok.Nu, terug: r.Count == 1 && terug);
            }
            _nietWeg410 = r[^1];
            if (Environment.GetEnvironmentVariable("MET683P") == "1") _stilval683 = true;
            _log.Waarschuwing($"Na melder {r[^1]} ({h.Tekst()}) kwam de loc niet verder, maar hij staat op de grens van melder {string.Join(" en ", _monitor.Bezet.OrderBy(x => x))}: " +
                              "stilgevallen op een scheiding of hartstuk, geen stootjuk; niet als doodlopend vastgelegd (BUG #683, nog niet getest op de baan).");
        }
        // BUG #675: de loc kwam niet van zijn plek terwijl bekend is dat het spoor daar doorloopt (#410/#650; een echt stootjuk telt dus niet): tellen per melder
        if (r.Count == 1 && locKwijt && !grens683) NoteerVast675(r[0]);   // (#683: stilvallen op een grens is een wisselstand, geen vuil: niet vragen)
        if (r.Count == 1) { if (_zonderBeweging675++ == 0) _vastSinds675 = _klok.Nu; } else _zonderBeweging675 = 0;   // BUG #675: ritten achter elkaar zonder één nieuwe melder
        // BUG #650: onthouden of het laatste 'doodlopend' zonder beweging was (de loc kwam geen melder verder); een rit die wel verder kwam wist dit
        if (r.Count >= 2) _stil650 = null;
        if (!locKwijt && res.Einde is RitEinde2.Kortsluiting or RitEinde2.Doodlopend)
        {
            int via = r.Count >= 2 ? r[^2] : (terug ? 0 : startVia);
            _k.Leg(via, r[^1], h, stand, res.Einde == RitEinde2.Kortsluiting ? StapUitkomst.Kortsluiting : StapUitkomst.Doodlopend, _klok.Nu, terug: r.Count == 1 && terug);
            if (res.Einde == RitEinde2.Doodlopend) _log.Vondst($"Na melder {r[^1]} ({h.Tekst()}) komt geen nieuwe melder: doodlopend (of de loc kon niet verder).");
            if (res.Einde == RitEinde2.Doodlopend && r.Count == 1) _stil650 = (r[0], h);   // BUG #650
        }
        foreach (var m in r) _status.Kaart.Melder(m);
        _status.Kaart.Ritten.Add(new GeredenRit
        {
            Nr = _status.Kaart.Ritten.Count + 1, Tijd = _klok.Nu, Navigatie = op.Reden.StartsWith("naar"), Start = r[0], Richting = h, Afbuigend = stand.ToList(), Reeks = r.ToList(),
            Einde = res.Einde switch { RitEinde2.Kortsluiting => RitEinde.Kortsluiting, RitEinde2.Doodlopend => RitEinde.Doodlopend, RitEinde2.Maximum => RitEinde.Maximum, RitEinde2.Afwijking => RitEinde.AfwijkingGevonden, _ => RitEinde.DoelBereikt }
        });
    }

    /// <summary>BUG #650: het laatste 'doodlopend' waarbij de loc geen melder verder kwam (melder, richting), of null.</summary>
    private (int Melder, Richting R)? _stil650;

    /// <summary>BUG #572: hoe vaak de loc per melder en richting "niet weg kwam" (#410).</summary>
    private readonly Dictionary<string, int> _nietWeg572 = new();

    /// <summary>WAT: alleen netjes op één melder gaan staan (kruipen in richting <paramref name="r"/> tot de loc alleen op één melder staat, plus het doorrijstuk).</summary>
    /// <summary>
    /// WAT (BUG #681, STILVALPROEF): staat de loc op de grens van twee melders en komt hij met rijstroom op alle blokken in geen enkele richting weg (geen
    /// kortsluiting), dan staat hij waarschijnlijk op een stroomloos hartstuk: het puntstuk van een wissel (of de kruising van een Engelse wissel) krijgt
    /// alleen stroom als de wissel goed staat. Net als bij de kortsluitproef (#414) worden met de loc STIL de wissels van deze plek één voor één omgezet; na
    /// elk omzetten krijgt de loc 3 s een kruipcommando in de richting waarin hij reed. Beweegt hij (een melder wordt vrij of een nieuwe bezet), dan was dat
    /// de wissel: die blijft zo staan en wordt onthouden als de stand die op deze plek nodig is (zoals een kortsluitproef-uitkomst).
    /// WAAROM (Marco 26-12 16:20-17:57 "hij reed vanzelf weer verder zonder acties van mij"): de loc viel steeds stil op de grens 24/21 (Engelse wissel) en
    /// 21/29, zonder kortsluiting. Wissels omzetten mocht niet ("de loc staat niet netjes op één melder", #395), dus elke taak faalde en de verkenning liep
    /// vast. Pas als er toevallig iets omging, reed hij weer. In de simulatie (MARCO2_KRUISDOOD=1) liep één zo'n stilval de hele verkenning stuk.
    /// Uit: ZONDER681=1.
    /// </summary>
    /// <summary>BUG #686: de laatste rit eindigde met een stilval op een grens (voor Proef: uitkomst als kortsluiting).</summary>
    private bool _grens686;

    /// <summary>BUG #683 (proef, MET683P=1): na een stilval op een grens meteen de stilvalproef doen.</summary>
    private bool _stilval683;

    private async Task<bool> Stilvalproef681(bool eenMelder = false)
    {
        if (Environment.GetEnvironmentVariable("ZONDER681") == "1" || (_adressen.Count == 0 && !eenMelder)) return false;
        _monitor.Bijwerken();
        var grens = _monitor.Bezet.OrderBy(x => x).ToList();
        if (grens.Count != 2 && !(eenMelder && grens.Count == 1)) return false;   // BUG #693: aan het eind ook met de loc op één melder
        var h = _k.LocRichting;
        var t0 = _klok.Nu;
        var kans = KansrijkeAdressen563();
        var kand = grens.SelectMany(m => _k.RelevantInKnoop(m, h).Concat(_k.RelevantInKnoop(m, h.Om())))
            .Concat(_adressen.Where(a => grens.Any(m => _k.Zone(a).Contains(m))))
            .Concat(_adressen.Where(kans.Contains)).Concat(_adressen).Distinct().ToList();
        // WAT (BUG #691): ook al gevonden wissels die bij een van de twee melders liggen meenemen (na de onbekende adressen).
        // WAAROM (log Marco 30-12 08:56-09:50): de loc stond 54 minuten op de grens 14/129; alleen wissel 5 werd geprobeerd.
        bool met691 = Environment.GetEnvironmentVariable("ZONDER691") != "1";
        if (met691)
            kand.AddRange(_k.Vondsten.Select(x => x.Adres).Distinct().Where(a => !kand.Contains(a) && grens.Any(m => _k.Zone(a).Contains(m))).OrderBy(a => a));
        string waar = grens.Count == 2 ? $"de grens van melder {grens[0]} en {grens[1]}" : $"melder {grens[0]}";
        _log.Waarschuwing($"De loc staat op {waar} en komt in geen richting weg, zonder kortsluiting: waarschijnlijk een stroomloos " +
                          $"hartstuk (wissel verkeerd). Stilvalproef: met de loc stil de wissels één voor één omzetten en telkens kort proberen te rijden (BUG #681, nog niet getest op de baan).");
        foreach (var a in kand)
        {
            if (_klok.Nu - t0 >= ZelfZoekenMaximaal / 2) break;
            if (Kortsluiting())
            {
                // BUG #691: een melding die na het terugzetten van de vorige wissel en het stoppen binnen 5 s weer weg is (rijstroom op alle blokken, kortsluitpiek
                // #631), is geen reden om de hele proef op te geven: even wachten en dan de volgende wissel proberen.
                if (!met691) return false;
                StuurSnelheid(0, h, AlleBlokken());
                var tot = _klok.Nu + TimeSpan.FromSeconds(5);
                while (_klok.Nu < tot && Kortsluiting()) await _klok.Wacht(TimeSpan.FromMilliseconds(200));
                if (Kortsluiting()) { _log.Info($"Stilvalproef gestopt: er blijft een kortsluiting (wissel {a} en verder niet meer geprobeerd, BUG #691)."); return false; }
            }
            bool oud = Fysiek(a);
            await ZetAdres(a, !oud);
            bool beweegt = await Beweegt681(grens, h);
            if (!beweegt && grens.Count == 1 && !Kortsluiting() && await Beweegt681(grens, h.Om())) { beweegt = true; h = h.Om(); }   // BUG #693: één melder: beide richtingen
            if (beweegt)
            {
                _log.Vondst($"Stilvalproef op {waar}: na het omzetten van wissel {a} naar {(!oud ? "afbuigend" : "rechtdoor")} reed de loc weer ({h.Tekst()}). " +
                            $"Deze wissel moet hier zo staan en blijft zo staan (BUG #681, nog niet getest op de baan).");
                int m681 = _k.LocMelder > 0 && grens.Contains(_k.LocMelder) ? _k.LocMelder : grens[0];
                _k.ProefOplossingen.Add($"{m681}|{h}|{a}|{!oud}");
                OnthoudOnderLoc395(a);
                try { await Herparkeer(h, alleBlokken: true); } catch (PlanFout) { }
                return true;
            }
            await ZetAdres(a, oud);
        }
        _log.Info("Stilvalproef: geen enkele wissel bracht de loc weer in beweging (BUG #681).");
        return false;
    }

    /// <summary>BUG #681: 3 s kruipen met rijstroom op alle blokken; true als de bezette melders veranderen.</summary>
    private async Task<bool> Beweegt681(List<int> voor, Richting h)
    {
        StuurSnelheid(Math.Max(_ins.Kruipsnelheid, 5), h, AlleBlokken());
        var eind = _klok.Nu + TimeSpan.FromSeconds(3);
        bool anders = false;
        while (_klok.Nu < eind && !anders)
        {
            await _klok.Wacht(TimeSpan.FromMilliseconds(200));
            _monitor.Bijwerken();
            anders = !_monitor.Bezet.OrderBy(x => x).SequenceEqual(voor);
        }
        await Stop();
        return anders && !Kortsluiting();
    }

    private async Task Herparkeer(Richting r, bool alleBlokken = false)
    {
        _monitor.Bijwerken();
        var bezet = _monitor.Bezet.ToList();
        if (bezet.Count > 0 && !bezet.Contains(_k.LocMelder)) _k.LocMelder = bezet[0];
        await Rijd(new RitOpdracht2 { Richting = r, ParkeerMeteen = true, AlleBlokken = alleBlokken, NietVastleggen = true, Reden = "netjes op één melder" });
    }

    // ================================================================ Dinamo-blok per melder (fase 6)

    /// <summary>WAT: staat de loc geparkeerd op een melder waarvan het blok onbekend is, dan krijgt elk blok om beurten een kort kruipcommando terug naar de
    /// vorige melder (buurblokken eerst). Het blok waarbij de loc beweegt, is het blok van deze melder. WAAROM: zonder blok kan de loc later niet met één
    /// commando gestuurd worden, en het rapport en de blokvoorstellen hebben het nodig. Een stukje terug kost per blok maar een paar seconden.</summary>
    private async Task BlokProefAlsNodig()
    {
        if (!_hw.LocCommandoVereistBlok) return;
        int m = _k.LocMelder;
        if (_k.Blokken.ContainsKey(m) || _k.LocVia <= 0) return;
        _monitor.Bijwerken();
        if (_monitor.Bezet.Count != 1 || !_monitor.Bezet.Contains(m)) return;
        var terug = _k.LocRichting.Om();
        var kandidaten = new List<int>();
        void Voeg(int? b) { if (b is int x && AlleBlokken().Contains(x) && !kandidaten.Contains(x)) kandidaten.Add(x); }
        // WAT (BUG #560): een melder hoort altijd bij een blok van dezelfde TM-module (TM-H/TM44 adres a: melders a*128+1.., blokken a*8+1..a*8+8).
        // Eerst de blokken van die module proberen, daarna pas de rest. WAAROM (Marco 16-12 "veel te langzaam"): op de tweede testbaan (6 TM-H's, 48 blokken)
        // kon de blokproef voor één melder tot 48 x 10 s duren.
        int module560 = (m - 1) / 128;
        var moduleBlokken560 = Environment.GetEnvironmentVariable("ZONDER560") == "1" ? new List<int>()
            : AlleBlokken().Where(b => (b - 1) / 8 == module560).ToList();
        int? viaBlok = _k.Blokken.TryGetValue(_k.LocVia, out var bv) ? bv : null;
        // BUG #562: het blok volgens de vaste TM-H-indeling als allereerste kandidaat
        if (Environment.GetEnvironmentVariable("ZONDER562") != "1" && Kennis2.VoorspelBlok562(m) is int vb562 && vb562 > 0 && AlleBlokken().Contains(vb562)) Voeg(vb562);
        if (moduleBlokken560.Count == 0 || viaBlok is int vb0 && moduleBlokken560.Contains(vb0)) Voeg(viaBlok);
        Voeg(Referentie?.BlokVan(m));
        foreach (var b in moduleBlokken560.Where(b => !_k.Blokken.ContainsValue(b))) Voeg(b);
        foreach (var b in moduleBlokken560) Voeg(b);
        Voeg(viaBlok);
        foreach (var s in _k.Stappen.Where(s => s.Melder == m && s.Uitkomst > 0)) Voeg(_k.Blokken.TryGetValue(s.Uitkomst, out var b2) ? b2 : null);
        foreach (var s in _k.Stappen.Where(s => s.Uitkomst == m)) Voeg(_k.Blokken.TryGetValue(s.Melder, out var b3) ? b3 : null);
        foreach (var b in AlleBlokken().Where(b => !_k.Blokken.ContainsValue(b))) Voeg(b);
        foreach (var b in AlleBlokken()) Voeg(b);
        int kruip = Math.Max(1, _ins.Kruipsnelheid);
        _log.Stap($"Blokproef voor melder {m}: elk blok om beurten een kort kruipcommando terug naar melder {_k.LocVia}.");
        foreach (var b in kandidaten)
        {
            _token.ThrowIfCancellationRequested();
            _monitor.Bijwerken();
            var t0 = _klok.Nu;
            StuurSnelheid(kruip, terug, new[] { b });
            bool bewogen = false;
            // BUG #377 (Marco 04-11 10:04, eerste rit met module 2 op de baan: "geen enkel blok liet de loc op melder 24/14/21 bewegen"): het wachten was de halve
            // doorrijtijd bij verkensnelheid, maar de proef kruipt. Bij kruipsnelheid duurt dezelfde afstand veel langer, en na het parkeren staat de loc soms
            // een hele melder van de vorige af. Nu: de hele melder bij kruipsnelheid, plus 3 s, hoogstens de ingestelde blokproeftijd.
            double factor = Math.Max(1, _ins.Verkensnelheid) / (double)kruip;
            double soloKruip = (_k.SoloTijd.TryGetValue(m, out var st377) && st377 > 0 ? st377 : 2 * Doorrij(m)) * factor;
            var eind = _klok.Nu + TimeSpan.FromSeconds(Math.Min(Math.Max(10, _ins.BlokproefLangSeconden), soloKruip + 3) + DinamoCyclus.TotalSeconds);
            while (_klok.Nu < eind)
            {
                await _klok.Wacht(Poll);
                if (Kortsluiting()) break;
                if (_monitor.Bijwerken().Any(x => x.Tijd >= t0)) { bewogen = true; break; }
            }
            if (bewogen)
            {
                _gestuurd.Add(b);
                await Stop();
                _k.Blokken[m] = b;
                _status.Kaart.Melder(m).DinamoBlok = b;
                _log.Vondst($"Melder {m} krijgt rijstroom van Dinamo-blok {b}.");
                if (Referentie?.BlokVan(m) is int kb && kb != b) _log.Waarschuwing($"Volgens de Koploper-export hoort melder {m} bij blok {kb}, niet bij {b}.");
                // weer netjes op melder m gaan staan (bij een korte melder kan de loc daarbij al op de volgende komen; dan staat hij daar)
                int via = _k.LocVia; var r = _k.LocRichting;
                _k.LocMelder = m;
                var her = await Rijd(new RitOpdracht2 { Richting = r, ParkeerMeteen = true, NietVastleggen = true, Reden = "terug na blokproef" });
                if (her.Reeks.Count >= 2) { _k.LocMelder = her.Reeks[^1]; _k.LocVia = her.Reeks[^2]; }
                else { _k.LocMelder = m; _k.LocVia = via; }
                _k.LocRichting = r;
                return;
            }
            _hw.ZetLocSnelheid(_ins.LocAdres, 0, _decoderVooruit, b, _ins.LocStappen);
            await _klok.Wacht(DinamoCyclus);
        }
        _gestuurd.Clear();
        _log.Waarschuwing($"Geen enkel blok liet de loc op melder {m} bewegen; het blok blijft onbekend.");
    }

    // ================================================================ wissels

    /// <summary>De volger(s) van een meester en het Dinamo-commando dat ze krijgen: op de baan dezelfde stand (bij een omgekeerd aangesloten wissel het tegenovergestelde commando).</summary>
    private IEnumerable<(int Volger, bool Stand)> Volgers(int meester, bool afb)
    {
        foreach (var p in _paren.Where(p => p.Meester == meester))
        {
            bool baan = afb ^ _omgekeerd.Contains(meester);
            yield return (p.Volger, baan ^ _omgekeerd.Contains(p.Volger));
        }
    }

    /// <summary>WAT: mag adres a nu omgezet worden? Een gevonden wissel niet als de loc op een melder van zijn wisselgebied staat (ook dat van zijn volger);
    /// een nog niet gevonden adres alleen als de loc netjes op één melder staat. WAAROM: nooit een wissel onder de loc omzetten (ontsporing, Marco 26-10 15:21).</summary>
    /// <summary>BUG #387: een taak mislukte alleen omdat de loc op een grens stond; dat telt niet als mislukte poging (de hoofdlus parkeert eerst netjes).</summary>
    private bool _nietNetjes387;

    /// <summary>BUG #605: de twee melders waar de loc bij de laatste kortsluiting-op-de-grens op stond (of null).</summary>
    private (int Van, int Naar)? _grens605;
    /// <summary>BUG #647: de kortsluitproef van de laatste kortsluiting loste hem op met deze wissel, terwijl de loc op de grens na 'Melder' stond.</summary>
    private (int Melder, int Adres, bool Stand)? _ksOpl644;

    /// <summary>BUG #395/#397: het omzetten of terugzetten van wissel a hief een kortsluiting op, dus ligt a onder of vlak bij de loc: de melders waar de loc nu staat
    /// horen voortaan bij de zone van a (daar wordt a niet meer omgezet; simulatie met start op 25: 864 keer wissel 10 omgezet met de loc op 24).</summary>
    private void OnthoudOnderLoc395(int a)
    {
        _monitor.Bijwerken();
        var bij = _k.ExtraZone.TryGetValue(a, out var h395) ? h395 : _k.ExtraZone[a] = new HashSet<int>();
        bij.UnionWith(_monitor.Bezet);
        if (_k.LocMelder > 0) bij.Add(_k.LocMelder);
    }

    private bool Veilig(int a, IReadOnlyCollection<int> bezet, out string reden)
    {
        reden = "";
        var zone = _k.Zone(a);
        foreach (var (v, _) in Volgers(a, false)) zone.UnionWith(_k.Zone(v));
        if (zone.Count > 0)
        {
            var raak = bezet.Where(zone.Contains).ToList();
            if (raak.Count > 0) { reden = $"de loc staat op melder {string.Join("/", raak)}, waar wissel {a} ligt"; _nietHier404 = true; return false; }
            // BUG #404 (Marco 12-11 09:25: "voltooid, maar maar 1 wissel"): is bekend waar de wissel ligt (ook als dat alleen uit een opgeheven kortsluiting komt, #395),
            // dan is elke andere plek veilig, net als in de planning (VeiligOp). In #395 gold hier daarna nog de eis "geen kruising"; de planning wist dat niet, zette
            // wissel 9 op melder 24 (de kruiswissel) in het plan, het zetten weigerde, en om 09:20:48 faalden zo binnen een halve seconde alle taken.
            return true;
        }
        if (bezet.Count != 1) { reden = $"de loc staat niet netjes op één melder ({string.Join("/", bezet)})"; _nietNetjes387 = true; return false; }
        if (!ProefPlek(bezet.First())) { reden = $"melder {bezet.First()} is een kruising of te kort om daar een nog niet gevonden adres om te zetten"; _nietHier404 = true; return false; }
        return true;
    }

    /// <summary>BUG #654: elk wisselcommando onthouden (tijd, adres, stand, waar de loc stond) voor het feitenboek; maximaal 300.</summary>
    private void Historie654(int a, bool afb)
    {
        _k.WisselHistorie654.Add($"{_klok.Nu:HH:mm:ss}|{a}|{afb}|{_k.LocMelder}|{_fase}");
        if (_k.WisselHistorie654.Count > 300) _k.WisselHistorie654.RemoveRange(0, _k.WisselHistorie654.Count - 300);
    }

    /// <summary>BUG #651: de geleerde overloopsets als (adresA, standA, adresB, standB).</summary>
    private IEnumerable<(int A1, bool S1, int A2, bool S2)> Overloop651Lijst()
    {
        foreach (var e in _k.Overloop651)
        {
            var d = e.Split('|');
            if (d.Length >= 4 && int.TryParse(d[0], out var a1) && bool.TryParse(d[1], out var s1) && int.TryParse(d[2], out var a2) && bool.TryParse(d[3], out var s2))
                yield return (a1, s1, a2, s2);
        }
    }

    /// <summary>WAT (BUG #651): onthoud dat wissel a1 (stand s1) en a2 (stand s2) samen een overloop vormen. Daarna zet <see cref="ZetStand"/> ze altijd samen.
    /// WAAROM (Marco 24-12 14:11 en 14:47): om 14:16 was al bewezen dat alleen wissel 1 én 2 samen afbuigend de loc vrijmaakten (#649), en om 14:46 nog eens met
    /// de kortsluitproef. Toch zette de proef "wissel 2 andersom" daarna weer alleen wissel 2 om (14:45, 14:47, 14:51) en stond de loc steeds opnieuw klem.
    /// Marco: "het lijkt of je bepaalde verzamelde feiten niet onthoudt". Dit feit wordt nu bewaard (ook in de voortgang en in de kaart).</summary>
    internal void LeerOverloop651(int a1, bool s1, int a2, bool s2, string bron)
    {
        if (a1 == a2 || Environment.GetEnvironmentVariable("ZONDER651") == "1") return;
        // Een overloop zet je om naar de andere tak: 'beide rechtdoor' is de gewone stand en geen overloopstand; motoren van een Engelse wissel horen bij elkaar
        // op een andere manier (#636). Die worden dus niet als overloop geleerd.
        if (!s1 && !s2) return;
        var kruis651 = KruisMotoren();
        if (kruis651.Contains(a1) || kruis651.Contains(a2)) return;
        if (Overloop651Lijst().Any(o => (o.A1 == a1 && o.A2 == a2) || (o.A1 == a2 && o.A2 == a1))) return;
        // WAT (BUG #673): een wissel die alleen gevonden is bij een melder met vier of meer buren (een Engelse wissel of kruising, zelf herkend uit de gereden
        // overgangen) wordt niet als overloopwissel geleerd: daar horen wissels op een andere manier bij elkaar.
        // WAAROM (log Marco 26-12 11:24): de proef 14 -> 129 met wissel 9 rechtdoor reed door tot op de Engelse wissel bij melder 24 en gaf kortsluiting op de
        // grens 129/24; wissel 10 (een motor van de Engelse wissel, ingesteld als Engelse wissel was hij niet) hief die op. Dat werd geleerd als 'overloop 9+10',
        // die op de baan niet bestaat (de overlopen zijn 1+2 en 5+6), en kwam zo ook in het ervaringsgeheugen.
        if (Environment.GetEnvironmentVariable("ZONDER673") != "1" && (InKruising673(a1) || InKruising673(a2)))
        {
            _log.Info($"Wissel {a1} en {a2} worden NIET als overloop geleerd: wissel {(InKruising673(a1) ? a1 : a2)} is alleen gevonden bij een melder met vier of meer buren " +
                      $"(waarschijnlijk een Engelse wissel of kruising) ({bron}; BUG #673, nog niet getest op de baan).");
            return;
        }
        _k.Overloop651.Add($"{a1}|{s1}|{a2}|{s2}|{bron}");
        _log.Vondst($"Geleerd: wissel {a1} en {a2} vormen een overloop (wissel {a1} {(s1 ? "afbuigend" : "rechtdoor")} hoort bij wissel {a2} {(s2 ? "afbuigend" : "rechtdoor")}); voortaan worden ze altijd samen gezet ({bron}; BUG #651, nog niet getest op de baan).");
    }

    /// <summary>BUG #673: is adres a alleen gevonden bij melders met vier of meer verschillende buren (Engelse wissel / kruising)?</summary>
    internal bool InKruising673(int a)
    {
        var plekken = _k.Vondsten.Where(v => v.Adres == a).Select(v => v.Melder).Distinct().ToList();
        if (plekken.Count == 0) return false;
        var buren = new Dictionary<int, HashSet<int>>();
        foreach (var x in _k.Stappen.Where(x => x.Uitkomst > 0 && x.Melder > 0))
        {
            (buren.TryGetValue(x.Melder, out var p) ? p : buren[x.Melder] = new()).Add(x.Uitkomst);
            (buren.TryGetValue(x.Uitkomst, out var q) ? q : buren[x.Uitkomst] = new()).Add(x.Melder);
        }
        return plekken.All(m => buren.TryGetValue(m, out var b) && b.Count >= 4);
    }

    /// <summary>WAT (BUG #651): vult een gewenste stand aan met de geleerde overloopsets. Vraagt de stand één van de twee wissels in zijn 'overloopstand', dan gaan
    /// beide in de overloopstand; anders (komt één van de twee erin voor) beide in de andere stand. Zo staat een overloop nooit half.</summary>
    private IReadOnlyDictionary<int, bool> MetOverloop651(IReadOnlyDictionary<int, bool> stand, string reden)
    {
        var lijst = Overloop651Lijst().ToList();
        if (lijst.Count == 0) return stand;
        Dictionary<int, bool>? uit = null;
        foreach (var (a1, s1, a2, s2) in lijst)
        {
            bool h1 = stand.TryGetValue(a1, out var v1), h2 = stand.TryGetValue(a2, out var v2);
            if (!h1 && !h2) continue;
            bool overloop = (h1 && v1 == s1) || (h2 && v2 == s2);
            bool w1 = overloop ? s1 : !s1, w2 = overloop ? s2 : !s2;
            if ((h1 ? v1 : Fysiek(a1)) == w1 && (h2 ? v2 : Fysiek(a2)) == w2 && h1 && h2) continue;
            uit ??= new Dictionary<int, bool>(stand);
            if (!h1 || v1 != w1 || !h2 || v2 != w2)
                _log.Info($"Overloop {a1}+{a2}: samen {(overloop ? "in de overloopstand" : "terug")} ({reden}; BUG #651).");
            uit[a1] = w1; uit[a2] = w2;
        }
        return uit ?? stand;
    }

    /// <summary>WAT: zet een reeks adressen (alleen de adressen die anders staan). Eerst controleren of ALLES veilig kan; anders niets.</summary>
    private async Task<bool> ZetStand(IReadOnlyDictionary<int, bool> stand, string reden = "")
    {
        stand = MetOverloop651(stand, reden);   // BUG #651
        _monitor.Bijwerken();
        var bezet = _monitor.Bezet.ToList();
        var nodig = stand.Where(kv => _adressen.Contains(kv.Key) && Fysiek(kv.Key) != kv.Value).ToList();
        // BUG #387 (simulatie met Marco's voortgang van 08-11): de loc stond na een kortsluitherstel op de grens van 129 en 4. Elke taak faalde daardoor binnen dezelfde
        // tiende seconde ("niet netjes op één melder"), werd overgeslagen, en de verkenning stopte als niet af. Eerst netjes op één melder gaan staan en dan opnieuw kijken.
        if (nodig.Count > 0 && bezet.Count == 2 && !Kortsluiting())
        {
            try { await Herparkeer(_k.LocRichting.Om(), alleBlokken: true); } catch (PlanFout) { }
            _monitor.Bijwerken();
            bezet = _monitor.Bezet.ToList();
            if (bezet.Count == 1) _k.LocMelder = bezet[0];
        }
        foreach (var (a, _) in nodig)
            if (!Veilig(a, bezet, out var waarom))
            {
                _log.Waarschuwing($"Wissel {a} wordt niet omgezet: {waarom}.");
                return false;
            }
        await ZetSamen560(nodig);
        return true;
    }

    /// <summary>
    /// WAT (BUG #560): veel wissels tegelijk zetten: alle commando's (met de volgers van de overloopsets) in één keer naar Dinamo sturen en daarna wachten
    /// tot ze allemaal teruggemeld zijn; wat niet teruggemeld wordt, gaat daarna nog één voor één (met de bekende herhalingen). Bij 1 of 2 adressen, of
    /// zonder terugmelding van de hardware, gewoon één voor één zoals altijd.
    /// WAAROM (Marco 16-12: "de verkenning loopt nu al uren ... veel te langzaam"; log 15-12 14:05-15:22): 1620 wisselcommando's kostten 25 van de 76 minuten,
    /// omdat elk commando apart op zijn terugmelding wachtte (gemiddeld 0,9 s). Dinamo voert de pulsen toch één voor één uit; door ze meteen allemaal in
    /// de rij te zetten valt het wachten tussen de commando's weg.
    /// </summary>
    internal async Task ZetSamen560(List<KeyValuePair<int, bool>> nodig, bool forceer = false)
    {
        var bron = _hw as IWisselBevestiging;
        // de volledige lijst commando's: meester en volgers, het laatste commando per adres telt
        var lijst = new Dictionary<int, bool>();
        foreach (var (a, v) in nodig)
        {
            if (!forceer && _k.Standen.TryGetValue(a, out var s0) && s0 == v) continue;
            lijst[a] = v;
            foreach (var (vo, dv) in Volgers(a, v)) lijst[vo] = dv;
        }
        if (!forceer) foreach (var a in lijst.Keys.Where(a => _k.Standen.TryGetValue(a, out var s1) && s1 == lijst[a]).ToList()) lijst.Remove(a);
        if (lijst.Count <= 2 || bron is null || Environment.GetEnvironmentVariable("ZONDER560") == "1" || lijst.Keys.Any(_k.GeenTerugmelding553.Contains))
        {
            foreach (var (a, v) in nodig) await ZetAdres(a, v, forceer);
            return;
        }
        if (_hw is IWisselPuls p && p.DinamoHold)
            for (int i = 0; i < 25 && p.DinamoHold; i++) await Wacht(TimeSpan.FromMilliseconds(200));
        await MotorRust621(lijst);
        var voor = lijst.ToDictionary(kv => kv.Key, kv => bron.BevestigingenVan(kv.Key, kv.Value));
        foreach (var (a, v) in lijst)
        {
            _laatsteCmd621[a] = (v, _klok.Nu);
            _hw.ZetWissel(a, v);
            Historie654(a, v);
            _log.Rijden($"Adres {a}: {(v ? "afbuigend" : "rechtdoor")} (samen met {lijst.Count - 1} andere, BUG #560).");
        }
        // wachten tot alles teruggemeld is: per commando ruim 0,5 s (Dinamo-cyclus + puls), plus 4 s marge
        int herh560 = _hw is IWisselPuls hp ? Math.Max(1, hp.WisselHerhalingen) : 1;   // elk datagram is een aparte puls (#352)
        var eind = _klok.Nu + TimeSpan.FromSeconds(4 + 0.6 * lijst.Count * herh560);
        var open = lijst.Keys.ToHashSet();
        while (open.Count > 0 && _klok.Nu < eind)
        {
            await Wacht(TimeSpan.FromMilliseconds(100));
            foreach (var a in open.ToList())
            {
                long n = bron.BevestigingenVan(a, lijst[a]);
                if (n >= 0 && voor[a] >= 0 ? n > voor[a] : false)
                {
                    open.Remove(a);
                    _k.Standen[a] = lijst[a];
                    _geenTerug553.Remove(a);
                    _laatsteTerugmelding553[a] = _klok.Nu;
                }
            }
        }
        await Wacht(TimeSpan.FromMilliseconds(300));   // de tongen de tijd geven
        // niet teruggemeld (of de hardware telt per adres niet): alsnog één voor één, met de gewone herhalingen
        foreach (var a in lijst.Keys.Where(open.Contains).ToList()) await Commando(a, lijst[a]);
    }

    /// <summary>WAT: één adres zetten, met de volger(s) van de overloopset. Zonder <paramref name="forceer"/> alleen als de stand anders is.</summary>
    private async Task ZetAdres(int a, bool afb, bool forceer = false)
    {
        if (!forceer && _k.Standen.TryGetValue(a, out var s) && s == afb) return;
        await Commando(a, afb);
        foreach (var (v, dv) in Volgers(a, afb))
            if (forceer || !_k.Standen.TryGetValue(v, out var sv) || sv != dv) await Commando(v, dv);
    }

    /// <summary>WAT: één wisselcommando naar Dinamo en wachten op de terugmelding (= de puls is gegeven). Komt die niet, dan na een pauze opnieuw, met steeds
    /// langere pauzes (Dinamo voerde soms een tijd niets uit, BUG #173). Na 10 minuten zonder succes wordt Marco gevraagd Dinamo te controleren.</summary>
    /// <summary>BUG #553: per adres de lopende reeks commando's zonder terugmelding (begin, aantal) en het tijdstip van de laatste terugmelding.</summary>
    private readonly Dictionary<int, (DateTime Begin, int Aantal)> _geenTerug553 = new();
    private readonly Dictionary<int, DateTime> _laatsteTerugmelding553 = new();

    /// <summary>
    /// WAT (BUG #621): een wissel nooit binnen enkele seconden eerst de ene en dan de andere kant op sturen. Kreeg een adres net het tegenovergestelde
    /// commando, dan eerst wachten tot er 3 seconden voorbij zijn (MOTORRUST621=seconden om te meten).
    /// WAAROM (hardwarelog Marco 20-12 15:09-15:18): bij elke proef kreeg wissel 9 eerst 'rechtdoor' (route naar het begin) en 0,8 s later 'afbuigend'
    /// (proefstand). Dinamo meldde beide pulsen terug, maar de wissel lag daarna de ene keer zo en de andere keer zo: met precies dezelfde stand reed de
    /// loc de ene keer naar 129 en de andere keer naar 24. Het halveren wees daardoor adres 17 aan, dat op de baan niet bestaat (Marco 20-12).
    /// </summary>
    private async Task MotorRust621(IReadOnlyDictionary<int, bool> komend)
    {
        if (Environment.GetEnvironmentVariable("ZONDER621") == "1") return;
        double rust = double.TryParse(Environment.GetEnvironmentVariable("MOTORRUST621"), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 3.0;
        var tot = DateTime.MinValue; int wie = 0;
        foreach (var (a, v) in komend)
            if (_laatsteCmd621.TryGetValue(a, out var l) && l.Stand != v && l.Tijd + TimeSpan.FromSeconds(rust) > tot) { tot = l.Tijd + TimeSpan.FromSeconds(rust); wie = a; }
        if (tot <= _klok.Nu) return;
        _log.Info($"Wissel {wie} kreeg net het tegenovergestelde commando; even wachten zodat de wisselmotor zeker omloopt (BUG #621, nog niet getest op de baan).");
        await Wacht(tot - _klok.Nu);
    }
    private readonly Dictionary<int, (bool Stand, DateTime Tijd)> _laatsteCmd621 = new();

    private async Task Commando(int a, bool afb)
    {
        if (_k.GeenTerugmelding553.Contains(a)) { _k.Standen[a] = afb; return; }   // BUG #553: onbekende wissel, niet meer sturen
        var bron = _hw as IWisselBevestiging;
        var t0 = _klok.Nu;
        int[] pauzes = { 0, 2, 5, 10, 20, 30 };
        bool gevraagd = false;
        for (int poging = 0; ; poging++)
        {
            _token.ThrowIfCancellationRequested();
            if (_hw is IWisselPuls p && p.DinamoHold)
                for (int i = 0; i < 25 && p.DinamoHold; i++) await Wacht(TimeSpan.FromMilliseconds(200));
            await MotorRust621(new Dictionary<int, bool> { [a] = afb });
            long voor = bron?.BevestigingenVan(a, afb) ?? -1;
            long totaalVoor = bron?.AantalWisselBevestigingen ?? 0;
            _laatsteCmd621[a] = (afb, _klok.Nu);
            _hw.ZetWissel(a, afb);
            Historie654(a, afb);
            _log.Rijden($"Adres {a}: {(afb ? "afbuigend" : "rechtdoor")}{(poging > 0 ? $" (poging {poging + 1})" : "")}.");
            if (bron is null)
            {
                await Wacht(TimeSpan.FromMilliseconds(Math.Max(200, _ins.WisselPauzeMs)));
                _k.Standen[a] = afb;
                return;
            }
            var eind = _klok.Nu + TimeSpan.FromSeconds(4);
            bool ok = false;
            while (_klok.Nu < eind)
            {
                await Wacht(TimeSpan.FromMilliseconds(100));
                if (voor >= 0 ? bron.BevestigingenVan(a, afb) > voor : bron.AantalWisselBevestigingen > totaalVoor) { ok = true; break; }
            }
            if (ok)
            {
                _k.Standen[a] = afb;
                _geenTerug553.Remove(a);
                _laatsteTerugmelding553[a] = _klok.Nu;
                await Wacht(TimeSpan.FromMilliseconds(300));   // de tong de tijd geven
                return;
            }
            // WAT (BUG #553): meer dan 10 keer geen terugmelding van dit adres, terwijl andere adressen in de 10 minuten vóór het begin van die reeks wél
            // teruggemeld werden: dan zit er geen uitgang op dit adres. Het komt op de lijst "onbekende wissels" en wordt niet meer getest.
            // WAAROM (Marco 15-12: "als je merkt dat je van een wissel meer dan 10 keer geen terugmelding hebt gehad en van andere wissels nog wel, mag je hem
            // in een lijst met onbekende wissels zetten"): op de baan met 2 PM32's horen adressen 33-64 bij geen enkele PM32; elk commando daarop werd
            // eindeloos herhaald. Valt de terugmelding van ALLE wissels weg (Dinamo-storing, #419), dan telt dit niet.
            if (!_geenTerug553.TryGetValue(a, out var reeks)) reeks = (_klok.Nu, 0);
            reeks = (reeks.Begin, reeks.Aantal + 1);
            _geenTerug553[a] = reeks;
            // BUG #665: ook NA het begin van deze reeks moet een ander adres teruggemeld zijn (Dinamo werkt nu dus wel). WAAROM (log Marco 24-12 16:09-16:17):
            // toen Dinamo geen enkel wisselcommando meer uitvoerde (Marco ging naar huis), werden adres 2 en 6 (allebei gevonden wissels!) na elkaar als
            // 'onbekende wissel' afgeschreven, omdat er vóór de storing wel terugmeldingen waren. ZONDER665=1 = oud.
            bool anderenWel = _laatsteTerugmelding553.Any(kv => kv.Key != a && kv.Value > reeks.Begin - TimeSpan.FromMinutes(10))
                              && (Environment.GetEnvironmentVariable("ZONDER665") == "1" || _laatsteTerugmelding553.Any(kv => kv.Key != a && kv.Value > reeks.Begin));
            // en een al gevonden wissel heeft per definitie een uitgang: die nooit afschrijven
            if (_k.IsGevonden(a) && Environment.GetEnvironmentVariable("ZONDER665") != "1") anderenWel = false;
            if (reeks.Aantal > 10 && anderenWel)
            {
                _k.GeenTerugmelding553.Add(a);
                _adressen.Remove(a);
                _k.Standen[a] = afb;
                _geenTerug553.Remove(a);
                _log.Vondst($"Adres {a}: {reeks.Aantal} keer geen terugmelding van Dinamo, terwijl andere wissels wel teruggemeld worden. Adres {a} staat nu bij de onbekende wissels en wordt niet meer getest (BUG #553, nog niet getest op de baan).");
                return;
            }
            int pauze = pauzes[Math.Min(poging, pauzes.Length - 1)];
            _log.Waarschuwing($"Wissel {a}: geen terugmelding van Dinamo (niet uitgevoerd). Over {pauze} s opnieuw.");
            // WAT: komt er na een kortsluiting geen enkele wisselterugmelding meer, dan zit het (volgens Marco 14-11 14:33) in de TM-H's: alle rode LEDjes
            // knipperden en alleen spanningsloos maken hielp. Dat kan het programma niet zelf oplossen, dus dan al na 3 minuten vragen in plaats van na 10.
            // WAAROM (BUG #419, 14-11 12:57-13:07): na de kortsluiting in blok 9 en 2 werd "wissel 9 afbuigend" 22 keer niet uitgevoerd.
            bool naKortsluiting = _laatsteKortsluiting419 is DateTime lk && t0 - lk < TimeSpan.FromMinutes(5);
            var vraagNa = naKortsluiting ? TimeSpan.FromMinutes(3) : ZelfZoekenMaximaal;
            // WAT (BUG #689): herstelt de Dinamo-aansturing zichzelf (#669: Reset Fault, daarna opnieuw verbinden), dan hier nog niets vragen. Lukte dat niet,
            // dan stelt #669 de vraag (uit/aan) meteen hier, ook midden in deze wachtlus. Pas na 20 minuten zonder enig resultaat alsnog de oude vraag.
            // WAAROM (log Marco 29-12 08:50-08:57): na 3 minuten kwam de vraag "Dinamo voert geen wisselcommando's uit", terwijl #669 op dat moment al met
            // stap 2 bezig was en om 08:57 zelf herstelde. Marco hoefde niets te doen. Uit: ZONDER689=1.
            if (Environment.GetEnvironmentVariable("ZONDER689") != "1" && _hw is DinamoHardware dh689 && dh689.Herstel669.Seconden > 0)
            {
                if (_uitAan669 is not null) { await DinamoHerstel669(); gevraagd = true; }
                vraagNa = vraagNa < TimeSpan.FromMinutes(20) ? TimeSpan.FromMinutes(20) : vraagNa;
            }
            if (!gevraagd && _klok.Nu - t0 > vraagNa)
            {
                gevraagd = true;
                _log.Waarschuwing($"Dinamo voert al {(_klok.Nu - t0).TotalMinutes:0} minuten geen wisselcommando uit{(naKortsluiting ? " (sinds een kortsluiting)" : "")}: Marco gevraagd Dinamo te controleren (BUG #419).");
                await _vraag("Dinamo voert geen wisselcommando's uit",
                    $"Dinamo meldt al {(_klok.Nu - t0).TotalMinutes:0} minuten geen enkel wisselcommando terug (laatste: wissel {a}){(naKortsluiting ? ", sinds de laatste kortsluiting" : "")}. " +
                    "Kijk of de rode LEDjes op de TM-H's knipperen. Zo ja: maak Dinamo even spanningsloos en zet hem weer aan. Klik daarna op OK.");
            }
            if (pauze > 0) await Wacht(TimeSpan.FromSeconds(pauze));
        }
    }

    // ================================================================ kortsluiting

    /// <summary>
    /// WAT: de loc staat in een kortsluiting na melder <paramref name="melder"/> (rijrichting <paramref name="r"/>). Eerst de adressen in <paramref name="terug"/>
    /// terugzetten (de wissels die voor deze rit anders stonden dan in een stand die bewezen goed ging); helpt dat niet, dan langzaam terugrijden; dan de wissels
    /// van die knoop één voor één proberen. Pas na 10 minuten wordt Marco gevraagd de loc terug te zetten.
    /// WAAROM: Marco 25-10 (BUG #305): zelf oplossen; BUG #169: een wissel van de gesplitste kant bereden: omzetten heft de kortsluiting op.
    /// </summary>
    /// <summary>BUG #414: hoe vaak de kortsluitproef moet lukken voordat een wissel als oorzaak geldt (Marco: "herhaal deze test 3x").</summary>
    private const int KortsluitProefHerhalen = 3;
    private DateTime? _laatsteKortsluiting419;   // BUG #419: tijd van de laatste kortsluiting

    private async Task<bool> HerstelKortsluiting(Dictionary<int, bool> terug, Richting r)
    {
        _k.Kortsluitingen++;
        _laatsteKortsluiting419 = _klok.Nu;   // BUG #419
        _polVrij564 = false;   // BUG #564: na een kortsluiting staat de loc (misschien) nog op de scheiding
        int melder = _k.LocMelder;
        _log.Waarschuwing($"KORTSLUITING na melder {melder} ({r.Tekst()}). Zelf oplossen.");
        _lader666.BijKortsluiting(Ctx666, melder, r);   // BUG #666
        var t0 = _klok.Nu;
        await Stop();
        // 1. de voor deze rit omgezette wissels terug (van de gesplitste kant bereden: dat lost het op)
        // Eén voor één, en na elke wissel kijken: zodra de kortsluiting weg is, gaat er niets meer om (de loc kan dan op een volgende wissel staan).
        var nietGeholpen644 = new List<(int Adres, bool Oud)>();
        _ksOpl644 = null;
        foreach (var (a, v) in terug.Where(kv => Fysiek(kv.Key) != kv.Value).ToList())
        {
            // WAT (BUG #633): is de kortsluiting al weg vóórdat deze wissel teruggaat, dan heeft geen enkele wissel hem opgeheven: niets toeschrijven.
            // WAAROM (log Marco 22-12 16:50:49-16:51:00): Dinamo meldde om 16:50:51.8 al "geen kortsluiting meer", pas om 16:50:58.8 ging wissel 32 terug,
            // en toch stond in het log "wissel 32 terugzetten hief de kortsluiting op" (adres 32 bestaat op de baan niet) en werd dat als hint onthouden.
            // De wissels gaan wel gewoon terug (veilig: zo ging deze rit eerder goed), alleen zonder 'deze wissel hief het op' te onthouden.
            if (Environment.GetEnvironmentVariable("ZONDER633") != "1" && !Kortsluiting())
            {
                foreach (var (a2, v2) in terug.Where(kv => Fysiek(kv.Key) != kv.Value).ToList()) await ZetAdres(a2, v2);
                _log.Info("Zelf opgelost: de kortsluiting was al vanzelf weg; de wissels van deze rit staan weer terug, maar geen wissel wordt als oorzaak onthouden (BUG #633, nog niet getest op de baan).");
                return true;
            }
            bool oud644 = Fysiek(a);
            await ZetAdres(a, v);
            nietGeholpen644.Add((a, oud644));
            if (await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(2)))
            {
                _log.Info($"Zelf opgelost: wissel {a} terugzetten hief de kortsluiting op.");
                OnthoudOnderLoc395(a);
                // BUG #555: onthouden als eerste kandidaat voor het uitzoeken van deze kortsluiting (zie DoeTegenspraak)
                var h555 = $"{melder}|{r}|{a}|{v}"; _k.Hints555[h555] = _k.Hints555.GetValueOrDefault(h555) + 1;
                return true;
            }
        }
        // 1a. POLARITEITSPROEF (BUG #559)
        bool overgeslagen609 = PolUitstellen609();
        if (!overgeslagen609 && await PolariteitsProef559(melder, r)) return true;
        // 1b. KORTSLUITPROEF volgens Marco's stappenplan (14-11, "Stappen plan.docx"; akkoord 09:18 om wissels om te zetten terwijl de loc stilstaat, ook als hij
        // er vlak bij of op staat). WAT: met de loc STIL de wissels van deze plek één voor één omzetten, steeds 5 s wachten (de Dinamo voert elk datagram als
        // aparte puls uit, #352). Verdwijnt de kortsluiting, dan de proef herhalen (terug: kortsluiting moet terugkomen; weer om: weg) tot 3 keer gelukt.
        // Lukt dat, dan blijft de wissel in de stand die de kortsluiting oploste en ligt hij "achter deze sectie".
        // WAAROM: eerder werd eerst teruggereden; dan verdwijnt de kortsluiting doordat de loc wegrijdt en weet je niet welke wissel het was
        // (zo ontstond ook de valse vondst "wissel 3", #406). Met de loc stil kan alleen de wissel de oorzaak zijn.
        // volgorde: de wissels van deze knoop, dan die in de buurt van deze melder, dan de rest
        // BUG #563: daarna eerst de kansrijke adressen (dezelfde groep van 32 als de al gevonden wissels), dan de rest
        var kans563 = KansrijkeAdressen563();
        var proefKand = _k.RelevantInKnoop(melder, r).Concat(_adressen.Where(a => _k.Zone(a).Contains(melder) || _k.Zone(a).Contains(_k.LocVia)))
                          .Concat(_adressen.Where(kans563.Contains)).Concat(_adressen).Distinct().ToList();
        // WAT (BUG #644): lukte de kortsluitproef niet en hielp het terugzetten van precies één wissel van deze rit ook niet (die wissel ligt bij de melders
        // van de grens waarop de loc staat), dan gaat die wissel weer in de stand waarmee de loc eroverheen reed en komt de kortsluitproef nog één keer.
        // WAAROM (Marco 24-12 10:27, "klem tussen wissel 1 en 2, beide rechtdoor, ze moesten beide afbuigend"): de proef zette wissel 1 afbuigend; de loc reed
        // via 12 de overloop in en liep vast tegen wissel 2 (rechtdoor). Wissel 1 terugzetten hielp niet (de loc stond er al op) en daarna stonden beide verkeerd:
        // geen enkele losse wissel kon het nog oplossen. Staat wissel 1 weer zoals de loc eroverheen reed, dan lost wissel 2 alleen het op.
        // Pas NA de gewone kortsluitproef (eerst ervoor gaf in de simulatie minder vondsten, bijvoorbeeld 'wissel 1 na melder 1').
        for (int ronde644 = 0; ronde644 < 2; ronde644++)
        {
        if (ronde644 == 1)
        {
            if (!(Kortsluiting() && nietGeholpen644.Count == 1 && _grens605 is (int gv644, int gn644) && gv644 == melder
                  && (_k.Zone(nietGeholpen644[0].Adres).Contains(melder) || _k.Zone(nietGeholpen644[0].Adres).Contains(gn644))
                  && Fysiek(nietGeholpen644[0].Adres) != nietGeholpen644[0].Oud && Environment.GetEnvironmentVariable("ZONDER644") != "1")) break;
            var (a644, oud644) = nietGeholpen644[0];
            await ZetAdres(a644, oud644);
            _log.Info($"Terugzetten van wissel {a644} hielp niet en de kortsluitproef ook niet: wissel {a644} weer in de stand waarmee de loc eroverheen reed (de loc staat er waarschijnlijk op), daarna de kortsluitproef nog een keer (BUG #644, nog niet getest op de baan).");
            if (await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(2))) { _log.Info("Zelf opgelost: de kortsluiting is weg."); return true; }
        }
        foreach (var a in proefKand)
        {
            if (ronde644 == 1 && a == nietGeholpen644[0].Adres) continue;
            if (_klok.Nu - t0 >= (ronde644 == 0 ? ZelfZoekenMaximaal / 2 : ZelfZoekenMaximaal * 0.8)) break;
            if (!Kortsluiting()) { _log.Info("Zelf opgelost: de kortsluiting is weg."); return true; }
            bool oud = Fysiek(a);
            await ZetAdres(a, !oud);
            // WAT (BUG #628): na het omzetten 2,5 s wachten of de kortsluiting verdwijnt (was 5 s); ZetAdres wacht al op de terugmelding van Dinamo (= de puls is gegeven).
            // WAAROM (hardwarelog Marco 22-12): in alle gevallen waarin een wissel de kortsluiting ophief, meldde Dinamo dat 0,4-0,8 s na de terugmelding. De proef
            // over alle 32 adressen kostte met 5 s per adres zo'n 4 minuten (08:58:56-09:03:01). KSPROEF628=seconden om te meten.
            double wacht628 = Environment.GetEnvironmentVariable("ZONDER628") == "1" ? 5.0
                : double.TryParse(Environment.GetEnvironmentVariable("KSPROEF628"), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var w628) ? w628 : 2.5;
            if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(wacht628))) { await ZetAdres(a, oud); await Wacht(TimeSpan.FromSeconds(1)); continue; }
            // herhalen: terug moet de kortsluiting teruggeven, weer om moet hem opheffen
            int gelukt = 1;
            while (gelukt < KortsluitProefHerhalen)
            {
                await ZetAdres(a, oud);
                // BUG #593: wachten tot de kortsluiting terugkomt (Dinamo meldt hem pas na ongeveer een seconde), niet na 0,7 s al "kwam niet terug"
                if (Environment.GetEnvironmentVariable("ZONDER593") != "1") { if (!await WachtOpKortsluiting593(TimeSpan.FromSeconds(5))) break; }
                else if (await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(5))) break;          // kwam niet terug: niet zeker
                await ZetAdres(a, !oud);
                if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(5))) break;         // ging niet weg: niet zeker
                gelukt++;
            }
            if (gelukt >= KortsluitProefHerhalen && !Kortsluiting())
            {
                _log.Vondst($"Kortsluitproef na melder {melder} ({r.Tekst()}): wissel {a} {(!oud ? "afbuigend" : "rechtdoor")} hief de kortsluiting {gelukt} keer op; deze wissel ligt achter deze sectie en blijft zo staan (stappenplan Marco 14-11, BUG #414, nog niet getest op de baan).");
                OnthoudOnderLoc395(a);
                _k.ProefOplossingen.Add($"{melder}|{r}|{a}|{!oud}");   // BUG #421: later de stap met deze stand opnieuw rijden
                // BUG #605: stond de loc op de grens met de volgende melder, dan ligt de wissel tussen die twee secties (voor het melderschema)
                if (_grens605 is (int g0, int g1) && g0 == melder) { _k.ProefNaar605[$"{melder}|{r}|{a}"] = g1; _ksOpl644 = (melder, a, !oud); }   // BUG #647
                return true;
            }
            // niet zeker: zorg dat de kortsluiting weg is als dat met deze stand kan, anders terug naar de oude stand
            if (Kortsluiting()) { await ZetAdres(a, !Fysiek(a)); await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(5)); }
            if (!Kortsluiting()) { _log.Info($"Kortsluiting weg na omzetten van wissel {a}, maar de herhaling klopte niet ({gelukt} van {KortsluitProefHerhalen}): niet als oorzaak vastgelegd (BUG #414)."); return true; }
        }
        }
        // WAT (BUG #648): hielp geen enkele losse wissel, dan twee wissels tegelijk omzetten: de gevonden wissels die bij de melders liggen waar de loc nu
        // staat (of net stond).
        // WAAROM (Marco 24-12 12:25, "ik heb de loc op de kortsluiting tussen wissel 1 en 2 laten staan"): bij het hervatten staat de loc al klem in de
        // overloop met beide wissels verkeerd; er is dan geen proefwissel om terug te zetten (#644) en één wissel alleen helpt niet. ZONDER648=1 = uit.
        // Standaard UIT (MET648=1 = aan): in de simulatie kopsporen vuil (zaad 4, start 17) gaf het samen omzetten van paren 4 valse wissels; #649 (alles in één
        // keer, daarna één voor één terug) lost dezelfde klem op zonder dat (test KlemBijHervatten648Test).
        if (Kortsluiting() && Environment.GetEnvironmentVariable("MET648") == "1" && _klok.Nu - t0 < ZelfZoekenMaximaal * 0.9)
        {
            _monitor.Bijwerken();
            var plek648 = new HashSet<int>(_monitor.Bezet) { melder };
            if (_k.LocVia > 0) plek648.Add(_k.LocVia);
            if (_grens605 is (int g648a, int g648b)) { plek648.Add(g648a); plek648.Add(g648b); }
            var kand648 = _adressen.Where(a => _k.IsGevonden(a) && _k.Zone(a).Overlaps(plek648)).Take(6).ToList();
            if (kand648.Count >= 2)
                _log.Stap($"Geen enkele losse wissel hief de kortsluiting op; nu twee wissels tegelijk omzetten (wissels bij melder {string.Join(", ", plek648.Where(x => x > 0).OrderBy(x => x))}: {string.Join(", ", kand648)}; BUG #648, nog niet getest op de baan).");
            for (int i = 0; i < kand648.Count && Kortsluiting(); i++)
            for (int j = i + 1; j < kand648.Count && Kortsluiting(); j++)
            {
                if (_klok.Nu - t0 >= ZelfZoekenMaximaal * 0.9) break;
                int a1 = kand648[i], a2 = kand648[j];
                bool o1 = Fysiek(a1), o2 = Fysiek(a2);
                await ZetAdres(a1, !o1); await ZetAdres(a2, !o2);
                if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(2.5))) { await ZetAdres(a1, o1); await ZetAdres(a2, o2); await Wacht(TimeSpan.FromSeconds(1)); continue; }
                // Geen herhaling ter bevestiging: de twee wissels gaan na elkaar om, en terug-en-weer onder een stilstaande loc gaf in de simulatie juist een
                // nieuwe kortsluiting (eerst de ene wissel terug = 'omgezet onder de loc'). Alleen gevonden wissels bij de melders van de loc doen mee.
                OnthoudOnderLoc395(a1); OnthoudOnderLoc395(a2);
                // (geen overloop leren uit #648: samen omzetten zegt niet dat ze allebei nodig waren; in de simulatie gaf dat de valse overloop 5+10)
                _log.Vondst($"Kortsluitproef na melder {melder} ({r.Tekst()}): wissel {a1} {(!o1 ? "afbuigend" : "rechtdoor")} en wissel {a2} {(!o2 ? "afbuigend" : "rechtdoor")} SAMEN hieven de kortsluiting op (een overloop: twee wissels samen); ze blijven zo staan (BUG #648, nog niet getest op de baan).");
                return true;
            }
        }
        // BUG #609: de polariteitsproef was uitgesteld omdat hij op deze baan steeds niets opleverde; de kortsluitproef hielp ook niet, dan nu toch proberen
        if (overgeslagen609 && Kortsluiting() && await PolariteitsProef559(melder, r)) return true;
        // 2. langzaam terugrijden (van het puntstuk af)
        for (int poging = 0; poging < 2; poging++)
        {
            StuurSnelheid(Math.Max(1, _ins.Kruipsnelheid), r.Om(), BlokkenVoor(_monitor.Bezet, alles: true));
            bool weg = await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(8));
            await Wacht(TimeSpan.FromSeconds(1));
            await Stop();
            if (weg && !Kortsluiting()) { _log.Info("Zelf opgelost: langzaam terugrijden hief de kortsluiting op."); return true; }
        }
        // WAT (BUG #649, idee van Marco 24-12 12:50): hielpen de losse wissels en het langzaam terugrijden niet (en, met MET648, ook twee wissels samen niet),
        // (pas NA het terugrijden: ervoor gaf het in de simulatie met vuil spoor valse wissels, zoals adres 11, door een adres dat toevallig 'nodig' leek) dan ALLE adressen in één keer naar afbuigend (en daarna naar rechtdoor).
        // Komt de loc daarmee los, dan gaan de adressen één voor één terug naar hun oude stand; komt de kortsluiting dan terug, dan is die wissel nodig en gaat
        // hij weer om. Wat overblijft is de combinatie die de loc vrijmaakte (bijvoorbeeld een overloop van twee wissels). ZONDER649=1 = uit.
        // WAAROM: een loc die op de puntstukken van meer dan twee verkeerd staande wissels staat, of een wissel die nog niet gevonden is, komt met losse
        // wissels of paren nooit vrij.
        if (Kortsluiting() && Environment.GetEnvironmentVariable("ZONDER649") != "1" && _klok.Nu - t0 < ZelfZoekenMaximaal * 0.9)
        {
            foreach (bool afb649 in new[] { true, false })
            {
                if (!Kortsluiting()) break;
                var oud649 = _adressen.ToDictionary(a => a, Fysiek);
                var alles649 = _adressen.Where(a => oud649[a] != afb649).ToDictionary(a => a, _ => afb649);
                if (alles649.Count == 0) continue;
                _log.Stap($"Losse wissels en terugrijden hielpen niet: alle adressen in één keer naar {(afb649 ? "afbuigend" : "rechtdoor")} (idee Marco 24-12, BUG #649, nog niet getest op de baan).");
                // met ZetAdres (zoals de kortsluitproef): ZetStand slaat wissels onder de loc over (#395), en juist die moeten hier mee
                foreach (var (a, v) in alles649) await ZetAdres(a, v);
                if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4))) { foreach (var a in alles649.Keys) await ZetAdres(a, oud649[a]); await Wacht(TimeSpan.FromSeconds(1)); continue; }
                // los: de adressen één voor één terug (eerst die verder van de loc), en houden wat nodig is
                _monitor.Bijwerken();
                var plek649 = new HashSet<int>(_monitor.Bezet) { melder };
                var volgorde649 = alles649.Keys.OrderBy(a => _k.Zone(a).Overlaps(plek649) ? 1 : 0).ToList();
                var nodig649 = new List<int>();
                foreach (var a in volgorde649)
                {
                    await ZetAdres(a, oud649[a]);
                    if (await WachtOpKortsluiting593(TimeSpan.FromSeconds(2.5))) { await ZetAdres(a, afb649); nodig649.Add(a); await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4)); }
                }
                foreach (var a in nodig649) OnthoudOnderLoc395(a);
                if (nodig649.Count == 2 && !Kortsluiting()) LeerOverloop651(nodig649[0], afb649, nodig649[1], afb649, $"alles omzetten na melder {melder}, #649");
                if (Kortsluiting()) { _log.Info("Na het terugzetten bleef de kortsluiting staan (BUG #649); verder zoeken."); break; }
                _log.Vondst($"Kortsluitproef na melder {melder} ({r.Tekst()}): alle adressen {(afb649 ? "afbuigend" : "rechtdoor")} maakte de loc los; nodig bleek: wissel {string.Join(", ", nodig649)} {(afb649 ? "afbuigend" : "rechtdoor")} (BUG #649, nog niet getest op de baan).");
                return true;
            }
        }
        // 3. de wissels van deze knoop (en daarna alle adressen) één voor één proberen
        var kandidaten = _k.RelevantInKnoop(melder, r).Concat(_adressen).Distinct().ToList();
        while (_klok.Nu - t0 < ZelfZoekenMaximaal)
        {
            foreach (var a in kandidaten)
            {
                // WAT (BUG #637): is de kortsluiting al weg vóór deze wissel om gaat, dan heeft geen wissel hem opgeheven: niets toeschrijven.
                // WAAROM (controle Marco 23-12 08:34-08:39): Dinamo meldde om 08:39:22.0 "geen kortsluiting meer"; daarna pas ging wissel 27 om (bestaat niet),
                // en het log zei "wissel 27 omzetten hief de kortsluiting op".
                if (Environment.GetEnvironmentVariable("ZONDER637") != "1" && !Kortsluiting()) { _log.Info("Zelf opgelost: de kortsluiting was al weg; geen wissel als oorzaak onthouden (BUG #637, nog niet getest op de baan)."); return true; }
                bool oud = Fysiek(a);
                await ZetAdres(a, !oud);
                if (await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(3)))
                {
                    _log.Info($"Zelf opgelost: wissel {a} omzetten hief de kortsluiting op.");
                    { var k687 = $"{melder}|{r}|{a}|{!oud}"; _k.KsOpgelost687[k687] = _k.KsOpgelost687.GetValueOrDefault(k687) + 1; }   // BUG #687 (alleen tabel)
                    // BUG #395: deze wissel ligt dus onder of vlak bij de loc. Niet terugzetten zolang de loc op deze melder(s) staat (simulatie: wissel 14 hief de kortsluiting
                    // op melder 8 op; de volgende proef zette hem meteen terug, met de loc nog op 8 = omgezet onder de loc).
                    OnthoudOnderLoc395(a);
                    return true;
                }
                await ZetAdres(a, oud);
                if (_klok.Nu - t0 >= ZelfZoekenMaximaal) break;
            }
            StuurSnelheid(Math.Max(1, _ins.Kruipsnelheid), r.Om(), BlokkenVoor(_monitor.Bezet, alles: true));
            await Wacht(TimeSpan.FromSeconds(6));
            await Stop();
            if (!Kortsluiting()) { _log.Info("Zelf opgelost: terugrijden hief de kortsluiting op."); return true; }
        }
        _log.Waarschuwing("Zelf oplossen lukte niet in 10 minuten. Gebruiker heeft de loc gevraagd terug te zetten.");
        int doel = _k.LocVia > 0 ? _k.LocVia : melder;
        // WAT (BUG #646): staat er nog een blok in kortsluiting, dan in de vraag zeggen dat de melders van dat blok niet gelezen worden tot de kortsluiting weg is.
        // WAAROM (Marco 24-12 10:37-10:48): hij zette de loc op 11, maar het scherm bleef 12 bezet tonen. Dinamo zet een blok in kortsluiting spanningsloos en
        // meldt dan van de melders in dat blok niets meer (11 minuten geen enkele melderwijziging); pas na 'geen kortsluiting meer in blok 2' kwam 11 binnen.
        string extra646 = "";
        if (_hw is IBlokAlarmBron ab646 && ab646.ActieveAlarmBlokken.ToList() is { Count: > 0 } alarm646)
        {
            var mel646 = _k.Blokken.Where(kv => alarm646.Contains(kv.Value)).Select(kv => kv.Key).OrderBy(x => x).ToList();
            extra646 = $"\n\nLet op: blok {string.Join(", ", alarm646)} staat nog in kortsluiting. Dinamo zet dat blok spanningsloos en kan de melders daarin" +
                       (mel646.Count > 0 ? $" ({string.Join(", ", mel646)})" : "") + " pas weer lezen als de kortsluiting weg is (loc eraf of Dinamo resetten). Tot die tijd toont het scherm nog de oude stand.";
            _log.Info($"Blok {string.Join(", ", alarm646)} staat nog in kortsluiting: de melders daarin worden niet gelezen tot de kortsluiting weg is (BUG #646).");
        }
        await _vraag("Loc terugzetten", $"De loc zit na melder {melder} in een kortsluiting die niet zelf op te lossen was. Zet de loc met de hand op melder {doel}, zodat de verkenning verder kan, en klik op OK.{extra646}");
        await Wacht(TimeSpan.FromSeconds(2));
        _monitor.Bijwerken();
        _k.LocMelder = doel; _k.LocVia = 0;
        return !Kortsluiting();
    }

    /// <summary>
    /// WAT (BUG #559): staat de loc op een blokscheiding (twee blokken bezet of in alarm), dan eerst de polariteit van de blokken één voor één omdraaien,
    /// met de loc stil (eerst het blok waar hij naartoe reed). Verdwijnt de kortsluiting, dan 3 keer bevestigen (terug: kortsluiting komt terug; weer om:
    /// weg), net als de kortsluitproef van Marco (#414). Lukt dat, dan wordt de scheiding geleerd: voortaan krijgt dat blok vóór de overgang de juiste
    /// polariteit (zie <see cref="PolVoorOvergang559"/>).
    /// WAAROM (Marco 16-12): de verkenner bleef hangen op een kortsluiting die hij niet kon oplossen, waarschijnlijk op een keerdriehoek. Daar zit de
    /// kortsluiting in de blokscheiding zelf (linker rail tegen rechter rail); geen wissel en geen terugrijden lost dat op.
    /// </summary>
    /// <summary>WAT (BUG #609): de polariteitsproef uitstellen (eerst de kortsluitproef met de wissels) als hij op deze baan al 3 keer na elkaar niets
    /// opleverde, er nog geen enkele polariteitsscheiding geleerd is en er geen keerlus bewezen is. Hielp de kortsluitproef dan ook niet, dan komt de
    /// polariteitsproef alsnog (niets wordt uitgesloten, het programma blijft zelflerend).
    /// WAAROM (log Marco 20-12 09:25-09:55, Miniworld-baan zonder keerlus): bij elke kortsluiting op een blokgrens eerst ~10 s polariteit omdraaien, geen
    /// enkele keer met resultaat; daarna loste de kortsluitproef (wissel 5, 9, 10) het steeds op.</summary>
    private bool PolUitstellen609()
    {
        if (Environment.GetEnvironmentVariable("ZONDER609") == "1" || !_hw.OndersteuntPolariteit) return false;
        if (_k.PolNutteloos609 < 3 || _k.PolGrenzen559.Count > 0 || _k.KeerlusBewezen559) return false;
        if (!_pol609Gemeld) { _log.Info($"De polariteitsproef leverde op deze baan {_k.PolNutteloos609} keer na elkaar niets op: voortaan eerst de wissels proberen, de polariteit pas als dat niet helpt (BUG #609, nog niet getest op de baan)."); _pol609Gemeld = true; }
        return true;
    }
    private bool _pol609Gemeld;

    private async Task<bool> PolariteitsProef559(int melder, Richting r)
    {
        if (!_hw.OndersteuntPolariteit || Environment.GetEnvironmentVariable("ZONDER559") == "1") return false;
        var bezet = _monitor.Bezet.ToList();
        var alarm = _hw is IBlokAlarmBron ab ? ab.ActieveAlarmBlokken.ToList() : new List<int>();
        int? BlokVan(int m) => _k.Blokken.TryGetValue(m, out var b) ? b : null;
        // de melder aan de andere kant van de scheiding: een andere bezette melder in een ander blok, anders de vorige melder
        int ander = bezet.FirstOrDefault(m => m != melder && BlokVan(m) is int ba && alarm.Contains(ba) && BlokVan(melder) != ba);
        if (ander == 0) ander = bezet.FirstOrDefault(m => m != melder && BlokVan(m) is int bm && BlokVan(melder) is int bn && bm != bn);
        if (ander == 0) ander = bezet.FirstOrDefault(m => m != melder);
        if (ander == 0) ander = _k.LocVia;
        var kandidaten = new List<int>();
        void Voeg(int? b) { if (b is int x && x > 0 && !kandidaten.Contains(x)) kandidaten.Add(x); }
        Voeg(BlokVan(melder));
        foreach (var b in alarm) Voeg(b);
        Voeg(ander > 0 ? BlokVan(ander) : null);
        foreach (var m in bezet) Voeg(BlokVan(m));
        // alleen zinvol op een scheiding: minstens twee verschillende blokken betrokken
        if (kandidaten.Count < 2) return false;
        _log.Stap($"Polariteitsproef na melder {melder} ({r.Tekst()}): de loc staat stil op een blokscheiding (blok {string.Join(", ", kandidaten)}); eerst de polariteit per blok omdraaien (keerdriehoek/keerlus, BUG #559).");
        foreach (var b in kandidaten)
        {
            if (!Kortsluiting()) { _log.Info("Zelf opgelost: de kortsluiting is weg."); if (b == kandidaten[0]) _k.PolNutteloos609++; return true; }   // BUG #609: de proef zelf deed niets
            bool oud = Pol559(b);
            ZetPol559(b, !oud, "polariteitsproef");
            if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4))) { ZetPol559(b, oud, "polariteitsproef terug"); await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(1)); continue; }
            int gelukt = 1;
            bool met593 = Environment.GetEnvironmentVariable("ZONDER593") != "1";
            while (gelukt < KortsluitProefHerhalen)
            {
                ZetPol559(b, oud, "polariteitsproef, herhaling");
                // WAT (BUG #593): wachten tot de kortsluiting TERUGKOMT (hoogstens 4 s). WAAROM (log Marco 17-12 15:00-15:44, melder 153): Dinamo meldt een
                // kortsluiting pas na ongeveer een seconde; er werd maar 0,7 s gewacht, dus "kwam niet terug", en blok 9 bleef in de foute stand staan. Elke
                // volgende rit gaf weer kortsluiting: 45 minuten lang dezelfde lus.
                if (met593) { if (!await WachtOpKortsluiting593(TimeSpan.FromSeconds(4))) break; }
                else if (await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4))) break;          // kwam niet terug: niet zeker
                ZetPol559(b, !oud, "polariteitsproef, herhaling");
                if (!await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4))) break;         // ging niet weg: niet zeker
                gelukt++;
            }
            if (Kortsluiting()) { ZetPol559(b, !Pol559(b), "polariteitsproef"); await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(4)); }
            if (Kortsluiting()) continue;
            if (gelukt < KortsluitProefHerhalen)
            {
                // WAT (BUG #593): het blok blijft in de stand die de kortsluiting ophief (niet terug naar de stand die kortsluiting gaf). Gebeurt hetzelfde bij
                // deze melder en dit blok voor de tweede keer, dan geldt het toch als geleerd (Marco 17-12: "als je dat toch 1 keer hebt, dan kan je dat
                // voorkomen bij een volgende rit").
                if (met593 && Pol559(b) == oud) { ZetPol559(b, !oud, "polariteitsproef: de stand zonder kortsluiting houden"); await WachtOpGeenKortsluiting(TimeSpan.FromSeconds(2)); }
                string sleutel593 = $"{melder}|{b}";
                int keer593 = _k.PolHint593[sleutel593] = _k.PolHint593.GetValueOrDefault(sleutel593) + 1;
                if (!met593 || keer593 < 2)
                {
                    _log.Info($"Kortsluiting weg na het omdraaien van de polariteit van blok {b}, maar de herhaling klopte niet ({gelukt} van {KortsluitProefHerhalen}): nog niet vastgelegd (BUG #559/#593).");
                    return true;
                }
                _log.Info($"Bij melder {melder} hief het omdraaien van blok {b} de kortsluiting nu {keer593} keer op: dat geldt als geleerd (BUG #593, nog niet getest op de baan).");
            }
            // vastleggen: welke twee melders en blokken liggen aan weerszijden van de scheiding?
            int? bMelder = BlokVan(melder), bAnder = ander > 0 ? BlokVan(ander) : null;
            if (bMelder is null && bAnder is int ba0 && ba0 != b) bMelder = b;
            if (bAnder is null && bMelder is int bm0) bAnder = bm0 == b ? kandidaten.FirstOrDefault(x => x != b) : b;
            if (ander > 0 && bMelder is int bm1 && bAnder is int ba1 && bm1 != ba1 && bm1 > 0 && ba1 > 0)
            {
                bool tegen = Pol559(bm1) != Pol559(ba1);
                _k.LegPolGrens559(melder, ander, bm1, ba1, tegen);
                // Ligt de andere melder vóór de loc (niet de melder waar hij vandaan kwam), dan is de stap melder -> ander nu ook gezien: de loc overbrugt
                // de scheiding. Vastleggen, zodat bekend is aan welke kant van melder 'melder' de andere melder ligt (nodig om bij een keerlus te zien dat de
                // loc later vanaf die kant terugkomt en dus 'andersom' rijdt).
                if (ander != _k.LocVia && bezet.Contains(ander) && !_k.Stappen.Any(x => x.Melder == melder && x.Richting == r && x.Uitkomst == ander))
                    _k.Leg(_k.LocVia, melder, r, HuidigeStand(), ander, _klok.Nu);
                _log.Vondst($"Polariteitsproef na melder {melder} ({r.Tekst()}): blok {b} omdraaien hief de kortsluiting {gelukt} keer op. De scheiding tussen melder {ander} (blok {ba1}) en melder {melder} (blok {bm1}) vraagt {(tegen ? "TEGENGESTELDE" : "gelijke")} polariteit{(tegen ? ": hier zit een keerdriehoek of keerlus" : "")}. Dat wordt voortaan vóór de overgang goed gezet (BUG #559, nog niet getest op de baan).");
            }
            else
                _log.Vondst($"Polariteitsproef na melder {melder} ({r.Tekst()}): blok {b} omdraaien hief de kortsluiting {gelukt} keer op, maar welke twee melders bij de scheiding horen is nog onbekend; niet vastgelegd (BUG #559).");
            _k.PolNutteloos609 = 0;   // BUG #609: de proef hielp
            return true;
        }
        _k.PolNutteloos609++;   // BUG #609: geen enkel blok hielp
        return false;
    }

    /// <summary>BUG #593: wacht tot er een kortsluiting gemeld wordt (true) of tot de tijd om is (false).</summary>
    private async Task<bool> WachtOpKortsluiting593(TimeSpan max)
    {
        var eind = _klok.Nu + max;
        while (_klok.Nu < eind)
        {
            await Wacht(TimeSpan.FromMilliseconds(100));
            if (Kortsluiting()) return true;
        }
        return false;
    }

    /// <summary>WAT (BUG #631): de loc stoppen en kijken of de kortsluiting een korte piek was: binnen 5 s vanzelf weg (#639) en daarna 6 s niet terug.
    /// Geeft true als het een piek was (de rit mag dan verder). Er gaat hier geen wissel om.</summary>
    private async Task<bool> KortsluitPiek631(int melder, Richting h)
    {
        var t0 = _klok.Nu;
        await Stop();
        // (3 s: op de baan duurde zo'n piek 0,6-2,2 s, log 22-12 16:50:49)
        // BUG #639 (controle Marco 23-12 13:31:25: piek van 3,2-3,6 s telde als kortsluiting): 5 s na het begin, en minstens 1,5 s na het stoppen
        // (het stoppen zelf kan op de baan seconden duren: 08:41 was de piek pas na 7,1 s 'weg' gemeten).
        var tot = Environment.GetEnvironmentVariable("ZONDER639") == "1" ? t0 + TimeSpan.FromSeconds(3)
            : new[] { t0 + TimeSpan.FromSeconds(5), _klok.Nu + TimeSpan.FromSeconds(1.5) }.Max();
        while (Kortsluiting() && _klok.Nu < tot) await Wacht(TimeSpan.FromMilliseconds(100));
        if (Kortsluiting()) return false;
        var weg = _klok.Nu;
        var eind = weg + TimeSpan.FromSeconds(6);
        while (_klok.Nu < eind)
        {
            await Wacht(TimeSpan.FromMilliseconds(200));
            if (Kortsluiting()) return false;
        }
        _k.Pieken631++;
        _log.Waarschuwing($"Kortsluiting na melder {melder} ({h.Tekst()}) was na {(weg - t0).TotalSeconds:0.0} s vanzelf weg en kwam niet terug: een korte kortsluitpiek " +
                          $"(bijv. bij het oversteken van een blokgrens), geen echte kortsluiting. De loc rijdt verder ({_k.Pieken631}e keer, BUG #631, nog niet getest op de baan).");
        return true;
    }

    private async Task<bool> WachtOpGeenKortsluiting(TimeSpan max)
    {
        var eind = _klok.Nu + max;
        while (_klok.Nu < eind)
        {
            await Wacht(TimeSpan.FromMilliseconds(100));
            if (!Kortsluiting()) { await Wacht(TimeSpan.FromMilliseconds(600)); if (!Kortsluiting()) return true; }
        }
        return !Kortsluiting();
    }
}
