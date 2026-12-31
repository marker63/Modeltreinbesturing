using Modeltreinbesturing.Hardware;
using Baanverkenner.Kern.Aanpassingen;

namespace Baanverkenner.Kern;

/// <summary>
/// BAANVERKENNER MODULE 2 (Marco 27-10: "een compleet nieuwe tweede versie ... zodat ik kan kiezen welke ik gebruik").
///
/// WAT: verkent de baan opnieuw van de grond af, volgens het stappenplan van 27-10:
///   1. Basis: Dinamo-wachtrij leeg, één puls per wisselcommando, wachten op de terugmelding, nooit een wissel omzetten bij de loc.
///   2. Geraamte: met alle wissels in de basisstand rijden tot de lus rond is (melders, volgorde, richting).
///   3. Wissels zoeken: alle nog niet gevonden adressen tegelijk omzetten en een bekend stuk rijden; gebeurt er iets anders, dan wordt
///      met halveren (de helft van de adressen terug) uitgezocht welk adres het was. Daarna heen en weer om de andere stand te rijden.
///   4. Standen per overgang: elke stap wordt met de standen van de wissels in die knoop vastgelegd, in beide richtingen.
///   5. Doodlopende einden en uitwegen: geen nieuwe melder = doodlopend; een stap die alleen kortsluiting geeft wordt met andere
///      wisselstanden opnieuw geprobeerd.
///   6. Blokken: bij elke parkeerplek een kort rijcommando per Dinamo-blok (buurblokken eerst).
///   7. Volledig: alle melders, beide kanten, alle adressen getest, alle blokken; daarna de baankaart (zelfde formaat als module 1).
///
/// WAAROM zo: module 1 groeide in 357 bugfixes uit tot een verzameling uitzonderingen. Module 2 heeft één regel voor alles:
/// "rij alleen wat al eens gelukt is; iets nieuws is altijd een bewuste proef, en na een proef rijdt de loc langs dezelfde weg terug
/// voordat er een wissel terug gaat". Kennis staat op één plek (<see cref="Kennis2"/>), de baankaart wordt daaruit gemaakt.
///
/// Nog niet getest op de baan; wel volledig in de simulatie met Marco's echte aansluiting (overloopsets 5+6 en 2+1, wissel 6 omgekeerd, keerlus).
/// </summary>
public partial class BaanVerkenner2 : IBaanVerkenner
{
    private readonly IHardwareInterface _hw;
    private readonly VerkenInstellingen _ins;
    private readonly IKlok _klok;
    private readonly VerkenLog _log;
    private readonly Func<string, string, Task<bool>> _vraag;
    private readonly VerkenStatus _status;
    private Kennis2 _k;
    private readonly MelderMonitor _monitor;
    private readonly bool _hervat;
    private CancellationToken _token;
    private volatile bool _gepauzeerd;
    private string _fase = "Voorbereiden";
    private string _bezig = "";

    /// <summary>Overloopsets uit de instellingen (meester, volger): de volger schakelt altijd mee naar dezelfde stand op de baan.</summary>
    private readonly List<(int Meester, int Volger)> _paren;
    private readonly HashSet<int> _omgekeerd;
    /// <summary>De adressen die module 2 zelf omzet en test: alle wisseladressen behalve de volgers van een overloopset.</summary>
    private readonly List<int> _adressen;

    public event Action<VerkenVoortgang>? VoortgangGewijzigd;
    public Action<VerkenStatus>? Bewaren { get; set; }
    public KoploperReferentie? Referentie { get; set; }
    public VerkenLog Log => _log;
    public Baankaart Kaart => _status.Kaart;

    /// <summary>WAT (BUG #654, Marco 24-12: "toon ook alle variabelen, timers en wisselstanden duidelijk in de logging"): één regel met de toestand bij elke taak:
    /// waar de loc staat, alle wisselstanden (afbuigend), geleerde overloopsets, tellers (ritten, kortsluitingen, proeven, mislukte/overgeslagen taken) en
    /// hoe lang de laatste kortsluiting geleden is. Zo is in het logboek zonder zoeken te zien waarmee de taak begint.</summary>
    /// <summary>BUG #657: tekstdelen van taken die op verzoek uit het stuurbestand worden overgeslagen.</summary>
    private readonly List<string> _overslaan657 = new();

    /// <summary>
    /// WAT (BUG #657, idee van Marco 24-12: "via een file in de bekende directory het verloop van het programma aanpassen"): vóór elke taak kijkt de verkenner
    /// of er een bestand STUUR.txt in de map van de tussenstanden staat (standaard C:\Marco). Elke regel is één opdracht; daarna wordt het bestand hernoemd
    /// naar STUUR_verwerkt_datum_tijd.txt en staat in het logboek wat er met elke regel gebeurd is. Zo kan Claude (of Marco) tijdens het rijden bijsturen
    /// zonder nieuwe versie. Alleen deze opdrachten bestaan; al het andere wordt genegeerd:
    ///   OVERLOOP a b            wissel a en b zijn een overloop (beide afbuigend samen, beide rechtdoor samen), zie #651
    ///   OVERLOOP a afb b recht  idem met eigen Dinamo-standen (als een wissel omgekeerd aangesloten is, #692)
    ///   STOORDER m richting a s bij de stap na melder m (vooruit/achteruit) geeft wissel a in de andere stand dan s (afbuigend/rechtdoor) kortsluiting (#653)
    ///   VERGEET m richting u    vergeet de waarnemingen "na melder m (richting) -> u" (u = melder, kortsluiting of doodlopend)
    ///   SLA OVER tekst          sla taken over waarvan de omschrijving deze tekst bevat
    ///   SCHAKEL NAAM=waarde     zet een proef-schakelaar (zoals ZONDER644=1 of MET641=1) voor deze sessie
    ///   ZET naam waarde         afstelwaarde veranderen (BUG #667), bijv. ZET LusDrempel 2; "ZET ?" zet alle waarden in het logboek
    ///   ERVARING WEG            het ervaringsgeheugen van eerdere verkenningen wissen (BUG #668)
    ///   NOTITIE tekst           alleen in het logboek
    ///   STOP                    de verkenning netjes stoppen (de voortgang blijft bewaard)
    /// Geeft true bij STOP.
    /// </summary>
    private bool VerwerkStuurbestand657()
    {
        string pad;
        try { pad = Path.Combine(AutoTussenstand.Map(_ins.AutoTussenstandMap), "STUUR.txt"); if (!File.Exists(pad)) return false; }
        catch { return false; }
        string[] regels;
        try { regels = File.ReadAllLines(pad); File.Move(pad, Path.Combine(Path.GetDirectoryName(pad)!, $"STUUR_verwerkt_{DateTime.Now:yyyyMMdd_HHmmss}.txt"), true); }
        catch (Exception ex) { _log.Waarschuwing($"Stuurbestand {pad} kon niet gelezen worden: {ex.Message} (BUG #657)."); return false; }
        _stop666 = false;
        foreach (var ruw in regels)
        {
            var r = ruw.Trim();
            if (r.Length == 0 || r.StartsWith("#")) continue;
            _log.Waarschuwing($"STUURBESTAND: '{r}' -> {VoerStuurRegelUit(r)} (BUG #657).");
        }
        BewaarNu();
        return _stop666;
    }


    /// <summary>BUG #666: STOP uit het stuurbestand of uit een aanpassing.</summary>
    private bool _stop666;

    /// <summary>BUG #666: de aanpassingen die tijdens het rijden uit C:\Marco\Aanpassingen geladen worden.</summary>
    private readonly AanpassingenLader _lader666;
    public AanpassingenLader Aanpassingen => _lader666;

    /// <summary>BUG #666: wat een aanpassing te zien en te doen krijgt (de functies lezen steeds de actuele toestand).</summary>
    private AanpassingContext Ctx666() => new()
    {
        Kennis = _k, Log = _log, Klok = () => _klok.Nu, Opdracht = VoerStuurRegelUit,
        Bezet = () => { try { return _monitor.Bezet.ToList(); } catch { return Array.Empty<int>(); } },
        HuidigeTaak = () => _bezig,
    };

    private DateTime _laatsteLive667 = DateTime.MinValue;

    // =================================================================================================================================
    // BUG #675 (Marco 26-12: "de verkenning lijkt spontaan gestopt terwijl nog niet eens een kwart van de baan gereden is")
    // =================================================================================================================================
    /// <summary>Per melder: wanneer de loc daar niet van zijn plek kwam (rit zonder enige nieuwe melder).</summary>
    private readonly Dictionary<int, List<DateTime>> _vast675 = new();
    private readonly Dictionary<int, int> _vastGevraagd675 = new();
    private int _zonderBeweging675;
    private DateTime _vastSinds675;

    private void NoteerVast675(int melder)
    {
        if (!_vast675.TryGetValue(melder, out var l)) _vast675[melder] = l = new();
        l.Add(_klok.Nu);
        l.RemoveAll(t => _klok.Nu - t > TimeSpan.FromMinutes(30));
    }

    /// <summary>
    /// WAT (BUG #675): komt de loc bij één melder steeds niet van zijn plek, dan eerst zelf blijven proberen (zoals altijd: rijstroom per blok, andere richting,
    /// andere taken). Lukt dat na ZelfZoekenMinuten (standaard 10) nog steeds niet (minstens 4 keer niet weg bij dezelfde melder), of zou de verkenning
    /// daardoor als "NIET af" stoppen (minstens 3 keer in het afgelopen kwartier), dan Marco vragen: kijk of de loc of het spoor bij die melder vuil is of de
    /// loc vastzit. Na OK krijgen alle overgeslagen taken weer een kans. Hooguit 3 keer per melder; daarna het oude gedrag.
    /// WAAROM (log Marco 26-12): 12:04-12:45 kwam de loc 28 keer niet verder na melder 29 (vooruit) (elke keer vergeten als doodlopend, #650, en weer
    /// geprobeerd), en 12:58-13:14 kwam hij bij melder 25 in beide richtingen niet weg. Alle taken werden één voor één overgeslagen en de verkenning stopte
    /// als "NIET af" met 14 van de 23 melders, zonder iets te vragen. Een stilstaande loc lost de software niet op; een korte vraag na 10 minuten wel.
    /// Uit: ZONDER675=1.
    /// </summary>
    /// <summary>BUG #675: is ooit verder gereden vanaf melder m in richting r, of van een andere melder naar m in de andere richting (dan loopt het spoor door)?</summary>
    private bool LooptDoor675(int m, Richting r) =>
        _k.Stappen.Any(x => (x.Melder == m && x.Richting == r && x.Uitkomst > 0) || (x.Uitkomst == m && x.Richting == r.Om() && x.Melder > 0 && x.Melder != m));

    /// <summary>BUG #693: doodlopende einden die aan het eind nog één keer gereden zijn (melder, richting).</summary>
    private readonly HashSet<(int, Richting)> _doodHerhaald693 = new();
    /// <summary>BUG #693: melders waar aan het eind al een stilvalproef (één melder) gedaan is.</summary>
    private readonly HashSet<int> _stilEind693 = new();
    private bool _eindVraag693;
    private readonly HashSet<(int, Richting)> _tegen694 = new();
    private int _eindPogingen693;

    /// <summary>
    /// WAT (BUG #693): vlak voordat de verkenning zou stoppen (klaar of "nog NIET af"):
    /// 1. (alleen zolang er nog geen wissel gevonden is) elk doodlopend einde dat maar één keer gezien is, nog één keer rijden (de waarneming vergeten, zodat de gewone taak "verkennen wat er na melder X
    ///    komt" terugkomt); pas bij de tweede keer doodlopend telt het echt;
    /// 2. zijn er nog taken die niet te plannen zijn en kwam de loc de laatste ritten niet van zijn plek: eerst de stilvalproef met de loc op één melder
    ///    (wissels één voor één om, in beide richtingen proberen), en lukt dat niet, Marco vragen de loc na te kijken in plaats van te stoppen.
    /// WAAROM (Marco 31-12: "met deze en vorige versie stop je de verkenning veel te vroeg, dat mag niet gebeuren"): 30-12 07:58 stopte de verkenning na
    /// 7 melders als 'voltooid' (na 139 vooruit en 143 achteruit één keer doodlopend), 31-12 07:58 na 9 melders als "NIET af": de loc viel bij melder 27
    /// in beide richtingen stil, beide werden als doodlopend vastgelegd, en daarna was er geen enkele taak meer te plannen.
    /// Uit: ZONDER693=1.
    /// </summary>
    internal async Task<bool> EindControle693()
    {
        if (Environment.GetEnvironmentVariable("ZONDER693") == "1") return false;
        // WAT (BUG #694): een 'doodlopend' (of bekend stootjuk) na melder m in richting r, terwijl de loc daar al eens in die richting verder is gereden of
        // vanaf de andere kant naar m is gekomen, kan niet kloppen: dat was een stilval. Vlak voor het einde zulke waarnemingen vergeten (één keer per plek),
        // zodat de taken daarachter weer gepland kunnen worden.
        // WAAROM (log Marco 31-12 09:29, versie 692): de loc kwam via 28 (achteruit) op 27; later gold "na 27 vooruit" als bekend stootjuk (#584), de rit
        // 27 -> 28 werd geweigerd en de verkenning was 'klaar' na 16 melders en 2 wissels, met nog 30 adressen ongetest.
        if (Environment.GetEnvironmentVariable("ZONDER694") != "1")
        {
            var tegen = _k.Stappen.Where(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid && x.Melder > 0 && !_tegen694.Contains((x.Melder, x.Richting))
                                              && LooptDoor675(x.Melder, x.Richting)).Select(x => (x.Melder, x.Richting)).Distinct().ToList();
            if (tegen.Count > 0)
            {
                foreach (var d in tegen) _tegen694.Add(d);
                _k.Stappen.RemoveAll(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid && tegen.Contains((x.Melder, x.Richting)));
                _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _herkansing404 = false;
                _log.Waarschuwing($"Voor het einde: 'doodlopend' {string.Join(", ", tegen.Select(d => $"na melder {d.Item1} ({d.Item2.Tekst()})"))} kan niet kloppen " +
                                  "(daar is de loc al eens verder gereden of vandaan gekomen); dat was een stilval en wordt vergeten (BUG #694, nog niet getest op de baan).");
                _monitor.Bijwerken();
                return true;
            }
        }
        // alleen als er nog GEEN enkele wissel gevonden is: dan is een verkenning die al na een paar melders 'klaar' is, vrijwel zeker te vroeg (beide gevallen
        // van Marco). Met gevonden wissels kost het opnieuw rijden van elk einde in de simulatie meer dan het oplevert (kopsporenbaan: 2x zo vaak tegen een
        // stootjuk, meer kortsluitingen en een valse wissel).
        var twijfel = _k.Vondsten.Count > 0 ? new List<(int, Richting)>() : _k.Stappen.Where(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid && x.Melder > 0 && !_doodHerhaald693.Contains((x.Melder, x.Richting)))
            .GroupBy(x => (x.Melder, x.Richting)).Where(g => g.Sum(x => x.Aantal) <= 1).Select(g => g.Key).ToList();
        if (twijfel.Count > 0)
        {
            foreach (var d in twijfel) _doodHerhaald693.Add(d);
            _k.Stappen.RemoveAll(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid && twijfel.Contains((x.Melder, x.Richting)));
            _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _herkansing404 = false;
            _log.Waarschuwing($"Voor het einde: {twijfel.Count} doodlopend(e) einde(n) is maar één keer gezien en wordt nog één keer gereden: " +
                              $"{string.Join(", ", twijfel.Select(d => $"na melder {d.Item1} ({d.Item2.Tekst()})"))} (BUG #693, nog niet getest op de baan).");
            _monitor.Bijwerken();
            return true;
        }
        // nog steeds geen enkele wissel en toch klaar: één keer Marco laten kijken of de loc bij een einde vastzat (het spoor daar echt ophoudt).
        if (_k.Vondsten.Count == 0 && !_eindVraag693 && _k.LocMelder > 0 && Environment.GetEnvironmentVariable("ZONDER675") != "1"
            && _k.Stappen.Any(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid))
        {
            _eindVraag693 = true;
            var einden = _k.Stappen.Where(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid).Select(x => $"na melder {x.Melder} ({x.Richting.Tekst()})").Distinct().ToList();
            var tekst = $"De verkenning lijkt klaar na {_k.Melders.Count()} melders, zonder één wissel. Doodlopend: {string.Join(", ", einden)}. " +
                        $"Houdt het spoor daar echt op? Zo niet: kijk of de loc bij melder {_k.LocMelder} vastzit of het spoor vuil is, maak het zo nodig schoon of duw de loc even aan. " +
                        "Klik daarna op OK; de verkenning rijdt de einden dan nog één keer.";
            _log.Waarschuwing($"VRAAG AAN MARCO: {tekst} (BUG #693, nog niet getest op de baan)");
            await _vraag("Verkenning al klaar?", tekst);
            _k.Stappen.RemoveAll(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid);
            _vast675.Clear(); _zonderBeweging675 = 0; _nietWeg572.Clear();
            _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _k.Lus656.Clear(); _overslaan657.Clear(); _herkansing404 = false;
            _monitor.Bijwerken();
            return true;
        }
        if (_onbereikbaar <= 0) return false;
        // hoogstens 3 keer per verkenning opnieuw beginnen via de stilvalproef/vraag hieronder (simulatie met kortsluitpieken: anders uren extra rijden en
        // meer valse wissels)
        if (_eindPogingen693 >= 3) return false;
        // alleen als de loc de laatste ritten niet van zijn plek kwam (anders is het een gewone "nog niet af", #402)
        if (_zonderBeweging675 < 2) return false;
        _monitor.Bijwerken();
        int hier = _k.LocMelder;
        if (hier > 0 && !Kortsluiting() && _monitor.Bezet.Count is 1 or 2 && _stilEind693.Add(hier))
        {
            _log.Waarschuwing($"Er zijn nog taken, maar vanaf melder {hier} is niets meer te plannen: eerst kijken of de loc stilvalt door een wissel (BUG #693).");
            _eindPogingen693++;
            if (await Stilvalproef681(eenMelder: true))
            {
                int weg = _k.Stappen.RemoveAll(x => x.Uitkomst == StapUitkomst.Doodlopend && _monitor.Bezet.Contains(x.Melder) || (x.Uitkomst == StapUitkomst.Doodlopend && x.Melder == hier));
                _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _herkansing404 = false;
                if (weg > 0) _log.Info($"'Doodlopend' bij melder {hier} was een stilval en wordt vergeten (BUG #693).");
                return true;
            }
        }
        if (hier > 0 && _vastGevraagd675.GetValueOrDefault(hier) < 3 && Environment.GetEnvironmentVariable("ZONDER675") != "1")
        {
            _vastGevraagd675[hier] = _vastGevraagd675.GetValueOrDefault(hier) + 1;
            _eindPogingen693++;
            var tekst = $"De verkenning is nog niet af, maar vanaf melder {hier} kan de loc nergens meer heen (in beide richtingen 'doodlopend' of niet te plannen). " +
                        $"Kijk of de loc bij melder {hier} vastzit of het spoor daar vuil is; maak het zo nodig schoon of duw de loc even aan (laat hem op of bij melder {hier} staan). " +
                        "Klik daarna op OK; de verkenning gaat dan verder.";
            _log.Waarschuwing($"VRAAG AAN MARCO: {tekst} (BUG #693, nog niet getest op de baan)");
            await _vraag("Verkenning nog niet af", tekst);
            _k.Stappen.RemoveAll(x => x.Melder == hier && x.Uitkomst == StapUitkomst.Doodlopend);
            _vast675.Remove(hier); _zonderBeweging675 = 0;
            _nietWeg572.Remove($"{hier}|{Richting.Vooruit}"); _nietWeg572.Remove($"{hier}|{Richting.Achteruit}");
            _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _herkansing404 = false;   // de lusbescherming (#656) blijft staan
            _monitor.Bijwerken();
            return true;
        }
        return false;
    }

    private async Task<bool> VastVraag675(bool eindeVerkenning)
    {
        if (Environment.GetEnvironmentVariable("ZONDER675") == "1") return false;
        int? melder = null; string hoe = "";
        foreach (var (m, l) in _vast675.OrderByDescending(kv => kv.Value.Count))
        {
            l.RemoveAll(t => _klok.Nu - t > TimeSpan.FromMinutes(30));
            if (_vastGevraagd675.GetValueOrDefault(m) >= 3) continue;
            bool lang = l.Count >= 4 && l[^1] - l[0] >= ZelfZoekenMaximaal;
            bool einde = eindeVerkenning && l.Count(t => _klok.Nu - t <= TimeSpan.FromMinutes(15)) >= 3;
            if (!lang && !einde) continue;
            melder = m; hoe = $"{l.Count} keer in {(l[^1] - l[0]).TotalMinutes:0} minuten";
            break;
        }
        // de verkenning zou stoppen terwijl de laatste ritten de loc geen melder verder brachten: eerst laten nakijken (ook als 'voltooid')
        // (alleen bij een melder midden op de baan: in beide richtingen is al eens verder gereden; een kopspoor-einde telt niet)
        if (melder is null && eindeVerkenning && _zonderBeweging675 >= 2 && _k.LocMelder > 0 && _vastGevraagd675.GetValueOrDefault(_k.LocMelder) < 3
            && LooptDoor675(_k.LocMelder, Richting.Vooruit) && LooptDoor675(_k.LocMelder, Richting.Achteruit))
        { melder = _k.LocMelder; hoe = $"de laatste {_zonderBeweging675} ritten"; }
        if (melder is not int mv) return false;
        _vastGevraagd675[mv] = _vastGevraagd675.GetValueOrDefault(mv) + 1;
        var tekst = $"De loc komt bij melder {mv} niet van zijn plek ({hoe}). " +
                    $"Kijk of de loc of het spoor bij melder {mv} vuil is of de loc vastzit; maak het zo nodig schoon of duw de loc even aan (laat hem op of bij melder {mv} staan). " +
                    "Klik daarna op OK; de verkenning gaat dan verder en probeert de overgeslagen taken opnieuw.";
        _log.Waarschuwing($"VRAAG AAN MARCO: {tekst} (BUG #675, nog niet getest op de baan)");
        await _vraag("Loc komt niet van zijn plek", tekst);
        // wat tijdens het vastzitten als 'doodlopend' bij deze melder is vastgelegd, klopt niet (de loc kon niet weg): vergeten
        var sinds = _vast675.TryGetValue(mv, out var lv) && lv.Count > 0 ? (lv[0] < _vastSinds675 || _zonderBeweging675 == 0 ? lv[0] : _vastSinds675) : _vastSinds675;
        int weg = _k.Stappen.RemoveAll(x => x.Melder == mv && x.Uitkomst == StapUitkomst.Doodlopend && x.Laatst >= sinds - TimeSpan.FromSeconds(5));
        if (weg > 0) _log.Info($"'Doodlopend na melder {mv}' was vastgelegd terwijl de loc vastzat; dat wordt vergeten (BUG #675).");
        _vast675.Remove(mv); _zonderBeweging675 = 0;
        _nietWeg572.Remove($"{mv}|{Richting.Vooruit}"); _nietWeg572.Remove($"{mv}|{Richting.Achteruit}");
        _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); _k.Lus656.Clear(); _overslaan657.Clear();
        _herkansing404 = false;
        _monitor.Bijwerken();
        _log.Info("Na de controle door Marco krijgen alle overgeslagen taken weer een kans (BUG #675).");
        return true;
    }

    /// <summary>BUG #669: tekst van de Dinamo-aansturing als zelf herstellen niet gelukt is (komt op de timer-thread binnen; de vraag gaat tussen twee taken).</summary>
    private volatile string? _uitAan669;
    private void HerstelMislukt669(string tekst) => _uitAan669 = tekst;

    /// <summary>
    /// WAT (BUG #669): vóór elke taak: de hersteltijd uit de afstelling doorgeven aan de Dinamo-aansturing, en als die zelf niet verder kwam (Reset Fault en
    /// opnieuw verbinden hielpen niet, minstens 10 minuten) Marco vragen de Dinamo uit en aan te zetten; daarna opnieuw verbinden en de wissels opnieuw sturen.
    /// WAAROM: 24-12 16:09-16:17 voerde de Dinamo minutenlang niets uit zonder een foutstatus te melden; de verkenning reed intussen door op wisselstanden
    /// die niet klopten.
    /// </summary>
    private async Task DinamoHerstel669()
    {
        if (_hw is not DinamoHardware d) return;
        d.Herstel669.Seconden = Afstelling.Getal("DinamoHerstelSeconden");
        var tekst = _uitAan669;
        if (tekst is null) return;
        _uitAan669 = null;
        _log.Waarschuwing("DINAMO: " + tekst + " (BUG #669)");
        await _vraag("Dinamo uit en aan zetten", tekst);
        try { await d.HerstelNaUitAan669(); _log.Info("Dinamo opnieuw verbonden na uit/aan; de onbevestigde wissels zijn opnieuw gestuurd (BUG #669)."); }
        catch (Exception ex) { _log.Fout($"Opnieuw verbinden met de Dinamo mislukt: {ex.Message} (BUG #669)."); }
    }

    /// <summary>
    /// WAT (BUG #667): schrijft elke paar seconden (echte tijd, "ZET StatusSeconden n") het bestand baanverkenner_live.txt in C:\Marco: de huidige taak,
    /// de TOESTAND-regel, de actieve aanpassingen, de afstelwaarden en de laatste 80 regels van het logboek.
    /// WAAROM: zo kan Claude tijdens het rijden meelezen zonder te wachten op de tussenstand van 10 minuten, en een lus meteen zien en met een
    /// aanpassing of STUUR.txt verhelpen. Alleen als de map bestaat (in de simulatie dus niet).
    /// </summary>
    private void SchrijfLive667(bool altijd = false)
    {
        try
        {
            if (Environment.GetEnvironmentVariable("ZONDER667") == "1") return;
            if (!altijd && (DateTime.UtcNow - _laatsteLive667).TotalSeconds < Math.Max(1, Afstelling.Getal("StatusSeconden"))) return;
            _laatsteLive667 = DateTime.UtcNow;
            var map = AutoTussenstand.Map(_ins.AutoTussenstandMap);
            if (!Directory.Exists(map)) return;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Baanverkenner module 2 - live status (BUG #667), bijgewerkt {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Fase: {_fase}{(_gepauzeerd ? " (gepauzeerd)" : "")}; taak: {_bezig}");
            sb.AppendLine(Toestand654());
            var act = _lader666.Actief;
            sb.AppendLine($"Aanpassingen ({_lader666.Map}): {(act.Count == 0 ? "geen" : string.Join("; ", act))}");
            sb.AppendLine("Afstelling: " + Afstelling.Overzicht());
            sb.AppendLine($"Overgeslagen taken: {_k.Overgeslagen.Count}; lus-tellers: {string.Join("; ", _k.Lus656.Where(kv => kv.Value >= 2).Select(kv => $"{kv.Key} = {kv.Value}x"))}");
            sb.AppendLine(new string('-', 100));
            var regels = _log.Regels;
            foreach (var r in regels.Skip(Math.Max(0, regels.Count - 80))) sb.AppendLine(VerkenLog.Opmaak(r));
            var pad = Path.Combine(map, "baanverkenner_live.txt");
            File.WriteAllText(pad + ".tmp", sb.ToString());
            File.Move(pad + ".tmp", pad, true);
        }
        catch { /* het statusbestand mag de verkenning nooit hinderen */ }
    }

    /// <summary>
    /// WAT (BUG #657/#666): voert één opdrachtregel uit (uit STUUR.txt of vanuit een aanpassing) en geeft in gewone woorden terug wat er gebeurde.
    /// Nieuw in #667: "ZET naam waarde" (afstelwaarde, zie <see cref="Afstelling"/>) en "ZET ?" (overzicht in het logboek).
    /// </summary>
    internal string VoerStuurRegelUit(string r)
    {
        Richting? Rt(string w) => w.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? Richting.Vooruit : w.StartsWith("a", StringComparison.OrdinalIgnoreCase) ? Richting.Achteruit : null;
        bool? St(string w) => w.StartsWith("af", StringComparison.OrdinalIgnoreCase) ? true : w.StartsWith("re", StringComparison.OrdinalIgnoreCase) ? false : null;
        var w = r.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (w.Length == 0) return "lege regel";
        string op = w[0].ToUpperInvariant(), uit;
        try
        {
            if (op == "OVERLOOP" && w.Length >= 3 && int.TryParse(w[1], out var a1))
            {
                // WAT (BUG #692): "OVERLOOP 5 6" (beide afbuigend) of "OVERLOOP 5 afbuigend 6 rechtdoor" (Dinamo-standen; nodig als een van de twee omgekeerd
                // aangesloten is). Daarna eerlijk melden of de overloop echt is vastgelegd.
                // WAAROM (log Marco 30-12 09:36): "OVERLOOP 5 6" werd door #673 geweigerd, maar de melding zei "overloop 5+6 vastgelegd".
                bool s1 = true, s2 = true; int a2;
                if (w.Length >= 5 && St(w[2]) is bool x1 && int.TryParse(w[3], out a2) && St(w[4]) is bool x2) { s1 = x1; s2 = x2; }
                else if (!int.TryParse(w[2], out a2)) return $"onbekende opdracht: {r}";
                int voor = _k.Overloop651.Count;
                LeerOverloop651(a1, s1, a2, s2, "stuurbestand");
                uit = _k.Overloop651.Count > voor || Environment.GetEnvironmentVariable("ZONDER692") == "1"
                    ? $"overloop {a1} {(s1 ? "afbuigend" : "rechtdoor")} + {a2} {(s2 ? "afbuigend" : "rechtdoor")} vastgelegd"
                    : $"overloop {a1}+{a2} NIET vastgelegd (al bekend of geweigerd; zie de regel hierboven in het logboek)";
            }
            else if (op == "STOORDER" && w.Length >= 5 && int.TryParse(w[1], out var sm) && Rt(w[2]) is Richting sr && int.TryParse(w[3], out var sa) && St(w[4]) is bool sg)
            { _k.Stoorders653.Add($"{sm}|{sr}|{sa}|{sg}"); uit = $"na melder {sm} ({sr.Tekst()}): wissel {sa} {(sg ? "afbuigend" : "rechtdoor")} is de goede stand"; }
            else if (op == "VERGEET" && w.Length >= 4 && int.TryParse(w[1], out var vm) && Rt(w[2]) is Richting vr)
            {
                int u = int.TryParse(w[3], out var um) ? um : w[3].StartsWith("k", StringComparison.OrdinalIgnoreCase) ? StapUitkomst.Kortsluiting : StapUitkomst.Doodlopend;
                int n = _k.Stappen.RemoveAll(x => x.Melder == vm && x.Richting == vr && x.Uitkomst == u);
                uit = $"{n} waarneming(en) 'na melder {vm} ({vr.Tekst()}) -> {StapUitkomst.Tekst(u)}' vergeten";
            }
            else if (op == "SLA" && w.Length >= 3 && w[1].Equals("OVER", StringComparison.OrdinalIgnoreCase))
            { var t = r.Substring(r.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) + 4).Trim(); _overslaan657.Add(t); uit = $"taken met '{t}' worden overgeslagen"; }
            else if (op == "SCHAKEL" && w.Length >= 2 && w[1].Contains('='))
            {
                var (naam, waarde) = (w[1][..w[1].IndexOf('=')], w[1][(w[1].IndexOf('=') + 1)..]);
                if (!System.Text.RegularExpressions.Regex.IsMatch(naam, @"^(ZONDER|MET)\d{3}[A-Z]?$")) uit = "geweigerd: alleen schakelaars ZONDERnnn of METnnn";
                else { Environment.SetEnvironmentVariable(naam, waarde.Length == 0 ? null : waarde); uit = $"schakelaar {naam}={waarde}"; }
            }
            else if (op == "ZET" && w.Length >= 2 && w[1] == "?") uit = "afstelling: " + Afstelling.Overzicht();
            else if (op == "ZET" && w.Length >= 3 && double.TryParse(w[2].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zw))
                uit = Afstelling.Zet(w[1], zw);
            else if (op == "ERVARING" && w.Length >= 2 && w[1].Equals("WEG", StringComparison.OrdinalIgnoreCase)) uit = WisErvaring668();   // BUG #668
            else if (op == "NOTITIE") uit = "notitie";
            else if (op == "STOP") { _stop666 = true; uit = "de verkenning stopt na deze opdrachten"; }
            else uit = "onbekende opdracht, genegeerd";
        }
        catch (Exception ex) { uit = "fout: " + ex.Message; }
        return uit;
    }

    /// <summary>BUG #656: een vingerafdruk van alle feiten (verandert alleen als er iets nieuws geleerd is, niet als dezelfde stap nog eens gereden wordt).</summary>
    private string Feiten656() => $"{_k.Melders.Count()}|{_k.Stappen.Count(x => !x.Afgeleid)}|{string.Join(",", _k.Stappen.Where(x => !x.Afgeleid).Select(x => x.Uitkomst).Distinct().Count())}|{_k.Vondsten.Count}|{_k.ProefOplossingen.Count}|{_k.Stoorders653.Count}|{_k.Overloop651.Count}|{_k.Blokken.Count}|{_k.Getest.Values.Sum(l => l.Count)}";

    private string Toestand654()
    {
        var afb = _k.Standen.Where(kv => kv.Value).Select(kv => kv.Key).OrderBy(x => x).ToList();
        string ks = _laatsteKortsluiting419 is DateTime lk654 ? $"{(_klok.Nu - lk654).TotalSeconds:0} s geleden" : "nog geen";
        string ov = _k.Overloop651.Count == 0 ? "geen" : string.Join(", ", _k.Overloop651.Select(e => { var d = e.Split('|'); return d.Length >= 3 ? $"{d[0]}+{d[2]}" : e; }));
        return $"TOESTAND: loc op melder {_k.LocMelder}{(_k.LocVia > 0 ? $" (kwam van {_k.LocVia})" : "")}, rijrichting {_k.LocRichting.Tekst()}; wissels afbuigend: {(afb.Count == 0 ? "geen" : string.Join(",", afb))}; " +
               $"gevonden wissels: {string.Join(",", _adressen.Where(_k.IsGevonden))}; overloop: {ov}; ritten {_k.Ritten}, kortsluitingen {_k.Kortsluitingen} (laatste {ks}), proeven {_k.Experimenten}, " +
               $"stappen {_k.Stappen.Count}, mislukte taken {_k.Mislukt.Count}, overgeslagen {_k.Overgeslagen.Count}, verklaarde kortsluitingen {_k.ProefOplossingen.Count + _k.Stoorders653.Count} (BUG #654).";
    }
    public VerkenStatus Status => _status;
    public Kennis2 Kennis => _k;
    public bool Gepauzeerd => _gepauzeerd;
    public IReadOnlyCollection<int> BezetteMelders
    {
        get { try { return _monitor.Bezet; } catch { return Array.Empty<int>(); } }
    }

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan DinamoCyclus = TimeSpan.FromMilliseconds(200);
    /// <summary>Marco 25-10 (BUG #305): eerst 10 minuten zelf proberen, pas daarna iets aan Marco vragen. BUG #667: afstelbaar met "ZET ZelfZoekenMinuten n" (standaard 10).</summary>
    private static TimeSpan ZelfZoekenMaximaal => TimeSpan.FromMinutes(Math.Max(1, Afstelling.Getal("ZelfZoekenMinuten")));
    /// <summary>BUG #667: afstelbaar met "ZET MaxTaken n" (standaard 900).</summary>
    private static int MaxTaken => Afstelling.Geheel("MaxTaken");

    public BaanVerkenner2(IHardwareInterface hw, VerkenInstellingen ins, IKlok klok, VerkenLog log,
        Func<string, string, Task<bool>> vraag, VerkenStatus? hervatVan = null)
    {
        _hw = hw; _ins = ins; _klok = klok; _log = log; _vraag = vraag;
        _status = hervatVan ?? new VerkenStatus { Instellingen = ins };
        _status.Instellingen = ins;
        _hervat = hervatVan?.Module2 is not null;
        _k = hervatVan?.Module2 ?? new Kennis2();
        _status.Module = 2;
        _status.Module2 = _k;
        _paren = ins.GekoppeldeParen();
        _omgekeerd = ins.OmgekeerdeWissels();
        _log.OmgekeerdeWissels = _omgekeerd;
        // BUG #665: een gevonden wissel die (door een Dinamo-storing) als 'onbekend' was afgeschreven, doet weer mee (Marco's voortgang 24-12 16:17: adres 2 en 6)
        if (Environment.GetEnvironmentVariable("ZONDER665") != "1")
            foreach (var a665 in _k.GeenTerugmelding553.Where(_k.IsGevonden).ToList()) _k.GeenTerugmelding553.Remove(a665);
        _adressen = ins.WisselAdressen().Where(a => !_paren.Any(p => p.Volger == a) && !_k.GeenTerugmelding553.Contains(a)).ToList();   // #553
        // Zelfde melderbewaking als module 1: ontdenderen, flikkerende en vastzittende melders herkennen (BUG #262/#306).
        _monitor = new MelderMonitor(klok, () => _ins.OntdenderMs, m => _k.Melders.Contains(m));
        // BUG #666/#667: aanpassingen uit C:\Marco\Aanpassingen (in de simulatie AANPASSINGEN_MAP) en de afstelwaarden van een vorige verkenning terug naar standaard
        Afstelling.Herstel();
        _lader666 = new AanpassingenLader(Environment.GetEnvironmentVariable("AANPASSINGEN_MAP") is { Length: > 0 } am666 ? am666
            : Path.Combine(AutoTussenstand.Map(_ins.AutoTussenstandMap), "Aanpassingen"), _log);
        foreach (var sp in _k.Spookmelders) _monitor.MarkeerSpook(sp);   // BUG #382
    }

    /// <summary>BUG #382: spookmelders opsporen en uit de kennis en de kaart halen.</summary>
    private void RuimSpookmeldersOp()
    {
        while (_k.ZoekSpook() is int sp)
        {
            _log.Vondst($"Melder {sp} is geen echte melder: de loc reed met dezelfde wisselstand ook zonder melder {sp} van de melder ervoor naar de melder erna. Melder {sp} wordt voortaan genegeerd (BUG #382, nog niet getest op de baan).");
            _k.VerwijderSpook(sp);
            _monitor.MarkeerSpook(sp);
            _status.Kaart.Melders.RemoveAll(x => x.Nummer == sp);
            if (_k.LocMelder == sp) _k.LocMelder = 0;
        }
    }

    // ================================================================ bediening vanuit het venster

    public void Pauzeer() { _gepauzeerd = true; _log.Info("Pauze gevraagd - de loc stopt."); MeldVoortgang(); }
    public void Hervat() { _gepauzeerd = false; _log.Info("Verkenning hervat."); MeldVoortgang(); }

    /// <summary>WAT: noodstop vanuit het venster: Dinamo-noodstop en snelheid 0 naar alle blokken. WAAROM: direct, zonder op de verkenner te wachten.</summary>
    public void Noodstop()
    {
        try
        {
            _hw.Noodstop();
            foreach (var b in AlleBlokken()) _hw.ZetLocSnelheidUrgent(_ins.LocAdres, 0, true, b, _ins.LocStappen);
        }
        catch { /* noodstop mag nooit zelf een fout geven */ }
    }

    public void PasSnelhedenAan(int verkensnelheid, int kruipsnelheid)
    {
        _ins.Verkensnelheid = Math.Max(1, verkensnelheid);
        _ins.Kruipsnelheid = Math.Max(1, kruipsnelheid);
        _log.Info($"Snelheden aangepast: verkensnelheid {_ins.Verkensnelheid}, kruipsnelheid {_ins.Kruipsnelheid}.");
    }

    // ================================================================ hoofdlus

    /// <summary>WAT: de hele verkenning. WAAROM: steeds de nuttigste taak die het dichtst bij de loc ligt, tot er niets meer te leren is.</summary>
    public async Task VoerUit(CancellationToken token)
    {
        _token = token;
        _hw.BezetmeldingGewijzigd += _monitor.Ontvang;
        _hw.KortsluitingStatusGewijzigd += KortsluitStatus;
        try
        {
            await Voorbereiden();
            PasErvaringToe668();   // BUG #668: ervaring laden (en toepassen als de wissels bij een hervatting al gevonden zijn)
            if (_hw is DinamoHardware dh669) dh669.HerstelMislukt669 += HerstelMislukt669;   // BUG #669
            _lader666.MaakMap();   // BUG #666: C:\Marco\Aanpassingen met LEESMIJ.txt
            _lader666.Controleer(Ctx666, altijd: true);   // BUG #666: aanpassingen die al klaarstaan meteen inladen
            // BUG #412: 'Voltooide baan nogmaals checken' met module 2
            // Klopt alles, dan is de controle klaar. Zijn er fouten (kortsluiting, afwijking, niet te bereiken), dan lost de gewone verkenning ze meteen op
            // (de nieuwe waarnemingen geven tegenspraak-taken) en daarna volgt een tweede controle.
            bool naControle412 = false;
            if (_status.Controle)
            {
                NormaliseerAchteren426();   // BUG #426
                if (await Controle412()) { BewaarNu(); return; }
                _log.Stap("Controle: er zijn fouten gevonden; de verkenning lost ze nu zelf op en controleert daarna opnieuw (BUG #412, nog niet getest op de baan).");
                naControle412 = true;
            }
            // BUG #622 (Marco 20-12): de rondritten (optie 6, #591/#613/#617) zijn verwijderd: "werkt zeer slecht, blokproef niet goed, wissels slecht gevonden".
            int taken = 0;
            int verplaatst = 0;
            while (taken++ < MaxTaken)
            {
                _token.ThrowIfCancellationRequested();
                await PauzeMoment();
                _onbereikbaar = 0;
                RuimSpookmeldersOp();   // BUG #382
                // WAT: staat de loc niet netjes op één melder (op de grens van twee, of op geen enkele), dan eerst netjes parkeren.
                // WAAROM (BUG #378, Marco 04-11 10:22, eerste rit met module 2): na het zelf oplossen bij 4/129 bleef de loc op de grens staan. Elke taak faalde
                // daarna meteen ("de loc staat niet netjes op één melder"), werd twee keer geprobeerd en overgeslagen: binnen 0,1 s stopte de hele verkenning.
                _monitor.Bijwerken();
                // BUG #387: staat er nog een kortsluiting (bijv. na een afwijkende rit die op de grens van 4 en 129 eindigde), dan eerst die opheffen; anders faalde
                // elke taak meteen en stopte de verkenning als niet af (simulatie met Marco's voortgang van 08-11).
                if (Kortsluiting())
                {
                    _log.Waarschuwing("Er staat nog een kortsluiting: eerst opheffen (BUG #387, nog niet getest op de baan).");
                    await HerstelKortsluiting(new Dictionary<int, bool>(), _k.LocRichting);
                    _monitor.Bijwerken();
                }
                if (_monitor.Bezet.Count != 1 && !Kortsluiting())
                {
                    _log.Info($"De loc staat niet netjes op één melder ({(_monitor.Bezet.Count == 0 ? "geen melder bezet" : string.Join(" en ", _monitor.Bezet.OrderBy(x => x)))}): eerst netjes parkeren (BUG #378, nog niet getest op de baan).");
                    try { await Herparkeer(_k.LocRichting.Om(), alleBlokken: true); } catch (PlanFout) { }
                    _monitor.Bijwerken();
                    if (_monitor.Bezet.Count != 1) { try { await Herparkeer(_k.LocRichting, alleBlokken: true); } catch (PlanFout) { } }
                    _monitor.Bijwerken();
                    // BUG #681: nog steeds op de grens van twee melders en in geen richting weg te krijgen: waarschijnlijk een stroomloos hartstuk (wissel verkeerd)
                    if (_monitor.Bezet.Count == 2 && !Kortsluiting() && await Stilvalproef681()) _monitor.Bijwerken();
                    if (_monitor.Bezet.Count == 1) _k.LocMelder = _monitor.Bezet.First();
                    // BUG #402 (Marco 12-11 08:42: "de voltooide verkenning klopt totaal niet, 17 minuten"): na een rit met alle adressen omgezet verdween de loc voorbij
                    // melder 129 (129 en 14 vrij, daarna geen enkele melder meer). Het programma noemde dat "doodlopend" in beide richtingen en rondde af als VOLTOOID,
                    // met 17 melders en 0 wissels. Nu: is er geen enkele melder bezet, dan de loc zoeken (#396, hoogstens 10 minuten); lukt dat niet, dan stoppen als
                    // NIET af met de melding dat de loc kwijt is.
                    if (_monitor.Bezet.Count == 0 && !Kortsluiting())
                    {
                        _log.Waarschuwing($"De loc is na melder {_k.LocMelder} op geen enkele melder meer te zien: zoeken (BUG #402, nog niet getest op de baan).");
                        Kwijt592();   // BUG #592
                        var gevonden = await ZoekLoc396();
                        _startOnzeker432 = true;
                        if (gevonden.Count == 0)
                        {
                            _locKwijt402 = $"De loc is na melder {_k.LocMelder} kwijtgeraakt (geen enkele melder bezet, ook niet na 10 minuten zoeken). Kijk of de loc ontspoord is of op een stuk zonder stroom staat, zet hem op een melder en hervat.";
                            _log.Waarschuwing(_locKwijt402);
                            break;
                        }
                        if (gevonden.Count == 1) _k.LocMelder = gevonden[0];
                        continue;
                    }
                }
                // WAT: staat de loc netjes op één melder, maar is dat niet de melder waar de verkenner hem denkt, dan geldt de melder die bezet is.
                // WAAROM (BUG #407, Marco 12-11 14:55): na "26, 25, 268" dacht de verkenner dat de loc op 268 stond, maar alleen melder 25 was bezet. Elke taak
                // wilde vanaf 268 plannen, het omzetten werd bij 25 geweigerd ("kruising of te kort"), en binnen een seconde waren 10 taken overgeslagen: NIET af.
                // BUG #410: kwam de loc niet weg (geen doodlopend spoor), dan eerst de rijstroom per blok proberen
                if (_nietWeg410 > 0)
                {
                    _nietWeg410 = 0;
                    await ZoekPerBlok408(alleenBijVerandering: true);
                    _monitor.Bijwerken();
                }
                if (_monitor.Bezet.Count == 1 && !Kortsluiting() && _monitor.Bezet.First() != _k.LocMelder && _syncAchterElkaar407++ < 3)
                {
                    int echt = _monitor.Bezet.First();
                    _log.Info($"De loc staat op melder {echt}, niet op {_k.LocMelder}: vanaf nu wordt vanaf melder {echt} gepland (BUG #407, nog niet getest op de baan).");
                    _k.LocVia = 0;   // van welke kant hij kwam is niet zeker
                    _k.LocMelder = echt;
                }
                else if (_monitor.Bezet.Count == 1 && _monitor.Bezet.First() == _k.LocMelder) _syncAchterElkaar407 = 0;
                if (_monitor.Bezet.Count == 1 && !Kortsluiting()) _k.Echt.Add(_monitor.Bezet.First());   // BUG #393: de loc staat stil en alleen op deze melder
                // BUG #394 (werkwijze van Marco): staat de loc netjes op een melder waarvan het blok nog onbekend is, dan daar meteen de blokproef.
                if (W3a && _monitor.Bezet.Count == 1 && !Kortsluiting() && _k.LocMelder == _monitor.Bezet.First()) await BlokProefAlsNodig();
                NormaliseerAchteren426();   // BUG #426
                if (await VastVraag675(eindeVerkenning: false)) continue;   // BUG #675
                if (_stilval683) { _stilval683 = false; _monitor.Bijwerken(); if (_monitor.Bezet.Count == 2 && !Kortsluiting()) await Stilvalproef681(); }   // BUG #683 (proef)
                var taak = KiesTaak();
                if (taak is null)
                {
                    // Er zijn nog taken, maar vanaf hier lukt geen plan (bijv. geen veilige plek om een wissel om te zetten): een stukje bekende baan
                    // rijden en opnieuw proberen (hoogstens 6 keer achter elkaar).
                    if (_onbereikbaar > 0 && verplaatst++ < 6 && await RijdStukjeVerder()) continue;
                    // WAT: is de loc bij dat stukje verder rijden uit beeld geraakt, dan eerst zoeken (begin van de lus) in plaats van stoppen.
                    // WAAROM (BUG #409, Marco 12-11 16:25): de rit 129 -> 4 liep vast, geen melder meer bezet, en de verkenning stopte meteen als NIET af
                    // ("4 taken konden vanaf melder 129 niet gepland worden") zonder de loc te zoeken.
                    _monitor.Bijwerken();
                    if (_monitor.Bezet.Count == 0 && !Kortsluiting() && verplaatst <= 6) continue;
                    // BUG #675: kwam de loc de laatste tijd steeds niet van zijn plek, dan niet stoppen met "NIET af" maar Marco vragen de loc/het spoor na te kijken
                    if (await VastVraag675(eindeVerkenning: true)) { verplaatst = 0; continue; }
                    // BUG #592: is er verder niets meer te doen, dan de stukken waar de loc steeds kwijtraakte nog één keer proberen
                    if (_k.Verdacht592.Count > 0 && !_k.EindPoging592)
                    {
                        _k.EindPoging592 = true;
                        _log.Waarschuwing($"Alles wat kon is gedaan; nu nog één keer de stukken waar de loc steeds kwijtraakte: {string.Join(", ", _k.Verdacht592.Select(Tekst592))} (BUG #592, nog niet getest op de baan).");
                        _k.Overgeslagen.Clear(); _k.Mislukt.Clear();
                        continue;
                    }
                    // BUG #404: zijn er taken overgeslagen, dan krijgen die aan het eind nog één keer een kans (met alles wat inmiddels bekend is)
                    if (_k.Overgeslagen.Count > 0 && !_herkansing404)
                    {
                        _herkansing404 = true;
                        _log.Info($"Nog {_k.Overgeslagen.Count} overgeslagen taak/taken: die krijgen nog één kans (BUG #404).");
                        _k.Overgeslagen.Clear(); _k.Mislukt.Clear();
                        continue;
                    }
                    // BUG #447 (Marco 29-11 17:43): liggen de taken die niet te plannen zijn op een ander, fysiek gescheiden traject, dan de gebruiker vragen
                    // de loc daarheen te zetten en daar verder gaan.
                    var elders447 = _onbereikbaarMelders447.Where(m => m > 0).ToList();
                    var hier447 = VerbondenMet445(_k.LocMelder);
                    if (elders447.Count > 0 && elders447.All(m => !hier447.Contains(m)) && _trajectVragen447 < 4
                        && await NaarAnderTraject447(elders447, "de verkenning"))
                    {
                        verplaatst = 0; _herkansing404 = false;
                        continue;
                    }
                    if (await EindControle693()) { verplaatst = 0; continue; }   // BUG #693
                    break;
                }
                verplaatst = 0;
                _stukjeDoelen569.Clear();   // BUG #569
                _bezig = taak.Omschrijving;
                MeldVoortgang();
                // BUG #657: opdrachten uit het stuurbestand (C:\Marco\STUUR.txt) eerst verwerken; een 'SLA OVER' kan deze taak overslaan
                if (VerwerkStuurbestand657()) break;
                // BUG #666: nieuwe/gewijzigde aanpassingen inladen en ze laten beslissen over deze taak
                _lader666.Controleer(Ctx666);
                var besluit666 = _lader666.VoorTaak(Ctx666, taak.Omschrijving);
                if (besluit666 == TaakBesluit.StopVerkenning || _stop666) break;
                if (besluit666 == TaakBesluit.Overslaan)
                {
                    if (!_k.Overgeslagen.Contains(taak.Sleutel)) _k.Overgeslagen.Add(taak.Sleutel);
                    continue;
                }
                SchrijfLive667();   // BUG #667
                await DinamoHerstel669();   // BUG #669
                if (_overslaan657.Any(p => taak.Omschrijving.Contains(p, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!_k.Overgeslagen.Contains(taak.Sleutel)) _k.Overgeslagen.Add(taak.Sleutel);
                    _log.Info($"Taak '{taak.Omschrijving}' wordt overgeslagen (lus #656 of stuurbestand #657).");
                    continue;
                }
                _log.Stap($"Taak: {taak.Omschrijving}.");
                if (Environment.GetEnvironmentVariable("ZONDER654") != "1") _log.Info(Toestand654());   // BUG #654
                bool gelukt;
                _nietNetjes387 = false;
                _nietHier404 = false;
                int meldersVoor394 = _k.Melders.Count(), stappenVoor394 = _k.Stappen.Count(x => !x.Afgeleid);
                string feitenVoor656 = Feiten656();
                try { gelukt = await VoerTaakUit(taak); }
                catch (PlanFout pf) { _log.Waarschuwing($"Taak '{taak.Omschrijving}' lukt nu niet: {pf.Message}"); gelukt = false; }
                // BUG #387: mislukte de taak alleen omdat de loc op de grens van twee melders stond, dan eerst netjes parkeren (begin van de lus) en niet als poging tellen
                // (hoogstens 5 keer achter elkaar, zodat het geen eindeloze lus wordt).
                if (!gelukt && _nietNetjes387 && _nietNetjesAchterElkaar++ < 5) { _log.Info("De taak lukte niet omdat de loc op de grens van twee melders staat: eerst netjes parkeren, dan opnieuw (BUG #387)."); continue; }
                if (gelukt) { _nietNetjesAchterElkaar = 0; _andereAannameGeprobeerd = false; }
                // BUG #394: mislukte de taak maar is er onderweg iets nieuws gevonden (een nieuwe melder of overgang), dan telt het niet als mislukte poging, en mogen
                // eerder overgeslagen taken weer: met de nieuwe kennis is er vaak wel een weg (simulatie: "verkennen na melder 5" werd overgeslagen omdat de route twee keer
                // ergens anders uitkwam, daarna bleef de hele buitenring onverkend).
                bool nieuws394 = _k.Melders.Count() > meldersVoor394 || _k.Stappen.Count(x => !x.Afgeleid) > stappenVoor394 + 1;
                if (nieuws394 && _k.Overgeslagen.Count > 0) { _k.Overgeslagen.Clear(); _k.Mislukt.Clear(); }
                // BUG #421: mislukte pogingen over de hele verkenning tellen (de gewone teller hieronder wordt bij nieuws weer leeggemaakt)
                if (!gelukt || taak.Soort == Soort.Dekking) _mislukTotaal421[taak.Sleutel] = _mislukTotaal421.GetValueOrDefault(taak.Sleutel) + 1;   // dekking: elke poging telt
                if (!gelukt && !nieuws394)
                {
                    int n = _k.Mislukt[taak.Sleutel] = _k.Mislukt.GetValueOrDefault(taak.Sleutel) + 1;
                    if (n >= Afstelling.Geheel("MisluktDrempel") && !_k.Overgeslagen.Contains(taak.Sleutel))   // BUG #667: standaard 2
                    {
                        _k.Overgeslagen.Add(taak.Sleutel);
                        _log.Waarschuwing($"Taak '{taak.Omschrijving}' is {n} keer niet gelukt en wordt overgeslagen.");
                    }
                }
                // WAT (BUG #656): begint dezelfde taak voor de derde keer zonder dat er tussendoor één nieuw feit bij kwam (geen nieuwe stap, melder, wissel,
                // verklaarde kortsluiting of overloop), dan is het een lus: de taak wordt overgeslagen (aan het eind nog één herkansing, #404).
                // WAAROM (Marco 24-12 14:58-15:01: "je zit weer in een loop"): "na de kortsluitproef: 11 -> 4 met wissel 9 afbuigend" werd elke 34 s opnieuw
                // gereden, met steeds precies dezelfde uitkomst. Lussen zijn er de afgelopen weken vaker geweest (#638, #577); dit is de algemene noodrem.
                if (Environment.GetEnvironmentVariable("ZONDER656") != "1")
                {
                    if (Feiten656() == feitenVoor656)
                    {
                        int l656 = _k.Lus656[taak.Omschrijving] = _k.Lus656.GetValueOrDefault(taak.Omschrijving) + 1;
                        if (l656 >= Afstelling.Geheel("LusDrempel") && !_k.Overgeslagen.Contains(taak.Sleutel))   // BUG #667: standaard 3
                        {
                            _k.Overgeslagen.Add(taak.Sleutel);
                            _log.Waarschuwing($"LUS: de taak '{taak.Omschrijving}' is {l656} keer gedaan zonder één nieuw feit; hij wordt overgeslagen (BUG #656, nog niet getest op de baan).");
                        }
                        // komt hij toch steeds terug (de lijst overgeslagen taken wordt bij nieuws weer leeggemaakt, #394), dan na 6 keer voor deze sessie helemaal niet meer
                        if (l656 >= Afstelling.Geheel("LusSessie") && !_overslaan657.Contains(taak.Omschrijving))   // BUG #667: standaard 6
                        {
                            _overslaan657.Add(taak.Omschrijving);
                            _log.Waarschuwing($"LUS: de taak '{taak.Omschrijving}' komt na {l656} keer zonder nieuw feit deze sessie niet meer aan de beurt (BUG #656).");
                        }
                    }
                    else _k.Lus656.Remove(taak.Omschrijving);
                }
                _lader666.NaTaak(Ctx666, taak.Omschrijving, gelukt, Feiten656() != feitenVoor656);   // BUG #666
                PasErvaringToe668();   // BUG #668
                BewaarNu();
                if (_stop666) break;   // BUG #666: STOP vanuit een aanpassing
            }
            Afronden();
            BewaarNu();
            if (naControle412)
            {
                _status.Controle = true;
                NormaliseerAchteren426();   // BUG #426
                await Controle412(tweede: true);
                BewaarNu();
            }
        }
        catch (OperationCanceledException)
        {
            try { NoodstopZonderWachten(); } catch { }
            _fase = "Gestopt";
            BewaarNu();
            throw;
        }
        finally
        {
            try { _lader666.StopAlles(Ctx666); } catch { }   // BUG #666
            if (_hw is DinamoHardware dh669) dh669.HerstelMislukt669 -= HerstelMislukt669;   // BUG #669
            BewaarErvaring668(altijd: true);   // BUG #668
            SchrijfLive667(altijd: true);   // BUG #667
            _hw.BezetmeldingGewijzigd -= _monitor.Ontvang;
            _hw.KortsluitingStatusGewijzigd -= KortsluitStatus;
        }
    }

    /// <summary>
    /// WAT (BUG #591, werkwijze van Marco 17-12): eerst een reeks rondritten, elk met een vaste wisselstand en zonder onderweg iets om te zetten:
    /// alles rechtdoor, alles afbuigend, en daarna steeds de helft van de adressen afbuigend (per bit van het volgnummer: eerst om de 16, dan om de 8, ...,
    /// telkens ook het omgekeerde). Elke rit begint op de startmelder en gaat in dezelfde richting door tot de loc weer op de startmelder staat, een stuk van
    /// de rit opnieuw tegenkomt (een ander rondje) of op een stootjuk of kortsluiting stuit. Alle gereden stappen gaan als gewone waarnemingen in de kennis;
    /// daarna gaat de gewone verkenning verder (blokproeven, wissels aanwijzen met de halveringsproef, ontbrekende stukken).
    /// WAAROM: Marco wilde zien of de baan zo sneller in beeld komt dan stap voor stap: met weinig ritten is meteen bijna alles bereden en weet de
    /// verkenner bij de blokproeven al wat er komt. Alleen aan met MARCO2_RONDE=1 (proef in de simulatie, nog niet getest op de baan).
    /// </summary>

    /// <summary>
    /// WAT (BUG #592, Marco 17-12): telt hoe vaak de loc kwijtraakt na een melder in een richting. Na de tweede keer is dat stuk 'verdacht' (mogelijk vuil,
    /// een defect of een los contact): de verkenning mijdt het en probeert het pas aan het eind nog één keer. Raakt de loc daar dan weer kwijt, dan blijft
    /// het gemeden en komt het als waarschuwing in het rapport, zodat Marco weet waar hij moet kijken.
    /// WAAROM: Marco zag dat de loc op sommige plekken steeds weer kwijtraakte; telkens opnieuw daarheen rijden kost veel tijd en levert niets op.
    /// </summary>
    private void Kwijt592() => Kwijt592(_k.LocMelder, _k.LocRichting);

    private readonly Dictionary<string, DateTime> _laatsteKwijt592 = new();

    private void Kwijt592(int melder, Richting richting)
    {
        if (Environment.GetEnvironmentVariable("ZONDER592") == "1" || melder <= 0) return;
        string key = $"{melder}|{richting}";
        // hetzelfde kwijtraken telt maar één keer (de rit meldt het, daarna zoekt ZoekLoc396 de loc)
        if (_laatsteKwijt592.TryGetValue(key, out var vorige) && _klok.Nu - vorige < TimeSpan.FromMinutes(2)) { _laatsteKwijt592[key] = _klok.Nu; return; }
        _laatsteKwijt592[key] = _klok.Nu;
        int n = _k.Kwijt592[key] = _k.Kwijt592.GetValueOrDefault(key) + 1;
        _log.Info($"De loc raakte kwijt na {Tekst592(key)} ({n}e keer op deze plek) (BUG #592).");
        if (_k.EindPoging592 && _k.Verdacht592.Contains(key) && _k.Definitief592.Add(key))
        {
            var w = $"Na {Tekst592(key)} raakt de loc steeds kwijt, ook bij de laatste poging: mogelijk vuil spoor, een defect of een los contact. Dit stuk is niet verder verkend; controleer het spoor daar (BUG #592).";
            if (!_status.Kaart.Waarschuwingen.Contains(w)) _status.Kaart.Waarschuwingen.Add(w);
            _log.Waarschuwing(w);
        }
        else if (n >= 2 && !_k.EindPoging592 && _k.Verdacht592.Add(key))
            _log.Waarschuwing($"Na {Tekst592(key)} raakt de loc nu {n} keer kwijt: mogelijk vuil spoor, een defect of een los contact. Dit stuk wordt voorlopig overgeslagen en aan het eind nog één keer geprobeerd (BUG #592, nog niet getest op de baan).");
    }

    private static string Tekst592(string key) { var d = key.Split('|'); return $"melder {d[0]} ({(Enum.TryParse<Richting>(d[1], out var r) ? r.Tekst() : d[1])})"; }

    /// <summary>BUG #592: wordt het vertrek van melder m in richting h nu gemeden?</summary>
    private bool Gemeden592(int m, Richting h)
    {
        if (_k.Verdacht592.Count == 0) return false;
        string key = $"{m}|{h}";
        return _k.Definitief592.Contains(key) || (!_k.EindPoging592 && _k.Verdacht592.Contains(key));
    }

    /// <summary>BUG #592: komt deze taak over een gemeden stuk (de ingang zelf of de dekkingsroute)?</summary>
    private bool RaaktGemeden592(Taak t)
    {
        if (_k.Verdacht592.Count == 0) return false;
        if (t.Melder > 0 && Gemeden592(t.Melder, t.Richting)) return true;
        if (t.Via > 0 && Gemeden592(t.Via, t.Richting)) return true;
        if (t.Dekking is { } d) for (int i = 0; i + 1 < d.Pad.Count; i++) if (Gemeden592(d.Pad[i], d.Start.H)) return true;
        return false;
    }

    private async Task PauzeMoment()
    {
        if (!_gepauzeerd) return;
        await Stop();
        MeldVoortgang();
        while (_gepauzeerd) { _token.ThrowIfCancellationRequested(); await Wacht(TimeSpan.FromMilliseconds(200)); }
    }

    private Task Wacht(TimeSpan t) => _klok.Wacht(t, _token);

    // ================================================================ voorbereiden (fase 1 van het stappenplan)

    /// <summary>WAT: verbinding klaarzetten, Dinamo-wachtrij laten leeglopen, de plek van de loc bepalen en (bij een nieuwe verkenning) alle
    /// wissels in de basisstand zetten. WAAROM: BUG #352/#355: een oude wachtrij in Dinamo voerde nog minuten later wisselcommando's uit.</summary>
    private async Task Voorbereiden()
    {
        _fase = "Voorbereiden";
        var k = _status.Kaart;
        if (!_hervat)
        {
            _k.Gestart = _klok.Nu;
            k.Gestart = _klok.Nu;
            k.Programma = "Baanverkenner module 2";
        }
        k.Hardware = _hw.Naam; k.LocAdres = _ins.LocAdres; k.LocStappen = _ins.LocStappen; k.RefSnelheid = _ins.Verkensnelheid;
        k.WisselAdresVan = _ins.WisselAdresVan; k.WisselAdresTot = _ins.WisselAdresTot;
        k.OmgekeerdeWissels = _omgekeerd.OrderBy(a => a).ToList(); k.KruisMotoren = _ins.KruisMotoren;
        _log.Info($"Baanverkenner module 2 {(_hervat ? "hervat" : "gestart")}. Te testen adressen: {string.Join(", ", _adressen)}" +
                  (_paren.Count > 0 ? $"; overloopsets (schakelen mee): {string.Join(", ", _paren.Select(p => $"{p.Meester}+{p.Volger}"))}" : "") +
                  (_omgekeerd.Count > 0 ? $"; omgekeerd aangesloten: {string.Join(", ", _omgekeerd)}" : "") + ".");
        if (_hw is IWisselPuls puls)
        {
            // BUG #352: elk datagram is een aparte puls; één keer sturen is genoeg (Dinamo meldt terug als de puls gegeven is).
            puls.WisselHerhalingen = Math.Max(1, _ins.WisselHerhalingen);
            foreach (var m in KruisMotoren()) puls.ZetPulsTijd(m, _ins.KruisPulsTijd);
        }
        // BUG #404: bij hervatten krijgen eerder overgeslagen taken een nieuwe kans (Marco's voortgang van 09:20 had er 8, allemaal binnen een halve seconde mislukt)
        if (_hervat && (_k.Overgeslagen.Count > 0 || _k.Mislukt.Count > 0))
        {
            _log.Info($"Hervat: {_k.Overgeslagen.Count} eerder overgeslagen taak/taken krijgen een nieuwe kans (BUG #404).");
            _k.Overgeslagen.Clear(); _k.Mislukt.Clear();
        }
        NormaliseerAchteren426();   // BUG #426: ook een bestaande voortgang corrigeren
        await WachtTotDinamoRustig();
        // WAT (BUG #559): alle blokken een bekende polariteit geven (de bewaarde, anders positief). WAAROM: de polariteitsproef en het omzetten vóór een
        // keerdriehoek rekenen met wat elk blok heeft; Modeltreinbesturing laat vrije blokken bijvoorbeeld negatief achter (#523).
        if (_hw.OndersteuntPolariteit && _hw.LocCommandoVereistBlok)
        {
            foreach (var b in _ins.DinamoBlokLijst()) ZetPol559(b, Pol559(b), "start", altijd: true);
            _log.Info($"Polariteit van alle blokken ingesteld ({_k.Polariteit559.Count(kv => !kv.Value)} negatief, de rest positief; BUG #559).");
        }
        await BepaalPlek();
        if (!_hervat)
        {
            _log.Stap("Alle wissels in de basisstand zetten (op de baan rechtdoor; overloopsets samen).");
            await ZetSamen560(_adressen.Select(a => new KeyValuePair<int, bool>(a, BasisStand(a))).ToList(), forceer: true);   // BUG #560: in één keer
        }
        else
        {
            // Hervatten: dezelfde standen nog eens sturen. Een wissel die al zo staat beweegt daardoor niet (dus ook niet onder de loc).
            _log.Stap("Hervatten: de bewaarde wisselstanden opnieuw sturen (een wissel die al zo staat beweegt niet).");
            // WAT (BUG #557): alleen de al gevonden wissels opnieuw sturen (en adressen waarvan geen stand bewaard is). WAAROM (Marco 15-12 "veel efficiënter";
            // log 14:09): bij 96 adressen kostte het opnieuw sturen van alles ruim een minuut, bij elke hervatting. Een wissel verandert niet vanzelf van stand;
            // de nog niet gevonden adressen die niet in de basisstand staan, gaan hieronder toch al terug naar de basisstand.
            bool alles557 = Environment.GetEnvironmentVariable("ALLES557") == "1";
            var opnieuw557 = _adressen.Where(a => alles557 || _k.IsGevonden(a) || !_k.Standen.ContainsKey(a)).ToList();
            await ZetSamen560(opnieuw557.Select(a => new KeyValuePair<int, bool>(a, _k.Standen.TryGetValue(a, out var s) ? s : BasisStand(a))).ToList(), forceer: true);   // BUG #560
            if (opnieuw557.Count < _adressen.Count) _log.Info($"Hervatten: {opnieuw557.Count} van de {_adressen.Count} adressen opnieuw gestuurd (de al gevonden wissels); de rest staat nog zoals bewaard (BUG #557, nog niet getest op de baan).");
            // Gestopt midden in een proef: de nog niet gevonden adressen gaan terug naar de basisstand (als dat hier veilig kan; anders bij de eerste geschikte plek).
            var proefStanden = _adressen.Where(a => !_k.IsGevonden(a) && Fysiek(a) != BasisStand(a)).ToDictionary(a => a, a => BasisStand(a));
            if (proefStanden.Count > 0 && ProefPlek(_k.LocMelder)) await ZetStand(proefStanden, "na hervatten");
        }
        _fase = "Verkennen";
        BewaarNu();
    }

    /// <summary>BUG #456: de melder(s) van de kruiswissel volgens de kennis (zelfde bepaling als in de kaart, BUG #425): waar de motoren aan beide kanten van
    /// invloed zijn; anders de melders waar de uitkomst van de vorige melder afhangt.</summary>
    private HashSet<int> KruisMidden456()
    {
        var motoren = KruisMotoren();
        var midden = _k.Melders.Where(m => motoren.Count > 0 && _k.RelevantInKnoop(m, Richting.Vooruit).Overlaps(motoren) && _k.RelevantInKnoop(m, Richting.Achteruit).Overlaps(motoren)).ToHashSet();
        if (midden.Count == 1) return midden;
        // nog niet aan beide kanten bekend (simulatie start 25: alleen 21 -> 24 achteruit had motor 10): de melder(s) waar een motor kiest tussen twee
        // verschillende melders (niet alleen tussen een melder en kortsluiting, zoals bij 129 -> 24)
        return _k.Melders.Where(m => motoren.Any(km => new[] { Richting.Vooruit, Richting.Achteruit }.Any(r =>
        {
            var perUit = _k.Stappen.Where(x => x.Melder == m && x.Richting == r && x.Uitkomst > 0 && !x.Afgeleid).GroupBy(x => x.Uitkomst)
                .Select(u => u.Select(x => x.Stand.Contains(km)).Distinct().ToList()).ToList();
            return perUit.Count >= 2 && perUit.All(st => st.Count == 1) && perUit.Select(st => st[0]).Distinct().Count() == 2;
        }))).ToHashSet();
    }

    private List<int> KruisMotoren()
        => (_ins.KruisMotoren ?? "").Split(new[] { '+', ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x.Trim(), out var a) ? a : 0).Where(a => a > 0).ToList();

    /// <summary>De basisstand van een adres: rechtdoor (Dinamo). Voor een volger van een overloopset volgt de stand uit de meester.</summary>
    /// <summary>WAT: de beginstand van een adres (Dinamo-commando 'rechtdoor').
    /// BUG #418: geprobeerd om bij een omgekeerd aangesloten wissel (9) met Dinamo 'afbuigend' te beginnen (op de baan rechtdoor, stappenplan stap 1). In de simulatie
    /// werd dat duidelijk slechter (start 13: 66 -> 90 min, start 17 niet meer voltooid), dus niet gedaan: de verkenner begint met alle Dinamo-commando's rechtdoor.</summary>
    private bool BasisStand(int a) => false;

    /// <summary>WAT: wacht tot Dinamo 3 s lang niets meer terugmeldt (hoogstens 3 minuten). WAAROM: BUG #355: anders voert Dinamo nog oude commando's uit tijdens de eerste rit.</summary>
    private async Task WachtTotDinamoRustig()
    {
        if (_hw is not IWisselBevestiging b) return;
        var eind = _klok.Nu + TimeSpan.FromMinutes(3);
        long vorige = b.AantalWisselBevestigingen;
        var stilSinds = _klok.Nu;
        while (_klok.Nu < eind)
        {
            await Wacht(TimeSpan.FromMilliseconds(250));
            if (b.AantalWisselBevestigingen != vorige) { vorige = b.AantalWisselBevestigingen; stilSinds = _klok.Nu; }
            else if ((_klok.Nu - stilSinds).TotalSeconds >= 3) return;
        }
        _log.Waarschuwing("Dinamo bleef 3 minuten lang oude wisselcommando's uitvoeren. Zet Dinamo eventueel even uit en aan.");
    }

    /// <summary>
    /// WAT (BUG #475): is er volgens de kaart vanaf melder <paramref name="m"/> in richting <paramref name="r"/> geen enkele bekende weg naar een volgende
    /// melder (een doodlopend eind, mogelijk met een stootjuk)? Alleen voor bekende melders (m &gt; 0 en ooit gereden); anders false.
    /// WAAROM: bij het blind zoeken van de loc nooit die kant op kruipen (Marco 1-12 14:45: de loc reed bij het starten tegen het stootjuk).
    /// </summary>
    /// Alleen met bewijs: een gereden stap die daar doodliep, of een voltooide kaart (dan is elke weg bekend). Tijdens een verkenning die nog niet af is, is
    /// 'nog geen weg bekend' meestal gewoon 'nog niet gereden'; dan verandert er niets aan het zoeken.
    private bool GeenWegVerder475(int m, Richting r)
    {
        if (m <= 0 || _k.Stappen.Any(s => s.Melder == m && s.Richting == r && s.Uitkomst > 0)) return false;
        if (_k.Stappen.Any(s => s.Melder == m && s.Richting == r && s.Uitkomst == StapUitkomst.Doodlopend)) return true;
        return _status.Kaart.Voltooid && _k.Stappen.Any(s => s.Melder == m || s.Uitkomst == m);
    }

    /// <summary>WAT: waar staat de loc? Bij Dinamo alle melders opvragen; staat de loc op twee melders, dan een stukje door tot hij op één staat.</summary>
    private async Task BepaalPlek()
    {
        if (_hw.KanMelderStatusOpvragen)
        {
            var teVragen552 = _ins.TeVragenMelders().ToList();   // BUG #552: bij meerdere TM-modules alleen de eerste 32 per module
            _log.Info($"Stand van {teVragen552.Count} melder(s) opvragen (1 t/m {_ins.HoogsteMelder})…");
            foreach (int m in teVragen552) _hw.VraagMelderStatusOp(m);
            await Wacht(TimeSpan.FromMilliseconds(Math.Min(60000, teVragen552.Count * DinamoCyclus.TotalMilliseconds + 1500)));
        }
        else await Wacht(TimeSpan.FromSeconds(1));
        _monitor.Bijwerken();
        var bezet = _monitor.Bezet.ToList();
        if (bezet.Count == 0 && _hw.KanMelderStatusOpvragen)
        {
            // BUG #430 (hardwarelog Marco 27-11 10:14): op 64 standvragen kwam geen enkel antwoord, terwijl melder 21 wel bezet was (later kwam "21 vrij").
            // Eerder (18-11 t/m 26-11) antwoordde Dinamo altijd binnen de minuut. Daarom nog één keer alles vragen voordat de loc blind gaat kruipen.
            _log.Info("Geen enkele melder meldt zich bezet: de stand van alle melders nog een keer opvragen (BUG #430).");
            await VraagStatusOp430(_ins.TeVragenMelders());
            bezet = _monitor.Bezet.ToList();
        }
        // WAT: bij hervatten zonder enige melding: de loc staat waarschijnlijk nog op de bewaarde melder X (Dinamo meldt een melder alleen als hij verandert, en
        // beantwoordt de standvraag niet altijd). Dat controleren door met rijstroom op alleen de blokken van X en de melder waar hij vandaan kwam (de weg terug is
        // altijd berijdbaar) terug te kruipen tot die melder bezet wordt. Lukt dat, dan is bekend waar de loc staat en van welke kant hij komt.
        // WAAROM (BUG #448, Marco 29-11 18:08/18:11, hardwarelog 18:03-18:10): na opnieuw starten stond de loc op 29; er kwam geen enkele melding. Het blinde kruipen
        // (alle blokken) bleef binnen de lange melder 29, en daarna zocht hij zes minuten met blok 7 tegen elk ander blok.
        if (bezet.Count == 0 && _hervat && _k.LocMelder > 0 && _k.LocVia > 0 && _hw.LocCommandoVereistBlok
            && _k.Blokken.TryGetValue(_k.LocMelder, out var blokX448) && _k.Blokken.TryGetValue(_k.LocVia, out var blokV448))
        {
            var r448 = _k.LocRichting.Om();
            // WAT (BUG #475): is er volgens de kaart achter melder Via (in de richting terug) geen weg verder, dan kan de loc al op Via staan, vlak voor een
            // stootjuk. Dan niet terug kruipen maar de andere kant op (weg van het eind); de eerste melder die bezet wordt zegt waar de loc staat.
            // WAAROM (Marco 1-12 14:45, hardwarelog 14:42:30): bewaard was "loc op 144, kwam van 143", maar na het ijken stond de loc op 143 vlak voor het
            // stootjuk en Dinamo meldde niets. De loc kroop 30 s "terug naar 143" en daarna nog blind vooruit: tegen het stootjuk.
            bool weg475 = GeenWegVerder475(_k.LocVia, r448);
            if (weg475) r448 = _k.LocRichting;
            _log.Info(weg475
                ? $"Geen enkele melder meldt zich. De loc stond bij het stoppen op melder {_k.LocMelder} (kwam van {_k.LocVia}). Achter melder {_k.LocVia} is geen weg verder (mogelijk een stootjuk), dus ik kruip met rijstroom op alleen blok {string.Join(" en ", new[] { blokX448, blokV448 }.Distinct())} de andere kant op ({r448.Tekst()}) tot er een melder bezet wordt (BUG #475, nog niet getest op de baan)."
                : $"Geen enkele melder meldt zich. De loc stond bij het stoppen op melder {_k.LocMelder} (kwam van {_k.LocVia}); ik kruip met rijstroom op alleen blok {string.Join(" en ", new[] { blokX448, blokV448 }.Distinct())} terug naar melder {_k.LocVia} om dat te controleren (BUG #448, nog niet getest op de baan).");
            _monitor.Bijwerken();
            var t448 = _klok.Nu;
            StuurSnelheid(Math.Max(1, _ins.Kruipsnelheid), r448, new[] { blokX448, blokV448 }.Distinct());
            bool via448 = false;
            while (_klok.Nu - t448 < TimeSpan.FromSeconds(Math.Max(30, _ins.MaxSecondenTussenMelders)) && !Kortsluiting())
            {
                await _klok.Wacht(Poll);
                _monitor.Bijwerken();
                if (_monitor.Bezet.Count > 0) { via448 = !weg475 && _monitor.Bezet.Contains(_k.LocVia); break; }
            }
            await Stop();
            await Wacht(TimeSpan.FromSeconds(1));
            _monitor.Bijwerken();
            if (Kortsluiting()) { await HerstelKortsluiting(new Dictionary<int, bool>(), r448); _monitor.Bijwerken(); }
            bezet = _monitor.Bezet.ToList();
            if (via448 && bezet.Contains(_k.LocVia))
            {
                // de loc stond op X en rijdt nu X -> Via binnen (X zelf meldt Dinamo pas als hij vrij wordt): hij staat op Via, komend van X
                _log.Vondst($"De loc stond inderdaad op melder {_k.LocMelder}: hij staat nu op melder {_k.LocVia} (BUG #448).");
                int x448 = _k.LocMelder;
                _k.LocMelder = _k.LocVia; _k.LocVia = x448; _k.LocRichting = r448;
                if (_status.Kaart.StartMelder == 0) _status.Kaart.StartMelder = _k.LocMelder;
                _log.Info($"De loc staat op melder {_k.LocMelder} (rijrichting {_k.LocRichting.Tekst()}, kwam van {_k.LocVia}).");
                return;
            }
            if (weg475 && bezet.Count == 1)
            {
                // BUG #475: weg van het eind gekropen. Is de bezette melder de bewaarde melder X, dan stond de loc op Via (het eind) en komt hij daar vandaan;
                // is het een buur van X in deze richting, dan stond hij op X; anders is onbekend waar hij vandaan kwam.
                int x475 = _k.LocMelder, v475 = _k.LocVia, nu475 = bezet[0];
                _k.LocVia = nu475 == x475 ? v475 : _k.Stappen.Any(st => st.Melder == x475 && st.Richting == r448 && st.Uitkomst == nu475) ? x475 : 0;
                _k.LocMelder = nu475; _k.LocRichting = r448;
                if (_status.Kaart.StartMelder == 0) _status.Kaart.StartMelder = _k.LocMelder;
                _log.Vondst($"De loc staat op melder {_k.LocMelder} (rijrichting {_k.LocRichting.Tekst()}{(_k.LocVia > 0 ? $", kwam van {_k.LocVia}" : "")}) (BUG #475).");
                return;
            }
        }
        if (bezet.Count == 0)
        {
            // BUG #475: niet blind een kant op waar volgens de kaart (bij de bewaarde melder of de melder waar hij vandaan kwam) geen weg verder is: daar kan
            // een stootjuk zijn. Eerst de veilige kant; de onveilige kant alleen als er geen bewaarde plek is.
            bool Riskant(Richting r) => GeenWegVerder475(_k.LocMelder, r) || GeenWegVerder475(_k.LocVia, r);
            var eerst = Riskant(Richting.Vooruit) && !Riskant(Richting.Achteruit) ? Richting.Achteruit : Richting.Vooruit;
            var dan = eerst.Om();
            _log.Waarschuwing($"Geen enkele melder is bezet: de loc kruipt {eerst.Tekst()} tot er een melder bezet wordt" +
                              (eerst == Richting.Achteruit ? " (vooruit is bij de bewaarde plek geen weg verder: mogelijk een stootjuk, BUG #475)." : "."));
            _startOnzeker432 = true;
            await Herparkeer(eerst, alleBlokken: true);
            bezet = _monitor.Bezet.ToList();
            if (bezet.Count == 0 && !Riskant(dan)) { await Herparkeer(dan, alleBlokken: true); bezet = _monitor.Bezet.ToList(); }
            else if (bezet.Count == 0) _log.Waarschuwing($"Niet {dan.Tekst()} gekropen: daar is bij de bewaarde plek geen weg verder (mogelijk een stootjuk, BUG #475).");
            if (bezet.Count == 0) bezet = await ZoekLoc396();
            // BUG #432 (log Marco 27-11 10:16): na het zoeken stond de loc op 29 én 21 (21 meldde zich niet); de controle legde "29 -> 24 (achteruit)" vast, en
            // daaruit volgde "14 -> 24 (vooruit) komt op 29". Dat gaf daarna de taak "uitzoeken welk adres de stap 14 -> 24 (vooruit) verandert (21 of 29)",
            // die vanaf het tweede traject niet te plannen was. Na zoeken is de eerste stap van de eerste rit dus onzeker.
            _startOnzeker432 = true;
            if (bezet.Count == 0) throw new InvalidOperationException("De loc is op geen enkele melder te vinden. Zet de loc op een melder en start opnieuw.");
            // BUG #383 (log 05-11 10:51): de kruiprit begon "vanaf" de bewaarde melder (30), maar de loc stond daar niet meer; daardoor gold 30 als 'kwam van' en plande hij
            // 14 -> 30 (omkeren), wat meteen misging. Waar de loc vandaan kwam is na zo'n kruiprit onbekend.
            if (bezet.Count == 1) { _k.LocMelder = bezet[0]; _k.LocVia = 0; }
        }
        if (_hervat && bezet.Count == 1 && bezet[0] == _k.LocMelder)
        {
            _log.Info($"De loc staat nog op melder {_k.LocMelder} (rijrichting {_k.LocRichting.Tekst()}{(_k.LocVia > 0 ? $", kwam van {_k.LocVia}" : "")}).");
            return;
        }
        if (bezet.Count > 1)
        {
            // bij hervatten terug zoals hij kwam (de weg terug is altijd berijdbaar), anders vooruit
            var r0 = _hervat ? _k.LocRichting.Om() : Richting.Vooruit;
            _log.Info($"De loc staat op meerdere melders ({string.Join(", ", bezet.OrderBy(x => x))}); hij kruipt {r0.Tekst()} tot hij op één melder staat.");
            await Herparkeer(r0, alleBlokken: true);
            bezet = _monitor.Bezet.ToList();
        }
        if (bezet.Count >= 1)
        {
            int oud = _k.LocMelder;
            // Gestopt tijdens een rit: staat de loc nu op de melder die (in de rijrichting van toen) na de bewaarde melder komt, dan kwam hij daarvandaan.
            bool verder = _hervat && oud > 0 && _k.Stappen.Any(s => s.Melder == oud && s.Richting == _k.LocRichting && s.Uitkomst == bezet[0]);
            _k.LocMelder = bezet[0]; _k.LocVia = verder ? oud : 0;
            if (!_hervat) _k.LocRichting = Richting.Vooruit;
        }
        if (_status.Kaart.StartMelder == 0) _status.Kaart.StartMelder = _k.LocMelder;
        _log.Info($"De loc staat op melder {_k.LocMelder}.");
    }

    /// <summary>WAT: de loc zoeken als na twee korte kruipritten nog geen melder bezet is: om beurten vooruit en achteruit, elke keer langer en (elke twee pogingen) iets
    /// sneller, tot er een melder verandert; hoogstens 10 minuten (zelf oplossen, BUG #305). WAAROM (BUG #396, Marco 09-11 17:50: "deze versie vindt de hele loc niet"):
    /// bij een nieuwe verkenning stond de loc nog op melder 25, maar Dinamo meldt alleen wijzigingen, dus het programma wist dat niet. Twee keer 22 s kruipen bleef binnen
    /// melder 25 (een lange melder), er veranderde niets en de verkenning stopte met "de loc is op geen enkele melder te vinden".</summary>
    private async Task<List<int>> ZoekLoc396()
    {
        var eind = _klok.Nu + TimeSpan.FromMinutes(10);
        // BUG #408: eerst per blok proberen (de loc staat waarschijnlijk op een sectiescheiding)
        var perBlok = await ZoekPerBlok408();
        if (perBlok.Count > 0) return perBlok;
        for (int n = 1; _klok.Nu < eind; n++)
        {
            _token.ThrowIfCancellationRequested();
            var r = n % 2 == 1 ? Richting.Vooruit : Richting.Achteruit;
            int v = BaanVerkenner.ZoekKruipSnelheid(Math.Max(1, _ins.Kruipsnelheid), _ins.Verkensnelheid, n + 2);
            var duur = TimeSpan.FromSeconds(Math.Min(90, 20 + 15 * n));
            _log.Info($"Loc zoeken, poging {n}: {r.Tekst()} met snelheid {v}, hoogstens {duur.TotalSeconds:0} s, tot er een melder verandert (BUG #396, nog niet getest op de baan).");
            _monitor.Bijwerken();
            var t0 = _klok.Nu;
            StuurSnelheid(v, r, AlleBlokken());
            bool veranderd = false;
            while (_klok.Nu - t0 < duur)
            {
                await _klok.Wacht(Poll);
                if (Kortsluiting()) break;
                if (_monitor.Bijwerken().Any(x => x.Tijd >= t0) || _monitor.Bezet.Count > 0) { veranderd = true; break; }
            }
            await Stop();
            _monitor.Bijwerken();
            if (Kortsluiting()) { await HerstelKortsluiting(new Dictionary<int, bool>(), r); _monitor.Bijwerken(); }
            // BUG #403 (Marco 12-11 08:47: de loc stond op melder 129, terwijl Dinamo 129 als vrij meldde): een melder ziet de loc alleen als er stroom loopt. Met
            // de proefstand (alle adressen omgezet) lag het stuk van de kruiswissel waar de loc stond zonder stroom: de loc kon niet weg en was voor Dinamo
            // onzichtbaar. Na twee vergeefse pogingen daarom alle wissels terug in de basisstand (de loc staat stil en er loopt geen stroom), daarna verder zoeken.
            // BUG #405 (Marco 12-11, 08:35 bij 129, 09:33 bij 129 en 10:35 bij 10, telkens ook in de basisstand): de loc stond zonder stroom op een stuk zonder melder
            // (het puntstuk van wissel 5/6 bij de overloop en de keerlus). Zoeken met rijstroom helpt dan niet: alleen een wissel daar geeft het stuk weer stroom.
            // Daarom na de basisstand de wissels die bij de laatste melder van de loc horen, één voor één omzetten; na elke omzetting kort heen en weer kruipen.
            // Geeft dat een melder, dan blijft die stand staan. De loc staat stil en er loopt geen stroom (een kleine kans dat een tong onder een stilstaande loc
            // verschuift blijft, gemeld aan Marco 12-11 10:09).
            if (!veranderd && _monitor.Bezet.Count == 0 && n == 3)
            {
                var kandidaten = KandidatenStroom405(_k.LocMelder);
                _log.Waarschuwing($"De loc staat waarschijnlijk zonder stroom bij melder {_k.LocMelder}: wissel {string.Join(", ", kandidaten)} één voor één omzetten tot hij weer stroom krijgt (BUG #405, nog niet getest op de baan).");
                foreach (var a in kandidaten)
                {
                    bool oud = Fysiek(a);
                    await ZetAdres(a, !oud);
                    foreach (var r2 in new[] { Richting.Achteruit, Richting.Vooruit })
                    {
                        _monitor.Bijwerken();
                        var t1 = _klok.Nu;
                        StuurSnelheid(BaanVerkenner.ZoekKruipSnelheid(Math.Max(1, _ins.Kruipsnelheid), _ins.Verkensnelheid, 3), r2, AlleBlokken());
                        bool gezien = false;
                        while (_klok.Nu - t1 < TimeSpan.FromSeconds(8))
                        {
                            await _klok.Wacht(Poll);
                            if (Kortsluiting()) break;
                            if (_monitor.Bijwerken().Any(x => x.Tijd >= t1) || _monitor.Bezet.Count > 0) { gezien = true; break; }
                        }
                        await Stop();
                        _monitor.Bijwerken();
                        if (Kortsluiting()) { await HerstelKortsluiting(new Dictionary<int, bool>(), r2); _monitor.Bijwerken(); }
                        if (gezien || _monitor.Bezet.Count > 0)
                        {
                            // BUG #406 (12-11 12:58): bij "wissel 3" verscheen melder 10 in plaats van 129, maar wissel 3 bestaat op de baan niet. De loc was dus
                            // al gaan rijden (hij had stroom, alleen op een stuk zonder melder). Alleen als dezelfde melder terugkomt wijst het op de wissel.
                            var gezienM = _monitor.Bezet.ToList();
                            if (gezienM.Contains(_k.LocMelder))
                                _log.Vondst($"Met wissel {a} omgezet kreeg de loc weer stroom op melder {_k.LocMelder} (BUG #405).");
                            else
                                _log.Info($"Loc weer gezien op melder {string.Join(", ", gezienM)} (was {_k.LocMelder}) tijdens het proberen van wissel {a}: de loc was al aan het rijden op een stuk zonder melder, dus niet door deze wissel (BUG #406).");
                            if (_monitor.Bezet.Count != 1) { try { await Herparkeer(r2, alleBlokken: true); } catch (PlanFout) { } }
                            var b2 = _monitor.Bezet.ToList();
                            if (b2.Count > 0) return b2;
                        }
                    }
                    await ZetAdres(a, oud);
                }
            }
            if (!veranderd && _monitor.Bezet.Count == 0 && n == 2)
            {
                var om = _adressen.Where(Fysiek).ToList();
                if (om.Count > 0)
                {
                    _log.Waarschuwing($"De loc staat waarschijnlijk zonder stroom (nog steeds op melder {_k.LocMelder}?): wissel {string.Join(", ", om)} terug in de basisstand, daarna verder zoeken (BUG #403, nog niet getest op de baan).");
                    foreach (var a in om) await ZetAdres(a, false);
                }
            }
            if (veranderd || _monitor.Bezet.Count > 0)
            {
                if (_monitor.Bezet.Count != 1) { try { await Herparkeer(r, alleBlokken: true); } catch (PlanFout) { } }
                var b = _monitor.Bezet.ToList();
                if (b.Count > 0) { _log.Vondst($"Loc gevonden: melder {string.Join(", ", b)} (BUG #396)."); return b; }
            }
        }
        return new List<int>();
    }

    /// <summary>WAT: de loc zoeken door de rijstroom per blok te geven: eerst elk blok rond de laatste melder alleen (beide richtingen), daarna twee blokken
    /// tegelijk in tegengestelde richting. Na elke poging even kijken of een melder de loc weer ziet.
    /// WAAROM (BUG #408, Marco 12-11 16:21: "daar zit ook een sectiescheiding waardoor hij vaak in 2 secties staat"): om 15:35 stond de loc op de grens van
    /// melder 12 (blok 2) en melder 1 (blok 1). Met hetzelfde rijcommando naar blok 1 en 2 werden melder 1 én 12 vrij en reed de loc niet meer, ook niet met
    /// rijstroom op alle blokken. Over de scheiding kan het commando in de twee blokken elkaar tegenwerken; één blok alleen (of tegengesteld) kan hem weer laten rijden.</summary>
    /// <summary>BUG #448: de melders die tijdens de laatste poging van <see cref="ZoekPerBlok408"/> veranderden.</summary>
    private readonly HashSet<int> _laatsteBuurBlink448 = new();

    private async Task<List<int>> ZoekPerBlok408(bool alleenBijVerandering = false)
    {
        if (!_hw.LocCommandoVereistBlok) return new List<int>();
        var melders = new List<int> { _k.LocMelder };
        if (_k.LocVia > 0) melders.Add(_k.LocVia);
        foreach (var r0 in new[] { Richting.Vooruit, Richting.Achteruit }) foreach (var b in _k.KantBuren(_k.LocMelder, r0)) if (!melders.Contains(b)) melders.Add(b);
        // BUG #459: een stroompiek-melding (zoals 268 na 139) is geen buurmelder; die mag het zoeken niet over alle blokken laten gaan
        melders.RemoveAll(m => m != _k.LocMelder && Verdacht459(m));
        var blokken = new List<int>();
        foreach (var m in melders) if (_k.Blokken.TryGetValue(m, out var bl) && !blokken.Contains(bl)) blokken.Add(bl);
        // BUG #415 (Marco 14-11 09:33): van melder 10 en zijn buren was het blok nog niet bekend, en toen werd het zoeken per blok helemaal overgeslagen.
        // Dan elk blok alleen proberen (achteruit en vooruit); paren van blokken dan niet (alle paren zou te lang duren). Op de baan werkte om 09:03 juist
        // "alleen blok 3".
        bool onbekend415 = blokken.Count == 0;
        if (onbekend415) blokken = AlleBlokken().OrderBy(x => Environment.GetEnvironmentVariable("ZONDER560") != "1" && (x - 1) / 8 == (_k.LocMelder - 1) / 128 ? 0 : 1).ToList();   // BUG #560: eigen TM-module eerst
        if (blokken.Count == 0) return new List<int>();
        if (!onbekend415) blokken = blokken.Take(3).ToList();
        _log.Waarschuwing($"De loc staat waarschijnlijk op een sectiescheiding bij melder {_k.LocMelder}: rijstroom per blok proberen (blok {string.Join(", ", blokken)}) (BUG #408, nog niet getest op de baan).");
        int v = BaanVerkenner.ZoekKruipSnelheid(Math.Max(1, _ins.Kruipsnelheid), _ins.Verkensnelheid, 3);
        var pogingen = new List<(int blok, Richting r, int? tweede)>();
        foreach (var b in blokken) foreach (var r in new[] { Richting.Achteruit, Richting.Vooruit }) pogingen.Add((b, r, null));
        if (!onbekend415) for (int i = 0; i < blokken.Count; i++) for (int j = 0; j < blokken.Count; j++) if (i != j) pogingen.Add((blokken[i], Richting.Vooruit, blokken[j]));
        // BUG #410: daarna het blok van de loc tegen elk ander blok (het blok van de buurmelder kan nog onbekend zijn)
        // (ook als er wel twee bekend zijn: in de simulatie lag de scheiding bij 129 tegen blok 2 van melder 4, waarvan het blok nog niet bekend was)
        // WAT (BUG #459, Marco 30-11 09:07: "je stuurt snelheid 7 naar allerlei andere blokken, dit klopt niet, dit hadden we gisteren ook al"): dit alleen
        // als het blok van een buurmelder nog onbekend is. Zijn de blokken van de loc en zijn buren bekend, dan heeft rijstroom op een ander blok geen zin:
        // daar staat de loc niet en daar gaat hij ook niet heen.
        bool onbekendeBuur459 = Uit459 || melders.Any(m => !_k.Blokken.ContainsKey(m));
        if (!onbekend415 && !onbekendeBuur459)
            _log.Info($"De blokken van melder {_k.LocMelder} en zijn buren zijn bekend (blok {string.Join(", ", blokken)}): geen rijstroom naar andere blokken (BUG #459).");
        // BUG #560: eerst de blokken van dezelfde TM-module als de loc (daar ligt een onbekende buurmelder vrijwel altijd), daarna de rest
        int module560 = (_k.LocMelder - 1) / 128;
        foreach (var ander in AlleBlokken().Where(x => !blokken.Contains(x) && onbekendeBuur459)
                     .OrderBy(x => Environment.GetEnvironmentVariable("ZONDER560") != "1" && (x - 1) / 8 == module560 ? 0 : 1))
            {
                pogingen.Add((blokken[0], Richting.Vooruit, ander));
                pogingen.Add((ander, Richting.Vooruit, blokken[0]));
            }
        // BUG #410: wat hier eerder werkte als eerste proberen
        if (_k.BlokTruc.TryGetValue(_k.LocMelder, out var truc))
        {
            var d = truc.Split(',');
            if (d.Length >= 2 && int.TryParse(d[0], out var tb) && Enum.TryParse<Richting>(d[1], out var tr))
            {
                (int, Richting, int?) eerst = (tb, tr, d.Length > 2 && int.TryParse(d[2], out var t2) ? t2 : null);
                pogingen.Remove(eerst); pogingen.Insert(0, eerst);
                _log.Info($"Bij melder {_k.LocMelder} werkte eerder: {truc} (BUG #410).");
            }
        }
        int startMelder = _k.LocMelder;
        foreach (var (b, r, tweede) in pogingen)
        {
            _token.ThrowIfCancellationRequested();
            _monitor.Bijwerken();
            var t0 = _klok.Nu;
            StuurSnelheid(v, r, new[] { b });
            if (tweede is int b2) StuurSnelheid(v, r.Om(), new[] { b2 });
            bool gezien = false;
            _laatsteBuurBlink448.Clear();
            while (_klok.Nu - t0 < TimeSpan.FromSeconds(6))
            {
                await _klok.Wacht(Poll);
                if (Kortsluiting()) break;
                var w448 = _monitor.Bijwerken();
                foreach (var x in w448.Where(x => x.Tijd >= t0)) _laatsteBuurBlink448.Add(x.Melder);
                if (w448.Any(x => x.Tijd >= t0) || (!alleenBijVerandering && _monitor.Bezet.Count > 0)) { gezien = true; break; }
            }
            await Stop();
            // BUG #448: na het stoppen nog even kijken: in het log van Marco werd 21 om 18:05:08 bezet en 4 s na het stoppen weer vrij (de loc stond op de grens 29/21)
            if (gezien && _monitor.Bezet.Count > 0 && startMelder > 0 && !_monitor.Bezet.Contains(startMelder))
            {
                var tw = _klok.Nu;
                while (_klok.Nu - tw < TimeSpan.FromSeconds(5) && _monitor.Bezet.Count > 0) { await _klok.Wacht(Poll); foreach (var x in _monitor.Bijwerken().Where(x => x.Tijd >= t0)) _laatsteBuurBlink448.Add(x.Melder); }
            }
            _monitor.Bijwerken();
            if (Kortsluiting()) { await HerstelKortsluiting(new Dictionary<int, bool>(), r); _monitor.Bijwerken(); }
            // WAT: werd tijdens deze poging alleen een buurmelder even bezet en weer vrij, en is nu geen enkele melder bezet, dan staat de loc nog op de melder waar
            // hij stond: Dinamo meldt een melder alleen bij een verandering, en die melder is nooit veranderd. Die melder wordt dan als bezet genomen.
            // WAAROM (BUG #448, Marco 29-11 18:08 "je zegt dat je naar 1 blok rijspanning stuurt maar de loc staat in een ander blok en rijdt steeds hele korte
            // stukjes", 18:11 "om 18:10:00 lijk je eindelijk door te hebben dat de loc gevonden is"; hardwarelog 18:03-18:10): na opnieuw starten stond de loc op 29
            // (sinds 18:01:56 bezet), de standvraag werd niet beantwoord. Bij "alleen blok 7" werd 21 even bezet en weer vrij; dat gold niet als gevonden, en daarna
            // ging hij vijf minuten heen en weer met blok 7 tegen elk ander blok.
            if (_monitor.Bezet.Count == 0 && startMelder > 0 && !Kortsluiting() && _laatsteBuurBlink448.Count > 0 && _laatsteBuurBlink448.All(x => melders.Contains(x) && x != startMelder))
            {
                _log.Info($"Melder {string.Join(", ", _laatsteBuurBlink448)} werd even bezet en weer vrij, en geen enkele melder is bezet: de loc staat nog op melder {startMelder}; Dinamo meldt die pas als hij verandert (BUG #448, nog niet getest op de baan).");
                _monitor.Ontvang(startMelder, true);
                await _klok.Wacht(TimeSpan.FromMilliseconds(Math.Max(400, _ins.OntdenderMs + 100)));
                _monitor.Bijwerken();
                gezien = true;
            }
            if (gezien || (!alleenBijVerandering && _monitor.Bezet.Count > 0))
            {
                _k.BlokTruc[startMelder] = tweede is int t3 ? $"{b},{r},{t3}" : $"{b},{r}";
                string wat = tweede is int t ? $"blok {b} {r.Tekst()} en blok {t} {r.Om().Tekst()}" : $"alleen blok {b} {r.Tekst()}";
                _log.Vondst($"Loc weer gezien met rijstroom op {wat}: melder {string.Join(", ", _monitor.Bezet)} (BUG #408).");
                // BUG #430 (log Marco 27-11 10:16): Dinamo meldde alleen 29 bezet, maar de loc stond ook nog op 21 (21 had zich nooit gemeld; "21 vrij" kwam pas
                // 20 s later). De controle begon daardoor met 29 -> 21 en kwam meteen op 24 uit. Daarom de buurmelders nog eens opvragen.
                await VraagStatusOp430(BuurMelders430(_monitor.Bezet));
                // WAT: staat de loc nog op twee melders, dan met HETZELFDE commando dat werkte verder kruipen tot er nog één melder bezet is.
                // WAAROM (BUG #413, Marco 14-11 09:03): op de baan werkte "alleen blok 3 achteruit" (loc op 14 en 129), maar het netjes parkeren daarna gaf
                // rijstroom naar alle blokken, en dat gaf meteen kortsluiting op de scheiding 14/129.
                if (_monitor.Bezet.Count > 1)
                {
                    var t1 = _klok.Nu;
                    StuurSnelheid(v, r, new[] { b });
                    if (tweede is int b3) StuurSnelheid(v, r.Om(), new[] { b3 });
                    while (_klok.Nu - t1 < TimeSpan.FromSeconds(10) && _monitor.Bezet.Count > 1 && !Kortsluiting()) { await _klok.Wacht(Poll); _monitor.Bijwerken(); }
                    await Stop();
                    _monitor.Bijwerken();
                    if (Kortsluiting()) { await HerstelKortsluiting(new Dictionary<int, bool>(), r); _monitor.Bijwerken(); }
                    _log.Info($"Met hetzelfde commando doorgekropen: nu melder {string.Join(", ", _monitor.Bezet)} (BUG #413, nog niet getest op de baan).");
                }
                if (_monitor.Bezet.Count == 0) { try { await Herparkeer(r, alleBlokken: true); } catch (PlanFout) { } }
                var res = _monitor.Bezet.ToList();
                if (res.Count > 0) return res;
            }
        }
        return new List<int>();
    }

    /// <summary>WAT: vraagt bij Dinamo de stand van deze melders op en wacht op de antwoorden (BUG #430).
    /// WAAROM: Dinamo meldt een melder alleen als hij verandert; een melder die al bezet was voordat het programma luisterde, of waarvan de melding
    /// verloren ging, blijft anders onzichtbaar.</summary>
    private async Task VraagStatusOp430(IEnumerable<int> melders)
    {
        if (!_hw.KanMelderStatusOpvragen) return;
        var lijst = melders.Where(m => m > 0).Distinct().ToList();
        if (lijst.Count == 0) return;
        foreach (var m in lijst) _hw.VraagMelderStatusOp(m);
        await Wacht(TimeSpan.FromMilliseconds(Math.Min(60000, lijst.Count * DinamoCyclus.TotalMilliseconds + 1500)));
        _monitor.Bijwerken();
    }

    /// <summary>WAT: de melders die volgens de gereden stappen direct naast een van deze melders liggen (BUG #430).</summary>
    private List<int> BuurMelders430(IEnumerable<int> melders)
    {
        var set = melders.ToHashSet();
        return _k.Stappen.Where(s => s.Uitkomst > 0 && (set.Contains(s.Melder) || set.Contains(s.Uitkomst)))
            .SelectMany(s => new[] { s.Melder, s.Uitkomst }).Where(m => !set.Contains(m)).Distinct().ToList();
    }

    /// <summary>BUG #405: de wissels die waarschijnlijk bij melder m liggen: eerst die met een zone of relevantie bij m, daarna de rest.</summary>
    private List<int> KandidatenStroom405(int m)
    {
        var dichtbij = new List<int>();
        foreach (var a in _adressen)
        {
            if (_k.Zone(a).Contains(m)) { dichtbij.Add(a); continue; }
            if (_k.Relevant.Any(kv => kv.Value.Contains(a) && (kv.Key.Contains($">{m}:") || kv.Key.StartsWith($"{m}>")))) dichtbij.Add(a);
        }
        return dichtbij.Concat(_adressen.Except(dichtbij)).ToList();
    }

    // ================================================================ taken kiezen (wat is nu het nuttigst?)

    private enum Soort { Tegenspraak, Verken, NaProef, Uitweg, Bevestig, Andersom, Dekking, Blok }

    private sealed class Taak
    {
        public Soort Soort;
        /// <summary>BUG #424: de geteste wissel mag bij de laatste stap al in de proefstand (alleen als de rit anders niet te plannen was).</summary>
        public bool VrijNaM;
        public string Sleutel = "";
        public string Omschrijving = "";
        public int Via, Melder; public Richting Richting;
        public StapWaarneming? A, B;
        public WisselVondst2? Vondst;
        public Plan? Plan;
        public DekkingRit? Dekking;
    }

    /// <summary>WAT: kiest de volgende taak. Volgorde: eerst tegenspraak oplossen (welk adres heeft invloed?), dan onbekende kanten van melders
    /// verkennen, dan uitwegen bij een stap die alleen kortsluiting gaf, dan de tweede stand van gevonden wissels, dan alle nog niet gevonden adressen
    /// over de bekende baan testen, en als laatste melders waarvan het blok nog onbekend is. Binnen een soort: de dichtstbijzijnde.
    /// WAAROM: zo leert de verkenner eerst het geraamte en rijdt hij zo min mogelijk heen en weer (Marco 26-10: "dat scheelt heel veel tijd").</summary>
    /// <summary>
    /// WAT (BUG #566, alleen voor metingen): voor elke openstaande taak of de planner er vanaf de huidige plek een uitvoerbare route naartoe vindt, met de reden
    /// als dat niet lukt. WAAROM: om met de kaart van een echte verkenning (Marco 16-12 12:24, "NIET af: 18 taken niet te plannen") na te gaan waarom de loc
    /// niet zelf naar de ontbrekende secties reed, zonder dat Marco opnieuw hoeft te rijden.
    /// </summary>
    internal List<string> PlanDiagnose566()
    {
        var res = new List<string>();
        var kaart = Dijkstra();
        res.Add($"bereikbaar vanaf {Hier.M}: {string.Join(" ", kaart.Kosten.Keys.Select(x => x.M).Distinct().OrderBy(x => x))}");
        res.Add($"alle melders: {string.Join(" ", _k.Melders.OrderBy(x => x))}");
        if (Environment.GetEnvironmentVariable("MARCO2_KAART_STAP") is { Length: > 0 } dm)
            foreach (var m in dm.Split(',').Select(int.Parse))
                foreach (var r in new[] { Richting.Vooruit, Richting.Achteruit })
                {
                    res.Add($"  stappen {m} {r}: " + string.Join(" | ", _k.Stappen.Where(x => x.Melder == m && x.Richting == r).Select(x => $"{x.Via}>{x.Melder}->{x.Uitkomst} [{string.Join(",", x.Stand.Where(a => a <= 32))}{(x.Stand.Any(a => a > 32) ? ",+" + x.Stand.Count(a => a > 32) : "")}] x{x.Aantal}{(x.Afgeleid ? " afg" : "")}{(x.Terug ? " terug" : "")}")));
                    foreach (var via in _k.Stappen.Where(x => x.Melder == m && x.Richting == r).Select(x => x.Via).Distinct())
                        res.Add($"    mogelijkheden via {via}: rel [{string.Join(",", _k.RelevantInKnoop(m, r))}] " + string.Join(" | ", _k.Mogelijkheden(via, m, r).Select(x => $"->{x.Uitkomst} eis {string.Join(" ", x.Eis.Select(e => $"{e.Key}{(e.Value ? "A" : "R")}").Take(8))}{(x.Eis.Count > 8 ? " +" + (x.Eis.Count - 8) : "")}{(x.Terugval ? " tv" : "")}")));
                }
        foreach (var soort in new[] { Soort.Tegenspraak, Soort.Verken, Soort.NaProef, Soort.Uitweg, Soort.Bevestig, Soort.Andersom, Soort.Dekking, Soort.Blok })
            foreach (var t in Kandidaten(soort))
            {
                _planFout = "";
                var (plan, kosten) = PlanVoor(t, kaart);
                res.Add(plan is null ? $"NIET {soort}: {t.Omschrijving} | {_planFout}" : $"ok   {soort}: {t.Omschrijving} | kosten {kosten}: {plan}");
            }
        return res;
    }

    private Taak? KiesTaak()
    {
        var kaart = Dijkstra();
        var onbereikbaar = new List<string>();
        _onbereikbaarMelders447.Clear();
        foreach (var soort in new[] { Soort.Tegenspraak, Soort.Verken, Soort.NaProef, Soort.Uitweg, Soort.Bevestig, Soort.Andersom, Soort.Dekking, Soort.Blok })
        {
            Taak? beste = null; int besteKosten = int.MaxValue;
            foreach (var t in Kandidaten(soort))
            {
                if (_k.Overgeslagen.Contains(t.Sleutel)) continue;
                if (RaaktGemeden592(t)) continue;   // BUG #592: ligt op een stuk waar de loc steeds kwijtraakt; komt aan het eind
                // WAT: een dekkingsrit (adressen testen) met precies dezelfde route en adressen die al 4 keer gereden is, niet meer proberen. WAAROM (BUG #421, simulatie start 25 'streng'): de rit
                // 21 - 24 - 129 gaf 327 keer dezelfde kortsluiting (wissel 9 en motor 10 samen verkeerd); elke keer werd de 'overgeslagen'-lijst door nieuws weer leeg.
                if (soort == Soort.Dekking && _mislukTotaal421.GetValueOrDefault(t.Sleutel) >= 4) continue;
                var (plan, kosten) = PlanVoor(t, kaart);
                // BUG #421: een 'andersom'- of 'na de kortsluitproef'-rit is een extra controle; is die niet te plannen, dan houdt dat de verkenning niet tegen
                if (plan is null)
                {
                    if (soort != Soort.Andersom && soort != Soort.NaProef)
                    {
                        onbereikbaar.Add(t.Omschrijving);
                        _onbereikbaarMelders447.Add(t.Dekking?.Start.M ?? (t.Melder > 0 ? t.Melder : t.Via));   // BUG #447: waar deze taak ligt
                    }
                    continue;
                }
                if (kosten >= besteKosten) continue;
                t.Plan = plan; beste = t; besteKosten = kosten;
                if (soort == Soort.Dekking) break;   // de dekkingsritten komen al op volgorde van nut
            }
            if (beste is not null) return beste;
        }
        // BUG #587: is er verder niets meer te doen, dan de wissels die alleen van achteren gevonden zijn ook vanaf de puntzijde verkennen
        if (Environment.GetEnvironmentVariable("ZONDER587") != "1")
        {
            _laatsteRonde587 = true;
            try
            {
                Taak? beste587 = null; int kosten587 = int.MaxValue;
                foreach (var t in Kandidaten(Soort.Andersom).Where(x => x.Vondst is { } vv && !(vv.Rechtdoor > 0 && vv.Afbuigend > 0)))
                {
                    if (_k.Overgeslagen.Contains(t.Sleutel) || RaaktGemeden592(t)) continue;
                    var (plan, kosten) = PlanVoor(t, kaart);
                    if (Environment.GetEnvironmentVariable("DEBUG587") == "1") _log.Info($"DEBUG587 plan {t.Omschrijving}: {(plan is null ? "geen" : kosten.ToString())} overgeslagen {_k.Overgeslagen.Contains(t.Sleutel)}");
                    if (plan is null || kosten >= kosten587) continue;
                    t.Plan = plan; beste587 = t; kosten587 = kosten;
                }
                if (beste587 is not null) return beste587;
            }
            finally { _laatsteRonde587 = false; }
        }
        // WAT: is er verder niets meer te doen, dan de 'andersom'- en 'na de kortsluitproef'-ritten die niet te plannen waren nog eens plannen, nu met de geteste
        // wissel al in de proefstand vóór de melder waar hij werkt. WAAROM (BUG #424, Marco 18-11 10:03, log 09:57: "wissel 13 na melder 24 (achteruit) ook afbuigend
        // rijden": steeds "geen veilige plek"). Alleen aan het eind: eerder gaf dat in de simulatie met ruis een andere volgorde en een slechtere verkenning.
        // (BUG #590: ook de #587-taken, 'wissel alleen van achteren gevonden': in de simulatie kopsporen (vuil, start 12) was 'wissel 7 andersom' anders nooit te plannen)
        _laatsteRonde587 = Environment.GetEnvironmentVariable("ZONDER590") != "1" && Environment.GetEnvironmentVariable("ZONDER587") != "1";
        foreach (var soort in new[] { Soort.NaProef, Soort.Andersom })
            foreach (var t in Kandidaten(soort).ToList())
            {
                if (RaaktGemeden592(t)) continue;
                if (Environment.GetEnvironmentVariable("DEBUG587") == "1") _log.Info($"DEBUG587 vrij {t.Omschrijving}");
                if (_k.Overgeslagen.Contains(t.Sleutel)) continue;
                t.VrijNaM = true;
                _vrijNaM424.Clear(); _vrijNaM424.UnionWith(AndersomStand(t).Keys);
                var (plan, _) = PlanVoor(t, kaart);
                _vrijNaM424.Clear();
                if (plan is not null) { t.Plan = plan; _laatsteRonde587 = false; return t; }
            }
        _laatsteRonde587 = false;
        // WAT: is er niets te plannen, probeer dan één keer de andere aanname over hoe de loc staat (omgedraaid of niet). De eerste rit controleert dat meteen (#379/#386).
        // WAAROM (BUG #388, Marco 09-11 12:03: "je vraagt nog steeds om de loc op een bepaalde melder te zetten, terwijl je er gewoon zelf naar toe kan rijden"; log 09:26-09:28 en
        // 12:01-12:03): na de keerlus stond de loc volgens de kennis "omgedraaid". Vanaf 10, 129, 4, 11 en 1 vond de planning geen enkele weg naar de buitenring meer; na zes keer
        // "niet te plannen" stopte de verkenning als niet af, en dan vraagt het scherm om de loc op de startmelder te zetten.
        if (onbereikbaar.Count > 0 && Environment.GetEnvironmentVariable("MARCO2_DEBUG") == "1")
            _log.Info($"DEBUG bereikbaar vanaf {Hier}: {string.Join(" ", Dijkstra().Kosten.Keys.Select(x => $"{x.M}<{x.Via}{(x.H == Richting.Vooruit ? "V" : "A")}").Distinct().OrderBy(x => x))}");
        // BUG #390 (Marco 09-11 14:03: "hoe kan het nou dat je vindt dat de loc andersom rijdt, dat is echt onmogelijk"): de loc draait nooit om. Deze gok is daarom
        // uitgezet; sinds #389 vindt de planning zelf de weg uit de keerlus (129 -> 24 -> 21).
        if (onbereikbaar.Count > 0 && !_andereAannameGeprobeerd && false)
        {
            _andereAannameGeprobeerd = true;
            _k.Omgedraaid = !_k.Omgedraaid;
            _k.LocRichting = _k.LocRichting.Om();
            _k.LocVia = 0;
            _omwegCache.Clear();
            _log.Info($"Vanaf melder {_k.LocMelder} is niets te plannen; ik probeer de andere aanname over de stand van de loc (omgedraaid: {(_k.Omgedraaid ? "ja" : "nee")}) (BUG #388, nog niet getest op de baan).");
            var opnieuw = KiesTaak();
            if (opnieuw is not null) return opnieuw;
            _k.Omgedraaid = !_k.Omgedraaid;
            _k.LocRichting = _k.LocRichting.Om();
            _omwegCache.Clear();
            return null;
        }
        // BUG #434: is er niets meer te plannen, kijk dan ook naar uitgangen die alleen 'bekend' zijn omdat de loc er ooit andersom binnenkwam, maar waar
        // nooit vanuit gereden is (tweede traject: 133 achteruit). Die worden dan gewone verkentaken.
        if (onbereikbaar.Count > 0 && !_strengeUitgang434)
        {
            _strengeUitgang434 = true;
            var t434 = KiesTaak();
            if (t434 is not null)
            {
                _log.Info("Vastgelopen: ik verken nu ook de uitgangen waar nog nooit vanuit gereden is (BUG #434, nog niet getest op de baan).");
                return t434;
            }
        }
        // BUG #432: is er niets meer te plannen en hangt een tegenspraak alleen aan één afgeleide waarneming die door minstens 3 echte ritten wordt
        // tegengesproken, dan is die waarneming fout (bijv. uit een rit met een onzekere start) en wordt hij vergeten.
        if (onbereikbaar.Count > 0 && _k.OverstemdeAfleidingen432() is { Count: > 0 } weg432)
        {
            foreach (var s in weg432)
            {
                _log.Waarschuwing($"De waarneming {s} (één keer afgeleid) spreekt minstens 3 echte ritten tegen en wordt vergeten (BUG #432, nog niet getest op de baan).");
                _k.Stappen.Remove(s);
            }
            _omwegCache.Clear();
            return KiesTaak();
        }
        if (onbereikbaar.Count > 0)
        {
            _log.Info($"Nog {onbereikbaar.Count} taak/taken die vanaf melder {_k.LocMelder} nu niet te plannen zijn: {string.Join("; ", onbereikbaar.Take(4))}{(onbereikbaar.Count > 4 ? " …" : "")}. Laatste reden: {_planFout}.");
            _onbereikbaar = onbereikbaar.Count;
        }
        return null;
    }
    private int _onbereikbaar;
    /// <summary>BUG #447: de melders van de taken die in de laatste taakkeuze niet te plannen waren.</summary>
    private readonly List<int> _onbereikbaarMelders447 = new();
    /// <summary>BUG #447: hoe vaak de gebruiker al gevraagd is de loc op een ander traject te zetten (niet eindeloos vragen).</summary>
    private int _trajectVragen447;

    /// <summary>WAT: alle trajecten (groepen melders die via gereden stappen met elkaar verbonden zijn). Fysiek gescheiden stukken baan zijn aparte trajecten.</summary>
    internal List<HashSet<int>> Trajecten447()
    {
        var rest = _k.Melders.Where(m => m > 0).ToHashSet();
        var uit = new List<HashSet<int>>();
        while (rest.Count > 0)
        {
            var t = VerbondenMet445(rest.First());
            t.IntersectWith(_k.Melders);
            if (t.Count == 0) t.Add(rest.First());
            uit.Add(t);
            rest.ExceptWith(t);
        }
        return uit;
    }

    /// <summary>WAT: vraagt de gebruiker de loc op het traject te zetten waar <paramref name="doelMelders"/> liggen (het traject met de meeste open punten),
    /// en zoekt de loc daarna op. Geeft true als de loc daarna op dat traject staat.
    /// WAAROM (BUG #447, Marco 29-11 17:43: "als er 2 of meer fysiek gescheiden trajecten zijn, dat je bij de 'voltooide baan checken' op een gegeven moment mij
    /// moet vragen om de loc op het volgende traject te zetten"): een los traject is nooit te bereiken; alleen de gebruiker kan de loc daar neerzetten.
    /// Dit is de enige vraag die nodig is (geen wisselvraag): zelf oplossen kan hier niet.</summary>
    private async Task<bool> NaarAnderTraject447(IEnumerable<int> doelMelders, string waarvoor)
    {
        _trajectVragen447++;
        var trajecten = Trajecten447();
        var hier = VerbondenMet445(_k.LocMelder);
        var doelen = doelMelders.Where(m => !hier.Contains(m)).ToList();
        if (doelen.Count == 0) return false;
        var traject = trajecten.Where(t => !t.Overlaps(hier)).OrderByDescending(t => doelen.Count(t.Contains)).FirstOrDefault();
        if (traject is null || !doelen.Any(traject.Contains)) return false;
        // de melder met de meeste open punten, en bij voorkeur een met een bekend blok (dan rijdt de loc er direct)
        // WAT: een gewone sectie (geen wissel of kruising: ProefPlek) met de meeste open punten, bij voorkeur met een bekend blok. WAAROM: de loc met de hand op
        // een wissel of de kruiswissel zetten geeft makkelijk kortsluiting of een ontsporing (simulatie: melder 24 en 129 zijn geen gewone sectie).
        // BUG #454: eerst een melder met aan beide kanten hoogstens één buur (gewoon spoor). ProefPlek alleen was niet genoeg: de kruiswissel 24 had in de
        // kennis aan één kant maar één buur en werd gekozen (simulatie, twee trajecten, start 25: de loc kon daar niet neergezet worden en de hele hoofdbaan
        // bleef in de controle 'niet gereden').
        int doel = traject.Where(m => _k.Melders.Contains(m))
            .OrderBy(m => _k.KantBuren(m, Richting.Vooruit).Count <= 1 && _k.KantBuren(m, Richting.Achteruit).Count <= 1 ? 0 : 1)
            .ThenBy(m => ProefPlek(m) ? 0 : 1).ThenByDescending(m => doelen.Count(d => d == m))
            .ThenBy(m => _k.Blokken.ContainsKey(m) ? 0 : 1).ThenBy(m => m).First();
        string lijst = string.Join(", ", traject.OrderBy(x => x));
        await Stop();
        _log.Waarschuwing($"Op dit traject is {waarvoor} klaar; het traject met melder {lijst} ligt los van dit traject en is alleen met de hand te bereiken (BUG #447, nog niet getest op de baan).");
        bool ok = await _vraag("Loc naar het volgende traject", $"Op dit traject is {waarvoor} klaar. Het traject met melder {lijst} ligt los van dit traject. "
            + $"Zet de loc met de hand op melder {doel}, zodat {waarvoor} ook dat traject kan doen, en klik op OK. Met Annuleren wordt dat traject overgeslagen.");
        if (!ok) { _log.Info($"De gebruiker slaat het traject met melder {lijst} over."); return false; }
        await Wacht(TimeSpan.FromSeconds(2));
        _monitor.Bijwerken();
        if (!_monitor.Bezet.Overlaps(traject) && _hw.KanMelderStatusOpvragen)
        {
            await VraagStatusOp430(traject);
            _monitor.Bijwerken();
        }
        bool gezocht = false;
        if (!_monitor.Bezet.Overlaps(traject))
        {
            await ZoekLoc396();
            _monitor.Bijwerken();
            gezocht = true;
        }
        var op = _monitor.Bezet.Where(traject.Contains).ToList();
        if (op.Count == 0)
        {
            _log.Waarschuwing($"De loc is niet op het traject met melder {lijst} gevonden.");
            return false;
        }
        _k.LocMelder = op.Contains(doel) ? doel : op[0]; _k.LocVia = 0;
        // waar hij vandaan kwam is onbekend (LocVia = 0); moest de loc gezocht worden, dan is ook de eerste stap van de volgende rit onzeker (#432)
        if (gezocht) _startOnzeker432 = true;
        _omwegCache.Clear();
        _log.Info($"De loc staat nu op melder {_k.LocMelder} (traject met melder {lijst}).");
        return true;
    }
    /// <summary>BUG #404: de laatste taak faalde doordat een wissel op de plek van de loc niet om mocht.</summary>
    private bool _nietHier404;
    private int _syncAchterElkaar407;
    internal int _nietWeg410;
    private readonly Dictionary<string, int> _combinatie411 = new();   // BUG #411: hoe vaak per stap de conclusie 'combinatie' viel   // BUG #410: melder waar de loc niet weg kwam (geen doodlopend), 0 = niets   // BUG #407: hoogstens 3 keer achter elkaar de plaats bijstellen (geen eindeloze lus)
    private bool _herkansing404;
    /// <summary>BUG #402: tekst als de loc kwijt is (dan is de verkenning nooit voltooid).</summary>
    private string? _locKwijt402;
    private int _nietNetjesAchterElkaar;
    /// <summary>BUG #388: al geprobeerd met de andere aanname over de stand van de loc (wordt teruggezet zodra een taak lukt).</summary>
    private bool _andereAannameGeprobeerd;
    /// <summary>Tegenspraken die met alle verschillende adressen (ook al gevonden wissels) uitgezocht worden.</summary>
    private readonly HashSet<string> _tegenspraakBreed = new();

    private IEnumerable<Taak> Kandidaten(Soort soort)
    {
        switch (soort)
        {
            case Soort.Tegenspraak:
                foreach (var g in _k.Stappen.Where(s => !s.Afgeleid && !s.Terug && s.Via > 0).GroupBy(s => s.IngangSleutel))
                {
                    var s0 = g.First();
                    // BUG #423: een tegenspraak die al 6 keer is aangepakt bij dezelfde ingang komt niet meer terug (de gewone 'overgeslagen'-lijst wordt bij nieuws leeggemaakt)
                    if (_tegenspraakPogingen421.GetValueOrDefault(Kennis2.Sleutel(s0.Via, s0.Melder, s0.Richting)) >= 6) continue;
                    if (_k.Tegenstrijdig(s0.Via, s0.Melder, s0.Richting) is { } t)
                        yield return new Taak { Soort = soort, Sleutel = "T|" + g.Key + "|" + string.Join(",", t.A.Stand) + "|" + string.Join(",", t.B.Stand), Via = s0.Via, Melder = s0.Melder, Richting = s0.Richting, A = t.A, B = t.B,
                            Omschrijving = $"uitzoeken welk adres de stap {s0.Via} -> {s0.Melder} ({s0.Richting.Tekst()}) verandert ({StapUitkomst.Tekst(t.A.Uitkomst)} of {StapUitkomst.Tekst(t.B.Uitkomst)})" };
                }
                break;
            case Soort.Verken:
                foreach (var m in _k.Melders.Append(_k.LocMelder).Where(x => x > 0).Distinct().OrderBy(x => x))
                    foreach (var r in new[] { Richting.Vooruit, Richting.Achteruit })
                        if (!UitgangBekend(m, r))
                            yield return new Taak { Soort = soort, Sleutel = $"V|{m}|{r}", Melder = m, Richting = r, Omschrijving = $"verkennen wat er na melder {m} komt ({r.Tekst()})" };
                break;
            case Soort.Uitweg:
                // BUG #388: zit de loc in een deel van de baan waar hij volgens de kennis niet uit kan (bijv. de binnenring met de keerlus, terwijl de buitenring wel bekend is),
                // dan ook een uitweg zoeken bij kortsluitingen in dat deel, ook als er vanaf die melder al een andere doorgang bekend is.
                var bereik388 = Dijkstra().Kosten.Keys.Select(x => x.M).ToHashSet();
                // BUG #445 (Marco 29-11 16:13, "als je 1 maal de oplossing gevonden hebt, waarom blijf je dan steeds tegen dit probleem oplopen"): alleen melders
                // tellen die via bekende stappen met de plek van de loc verbonden zijn. Het tweede traject (132-144) ligt fysiek los van de hoofdbaan; het is
                // nooit bereikbaar, en daardoor gold de hoofdbaan steeds als 'afgesneden'. Dan kwam bij elke kortsluiting (na 21 achteruit, na 8 vooruit) een
                // uitweg-taak, ook al was de doorgang (wissel 13 rechtdoor -> 24) bekend; die reed opnieuw de bekende kortsluitstand en deed de kortsluitproef.
                var samen445 = VerbondenMet445(_k.LocMelder);
                bool afgesneden388 = _k.Melders.Any(m => !bereik388.Contains(m) && !_k.Spookmelders.Contains(m) && samen445.Contains(m));
                foreach (var g in _k.Stappen.Where(s => !s.Afgeleid && !s.Terug && s.Via > 0 && s.Uitkomst == StapUitkomst.Kortsluiting).GroupBy(s => s.IngangSleutel))
                {
                    var s0 = g.First();
                    // alleen als er vanuit deze melder in deze richting nog géén enkele doorgang bekend is
                    if (_k.Stappen.Any(s => s.Melder == s0.Melder && s.Richting == s0.Richting && s.Uitkomst != StapUitkomst.Kortsluiting)
                        && !(afgesneden388 && bereik388.Contains(s0.Melder))) continue;
                    if (_k.GeenUitweg.Contains("U|" + g.Key)) continue;   // BUG #420: hier is al vastgesteld dat er geen uitweg is
                    // BUG #556: zijn alle kortsluitingen hier verklaard door een al gevonden wissel (die stand = kortsluiting, de andere stand = een melder),
                    // dan is er geen uitweg te zoeken: de andere stand van die wissel ís de uitweg.
                    if (Environment.GetEnvironmentVariable("ZONDER556") != "1" && g.All(KortsluitingVerklaard556)) continue;
                    yield return new Taak { Soort = soort, Sleutel = "U|" + g.Key, Via = s0.Via, Melder = s0.Melder, Richting = s0.Richting, A = s0,
                        Omschrijving = $"een uitweg zoeken na melder {s0.Melder} ({s0.Richting.Tekst()}): daar gaf elke stand tot nu toe kortsluiting" };
                }
                break;
            case Soort.Bevestig:
                foreach (var v in _k.Vondsten.Where(v => v.Rechtdoor is null || v.Afbuigend is null))
                {
                    // WAT (BUG #630): niet proberen als dezelfde wissel bij dezelfde melder vanaf de andere tak al bekend is als samenvoeging: vanaf die tak
                    // gaf de stand die hier bekend is kortsluiting, en de andere stand dezelfde melder als hier. Dan komen beide takken in deze wissel samen
                    // en is de stand die hier nog ontbreekt de verkeerde poot (van achteren bereden): daar valt niets te bevestigen.
                    // WAAROM (log Marco 22-12, 15:42-16:21): 'wissel 14 na melder 8 (vooruit) ook afbuigend rijden' (vanaf 17) werd na elke dekkingsrit
                    // opnieuw geprobeerd, kreeg nooit een startplek (de stap 17 -> 8 eist wissel 14 rechtdoor) en werd steeds weer overgeslagen.
                    if (Environment.GetEnvironmentVariable("ZONDER630") != "1" && Samenvoeging630(v)) continue;
                    yield return new Taak { Soort = soort, Sleutel = $"B|{v.Adres}|{Kennis2.Sleutel(v.Via, v.Melder, v.Richting)}", Via = v.Via, Melder = v.Melder, Richting = v.Richting, Vondst = v,
                        Omschrijving = $"wissel {v.Adres} na melder {v.Melder} ({v.Richting.Tekst()}) ook {(v.Rechtdoor is null ? "rechtdoor" : "afbuigend")} rijden" };
                }
                break;
            case Soort.NaProef:
                // WAT: een stap die kortsluiting gaf, waarbij de kortsluitproef liet zien welke wissel de kortsluiting ophief, nog eens rijden mét die stand.
                // WAAROM (BUG #421, Marco 14-11 15:22: "waarom ga je niet ... de wissel voorbij en dan alle aftakkingen afrijden"; simulatie met
                // sectiescheidingen, start 11): na de kortsluitproef op 129 (motor 10 afbuigend) werd de stap 129 -> 24 nooit met motor 10 afbuigend gereden.
                // De loc bleef in de binnenring en de verkenning eindigde 'voltooid' met 7 van de 23 melders.
                foreach (var po in _k.ProefOplossingen)
                {
                    var d = po.Split('|');
                    if (d.Length != 4 || !int.TryParse(d[0], out var pm) || !Enum.TryParse<Richting>(d[1], out var pr) || !int.TryParse(d[2], out var pa) || !bool.TryParse(d[3], out var ps)) continue;
                    foreach (var g in _k.Stappen.Where(x => !x.Afgeleid && !x.Terug && x.Via > 0 && x.Melder == pm && x.Richting == pr && x.Uitkomst == StapUitkomst.Kortsluiting).GroupBy(x => x.IngangSleutel))
                    {
                        if (_k.Stappen.Any(x => x.IngangSleutel == g.Key && !x.Afgeleid && x.Stand.Contains(pa) == ps)) continue;   // al met die stand gereden
                        string sl = $"N|{pa}|{ps}|{g.Key}";
                        if (_andersomMislukt421.GetValueOrDefault(sl) >= 3) continue;
                        var s0 = g.First();
                        yield return new Taak { Soort = soort, Sleutel = sl, Via = s0.Via, Melder = pm, Richting = pr, A = s0, Vondst = new WisselVondst2 { Adres = pa, Stand = ps ? new List<int>() : new List<int> { pa } },
                            Omschrijving = $"na de kortsluitproef: stap {s0.Via} -> {pm} ({pr.Tekst()}) met wissel {pa} {(ps ? "afbuigend" : "rechtdoor")} rijden" };
                    }
                }
                break;
            case Soort.Andersom:
                var kruis426 = KruisMotoren();
                // WAT: een gevonden wissel ook van de andere kant (vanaf de gesplitste kant terug naar de puntzijde) met de andere stand proberen.
                // WAAROM (BUG #421, Marco 14-11 16:03: "Dit moet ook gelden als we andersom rijden natuurlijk"; simulatie met ruis zoals in de logs):
                // werd de stap 12 -> 5 alleen met wissel 2 afbuigend gereden, dan bleef de kant 12 -> 1 (wissel 2 rechtdoor) onbekend. De verkenning
                // eindigde dan als 'voltooid' zonder melders 1, 9 en 10. Per gevonden wissel: voor elke tak (uitkomst) de stap terug naar de wissel, als die
                // stap nog nooit met de andere stand van deze wissel gereden is.
                // WAT (BUG #587): ook een wissel die alleen van achteren gevonden is (één stand gaf kortsluiting): vanaf de kant van de melder-uitkomst terug
                // rijden met de stand die van achteren kortsluiting gaf. Van die kant is de wissel een splitsing en komt de loc op de nog onbekende tak.
                // WAAROM (simulatie kopsporen 17-12, start 17 en 12): wissel 1 werd alleen gevonden als "na melder 4: rechtdoor 15, afbuigend kortsluiting";
                // het kopspoor 5-13-14 achter de afbuigende tak werd nooit gereden en de verkenning eindigde 'voltooid' met 19 van de 22 melders.
                // (alleen in de laatste ronde, als er verder niets meer te doen is: eerder gaven deze extra ritten in de Miniworld-simulatie met ruis een slechtere
        // volgorde, 61 -> 93 min)
        bool met587 = Environment.GetEnvironmentVariable("ZONDER587") != "1" && _laatsteRonde587;
                foreach (var v in _k.Vondsten.Where(v => (v.Rechtdoor > 0 && v.Afbuigend > 0)
                             || (met587 && ((v.Rechtdoor > 0 && v.Afbuigend == StapUitkomst.Kortsluiting) || (v.Afbuigend > 0 && v.Rechtdoor == StapUitkomst.Kortsluiting))
                                 // alleen als deze wissel nog nergens als splitsing (twee melders) bekend is, en niet bij de Engelse wissel: in de Miniworld-simulatie
                                 // gaven die extra ritten bij de kruiswissel veel kortsluitingen (82 -> 166 min, net als bij #426)
                                 && !_k.Vondsten.Any(w => w.Adres == v.Adres && w.Rechtdoor > 0 && w.Afbuigend > 0)
                                 && !kruis426.Contains(v.Adres) && !KruisMidden456().Contains(v.Melder)
                                 && !(v.Rechtdoor is int r587 && KruisMidden456().Contains(r587)) && !(v.Afbuigend is int a587 && KruisMidden456().Contains(a587))
                                 && !new[] { v.Melder, v.Rechtdoor ?? 0, v.Afbuigend ?? 0 }.Any(x => x > 0 && (_k.RelevantInKnoop(x, Richting.Vooruit).Overlaps(kruis426) || _k.RelevantInKnoop(x, Richting.Achteruit).Overlaps(kruis426))))))
                {
                    if (met587 && Environment.GetEnvironmentVariable("DEBUG587") == "1") _log.Info($"DEBUG587 vondst {v.Adres} m {v.Melder} {v.Richting}");
                    foreach (var (u, afb) in new[] { (v.Rechtdoor ?? 0, false), (v.Afbuigend ?? 0, true) }.Where(x => x.Item1 > 0))
                        foreach (var g in _k.Stappen.Where(x => !x.Afgeleid && !x.Terug && x.Via > 0 && x.Melder == u && x.Richting == v.Richting.Om() && x.Uitkomst == v.Melder).GroupBy(x => x.IngangSleutel))
                        {
                            var s0 = g.First();
                            if (met587 && Environment.GetEnvironmentVariable("DEBUG587") == "1") _log.Info($"DEBUG587 adres {v.Adres} vstand [{string.Join(",", v.Stand)}] mislukt {_andersomMislukt421.GetValueOrDefault($"A|{v.Adres}|{g.Key}")} u {u} afb {afb} ingang {g.Key} andere {_k.Stappen.Any(x => x.IngangSleutel == g.Key && x.Stand.Contains(v.Adres) != afb)} rel {(_k.Relevant.TryGetValue(g.Key, out var rr) && rr.Contains(v.Adres))} gedaan {_gedaan587.Contains($"A|{v.Adres}|{g.Key}")} ander {_k.Stappen.Any(x => x.Uitkomst == u && x.Richting == v.Richting && x.Melder > 0 && x.Melder != v.Melder)}");
                            // al eens met de andere stand gereden (BUG #595: bij een wissel die alleen van achteren bekend is alleen als die rit ook echt ergens uitkwam;
                            // een kortsluiting of doodlopend met tientallen adressen tegelijk om zegt niets over de andere tak; kopsporenbaan vuil start 12)
                            if (_k.Stappen.Any(x => x.IngangSleutel == g.Key && x.Stand.Contains(v.Adres) != afb
                                && ((v.Rechtdoor > 0 && v.Afbuigend > 0) || Environment.GetEnvironmentVariable("ZONDER595") == "1"
                                    // en met de wissels die voor deze vondst afbuigend moesten staan (bijv. wissel 20 vóór wissel 19) ook zo
                                    || (x.Uitkomst > 0 && v.Stand.Where(a => a != v.Adres).All(a => x.Stand.Contains(a)))))) continue;
                            if (_k.Relevant.TryGetValue(g.Key, out var rel421) && rel421.Contains(v.Adres)) continue;            // daar al gevonden
                            if (_andersomMislukt421.GetValueOrDefault($"A|{v.Adres}|{g.Key}") >= 3) continue;                  // lukt hier niet
                            if (!(v.Rechtdoor > 0 && v.Afbuigend > 0) && _gedaan587.Contains($"A|{v.Adres}|{g.Key}")) continue;   // #587: al eens geprobeerd
                            // #587: komt de loc in deze richting al vanaf een ANDERE melder op melder u uit, dan is de andere tak van deze wissel al bekend: niet nodig
                            // (Miniworld-simulatie met vuil spoor: zulke extra ritten gaven alleen nieuwe adres-testritten, 117 -> 163 min)
                            // (let op: de loc kan op melder u ook via een ANDERE wissel binnenkomen, zoals 31 -> 17 via wissel 20; zonder dit filter (ZONDER587B=1)
                            // werd op de kopsporenbaan wel meer gevonden, maar eindigde de Miniworld-simulatie met ruis 'niet voltooid' door een halve vondst van wissel 9)
                            if (Environment.GetEnvironmentVariable("ZONDER587B") != "1" && !(v.Rechtdoor > 0 && v.Afbuigend > 0) && _k.Stappen.Any(x => x.Uitkomst == u && x.Richting == v.Richting && x.Melder > 0 && x.Melder != v.Melder)) continue;
                            yield return new Taak { Soort = soort, Sleutel = $"A|{v.Adres}|{g.Key}", Via = s0.Via, Melder = u, Richting = s0.Richting, Vondst = v, A = s0,
                                Omschrijving = $"wissel {v.Adres} andersom: stap {s0.Via} -> {u} ({s0.Richting.Tekst()}) met wissel {v.Adres} {(afb ? "rechtdoor" : "afbuigend")}" };
                        }
                }
                // (BUG #426: een taak 'wissel vanaf de andere kant rijden' voor wissels die alleen van achteren gevonden zijn is geprobeerd en weer uitgezet:
                // in de simulatie gaf dat veel meer kortsluitingen en niet voltooide verkenningen.)
                // WAT (BUG #456): elke ingang van de kruiswissel (vorige melder -> kruiswisselmelder, met een bekende uitkomst) ook eens rijden met elke motor
                // van de Engelse wissel in de andere stand, zolang dat daar nog nooit gereden is en de motor daar niet al gevonden is. Een kortsluiting lost de
                // kortsluitproef op (bijv. wissel 14 afbuigend erbij); een nieuwe uitkomst is een nieuwe poot.
                // WAAROM (kaart Marco 29-11 18:43, 'voltooid'): de poot 24 <-> 8 (motor 13 afbuigend + wissel 14 afbuigend, KRUISWISSEL.md 16-10) was nooit gereden.
                // Motor 13 was al gevonden (bij 21: afbuigend = kortsluiting) en werd daarna nergens meer omgezet, dus kwam de loc vanaf 14 nooit naar 8.
                // In de simulatie gebeurde hetzelfde bij start 25.
                // Gemeten (24 simulaties): geen winst (start 11 vond de poot daarna juist niet meer, start 25 nog steeds niet: daar gaf 14 -> 24 met motor 13 afbuigend
                // kortsluiting en wees de kortsluitproef motor 13 rechtdoor als oplossing aan, terwijl wissel 14 afbuigend de andere oplossing was). Daarom
                // standaard uit; aan met MET456=1 (alleen voor metingen).
                if (Environment.GetEnvironmentVariable("MET456") == "1")
                {
                    var midden456 = KruisMidden456();
                    foreach (var km in kruis426)
                        foreach (var g in _k.Stappen.Where(x => !x.Afgeleid && !x.Terug && x.Via > 0 && midden456.Contains(x.Melder) && x.Uitkomst > 0).GroupBy(x => x.IngangSleutel))
                        {
                            var s0 = g.First();
                            bool nu = s0.Stand.Contains(km);
                            if (_k.Stappen.Any(x => x.IngangSleutel == g.Key && !x.Afgeleid && x.Stand.Contains(km) != nu)) continue;   // al met de andere stand gereden
                            if (_k.Relevant.TryGetValue(g.Key, out var rel456) && rel456.Contains(km)) continue;                            // hier al gevonden
                            if (_k.RelevantInKnoop(s0.Via, s0.Richting).Contains(km)) continue;   // de motor is al nodig om vanaf 'via' de kruiswissel in te rijden
                            if (_k.ProefOplossingen.Contains($"{s0.Melder}|{s0.Richting}|{km}|{nu}")) continue;                             // kortsluitproef: moet zo blijven
                            string sl = $"X|{km}|{g.Key}";
                            if (_andersomMislukt421.GetValueOrDefault(sl) >= 3) continue;
                            yield return new Taak { Soort = soort, Sleutel = sl, Via = s0.Via, Melder = s0.Melder, Richting = s0.Richting, A = s0,
                                Vondst = new WisselVondst2 { Adres = km, Via = s0.Via, Melder = s0.Melder, Richting = s0.Richting, Stand = s0.Stand.ToList() },
                                Omschrijving = $"kruiswissel: stap {s0.Via} -> {s0.Melder} ({s0.Richting.Tekst()}) met motor {km} {(nu ? "rechtdoor" : "afbuigend")} (andere poot?)" };
                        }
                }
                break;
            case Soort.Dekking:
                foreach (var d in DekkingRitten()) yield return new Taak { Soort = soort, Sleutel = d.Sleutel, Dekking = d, Omschrijving = d.Omschrijving };
                break;
            case Soort.Blok:
                if (_hw.LocCommandoVereistBlok)
                    foreach (var m in _k.Melders.Where(m => !_k.Blokken.ContainsKey(m)).OrderBy(x => x))
                        yield return new Taak { Soort = soort, Sleutel = $"K|{m}", Melder = m, Omschrijving = $"het Dinamo-blok van melder {m} bepalen" };
                break;
        }
    }

    /// <summary>Is bekend waar de loc komt als hij melder m in richting r verlaat? Ja als er een stap vanuit m in r is, of een stap die m in de
    /// andere richting binnenkwam (die kwam dan door het r-einde van m binnen).</summary>
    internal bool UitgangBekend(int m, Richting r)
    {
        // BUG #434 (Marco 29-11 08:46, tweede traject: "melder 139 wordt niet verder ontdekt"): de loc was 132 -> 133 vooruit gereden, dus 'achteruit uit 133
        // kom je bij 132' gold als bekend. Maar er was geen enkele stap vanuit 133 achteruit vastgelegd (de rit 132 -> 133 -> 136 begon met een onzekere eerste
        // stap), dus kon de planner nooit van 133 achteruit naar 132 en 139 rijden. Er kwam ook geen taak om dat te verkennen: de verkenning bleef 'niet af'.
        // Nu telt die regel, zodra de verkenning verder vastzit (_strengeUitgang434), alleen als er vanuit m in richting r ook echt een stap bekend is waarmee
        // de planner kan rijden. Altijd zo streng maakte de simulatie van de hoofdbaan veel slechter (start 8: niet af, met ruis 1847 ritten).
        if (_k.Stappen.Any(s => s.Uitkomst == m && s.Richting == r.Om())
            && (!_strengeUitgang434 || _k.Stappen.Any(s => s.Melder == m && s.Richting == r && s.Uitkomst > 0))) return true;
        var obs = _k.Stappen.Where(s => s.Melder == m && s.Richting == r).ToList();
        if (obs.Count == 0) return false;
        if (obs.Any(s => s.Uitkomst != StapUitkomst.Kortsluiting)) return true;
        // BUG #428 (Marco 25-11 09:23, "die vindt nu maar 2 melders"): gaf deze uitgang tot nu toe alleen kortsluiting, maar wees de kortsluitproef een oplossing aan
        // die nog nooit (allemaal tegelijk) gereden is, dan is de uitgang nog NIET bekend: verkennen met die stand.
        var opl = ProefOplossingen428(m, r);
        return opl.Count == 0 || obs.Any(s => opl.All(o => s.Stand.Contains(o.Key) == o.Value));
    }

    /// <summary>BUG #428: de standen die bij de kortsluitproef na melder <paramref name="m"/> (<paramref name="r"/>) de kortsluiting ophieven.</summary>
    private Dictionary<int, bool> ProefOplossingen428(int m, Richting r)
    {
        return _k.ProefOplossingenBij(m, r);
    }

    private async Task<bool> VoerTaakUit(Taak t)
    {
        switch (t.Soort)
        {
            case Soort.Verken: return await DoeVerken(t);
            case Soort.Tegenspraak: return await DoeTegenspraak(t);
            case Soort.Uitweg: return await DoeUitweg(t);
            case Soort.Bevestig: return await DoeBevestig(t);
            case Soort.Andersom: return await DoeAndersom(t);
            case Soort.NaProef: return await DoeAndersom(t);
            case Soort.Dekking: return await DoeDekking(t);
            case Soort.Blok: return await DoeBlok(t);
        }
        return false;
    }

    /// <summary>WAT: rijdt de loc een paar bekende melders verder (of terug) zonder wissels om te zetten. WAAROM: vanaf sommige plekken (bijv. in een
    /// wisselgebied) kan geen wissel veilig om; een paar melders verder wel.</summary>
    /// <summary>BUG #569: de melders waar de loc sinds de laatste uitgevoerde taak al 'een stukje verder' heen gestuurd is.</summary>
    private readonly HashSet<int> _stukjeDoelen569 = new();

    private async Task<bool> RijdStukjeVerder()
    {
        var kaart = Dijkstra();
        var kandidaten = kaart.Kosten.Where(kv => kv.Value >= 1 && kv.Value <= 12).OrderBy(kv => (kv.Key.M * 7919 + _k.Ritten) % 97).Select(kv => kv.Key).ToList();
        // WAT (BUG #569): eerst plekken waar de loc bij dit 'loskomen' nog niet heen gestuurd is, en buiten het wisselgebied van de wissel die nergens veilig om
        // kon; dan pas de rest. WAAROM (log 16-12 12:22-12:24): drie keer achter elkaar "een stukje verder rijden (naar melder 142)", juist de melder in het
        // gebied van wissel 23 die het plannen tegenhield; daarna stopte de verkenning als NIET af.
        if (Environment.GetEnvironmentVariable("ZONDER569") != "1")
        {
            var zone569 = _planFoutAdres > 0 ? _k.Zone(_planFoutAdres) : new HashSet<int>();
            kandidaten = kandidaten.OrderBy(d => _stukjeDoelen569.Contains(d.M) ? 1 : 0).ThenBy(d => zone569.Contains(d.M) ? 1 : 0).ThenBy(d => kaart.Kosten[d]).ToList();
        }
        foreach (var d in kandidaten)
        {
            var p = MaakPlan(kaart.Start, Pad(kaart, d), d, kaart.Kosten[d]);
            if (p is null) continue;
            _stukjeDoelen569.Add(d.M);
            _log.Info($"Een stukje verder rijden (naar melder {d.M}) om van daaruit verder te kunnen.");
            return await VoerPlanUit(p);
        }
        // Geen bekende route zonder wissels om te zetten (bijv. na hervatten midden in een wisselgebied): één melder verder met de wissels zoals ze staan.
        _log.Info("Geen bekende route zonder wissels om te zetten; de loc rijdt één melder verder met de wissels zoals ze nu staan.");
        var r = _k.LocVia > 0 ? _k.LocRichting.Om() : _k.LocRichting;
        // niet de kant op waar volgens de kennis een kortsluiting zit
        if (_k.Voorspel(_k.LocVia, _k.LocMelder, r, Fysiek) is { Uitkomst: <= 0 } || _k.Stappen.Any(x => x.Melder == _k.LocMelder && x.Richting == r && x.Uitkomst == StapUitkomst.Kortsluiting && x.Stand.SequenceEqual(HuidigeStand())))
            r = r.Om();
        // WAT (BUG #577): ook niet de kant op waar het spoor na deze melder doodloopt (bij welke wisselstand of herkomst ook gezien), als de andere kant dat
        // niet doet. WAAROM (log 17-12 11:18-11:21): de loc stond op melder 24; "één melder verder" koos twee keer vooruit, terwijl na 24 vooruit al vele
        // keren het stootjuk was vastgesteld. De controle hierboven keek alleen naar de huidige herkomst en wisselstand.
        if ((Environment.GetEnvironmentVariable("ZONDER577") != "1" && Environment.GetEnvironmentVariable("ZONDER577D") != "1"))
        {
            bool Dood(Richting rr) => _k.Stappen.Any(x => x.Melder == _k.LocMelder && x.Richting == rr && x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid);
            if (Dood(r) && !Dood(r.Om())) r = r.Om();
            else if (Dood(r) && Dood(r.Om()))
            {
                _log.Waarschuwing($"Na melder {_k.LocMelder} loopt het spoor in beide richtingen dood volgens de kennis; de loc rijdt niet 'een melder verder' (BUG #577).");
                return false;
            }
        }
        await Rijd(new RitOpdracht2 { Richting = r, ExtraStappen = 1, Reden = "loskomen" });
        return true;
    }

    // ================================================================ taak: verkennen (fase 2: het geraamte)

    /// <summary>WAT: rijdt naar melder m (in richting r binnenkomend) en rijdt dan door zolang wat volgt nog onbekend is.
    /// WAAROM: zo komt het geraamte (melders, volgorde, richting) er in zo weinig mogelijk ritten in.</summary>
    private async Task<bool> DoeVerken(Taak t)
    {
        if (!await VoerPlanUit(t.Plan!)) return false;
        if (UitgangBekend(t.Melder, t.Richting)) return true;   // onderweg al gezien
        if (_k.LocMelder != t.Melder) return false;
        // BUG #428: gaf deze uitgang eerder kortsluiting en wees de kortsluitproef een oplossing aan, dan eerst die standen zetten (de loc staat stil; zo deed de
        // kortsluitproef het ook, Marco 14-11 09:18)
        var opl428 = ProefOplossingen428(t.Melder, t.Richting);
        if (opl428.Count > 0)
        {
            var zet = new Dictionary<int, bool>(opl428);
            foreach (var (a, v) in opl428) foreach (var (vo, dv) in Volgers(a, v)) zet[vo] = dv;
            _log.Stap($"Verkennen na melder {t.Melder} ({t.Richting.Tekst()}) met de stand die bij de kortsluitproef de kortsluiting ophief: {string.Join(", ", opl428.Select(x => $"wissel {x.Key} {(x.Value ? "afbuigend" : "rechtdoor")}"))} (BUG #428, nog niet getest op de baan).");
            if (!await ZetStand(zet, "verkennen na de kortsluitproef")) return false;
        }
        await Rijd(new RitOpdracht2 { Richting = t.Richting, Verkennen = true, StopBijAfwijking = false, Reden = "verkennen" });
        return true;
    }

    // ================================================================ taak: tegenspraak (fase 3: welk adres?)

    /// <summary>WAT: bij dezelfde ingang en dezelfde stand van de bekende wissels kwam de loc twee keer ergens anders uit. Een van de adressen die
    /// toen anders stonden heeft dus invloed. Door steeds de helft van die adressen om te zetten (en daarna heen en terug) wordt binnen een paar
    /// proeven gevonden welk adres het is. WAAROM: zo kost het vinden van één wissel tussen bijv. 12 adressen hooguit 4 korte proeven.</summary>
    /// <summary>BUG #571b: hoe ver het halveren per tegenspraak was (sleutel = taak|uitkomst a|uitkomst b), zodat het na een onderbreking verder gaat.</summary>
    private readonly Dictionary<string, List<int>> _halveren571 = new();
    /// <summary>BUG #575: tegenspraken (taak|uitkomst a|uitkomst b) waarvoor de controle "alle andere adressen afbuigend / rechtdoor" al gedaan is.</summary>
    private readonly HashSet<string> _gedaan575 = new();
    /// <summary>BUG #587: taken 'wissel van de puntzijde' voor wissels die alleen van achteren gevonden zijn, die al uitgevoerd zijn (maar één keer).</summary>
    private readonly HashSet<string> _gedaan587 = new();
    private bool _laatsteRonde587;

    private async Task<bool> DoeTegenspraak(Taak t)
    {
        var a = t.A!; var b = t.B!;
        _tegenspraak599 = (a.Uitkomst, b.Uitkomst);   // BUG #599: voor Proef(): een kortsluiting op de grens met precies de andere uitkomst is niet bruikbaar
        try { return await DoeTegenspraak599(t, a, b); } finally { _tegenspraak599 = null; }
    }

    private (int, int)? _tegenspraak599;
    private bool _enkel599;   // BUG #599: alleen bij een proef met één adres (daar valt de beslissing welk adres het is)

    /// <summary>
    /// WAT (BUG #653): onthoud dat bij deze stap (melder, richting) wissel <paramref name="adres"/> in de andere stand dan <paramref name="goed"/> kortsluiting geeft
    /// (de kortsluitproef liet zien dat <paramref name="goed"/> de kortsluiting ophief). Waarnemingen bij deze stap met die wissel in de 'kortsluitstand' en
    /// een andere uitkomst dan kortsluiting kunnen niet kloppen (de wisselmotor liep toen waarschijnlijk niet om): die worden vergeten.
    /// WAAROM (Marco 24-12: "het lijkt of je bepaalde verzamelde feiten niet onthoudt"; log 08:32-08:51): de taak "uitzoeken welk adres 15 -> 16 verandert"
    /// kwam 4 keer terug met 16 proeven, allemaal kortsluiting, omdat de 'eerste uitkomst' (melder 5) een waarneming met wissel 2 afbuigend was. Om 08:36 was al
    /// gezien dat wissel 2 de kortsluiting gaf (#424), maar dat werd na de taak vergeten en elke nieuwe taak begon weer met wissel 2 afbuigend.
    /// </summary>
    private void Stoorder653(Taak t, int adres, bool goed)
    {
        if (Environment.GetEnvironmentVariable("ZONDER653") == "1") return;
        // alleen als deze wissel zelf bij deze stap gevonden is (hij ligt hier): bij de kruiswissel zonder ingestelde motoren gaf het anders valse wissels
        // (simulatie met Marco's instellingen, vuil, zaad 1, start 13: adres 7 en 11 na melder 8)
        if (!_k.Vondsten.Any(v => v.Adres == adres && v.Melder == t.Melder && v.Richting == t.Richting) && Environment.GetEnvironmentVariable("MET653ALLES") != "1") return;
        string feit = $"{t.Melder}|{t.Richting}|{adres}|{goed}";
        if (_k.Stoorders653.Add(feit))
            _log.Vondst($"Onthouden: bij de stap na melder {t.Melder} ({t.Richting.Tekst()}) geeft wissel {adres} {(goed ? "rechtdoor" : "afbuigend")} kortsluiting; bij het uitzoeken van deze stap staat hij voortaan {(goed ? "afbuigend" : "rechtdoor")} (BUG #653, nog niet getest op de baan).");
        int weg = _k.Stappen.RemoveAll(x => !x.Afgeleid && x.Melder == t.Melder && x.Richting == t.Richting && x.Stand.Contains(adres) != goed && x.Uitkomst != StapUitkomst.Kortsluiting
                                              && !(_k.IsGevonden(adres) && _k.RelevantInKnoop(t.Melder, t.Richting).Contains(adres)));
        if (weg > 0) _log.Info($"{weg} waarneming(en) bij melder {t.Melder} ({t.Richting.Tekst()}) met wissel {adres} {(goed ? "rechtdoor" : "afbuigend")} en géén kortsluiting vergeten: die kunnen niet kloppen (BUG #653).");
    }

    private async Task<bool> DoeTegenspraak599(Taak t, StapWaarneming a, StapWaarneming b)
    {
        // WAT (BUG #650b): is de tegenspraak "doodlopend of melder Y", is 'doodlopend' maar één keer gezien en melder Y vaker (of is er al van Y naar deze melder
        // gereden in de andere richting), dan was 'doodlopend' een loc die niet wegkwam (vuil spoor, slecht contact): vergeten in plaats van een wissel te zoeken.
        // WAAROM (simulatie vanaf Marco's voortgang van 24-12 15:05): de stilstand op melder 25 van 14:29 stond nog als 'doodlopend' in de kennis; het halveren
        // wees daarna adres 3 en 4 aan als wissel bij 25 (bestaan niet).
        if (Environment.GetEnvironmentVariable("ZONDER650") != "1" && Environment.GetEnvironmentVariable("ZONDER650B") != "1"
            && (a.Uitkomst == StapUitkomst.Doodlopend) != (b.Uitkomst == StapUitkomst.Doodlopend) && Math.Max(a.Uitkomst, b.Uitkomst) > 0)
        {
            var dood = a.Uitkomst == StapUitkomst.Doodlopend ? a : b;
            var echt = ReferenceEquals(dood, a) ? b : a;
            bool terugBekend = _k.Stappen.Any(x => !x.Afgeleid && x.Melder == echt.Uitkomst && x.Richting == t.Richting.Om() && x.Uitkomst == t.Melder);
            int doodN = _k.Stappen.Where(x => !x.Afgeleid && x.Melder == t.Melder && x.Richting == t.Richting && x.Uitkomst == StapUitkomst.Doodlopend).Sum(x => Math.Max(1, x.Aantal));
            int echtN = _k.Stappen.Where(x => !x.Afgeleid && x.Melder == t.Melder && x.Richting == t.Richting && x.Uitkomst == echt.Uitkomst).Sum(x => Math.Max(1, x.Aantal));
            // (alleen als het spoor hier OOK in de andere richting 'doodlopend' gaf: in beide richtingen doodlopend kan niet, dat was een loc die niet wegkwam.
            // Zonder die voorwaarde gaf het op de kopsporenbaan met vuil spoor (zaad 4, start 26) 4 valse wissels: daar was 'doodlopend' een echte tak.)
            bool beide650 = _k.Stappen.Any(x => x.Melder == t.Melder && x.Richting == t.Richting.Om() && x.Uitkomst == StapUitkomst.Doodlopend);
            if (doodN <= 1 && (echtN >= 2 || terugBekend) && beide650)
            {
                int weg = _k.Stappen.RemoveAll(x => x.Melder == t.Melder && x.Richting == t.Richting && x.Uitkomst == StapUitkomst.Doodlopend);
                _log.Info($"Na melder {t.Melder} ({t.Richting.Tekst()}) was één keer 'doodlopend' gezien en {echtN} keer melder {echt.Uitkomst}{(terugBekend ? $" (en de loc reed al van {echt.Uitkomst} naar {t.Melder})" : "")}: dat 'doodlopend' was een loc die niet wegkwam; {weg} waarneming(en) vergeten, geen wissel zoeken (BUG #650, nog niet getest op de baan).");
                return true;
            }
        }
        // BUG #653: bekende stoorders van deze stap: spreekt een van de twee waarnemingen zo'n feit tegen, dan die vergeten in plaats van opnieuw te halveren
        if (Environment.GetEnvironmentVariable("ZONDER653") != "1")
            foreach (var f in _k.Stoorders653.ToList())
            {
                var d = f.Split('|');
                if (d.Length != 4 || d[0] != t.Melder.ToString() || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var sa) || !bool.TryParse(d[3], out var sg)) continue;
                if (_k.IsGevonden(sa) && _k.RelevantInKnoop(t.Melder, t.Richting).Contains(sa)) continue;   // dan bepaalt die wissel deze stap zelf
                foreach (var x in new[] { a, b })
                    if (x.Stand.Contains(sa) != sg && x.Uitkomst != StapUitkomst.Kortsluiting && _k.Stappen.Remove(x))
                    {
                        _log.Info($"Waarneming '{x}' spreekt een bekend feit tegen (wissel {sa} {(sg ? "rechtdoor" : "afbuigend")} geeft hier kortsluiting): vergeten, niet opnieuw uitzoeken (BUG #653, nog niet getest op de baan).");
                        return true;
                    }
            }

        // A = de 'schoonste' stand (het minst afwijkend van de basisstand): de proeven zetten dan adressen ERBIJ, zodat een effect dat alleen door een
        // combinatie ontstaat niet ten onrechte aan één adres wordt toegeschreven.
        int Vuil(StapWaarneming x) => _adressen.Count(q => x.Stand.Contains(q) != BasisStand(q));
        if (Vuil(b) < Vuil(a)) (a, b) = (b, a);
        var rel = _k.RelevantInKnoop(t.Melder, t.Richting);
        // Een wissel ligt op één plek: een adres dat al bij een andere knoop gevonden is, kan het hier niet zijn (behalve een motor van de Engelse
        // wissel, die bij beide kanten van de kruising hoort).
        var kruis = KruisMotoren();
        var alleVerschil = _adressen.Where(x => a.Stand.Contains(x) != b.Stand.Contains(x) && !rel.Contains(x)).ToList();
        var verschil = alleVerschil.Where(x => !_k.IsGevonden(x) || kruis.Contains(x)).ToList();
        if (verschil.Count == 0 || _tegenspraakBreed.Contains(t.Sleutel)) verschil = alleVerschil;
        if (verschil.Count == 0)
        {
            // Alleen een volger of een adres buiten het bereik verschilt: dan is het geen wissel maar ruis (bijv. een kortsluiting die vanzelf ontstond).
            _log.Waarschuwing($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) gaf bij dezelfde stand twee uitkomsten ({StapUitkomst.Tekst(a.Uitkomst)} en {StapUitkomst.Tekst(b.Uitkomst)}); geen adres verschilt. De zeldzaamste uitkomst wordt vergeten.");
            var weg = a.Aantal <= b.Aantal ? a : b;
            _k.Stappen.Remove(weg);
            return true;
        }
        // WAT: regel van Marco (CLAUDE.md, BUG #169; stappenplan 14-11): rijdt de loc een al gevonden wissel binnen vanaf een gesplitste tak, dan geeft de wissel
        // in de stand naar de ANDERE tak kortsluiting ("verkeerde poot"). Is dat precies het verschil tussen de twee waarnemingen, dan is de tegenspraak verklaard
        // zonder te rijden: de wissel wordt bij deze stap vastgelegd.
        // WAAROM (BUG #424, Marco 18-11 10:03, log 09:56-10:01): de taken "24 -> 14 (melder 13 of kortsluiting)" (wissel 5) en "17 -> 8 (melder 15 of kortsluiting)"
        // (wissel 14) vonden geen veilige beginplek voor de controlerit, werden overgeslagen, en de verkenning stopte met "nog NIET af".
        if (VerkeerdePoot424() is { } vp)
        {
            var (w424, kortAfb) = vp;
            var goed = a.Uitkomst == StapUitkomst.Kortsluiting ? b : a;
            var kort425 = ReferenceEquals(goed, a) ? b : a;
            _k.MaakRelevant(t.Via, t.Melder, t.Richting, w424);   // BUG #426: ligt hij aan de binnenkomstkant, dan verplaatst NormaliseerAchteren426 hem
            var v424 = new WisselVondst2
            {
                Adres = w424, Via = t.Via, Melder = t.Melder, Richting = t.Richting, Tijd = _klok.Nu,
                Rechtdoor = kortAfb ? goed.Uitkomst : StapUitkomst.Kortsluiting, Afbuigend = kortAfb ? StapUitkomst.Kortsluiting : goed.Uitkomst,
                Stand = rel.Where(x => goed.Stand.Contains(x)).OrderBy(x => x).ToList()
            };
            _k.Vondsten.RemoveAll(x => x.Adres == w424 && x.Via == v424.Via && x.Melder == v424.Melder && x.Richting == v424.Richting);
            _k.Vondsten.Add(v424);
            _log.Vondst($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): wissel {w424} wordt hier vanaf een gesplitste tak bereden; {(kortAfb ? "afbuigend" : "rechtdoor")} is de verkeerde poot (kortsluiting), {(kortAfb ? "rechtdoor" : "afbuigend")} gaat naar {StapUitkomst.Tekst(goed.Uitkomst)}. Vastgelegd zonder extra rit (regel van Marco, BUG #424, nog niet getest op de baan).");
            return true;
        }
        (int Adres, bool KortAfbuigend)? VerkeerdePoot424()
        {
            if ((a.Uitkomst == StapUitkomst.Kortsluiting) == (b.Uitkomst == StapUitkomst.Kortsluiting)) return null;
            var kort = a.Uitkomst == StapUitkomst.Kortsluiting ? a : b;
            var goed = ReferenceEquals(kort, a) ? b : a;
            if (goed.Uitkomst <= 0) return null;
            foreach (var v in _k.Vondsten.Where(v => v.Rechtdoor > 0 && v.Afbuigend > 0 && alleVerschil.Contains(v.Adres)))
            {
                // de rit gaat van een tak terug naar de puntzijde: (tak -> melder van de wissel) of (melder van de wissel als tak, verder naar de puntzijde)
                int? tak = null;
                if (t.Richting == v.Richting.Om() && t.Melder == v.Melder && goed.Uitkomst == v.Via && (t.Via == v.Rechtdoor || t.Via == v.Afbuigend)) tak = t.Via;
                else if (t.Richting == v.Richting.Om() && goed.Uitkomst == v.Melder && (t.Melder == v.Rechtdoor || t.Melder == v.Afbuigend)) tak = t.Melder;
                if (tak is null) continue;
                bool takIsAfbuigend = tak == v.Afbuigend;
                bool kortAfb = kort.Stand.Contains(v.Adres);
                bool goedAfb = goed.Stand.Contains(v.Adres);
                // kortsluiting met de wissel naar de andere tak, goed met de wissel naar deze tak
                if (kortAfb != takIsAfbuigend && goedAfb == takIsAfbuigend) return (v.Adres, kortAfb);
            }
            return null;
        }
        // basis = de volledige stand A (uitkomst a.Uitkomst); proef = een deel van 'verschil' naar de stand van B. Alle andere adressen staan zoals bij A,
        // zodat de proef precies één verschil heeft met A.
        var basis = new Dictionary<int, bool>();
        foreach (var x in _adressen) basis[x] = a.Stand.Contains(x);
        // WAT (BUG #620): wissels waarvan de kortsluitproef al liet zien dat ze ACHTER een mogelijke uitkomst van deze stap liggen ("na melder 24 heft
        // wissel 10 rechtdoor de kortsluiting op"), kunnen deze stap niet bepalen. Ze doen niet mee als verdachte en staan in alle proeven in de stand
        // zonder kortsluiting. WAAROM (log Marco 20-12 15:05-15:20): bij het uitzoeken van 13 -> 14 kwam de loc op 24 en reed door tot in wissel 10, die
        // afbuigend stond; dezelfde kortsluiting kwam zo vier keer terug (15:05, 15:06, 15:14, 15:17, 15:20), terwijl al bekend was dat wissel 10
        // rechtdoor moest staan.
        if (Environment.GetEnvironmentVariable("MET620") == "1")   // BUG #624: standaard uit (simulaties met vuil spoor slechter dan versie 600)
        {
            var uitk620 = _k.Stappen.Where(x => !x.Afgeleid && x.Melder == t.Melder && x.Richting == t.Richting && x.Uitkomst > 0).Select(x => x.Uitkomst).ToHashSet();
            foreach (var po in _k.ProefOplossingen.ToList())
            {
                var d = po.Split('|');
                if (d.Length != 4 || !int.TryParse(d[0], out var m620) || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var a620) || !bool.TryParse(d[3], out var v620)) continue;
                if (m620 == t.Melder || !uitk620.Contains(m620) || rel.Contains(a620) || !basis.ContainsKey(a620)) continue;
                if (verschil.Contains(a620) && verschil.Count == 1) continue;   // dan is het het enige verschil: niet wegpoetsen
                bool was = basis[a620];
                basis[a620] = v620;
                verschil.Remove(a620); alleVerschil.Remove(a620);
                _log.Info($"Wissel {a620} ligt achter melder {m620} (kortsluitproef: {(v620 ? "afbuigend" : "rechtdoor")} heft daar de kortsluiting op); bij het uitzoeken van {t.Via} -> {t.Melder} staat hij steeds zo en doet hij niet mee{(was != v620 ? " (was anders)" : "")} (BUG #620, nog niet getest op de baan).");
            }
        }
        var kandidaten = verschil.ToList();
        // WAT (BUG #591): na de rondritten zijn er bij deze ingang vaak meer dan twee waarnemingen, elk met een andere wisselstand. Het adres dat de uitkomst
        // bepaalt, moet bij ALLE waarnemingen kloppen: afbuigend steeds de ene uitkomst, rechtdoor steeds de andere. Alleen die adressen blijven kandidaat;
        // de halveringsproeven hieronder zijn dan veel korter of meteen klaar. WAAROM: Marco's werkwijze (steeds de helft van de wissels omzetten) geeft
        // precies die informatie al tijdens het rijden.
        if (_k.RondeKlaar591 && kandidaten.Count > 1)
        {
            var obs = _k.Stappen.Where(x => !x.Afgeleid && x.IngangSleutel == a.IngangSleutel && (x.Uitkomst == a.Uitkomst || x.Uitkomst == b.Uitkomst)).ToList();
            if (_k.Stappen.Where(x => !x.Afgeleid && x.IngangSleutel == a.IngangSleutel).Select(x => x.Uitkomst).Distinct().Count() == 2)
            {
                var pas = kandidaten.Where(c => obs.Where(x => x.Stand.Contains(c)).Select(x => x.Uitkomst).Distinct().Count() <= 1
                                             && obs.Where(x => !x.Stand.Contains(c)).Select(x => x.Uitkomst).Distinct().Count() <= 1).ToList();
                if (pas.Count > 0 && pas.Count < kandidaten.Count)
                {
                    _log.Info($"Na de rondritten passen bij {t.Via} -> {t.Melder} nog {pas.Count} van de {kandidaten.Count} adressen: {string.Join(", ", pas)} (BUG #591, nog niet getest op de baan).");
                    kandidaten = pas;
                }
            }
        }
        int? uitkomstLos = null;   // uitkomst met alleen de gevonden kandidaat omgezet (als die proef gedaan is)
        int proeven = 0;
        bool aGezien = false;   // BUG #380: kwam de eerste uitkomst in deze ronde nog terug?
        bool bewezen423 = false;   // BUG #423: de kortsluitproef wees het adres al aan
        int opnieuw424 = 0;   // BUG #424: hoe vaak de proeven opnieuw begonnen omdat een andere wissel de kortsluiting gaf

        // WAT (BUG #554): gaven de twee waarnemingen twee melders, en ligt de ene uitkomst voorbij de andere (melder -> X -> Y bekend, en nu ook melder -> Y), dan is
        // de waarneming 'melder -> Y' waarschijnlijk een gemiste melder X (vuil spoor). Eerst die ene waarneming met precies zijn eigen stand opnieuw rijden
        // (één rit). Komt de loc dan wél op X, dan was het ruis: vergeten en onthouden (GemisteMelders554), zodat het niet opnieuw een zoektocht wordt.
        // WAAROM (Marco 15-12: "ik zie zo vaak dat hij meerdere keren heen en weer rijdt"; log 14:11-14:49): de stap 133 -> 141 gaf eens 129 i.p.v. 142
        // (142 niet gezien). Daarna volgden vijf keer 6 tot 8 halveerritten die allemaal 142 gaven; pas aan het eind werd de oude waarneming gecontroleerd.
        if (Environment.GetEnvironmentVariable("ZONDER554") != "1" && _k.MogelijkGemist554(a, b) is ({ } ruis554, { } echt554))
        {
            var sl554 = Kennis2.GemistSleutel554(t.Melder, t.Richting, echt554.Uitkomst, ruis554.Uitkomst);
            if (_k.GemisteMelders554.Contains(sl554))
            {
                _log.Info($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): {StapUitkomst.Tekst(ruis554.Uitkomst)} is een bekende gemiste melder {echt554.Uitkomst}; de waarneming wordt vergeten zonder te rijden (BUG #554, nog niet getest op de baan).");
                _k.Stappen.Remove(ruis554);
                return true;
            }
            _log.Stap($"Controle (BUG #554): melder {echt554.Uitkomst} ligt tussen {t.Melder} en {ruis554.Uitkomst}; eerst de waarneming '{StapUitkomst.Tekst(ruis554.Uitkomst)}' met precies die stand opnieuw rijden (misschien was melder {echt554.Uitkomst} even niet gezien).");
            var st554 = _adressen.ToDictionary(x => x, x => ruis554.Stand.Contains(x));
            var u554 = await Proef(t.Via, t.Melder, t.Richting, st554, herstel: new Dictionary<int, bool>());
            if (u554 is null) return false;
            if (u554.Value == echt554.Uitkomst)
            {
                _log.Vondst($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): met dezelfde stand nu {StapUitkomst.Tekst(echt554.Uitkomst)}. De waarneming '{StapUitkomst.Tekst(ruis554.Uitkomst)}' was een gemiste melder {echt554.Uitkomst} (vuil spoor); vergeten en onthouden, geen wissel (BUG #554, nog niet getest op de baan).");
                _k.Stappen.Remove(ruis554);
                _k.GemisteMelders554.Add(sl554);
                return true;
            }
            if (u554.Value != ruis554.Uitkomst) return true;   // weer iets anders: de taak komt met de nieuwe waarneming terug
            if (ReferenceEquals(ruis554, a)) aGezien = true;   // de eerste uitkomst is net nog eens gezien
        }

        // WAT (BUG #579): verschillen ook al gevonden wissels die vlak bij deze stap liggen (gevonden bij melder t.Melder, of met t.Melder als tak), dan eerst
        // één proef met alleen die wissels in de stand van de tweede uitkomst. Geeft dat de tweede uitkomst, dan wordt alleen tussen die wissels verder
        // gezocht. Zo niet, dan gaat het zoeken gewoon door zoals altijd (dat kost één rit extra).
        // WAAROM (log Marco 17-12 11:29-11:37): bij "25 -> 17 (achteruit): melder 30 of 27" verschilde ook wissel 19 (gevonden na melder 17). Gevonden wissels
        // deden pas mee na een complete zoektocht tussen ~90 andere adressen, die allemaal hetzelfde gaven: een half uur heen en weer rijden.
        // WAT (BUG #627): ook bij "kortsluiting of melder X": een al gevonden wissel die tussen de twee waarnemingen verschilt en waarvan het terugzetten een
        // kortsluiting na deze melder al eens ophief (zelf oplossen), telt ook als 'vlak bij'. WAAROM (log Marco 22-12 08:14-08:21): bij 13 -> 14 (kortsluiting
        // of 129) was het wissel 6 (overloopset met 5); "wissel 6 terugzetten" had de kortsluiting na 14 om 07:53:58 al opgeheven. Toch eerst 7 proeven met
        // adres 17-32 (3,5 min) en daarna nog 4 met kortsluitingen.
        bool hint627 = Environment.GetEnvironmentVariable("ZONDER627") != "1";
        bool HintHier627(int x) => hint627 && _k.Hints555.Keys.Any(h => h.StartsWith($"{t.Melder}|{t.Richting}|{x}|"));
        bool beideMelder579 = a.Uitkomst > 0 && b.Uitkomst > 0;
        if (Environment.GetEnvironmentVariable("ZONDER579") != "1" && !_tegenspraakBreed.Contains(t.Sleutel)
            && (beideMelder579 || alleVerschil.Any(x => !verschil.Contains(x) && HintHier627(x))))
        {
            var dichtbij = alleVerschil.Where(x => !verschil.Contains(x) && (HintHier627(x) || beideMelder579 && _k.Vondsten.Any(v => v.Adres == x
                               && (v.Melder == t.Melder || v.Rechtdoor == t.Melder || v.Afbuigend == t.Melder)))).ToList();
            if (dichtbij.Count > 0 && dichtbij.Count <= 3)
            {
                var st579 = new Dictionary<int, bool>(basis);
                foreach (var x in dichtbij) st579[x] = b.Stand.Contains(x);
                _log.Stap($"Proef (BUG #579): eerst alleen de al gevonden wissel(s) {string.Join(", ", dichtbij)} vlak bij melder {t.Melder} zoals bij de tweede uitkomst.");
                var u579 = await Proef(t.Via, t.Melder, t.Richting, st579, herstel: new Dictionary<int, bool>(basis));
                // niet te plannen: geen reden om de taak op te geven, dan gewoon zoeken zoals altijd
                if (u579 is null) _log.Info("De proef met alleen de gevonden wissel(s) is niet te plannen; verder met het gewone zoeken (BUG #579).");
                else if (u579.Value == b.Uitkomst)
                {
                    _log.Info($"Het verschil bij {t.Via} -> {t.Melder} komt van de al gevonden wissel(s) {string.Join(", ", dichtbij)} (BUG #579, nog niet getest op de baan).");
                    _tegenspraakBreed.Add(t.Sleutel);
                    verschil = dichtbij;
                    kandidaten = dichtbij.ToList();
                }
                else if (u579.Value != a.Uitkomst) return true;   // weer iets anders: de taak komt met de nieuwe waarneming terug
                else aGezien = true;
            }
        }

        // WAT: gaf een proef kortsluiting en hief de kortsluitproef die op door één van de kandidaten om te zetten naar de stand van de uitkomst zonder
        // kortsluiting, dan is dat het adres: de kortsluitproef heeft het al 3 keer bevestigd. Geen aparte controlerit meer nodig.
        // WAAROM (BUG #423, Marco 18-11 09:30 "ik krijg het idee dat ik in een loop ben beland", log 08:57-09:24): bij 8 -> 24 (achteruit) vond de kortsluitproef
        // elke keer correct "motor 13 afbuigend heft de kortsluiting op", maar daarna was er voor de controlerit "alleen adres 13" geen veilige beginplek.
        // De taak werd opgegeven en begon opnieuw: ruim een half uur steeds hetzelfde rondje.
        int? KortsluitproefWijst423(HashSet<string> voor, List<int> kand)
        {
            var schoon = a.Uitkomst == StapUitkomst.Kortsluiting ? b : a;   // de waarneming zonder kortsluiting
            foreach (var po in _k.ProefOplossingen)
            {
                var d = po.Split('|');
                if (d.Length != 4 || d[0] != t.Melder.ToString() || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var x) || !bool.TryParse(d[3], out var v)) continue;
                if (kand.Contains(x) && schoon.Stand.Contains(x) == v && (!voor.Contains(po) || kand.Count == 1)) return x;
            }
            return null;
        }

        // WAT: rijdt de stap met precies stand A nog steeds naar de eerste uitkomst? Zo niet, dan was die oude waarneming niet (meer) betrouwbaar: vergeten, geen wissel.
        // WAAROM (BUG #380, Marco 05-11, module 2 op de baan, log 08:34-08:36): de stap 29 -> 21 achteruit was eens naar 129 gegaan en later naar 24. Bij het halveren gaf ELKE
        // proef 24, dus kwam steeds de eerste helft "schuldig" uit: adres 4, 10 en 12 werden na elkaar als wissel gevonden (4 en 12 bestaan niet). Stand A zelf werd nooit
        // opnieuw gereden.
        async Task<bool> EersteUitkomstKlopt()
        {
            _log.Stap($"Controle: de eerste uitkomst ({StapUitkomst.Tekst(a.Uitkomst)}) nog eens met precies die stand.");
            var u0 = await Proef(t.Via, t.Melder, t.Richting, new Dictionary<int, bool>(basis), herstel: new Dictionary<int, bool>());
            // WAT (BUG #632): was de controle niet uit te voeren (geen veilige startplek), dan geen wissel vastleggen: de eerste uitkomst is in deze ronde dan
            // nooit meer gezien, en elke proef gaf de tweede. Beide waarnemingen blijven staan; de taak komt later terug (en #421 ruimt een waarneming op
            // die steeds niet terugkomt). WAAROM (simulatie kopsporenbaan 'spook' start 17): alle vijf proeven gaven melder 25, de controle 'melder 4' kon
            // niet gepland worden, en toch werden adres 51 en daarna 50 als wissel vastgelegd (bestaan niet).
            // (standaard uit, MET632=1: in de meting met 10 toevalsreeksen 1 rit meer voltooid, maar 7 in plaats van 4 valse wissels)
            if (u0 is null && Environment.GetEnvironmentVariable("MET632") == "1")
            {
                _log.Waarschuwing($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): de controle van de eerste uitkomst ({StapUitkomst.Tekst(a.Uitkomst)}) was niet uit te voeren en die uitkomst kwam bij geen enkele proef terug; geen wissel vastgelegd (BUG #632, nog niet getest op de baan).");
                return false;
            }
            if (u0 is null || u0.Value == a.Uitkomst) return true;
            _log.Waarschuwing($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): met dezelfde stand als toen nu {StapUitkomst.Tekst(u0.Value)} in plaats van {StapUitkomst.Tekst(a.Uitkomst)}. De oude waarneming wordt vergeten; geen wissel toegeschreven (BUG #380, nog niet getest op de baan).");
            _k.Stappen.Remove(a);
            return false;
        }
        // WAT: is de tegenspraak bij deze ingang al 4 keer aangepakt zonder uitkomst, dan wordt de zeldzaamste waarneming vergeten.
        // WAAROM (BUG #421, simulatie met ruis zoals in de hardwarelogs): 21 -> 24 -> 14 met motor 10 afbuigend (melder 129 niet gezien) stond als waarneming
        // tegenover het echte 21 -> 24 -> 129. Elke halveerproef liep vast op een kortsluiting en de taak kwam tientallen keren terug (de gewone teller voor
        // mislukte taken wordt bij nieuws weer leeggemaakt, BUG #394). Een waarneming die niet te herhalen is, is niet bruikbaar.
        string ingang421 = Kennis2.Sleutel(t.Via, t.Melder, t.Richting);
        int keer421 = _tegenspraakPogingen421[ingang421] = _tegenspraakPogingen421.GetValueOrDefault(ingang421) + 1;
        // Alleen als beide uitkomsten een melder zijn: een kortsluiting is wel te herhalen (vaak een combinatie van twee wissels, zoals 9 en motor 10),
        // een gemiste melder niet.
        if (keer421 > 4 && a.Uitkomst > 0 && b.Uitkomst > 0)
        {
            var weg = a.Aantal < b.Aantal ? a : b.Aantal < a.Aantal ? b : (a.Laatst <= b.Laatst ? a : b);
            _log.Waarschuwing($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): na {keer421 - 1} keer nog niet uitgezocht welk adres het verschil maakt. De waarneming {weg} wordt vergeten (BUG #421, nog niet getest op de baan).");
            _k.Stappen.Remove(weg);
            _tegenspraakPogingen421[ingang421] = 0;
            return true;
        }
        // WAT: wees een eerdere kortsluitproef bij deze melder (3 keer bevestigd) al één van de kandidaten aan, dan is dat het adres: niet meer halveren.
        // WAAROM (BUG #446, Marco 29-11 17:20 "bekende kortsluitingen die keer op keer weer opnieuw ontdekt worden"; log 17:11-17:20): na 16 vooruit wees de
        // kortsluitproef wissel 2 aan, na 14 achteruit wissel 5. Toch begon daarna het halveren met alle kandidaten, en elke helft met dat adres erin reed
        // opnieuw dezelfde kortsluiting (gevolgd door weer een kortsluitproef). Dit gold alleen voor een kortsluitproef tijdens het halveren zelf (#423).
        // Niet voor de motoren van de Engelse wissel: bij de kruising heft vaak elk van beide motoren de kortsluiting op (simulatie start 25: motor 10 werd
        // zo ten onrechte bij melder 21 vastgelegd en de binnenring werd nooit verkend).
        if (Environment.GetEnvironmentVariable("ZONDER446A") != "1" && (a.Uitkomst == StapUitkomst.Kortsluiting || b.Uitkomst == StapUitkomst.Kortsluiting) && kandidaten.Count > 1
            && KortsluitproefWijst423(new HashSet<string>(), kandidaten.Where(x => !kruis.Contains(x)).ToList()) is int vooraf446)
        {
            _log.Info($"De kortsluitproef bij melder {t.Melder} ({t.Richting.Tekst()}) wees adres {vooraf446} al aan; dat adres wordt zonder nieuwe proeven vastgelegd (BUG #446, nog niet getest op de baan).");
            kandidaten = new() { vooraf446 }; bewezen423 = true; aGezien = true;
        }
        // WAT (BUG #611): wees de kortsluitproef bij deze melder (3 keer bevestigd) een AL GEVONDEN wissel aan die tussen de twee waarnemingen verschilt, dan
        // is dat de oorzaak: die wissel bepaalt deze stap ook (bijv. via een overloopset). Meteen vastleggen, net als #446 voor nog niet gevonden adressen.
        // WAAROM (log Marco 20-12 10:23-10:34): bij 13 -> 5 (achteruit) wees de kortsluitproef vijf keer wissel 1 aan, maar gevonden wissels deden niet mee
        // als verdachte; adres 21-32 werden gehalveerd en elke proef gaf dezelfde kortsluiting door wissel 1 (ruim 10 minuten, 8 kortsluitingen).
        if (Environment.GetEnvironmentVariable("MET611") == "1" && !bewezen423 && (a.Uitkomst == StapUitkomst.Kortsluiting || b.Uitkomst == StapUitkomst.Kortsluiting))
        {
            // alleen wissels die hier echt in de buurt liggen (de melder hoort bij hun wisselgebied); een verre gevonden wissel kan in een vuile rit toevallig
            // ook de kortsluiting opheffen (simulatie vuil spoor: valse vondst zonder deze grens)
            var gevonden611 = alleVerschil.Where(x => !kandidaten.Contains(x) && _k.IsGevonden(x) && !kruis.Contains(x)
                && (Environment.GetEnvironmentVariable("ZONDER611B") == "1" || _k.Zone(x).Contains(t.Melder))).ToList();
            if (gevonden611.Count > 0 && KortsluitproefWijst423(new HashSet<string>(), gevonden611) is int w611)
            {
                _log.Info($"De kortsluitproef bij melder {t.Melder} ({t.Richting.Tekst()}) wees de al gevonden wissel {w611} aan, en die verschilt tussen de twee waarnemingen: die wordt hier zonder nieuwe proeven vastgelegd (BUG #611, nog niet getest op de baan).");
                _tegenspraakBreed.Add(t.Sleutel);
                verschil = new List<int> { w611 };
                kandidaten = new() { w611 }; bewezen423 = true; aGezien = true;
            }
        }
        // WAT (BUG #555): hief bij het zelf oplossen van een kortsluiting op deze plek al TWEE keer het terugzetten van dezelfde wissel de kortsluiting op, dan
        // is dat het adres: niet meer halveren en geen controlerit (net als een kortsluitproef die het adres aanwees, #446). Twee keer, met de loc stil en
        // telkens alleen die ene wissel teruggezet, is samen met de kortsluitingen zelf de bevestiging die Marco vraagt (#414).
        // WAAROM (Marco 15-12 "je rijdt steeds tegen dezelfde kortsluitingen aan"; log 14:54-15:05): "Zelf opgelost: wissel 24 terugzetten hief de kortsluiting
        // op" na 129 (achteruit), meerdere keren. Toch halveerde de verkenner met alle adressen; elke helft met wissel 24 erin reed dezelfde kortsluiting.
        // Bij één keer gebeurt er niets bijzonders: een eerste versie die dan meteen een controlerit deed, gaf in de simulatie met vuil spoor méér kortsluitingen.
        if (Environment.GetEnvironmentVariable("ZONDER555") != "1" && kandidaten.Count > 1 && !bewezen423
            && (a.Uitkomst == StapUitkomst.Kortsluiting || b.Uitkomst == StapUitkomst.Kortsluiting))
        {
            var schoon555 = a.Uitkomst == StapUitkomst.Kortsluiting ? b : a;
            foreach (var (h, n555) in _k.Hints555.ToList())
            {
                var d = h.Split('|');
                if (n555 < 2 || d.Length != 4 || d[0] != t.Melder.ToString() || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var x) || !bool.TryParse(d[3], out var v555)) continue;
                if (!kandidaten.Contains(x) || schoon555.Stand.Contains(x) != v555 || kruis.Contains(x)) continue;
                _k.Hints555.Remove(h);
                _log.Info($"Bij het zelf oplossen van de kortsluiting na melder {t.Melder} ({t.Richting.Tekst()}) hief wissel {x} terugzetten de kortsluiting {n555} keer op; dat adres wordt zonder nieuwe proeven vastgelegd (BUG #555, nog niet getest op de baan).");
                kandidaten = new() { x }; bewezen423 = true; aGezien = true;
                break;
            }
        }
        // WAT (BUG #453, slimme volgorde): elke kandidaat krijgt een gewicht = hoe waarschijnlijk hij de wissel op deze plek is. Een adres dat al eens
        // omgezet over precies deze overgang (melder -> uitkomst) reed zonder dat de uitkomst veranderde, is hier vrijwel zeker niet de wissel: laag gewicht.
        // De proeven verdelen daarna het GEWICHT in tweeën (niet het aantal): de waarschijnlijke adressen worden eerst onderzocht, de onwaarschijnlijke
        // samen in één grote groep. Niets is vast ingesteld: het gewicht komt alleen uit wat deze verkenning zelf gereden heeft.
        // WAAROM (Marco 29-11 16:16: "erg lang duren voor je weet waar de wissel zich bevindt"): de oude halvering nam steeds de eerste helft op nummer,
        // zodat adressen die al lang uitgesloten leken in elke proef opnieuw meededen.
        double Gewicht453(int c)
        {
            foreach (var w in new[] { a, b })
                if (w.Uitkomst > 0 && _k.IsGetest(c, t.Melder, w.Uitkomst) && w.Stand.Contains(c) == BasisStand(c)) return 0.15;
            return 1.0;
        }
        bool slim453 = Environment.GetEnvironmentVariable("MET453") == "1";   // BUG #453: in de simulatie geen winst, daarom standaard uit
        if (slim453) kandidaten = kandidaten.Select((x, i) => (x, i)).OrderByDescending(q => Gewicht453(q.x)).ThenBy(q => q.i).Select(q => q.x).ToList();
        List<int> Helft453(List<int> kand)
        {
            // BUG #563: zitten er kansrijke adressen (de groep van 32 met de gevonden wissels) én andere tussen, dan eerst die kansrijke als één groep:
            // meestal zit het adres daarin, en dan wordt er daarna alleen nog binnen die kleine groep gehalveerd (minder adressen omzetten per proef).
            var kans563 = KansrijkeAdressen563();
            var k563 = kand.Where(kans563.Contains).ToList();
            if (k563.Count > 0 && k563.Count < kand.Count) return k563;
            if (!slim453) return kand.Take(kand.Count / 2).ToList();
            double totaal = kand.Sum(Gewicht453), som = 0;
            var h = new List<int>();
            foreach (var x in kand) { if (h.Count > 0 && som + Gewicht453(x) > totaal / 2 + 1e-9) break; h.Add(x); som += Gewicht453(x); }
            if (h.Count >= kand.Count) h.RemoveAt(h.Count - 1);
            return h;
        }
        // BUG #453: de terugrit-proef kan alleen als de ene waarneming een melder gaf en de andere kortsluiting
        // WAT (BUG #571, Marco 17-12 "als je nu alle andere wissels 1 keer op rechtdoor en 1 keer op afbuigend zet en er verandert niets..."): voordat de
        // adressen gehalveerd worden, eerst één rit met ALLE verschillende adressen zoals bij de tweede (afwijkende) uitkomst. Komt dan gewoon de eerste
        // uitkomst, dan was de afwijking geen wissel maar ruis (vuil spoor, loc even kwijt): die waarneming wordt vergeten en er wordt niet verder gezocht.
        // Komt de afwijking terug, dan zit de wissel er echt tussen en begint het halveren. Alleen als één uitkomst terug naar de vorige melder is (dat kan
        // na een rechte stap niet echt): in de simulatie maakte deze controle bij gewone tegenspraken de verkenning langer (82 -> 97 min).
        // WAAROM (log 17-12 07:54-07:58): "30 -> 29 (achteruit): melder 21 of melder 30" kostte 6 proefritten die allemaal melder 21 gaven; het halveren ging
        // ervan uit dat de afwijking echt was. Eén rit had genoeg geweest.
        // Daarnaast (BUG #571b): raakte de loc tijdens het halveren kwijt (vuil spoor), dan begon de taak later weer helemaal opnieuw; de taak "25 -> 17
        // (melder 30 of 27)" begon zo vier keer op nieuw. Nu gaat het halveren verder waar het was.
        string sl571 = t.Sleutel + "|" + a.Uitkomst + "|" + b.Uitkomst;
        bool zonder571 = Environment.GetEnvironmentVariable("MET571") != "1";   // BUG #571: standaard UIT, in de simulatie langer (82 -> 118 min) en start 8 met vuil spoor niet meer voltooid
        if (!zonder571 && _halveren571.TryGetValue(sl571, out var eerder571) && eerder571.Count >= 1 && eerder571.All(kandidaten.Contains) && eerder571.Count < kandidaten.Count)
        {
            _log.Info($"Het uitzoeken bij {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) gaat verder waar het was: nog adres {string.Join(", ", eerder571)} (BUG #571, nog niet getest op de baan).");
            kandidaten = eerder571.ToList();
            aGezien = true;
        }
        else if (!zonder571 && kandidaten.Count > 1 && !bewezen423 && b.Uitkomst > 0 && a.Uitkomst > 0 && (b.Uitkomst == t.Via || a.Uitkomst == t.Via))
        {
            var st571 = new Dictionary<int, bool>(basis);
            foreach (var x in kandidaten) st571[x] = b.Stand.Contains(x);
            _log.Stap($"Controle eerst (BUG #571): alle {kandidaten.Count} verschillende adressen zoals bij de afwijkende uitkomst ({StapUitkomst.Tekst(b.Uitkomst)}). Komt de afwijking niet terug, dan was het geen wissel.");
            var u571 = await Proef(t.Via, t.Melder, t.Richting, st571, herstel: new Dictionary<int, bool>(basis));
            if (u571 is null) return false;
            if (u571.Value == a.Uitkomst)
            {
                _log.Vondst($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): met precies de stand van de afwijking nu gewoon {StapUitkomst.Tekst(a.Uitkomst)}. De waarneming '{StapUitkomst.Tekst(b.Uitkomst)}' was geen wissel (vuil spoor of loc even kwijt) en wordt vergeten; geen verdere proeven (BUG #571, nog niet getest op de baan).");
                _k.Stappen.Remove(b);
                return true;
            }
            if (u571.Value != b.Uitkomst) return true;   // weer iets anders: de taak komt met de nieuwe waarneming terug
        }
        // WAT (BUG #575, methode van Marco 17-12): voordat er gehalveerd wordt, het traject twee keer rijden met de al gevonden wissels zoals bij de eerste
        // uitkomst, en ALLE andere (verdachte) adressen één keer allemaal afbuigend en één keer allemaal rechtdoor. Komt de loc beide keren gewoon op de eerste
        // uitkomst, dan zit er in dit traject geen andere wissel: de afwijkende waarneming was ruis (vuil spoor, loc even kwijt) en wordt vergeten. Geeft één
        // van de twee ritten de afwijking, dan zit er echt een wissel tussen en begint pas dan het halveren.
        // WAAROM (Marco 17-12: "je rijdt tig keer heen en weer en er worden steeds vele wissels geschakeld; rijd het traject 1 keer met alle andere wissels
        // afbuigend en 1 keer rechtdoor"): op de echte baan bleken de meeste tegenspraken ruis, en het halveren ging ervan uit dat de afwijking echt was
        // (6 tot 8 proefritten per keer, elk met tientallen wissels anders). Twee ritten zijn dan genoeg. Alleen bij twee melders (geen kortsluiting) en
        // vanaf 4 verdachte adressen; met minder is het halveren zelf even snel. En alleen als de eerste uitkomst al minstens 2 keer gezien is en de afwijking
        // maar 1 keer (zo ziet ruis eruit): bij een echte wissel die net voor het eerst opvalt kostte de extra rit in de simulatie 82 -> 110 min.
        // (Geprobeerd: bij 16 of meer verdachte adressen altijd deze controle. In de simulatie met 40 adressen gaf dat bij een echte wissel 2 van de 6 keer een
        // veel langere verkenning, 99 -> 339 min, doordat de controlerit met alle adressen afbuigend de loc ergens anders bracht. Daarom alleen bij het ruispatroon.)
        // Eén keer per tegenspraak (taak + beide uitkomsten): is de controle al gedaan of niet te plannen, dan meteen halveren (simulatie: zonder dit werd
        // dezelfde onplanbare controle bij melder 21 tientallen keren opnieuw geprobeerd).
        string sl575 = t.Sleutel + "|" + a.Uitkomst + "|" + b.Uitkomst;
        // hoe vaak deze stap (zelfde ingang en richting, welke stand ook) echt gereden naar uitkomst u ging
        int Gezien575(int u) => _k.Stappen.Where(s => s.Via == t.Via && s.Melder == t.Melder && s.Richting == t.Richting && s.Uitkomst == u && !s.Afgeleid).Sum(s => s.Aantal);
        if (Environment.GetEnvironmentVariable("ZONDER575") != "1" && kandidaten.Count >= 4 && !bewezen423 && a.Uitkomst > 0 && b.Uitkomst > 0 && Gezien575(a.Uitkomst) >= 2 && Gezien575(b.Uitkomst) == 1 && _gedaan575.Add(sl575))
        {
            // eerst de rit die het meest op de afwijkende stand lijkt: geeft die de afwijking, dan is de tweede rit niet meer nodig
            bool eersteAfb = kandidaten.Count(x => b.Stand.Contains(x)) * 2 >= kandidaten.Count;
            bool echt575 = false;
            foreach (var afb in new[] { eersteAfb, !eersteAfb })
            {
                var st575 = new Dictionary<int, bool>(basis);
                foreach (var x in kandidaten) st575[x] = afb;
                proeven++;
                _log.Stap($"Controle (BUG #575, methode Marco): gevonden wissels zoals bij {StapUitkomst.Tekst(a.Uitkomst)}, alle {kandidaten.Count} andere adressen {(afb ? "afbuigend" : "rechtdoor")}. Komt de loc beide keren op {StapUitkomst.Tekst(a.Uitkomst)}, dan zit er geen andere wissel in dit traject.");
                var u575 = await Proef(t.Via, t.Melder, t.Richting, st575, herstel: new Dictionary<int, bool>(basis));
                // niet te plannen (een van de adressen kan nergens veilig om): dan gewoon halveren, net als zonder deze controle
                if (u575 is null) { echt575 = true; _log.Info($"De controle (BUG #575) is hier niet te rijden; verder met halveren."); break; }
                if (u575.Value != a.Uitkomst) { echt575 = true; break; }
            }
            if (!echt575)
            {
                _log.Vondst($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): met alle andere adressen afbuigend én met alle andere rechtdoor steeds {StapUitkomst.Tekst(a.Uitkomst)}. Er zit hier geen andere wissel; de waarneming '{StapUitkomst.Tekst(b.Uitkomst)}' was ruis en wordt vergeten (BUG #575, nog niet getest op de baan).");
                _k.Stappen.Remove(b);
                return true;
            }
            _log.Info($"Stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}): de afwijking kwam terug, er zit echt een wissel tussen; nu halveren (BUG #575).");
        }
        // WAT (BUG #672): gaf een proef kortsluiting en liet de kortsluitproef zien dat een AL GEVONDEN wissel die hier meetelt (geen verdachte) de oorzaak was,
        // dan zegt die proef niets over de verdachte adressen: de helft wordt dan niet als schuldige aangewezen en het uitzoeken stopt voor nu (de taak komt later
        // terug, en wordt na twee keer zonder resultaat overgeslagen).
        // WAAROM (log Marco 26-12 10:24-10:34): bij 29 -> 21 -> ? stond wissel 13 in de eerste waarneming afbuigend; om 10:18 was al bewezen dat 13 rechtdoor de
        // kortsluiting opheft, maar elke proef zette 13 weer afbuigend: 10 keer achter elkaar kortsluiting, elk met 6 keer wissel 13 om (kortsluitproef).
        // (Geprobeerd: wissel 13 in de proeven in de 'goede' stand zetten. Dat gaf in de simulatie meer valse wissels: de proeven verschilden dan in twee
        // dingen van de eerste waarneming. Daarom nu alleen stoppen in plaats van doorzoeken; MET672OUD=1 = de geprobeerde versie.)
        // (27-12: in de grote meting (zaad 1-10, 90 ritten) gaf dit 4 slechtere verkenningen, o.a. 'NIET af' met 16 van de 23 melders na 36 minuten;
        // daarom nu standaard UIT: MET672=1 = aan.)
        bool oud672 = Environment.GetEnvironmentVariable("MET672OUD") == "1", zonder672 = Environment.GetEnvironmentVariable("MET672") != "1";
        // BUG #672b (28-12, opt-in MET672B=1: grote meting 7 valse wissels tegen 4): stoppen pas als dit voor de DERDE keer in dezelfde zoektocht gebeurt (log Marco 26-12: tien keer achter elkaar).
        int ks672b = 0;
        void PasToe672(IEnumerable<string> oplossingen)
        {
            foreach (var po in oplossingen.ToList())
            {
                var d = po.Split('|');
                if (d.Length != 4 || d[0] != t.Melder.ToString() || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var x) || !bool.TryParse(d[3], out var v)) continue;
                if (kandidaten.Contains(x) || !rel.Contains(x) || !basis.TryGetValue(x, out var was) || was == v) continue;
                basis[x] = v;
                _log.Info($"Wissel {x} staat bij het verder uitzoeken van {t.Via} -> {t.Melder} steeds {(v ? "afbuigend" : "rechtdoor")} (BUG #672 oud).");
            }
        }
        if (oud672 && Environment.GetEnvironmentVariable("MET672START") == "1") PasToe672(_k.ProefOplossingen);
        var hints607 = new Dictionary<string, int>(_k.Hints555);   // BUG #607c: stand van de hints bij het begin van het halveren
        var kort453 = a.Uitkomst == StapUitkomst.Kortsluiting ? a : b.Uitkomst == StapUitkomst.Kortsluiting ? b : null;
        var goed453 = kort453 is null ? null : ReferenceEquals(kort453, a) ? b : a;
        bool terug453 = Environment.GetEnvironmentVariable("MET453") == "1" && kort453 is not null && goed453!.Uitkomst > 0;
        bool bewezen453 = false;   // de terugrit-proef liet met precies één adres de afwijking zien
        while (kandidaten.Count > 1 && proeven < 8)
        {
            var helft = Helft453(kandidaten);
            var stand = new Dictionary<int, bool>(basis);
            foreach (var x in helft) stand[x] = b.Stand.Contains(x);
            proeven++;
            _log.Stap($"Proef {proeven}: adres {string.Join(", ", helft)} {(helft.Count == 1 ? "staat" : "staan")} zoals bij de tweede uitkomst, de rest zoals bij de eerste.");
            // bij kortsluiting: terug naar stand A als die bewezen goed ging; anders langzaam terugrijden
            var voor423 = _k.ProefOplossingen.ToHashSet();
            // WAT (BUG #453, terugrit als proef): gaf de ene waarneming een melder en de andere kortsluiting, dan wordt op de terugweg alvast de volgende groep
            // verdachte adressen getest (zie TerugritProef453).
            List<int>? helft2 = null;
            Func<int, Dictionary<int, bool>?>? terugProef453 = null;
            if (terug453)
                terugProef453 = uit =>
                {
                    helft2 = null;
                    if (uit != goed453!.Uitkomst) return null;
                    // de motoren van de Engelse wissel gaan op de terugweg nooit om (daar gelden andere regels); zit de wissel daar, dan komt de loc gewoon terug
                    var over = (ReferenceEquals(goed453, a) ? kandidaten.Except(helft) : helft).Where(x => !kruis.Contains(x)).ToList();
                    if (over.Count < 2) return null;
                    helft2 = Helft453(over);
                    return helft2.ToDictionary(x => x, x => kort453!.Stand.Contains(x));
                };
            _enkel599 = helft.Count == 1;
            var u = await Proef(t.Via, t.Melder, t.Richting, stand, herstel: a.Uitkomst > 0 ? new Dictionary<int, bool>(basis) : new Dictionary<int, bool>(), terugProef: terugProef453);
            _enkel599 = false;
            if (u is null) return false;
            if (!oud672 && u.Value == StapUitkomst.Kortsluiting && _ksOpl644 is (int m672, int a672, bool v672) && m672 == t.Melder && !kandidaten.Contains(a672) && rel.Contains(a672)
                && (!zonder672 || (Environment.GetEnvironmentVariable("MET672B") == "1" && ++ks672b >= 3)))   // #672b: pas bij de 3e keer in dezelfde zoektocht
            {
                _log.Waarschuwing($"Proef {proeven} bij {t.Via} -> {t.Melder} gaf kortsluiting door de al gevonden wissel {a672} ({(v672 ? "afbuigend" : "rechtdoor")} heft hem op), niet door de verdachte adressen; " +
                                  $"deze proef telt niet en het uitzoeken stopt voor nu (BUG #672, nog niet getest op de baan).");
                return false;
            }
            if (u.Value != a.Uitkomst) { kandidaten = helft; uitkomstLos = helft.Count == 1 ? u : null; }
            else { kandidaten = kandidaten.Except(helft).ToList(); uitkomstLos = null; aGezien = true; }
            if (!zonder571) _halveren571[sl571] = kandidaten.ToList();   // BUG #571b: voortgang onthouden
            if (helft2 is not null && _terugUitslag453 is true && helft2.All(kandidaten.Contains))
            {
                bool schuldig453 = true;
                proeven++;
                // Alleen een afwijking telt (dat is een echte waarneming). Kwam de loc gewoon terug, dan zegt dat niets zeker: bij de Engelse wissel kan een wissel
                // die naast het pad ligt kortsluiting geven zonder de weg terug te veranderen (simulatie start 8: wissel 9 bij 8 -> 24 werd zo ten onrechte vrijgesproken).
                if (schuldig453) { kandidaten = helft2; uitkomstLos = null; bewezen453 = helft2.Count == 1; }
            }
            if (u.Value == StapUitkomst.Kortsluiting && KortsluitproefWijst423(voor423, kandidaten) is int bewijs) { kandidaten = new() { bewijs }; bewezen423 = true; aGezien = true; break; }
            if (oud672 && u.Value == StapUitkomst.Kortsluiting && _ksOpl644 is (int m672o, int a672o, bool v672o) && m672o == t.Melder) PasToe672(new[] { $"{t.Melder}|{t.Richting}|{a672o}|{v672o}" });
            // WAT (BUG #607): de regel van #555 (twee keer dezelfde wissel teruggezet hief de kortsluiting op = dat is het adres) ook TIJDENS het halveren
            // toepassen, na elke proef die kortsluiting gaf. WAAROM (log Marco 20-12 09:17-09:23): bij 29 -> 21 hief "wissel 13 terugzetten" de kortsluiting
            // om 09:17:20 en 09:18:41 op, maar het halveren was al begonnen; pas na nog drie proeven en twee kortsluitingen (09:23:09) werd wissel 13
            // vastgelegd. Ook stond wissel 13 daardoor zo lang niet in het melderschema (Marco 20-12).
            if (u.Value == StapUitkomst.Kortsluiting && kandidaten.Count > 1 && (Environment.GetEnvironmentVariable("MET607C") == "1" || Environment.GetEnvironmentVariable("MET607") == "1") && Environment.GetEnvironmentVariable("ZONDER555") != "1")
            {
                var schoon607 = a.Uitkomst == StapUitkomst.Kortsluiting ? b : a;
                int? x607 = null;
                foreach (var (h, n607) in _k.Hints555.ToList())
                {
                    var d = h.Split('|');
                    // #607c: alleen opheffingen tijdens DEZE taak tellen (een oude hint kan van een andere oorzaak zijn; simulatie vuil spoor)
                    int nu607 = Environment.GetEnvironmentVariable("MET607OUD") == "1" ? n607 : n607 - hints607.GetValueOrDefault(h);
                    if (nu607 < 2 || d.Length != 4 || d[0] != t.Melder.ToString() || d[1] != t.Richting.ToString() || !int.TryParse(d[2], out var x) || !bool.TryParse(d[3], out var v607)) continue;
                    if (!kandidaten.Contains(x) || schoon607.Stand.Contains(x) != v607 || kruis.Contains(x)) continue;
                    _k.Hints555.Remove(h);
                    _log.Info($"Tijdens het halveren bij {t.Via} -> {t.Melder}: wissel {x} terugzetten hief de kortsluiting {n607} keer op; nu meteen de controlerit met alleen dat adres in plaats van verder halveren (BUG #607, nog niet getest op de baan).");
                    x607 = x;
                    break;
                }
                // standaard (#607b): niet meteen vastleggen, maar direct de controlerit "alleen adres x" (in plaats van verder halveren); MET607=1 = meteen vastleggen
                if (x607 is int xx)
                {
                    kandidaten = new() { xx }; uitkomstLos = null;
                    // het terugzetten van x naar de stand van de eerste uitkomst hief de kortsluiting op terwijl de loc stilstond: dat bevestigt de eerste
                    // uitkomst al (geen aparte controle #380 nodig); de controlerit "alleen adres x" blijft (#607d)
                    if (Environment.GetEnvironmentVariable("MET607D") == "1") aGezien = true;
                    if (Environment.GetEnvironmentVariable("MET607") == "1") { bewezen423 = true; aGezien = true; }
                    break;
                }
            }
            // WAT: hief de kortsluitproef de kortsluiting op met een al gevonden wissel die GEEN kandidaat is, dan kwam de kortsluiting door die wissel en zegt
            // deze proef niets over de kandidaten. Die wissel gaat in de basisstand zoals de kortsluitproef liet zien, en de stand A wordt aan het eind opnieuw gecontroleerd.
            // WAAROM (BUG #424, simulatie met ruis, start 11: valse wissels 3 en 4 na melder 129): de kortsluiting kwam van motor 10 bij de kruiswissel (melder 24 werd
            // gemist), maar werd aan de nog niet gevonden adressen 3 en 4 toegeschreven.
            if (u.Value == StapUitkomst.Kortsluiting && opnieuw424 < 2)
            {
                var stoorder = _k.ProefOplossingen.Except(voor423).Select(x => x.Split('|')).Where(d => d.Length == 4 && int.TryParse(d[2], out _))
                    .Select(d => (Adres: int.Parse(d[2]), Stand: bool.Parse(d[3]))).FirstOrDefault(x => !kandidaten.Contains(x.Adres) && _k.IsGevonden(x.Adres));
                if (stoorder.Adres > 0)
                {
                    // BUG #653: dit feit onthouden (ook voor latere taken bij deze stap) en de waarnemingen die het tegenspreken vergeten
                    Stoorder653(t, stoorder.Adres, stoorder.Stand);
                    opnieuw424++;
                    basis[stoorder.Adres] = stoorder.Stand;
                    aGezien = false;
                    kandidaten = verschil.Where(x => x != stoorder.Adres).ToList();
                    _log.Info($"De kortsluiting kwam door wissel {stoorder.Adres} (geen kandidaat); die blijft {(stoorder.Stand ? "afbuigend" : "rechtdoor")} en de proeven beginnen opnieuw (BUG #424, nog niet getest op de baan).");
                    continue;
                }
            }
        }
        if (kandidaten.Count != 1) return false;
        int adres = kandidaten[0];
        // BUG #417 (Marco 14-11 11:49-11:51): ook zonder halveerproeven eerst controleren of stand A nog steeds de eerste uitkomst geeft. Er was één oude
        // waarneming "29 -> 21 -> 14" (24 niet gezien); daarna gaf elke losse controle 24, en zo werden na elkaar adres 4, 11, 12 en 2 "gevonden" bij melder 21.
        if (!aGezien && !await EersteUitkomstKlopt()) return true;
        if (uitkomstLos is null && bewezen423)
            _log.Vondst($"De kortsluitproef liet zien dat adres {adres} de stap {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) bepaalt; geen aparte controlerit nodig (BUG #423, nog niet getest op de baan).");
        if (uitkomstLos is null && bewezen453 && !bewezen423)
            _log.Vondst($"De terugrit-proef liet zien dat alleen adres {adres} de loc na melder {t.Melder} naar een andere tak stuurt; dat geldt als controle (BUG #453, nog niet getest op de baan).");
        if (uitkomstLos is null && !bewezen423 && !bewezen453)
        {
            // Nooit 'door wegstrepen' concluderen: het laatste adres eerst alléén omgezet rijden. Verandert er dan niets, dan kwam het verschil door een
            // combinatie van adressen (bijv. wissel 5 en motor 13 samen bij de Engelse wissel); die waarneming wordt dan vergeten.
            var stand1 = new Dictionary<int, bool>(basis) { [adres] = b.Stand.Contains(adres) };
            _log.Stap($"Controle: alleen adres {adres} zoals bij de tweede uitkomst.");
            _enkel599 = true;
            var u1 = await Proef(t.Via, t.Melder, t.Richting, stand1, herstel: a.Uitkomst > 0 ? new Dictionary<int, bool>(basis) : new Dictionary<int, bool>());
            _enkel599 = false;
            // BUG #423: niet te plannen, maar een eerdere kortsluitproef op deze plek wees precies dit adres al aan: dat geldt als controle
            if (u1 is null && KortsluitproefWijst423(new HashSet<string>(), new() { adres }) is int)
            {
                _log.Vondst($"De controlerit voor adres {adres} is niet te plannen, maar de kortsluitproef op deze plek wees adres {adres} al aan; dat geldt als controle (BUG #423, nog niet getest op de baan).");
                bewezen423 = true;
                goto Vastleggen423;
            }
            if (u1 is null) return false;
            if (u1.Value == a.Uitkomst && verschil.Count < alleVerschil.Count && !_tegenspraakBreed.Contains(t.Sleutel))
            {
                // Eerst nog eens met ALLE verschillende adressen, ook die al elders gevonden zijn: via een overloopset kan een wissel ook bij een andere
                // knoop invloed hebben (wissel 5 bepaalt via volger 6 de stap 10 -> 129, simulatie 28-10).
                _tegenspraakBreed.Add(t.Sleutel);
                _log.Info($"Geen enkel nog niet gevonden adres verklaart het verschil bij {t.Via} -> {t.Melder}; nu ook met de al gevonden wissels.");
                return false;
            }
            if (u1.Value == a.Uitkomst)
            {
                _k.Mislukt["U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting)] = _k.Mislukt.GetValueOrDefault("U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting)) + 1;
                if (_k.Mislukt["U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting)] >= 2 && !_k.Overgeslagen.Contains("U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting)))
                    _k.Overgeslagen.Add("U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting));
                // WAT: de tweede keer dezelfde combinatie bij dezelfde stap: de waarneming NIET meer vergeten. Er zijn dan twee uitkomsten voor (bijna) dezelfde
                // stand, en dan gebruikt de routeplanner deze stap met die stand niet meer om te navigeren.
                // WAAROM (BUG #411, simulatie met sectiescheiding, start 17: 349 keer dezelfde lus): de dekkingsrit reed 21 -> 24 -> 129 met 9 en 10 afbuigend,
                // de kruiswissel gaf kortsluiting, de proef concludeerde "combinatie" en vergat de kortsluiting, en de volgende dekkingsrit deed precies hetzelfde.
                // WAT: verschillen alleen al gevonden wissels (2 of 3) en gaf één van de twee kortsluiting, dan bepalen die wissels SAMEN deze stap
                // (bijv. wissel 9 en motor 10 van de kruiswissel: allebei 'verkeerd' = kortsluiting). Ze worden hier allebei als relevant vastgelegd en de
                // waarneming blijft staan; de routeplanner kiest dan alleen nog een combinatie die eerder goed ging.
                // WAAROM (BUG #421, simulatie start 25 'streng': 353 keer dezelfde tegenspraak 29 -> 21 en 327 keer dezelfde dekkingsrit 21 - 24 - 129):
                // de kortsluiting werd steeds vergeten en de volgende rit zette weer precies dezelfde combinatie.
                if ((a.Uitkomst == StapUitkomst.Kortsluiting || b.Uitkomst == StapUitkomst.Kortsluiting) && alleVerschil.Count is >= 2 and <= 3 && alleVerschil.All(_k.IsGevonden)
                    && _combinatie411.GetValueOrDefault("U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting)) >= 3)
                {
                    foreach (var x in alleVerschil) _k.MaakRelevant(t.Via, t.Melder, t.Richting, x);
                    _log.Waarschuwing($"Bij {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) bepalen de al gevonden wissels {string.Join(" en ", alleVerschil)} samen de uitkomst (kortsluiting bij {string.Join(",", (a.Uitkomst == StapUitkomst.Kortsluiting ? a : b).Stand)} afbuigend); dat wordt onthouden (BUG #421, nog niet getest op de baan).");
                    return true;
                }
                string sleutel411 = "U|" + Kennis2.Sleutel(t.Via, t.Melder, t.Richting);
                _combinatie411[sleutel411] = _combinatie411.GetValueOrDefault(sleutel411) + 1;
                if (_combinatie411[sleutel411] >= 2 && false)   // BUG #411: uitgezet, maakte start 17 en 25 (zonder scheiding) veel slechter (720 min); BUG #421: ook bij 5 keer slechter
                    _log.Waarschuwing($"Het verschil bij {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) komt weer door een combinatie; de waarneming met {StapUitkomst.Tekst(b.Uitkomst)} (adressen {string.Join(",", b.Stand)} afbuigend) blijft nu staan, zodat deze stap met die stand niet meer gepland wordt (BUG #411).");
                else
                {
                    _log.Waarschuwing($"Het verschil bij {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) komt niet door één adres maar door een combinatie; de waarneming met {StapUitkomst.Tekst(b.Uitkomst)} (adressen {string.Join(",", b.Stand)} afbuigend) wordt vergeten.");
                    _k.Stappen.Remove(b);
                }
                // BUG #397 (simulatie met de loc op 25 bij de start: 12 uur lang dezelfde lus): de dekkingsrit zette steeds weer alle open adressen tegelijk om over dit stuk,
                // de kruiswissel gaf dan door een combinatie (9 en 10 samen) kortsluiting, de proef vond geen los adres en vergat de waarneming, en zo eindeloos. Nu gelden de
                // adressen die hier verschilden een groep: een dekkingsrit die over dit stuk komt, zet er hoogstens één van om (zo wordt elk apart getest, niet meer samen).
                var stukken397 = _k.Stappen.Where(x => x.Melder == t.Melder && x.Richting == t.Richting && x.Uitkomst > 0).Select(x => (t.Melder, x.Uitkomst)).Append((t.Via, t.Melder)).Distinct().ToList();
                // (BUG #591: na de rondritten verschillen twee waarnemingen vaak in tientallen adressen; zo'n grote groep liet daarna elke dekkingsrit maar één
                // adres testen (kopsporenbaan: 182 dekkingsritten, 250 minuten). Dan geen groep.)
                if (!((_k.RondeKlaar591 || Environment.GetEnvironmentVariable("MET595A") == "1") && alleVerschil.Count > 8))
                foreach (var (van, naar) in stukken397) _k.NietSamen.Add($"{string.Join(",", alleVerschil.OrderBy(x => x))}|{van}>{naar}");
                return true;
            }
            uitkomstLos = u1;
        }
        Vastleggen423:
        _k.MaakRelevant(t.Via, t.Melder, t.Richting, adres);
        bool aAfb = a.Stand.Contains(adres);
        int? metB = uitkomstLos ?? (verschil.Count == 1 ? b.Uitkomst : null);
        var v = new WisselVondst2
        {
            Adres = adres, Via = t.Via, Melder = t.Melder, Richting = t.Richting, Tijd = _klok.Nu,
            Rechtdoor = aAfb ? metB : a.Uitkomst, Afbuigend = aAfb ? a.Uitkomst : metB,
            Stand = rel.Where(x => a.Stand.Contains(x)).OrderBy(x => x).ToList()
        };
        _k.Vondsten.RemoveAll(x => x.Adres == adres && x.Via == v.Via && x.Melder == v.Melder && x.Richting == v.Richting);
        _k.Vondsten.Add(v);
        _log.Vondst($"WISSEL GEVONDEN: adres {adres} na melder {t.Melder} ({t.Richting.Tekst()}, vanaf {t.Via}): rechtdoor -> {(v.Rechtdoor is int rd ? StapUitkomst.Tekst(rd) : "nog niet gereden")}, afbuigend -> {(v.Afbuigend is int af ? StapUitkomst.Tekst(af) : "nog niet gereden")}.");
        foreach (var p in _paren.Where(p => p.Meester == adres)) _log.Info($"Wissel {p.Volger} schakelt mee met wissel {adres} (overloopset); hij krijgt dezelfde vondst.");
        await Bevestig674(t, adres, aAfb, a.Uitkomst, basis, alleVerschil, kruis);
        return true;
    }

    /// <summary>
    /// WAT (BUG #674, idee Marco 26-12: "rijd van sectie A naar B met alle wissels afbuigend en daarna rechtdoor, behalve de gevonden wissel; dan weet je zeker
    /// dat er geen tweede wissel in dit trajectje zit"): direct na het vinden van een wissel het traject twee keer rijden met de gevonden wissel in de stand
    /// van de eerste uitkomst en alle andere verdachte adressen eerst allemaal afbuigend, dan allemaal rechtdoor. Beide keren dezelfde uitkomst = bewezen dat
    /// er op dit traject geen tweede wissel zit (dat komt in het logboek en het feitenboek). Gaat een van de twee anders (andere melder of kortsluiting), dan
    /// staat die waarneming in de kennis en zoekt de verkenner die tweede wissel daarna vanzelf uit (zoals altijd: wissels uitsluiten door te halveren).
    /// Standaard UIT tot de metingen in de simulatie laten zien dat het niet slechter wordt: MET674=1 = aan.
    /// </summary>
    private async Task Bevestig674(Taak t, int adres, bool aAfb, int uitkomstA, Dictionary<int, bool> basis, List<int> alleVerschil, List<int> kruis)
    {
        if (Environment.GetEnvironmentVariable("MET674") != "1" || uitkomstA <= 0) return;
        var anderen = alleVerschil.Where(x => x != adres && !kruis.Contains(x) && !_k.IsGevonden(x)).ToList();
        if (anderen.Count < 2) return;
        foreach (var afb in new[] { true, false })
        {
            var st = new Dictionary<int, bool>(basis) { [adres] = aAfb };
            foreach (var x in anderen) st[x] = afb;
            _log.Stap($"Controle (BUG #674, idee Marco): wissel {adres} {(aAfb ? "afbuigend" : "rechtdoor")}, de {anderen.Count} andere adressen allemaal {(afb ? "afbuigend" : "rechtdoor")}: komt de loc weer op {StapUitkomst.Tekst(uitkomstA)}?");
            var u = await Proef(t.Via, t.Melder, t.Richting, st, herstel: new Dictionary<int, bool>(basis));
            if (u is null) { _log.Info("De controle (BUG #674) is hier niet te rijden."); return; }
            if (u.Value != uitkomstA)
            {
                _log.Waarschuwing($"Controle (BUG #674): met de andere adressen {(afb ? "afbuigend" : "rechtdoor")} kwam de loc op {StapUitkomst.Tekst(u.Value)}: er zit op {t.Via} -> {t.Melder} nog een wissel; die wordt hierna uitgezocht.");
                return;
            }
        }
        _log.Vondst($"Bewezen (BUG #674): op het traject {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) zit naast wissel {adres} geen tweede wissel (alle {anderen.Count} andere adressen afbuigend én rechtdoor: steeds {StapUitkomst.Tekst(uitkomstA)}).");
    }

    // ================================================================ taak: bevestigen (de tweede stand van een gevonden wissel)

    private async Task<bool> DoeBevestig(Taak t)
    {
        var v = t.Vondst!;
        var rel = _k.RelevantInKnoop(v.Melder, v.Richting);
        var stand = rel.ToDictionary(x => x, x => v.Stand.Contains(x));
        bool afb = v.Afbuigend is null;
        var herstel = new Dictionary<int, bool>(stand) { [v.Adres] = !afb };
        bool bekendGoed = (afb ? v.Rechtdoor : v.Afbuigend) > 0;
        stand[v.Adres] = afb;
        var u = await Proef(v.Via, v.Melder, v.Richting, stand, herstel: bekendGoed ? herstel : new Dictionary<int, bool>());
        if (u is null) return false;
        if (afb) v.Afbuigend = u; else v.Rechtdoor = u;
        _log.Vondst($"Wissel {v.Adres} na melder {v.Melder} ({v.Richting.Tekst()}): {(afb ? "afbuigend" : "rechtdoor")} -> {StapUitkomst.Tekst(u.Value)}.");
        return true;
    }

    /// <summary>WAT: rijdt de stap t.Via -> t.Melder met wissel t.Vondst.Adres (en zijn overloop-partner) in de andere stand dan tot nu toe.
    /// De uitkomst wordt als gewone stap vastgelegd; komt er iets anders uit, dan zoekt de tegenspraak-taak daarna uit welk adres het verschil maakt.
    /// WAAROM: BUG #421 (zie Kandidaten, Soort.Andersom).</summary>
    private async Task<bool> DoeAndersom(Taak t)
    {
        var v = t.Vondst!;
        if (!(v.Rechtdoor > 0 && v.Afbuigend > 0)) _gedaan587.Add(t.Sleutel);   // BUG #587: een wissel die alleen van achteren gevonden is: maar één keer proberen
        bool nieuw = !t.A!.Stand.Contains(v.Adres);
        var stand = AndersomStand(t);
        var herstel = new Dictionary<int, bool> { [v.Adres] = !nieuw };
        foreach (var (vo, dv) in Volgers(v.Adres, !nieuw)) herstel[vo] = dv;
        _vrijNaM424.Clear();
        if (t.VrijNaM) _vrijNaM424.UnionWith(stand.Keys);   // BUG #424: zie KiesTaak
        int? u;
        int kortVoor427 = _k.Kortsluitingen;
        try { u = await Proef(t.Via, t.Melder, t.Richting, stand, herstel: herstel); }
        finally { _vrijNaM424.Clear(); }
        // WAT: gaf de rit 'na de kortsluitproef' met de oplossende stand tóch weer kortsluiting, dan klopte die oplossing niet (de kortsluitproef werd waarschijnlijk
        // gestoord, bijv. door een sectiescheiding). De oplossing wordt vergeten en de rit niet nog eens geprobeerd.
        // WAAROM (BUG #427, log 19-11 16:52-16:58): 'na de kortsluitproef: stap 21 -> 24 (achteruit) met wissel 13 afbuigend' gaf 3 keer opnieuw kortsluiting (9 kortsluitingen
        // met de kortsluitproeven erbij). Volgens de logs is 21 -> 24 met motor 13 afbuigend juist de verkeerde poot.
        if (t.Soort == Soort.NaProef && (u == StapUitkomst.Kortsluiting || (u is null && _k.Kortsluitingen > kortVoor427)))
        {
            _k.ProefOplossingen.RemoveWhere(x => x.StartsWith($"{t.Melder}|{t.Richting}|{v.Adres}|"));
            _andersomMislukt421[t.Sleutel] = 3;
            _log.Waarschuwing($"Na de kortsluitproef: {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) met wissel {v.Adres} {(nieuw ? "afbuigend" : "rechtdoor")} gaf opnieuw kortsluiting; die oplossing wordt vergeten (BUG #427, nog niet getest op de baan).");
            return u is not null;
        }
        if (u is null)
        {
            // hoogstens 3 pogingen in de hele verkenning (de gewone 'overgeslagen'-lijst wordt bij nieuws weer leeggemaakt, BUG #394)
            if ((_andersomMislukt421[t.Sleutel] = _andersomMislukt421.GetValueOrDefault(t.Sleutel) + 1) >= 3)
                _log.Info($"'{t.Omschrijving}' lukt niet; deze proef wordt niet meer geprobeerd (BUG #421).");
            return false;
        }
        _log.Vondst($"{(t.Soort == Soort.NaProef ? "Na de kortsluitproef" : $"Wissel {v.Adres} andersom")}: {t.Via} -> {t.Melder} ({t.Richting.Tekst()}) met wissel {v.Adres} {(nieuw ? "afbuigend" : "rechtdoor")} -> {StapUitkomst.Tekst(u.Value)} (BUG #421, nog niet getest op de baan).");
        return true;
    }

    /// <summary>BUG #425: maakt van de interne sleutel van een taak (bijv. "T|8>24:a|6,14|6,10,13,14") een leesbare tekst voor het rapport.</summary>
    private static string LeesbareTaak425(string sleutel)
    {
        var d = sleutel.Split('|');
        string Ingang(string x)
        {
            var m = System.Text.RegularExpressions.Regex.Match(x, @"^(\d+)>(\d+):([va])$");
            return m.Success ? $"{m.Groups[1].Value} -> {m.Groups[2].Value} ({(m.Groups[3].Value == "v" ? "vooruit" : "achteruit")})" : x;
        }
        try
        {
            return d[0] switch
            {
                "T" when d.Length >= 2 => $"uitzoeken welk adres de stap {Ingang(d[1])} verandert",
                "V" when d.Length >= 3 => $"verkennen wat er na melder {d[1]} komt ({(d[2].StartsWith("V") ? "vooruit" : "achteruit")})",
                "B" when d.Length >= 3 => $"wissel {d[1]} bij {Ingang(d[2])} ook in de andere stand rijden",
                "A" when d.Length >= 3 => $"wissel {d[1]} andersom rijden bij {Ingang(d[2])}",
                "P" when d.Length >= 3 => $"wissel {d[1]} vanaf de andere kant rijden bij {Ingang(d[2])} (onbekende tak)",
                "X" when d.Length >= 3 => $"kruiswissel: motor {d[1]} in de andere stand rijden bij {Ingang(d[2])} (BUG #456)",
                "N" when d.Length >= 4 => $"na de kortsluitproef: wissel {d[1]} {(d[2] == "True" ? "afbuigend" : "rechtdoor")} rijden bij {Ingang(d[3])}",
                "U" when d.Length >= 2 => $"een uitweg zoeken bij {Ingang(d[1])}",
                _ => sleutel
            };
        }
        catch { return sleutel; }
    }

    /// <summary>WAT: een wissel die een stap "van achteren" bepaalt (de ene stand: verder, de andere: kortsluiting) ligt soms aan de BINNENKOMSTKANT van de melder
    /// in plaats van aan de uitgang. Dat is zo als dezelfde wissel ook bepaalt waar de loc heen gaat als hij de melder de andere kant op verlaat (bijv. wissel 5:
    /// 14 vooruit gaat naar 24 of 129, dus wissel 5 ligt aan de 24/129-kant van melder 14; 24 -> 14 -> 13 met wissel 5 afbuigend is de verkeerde poot bij het
    /// binnenrijden). Dan wordt de wissel bij die kant vastgelegd en zijn de kortsluitingen bij deze stap verklaard (weggehaald).
    /// WAAROM (BUG #426, Marco 18-11 14:52, controle 14:06 en 14:16: "wissel 5 kan tussen stap 2 en 2 (14) nergens veilig om", 14 van de 50 overgangen niet gereden):
    /// wissel 5 stond als "na melder 14 (achteruit)" (de kant 14 | 13) en wissel 14 als "na melder 8 (vooruit)" (8 | 15). Elke route 13 -> 14 en 15 -> 8 eiste toen ook
    /// die wissel, en bij melder 14 en 8 kan hij niet om. Ook bij hervatten wordt een bestaande voortgang zo gecorrigeerd (vervangt de correctie van #425).</summary>
    private void NormaliseerAchteren426()
    {
        var kruis = KruisMotoren();
        foreach (var v in _k.Vondsten.Where(v => v.Via > 0 && !kruis.Contains(v.Adres) && (v.Rechtdoor == StapUitkomst.Kortsluiting || v.Afbuigend == StapUitkomst.Kortsluiting)).ToList())
        {
            string sl = Kennis2.Sleutel(v.Via, v.Melder, v.Richting);
            if (!_k.Relevant.TryGetValue(sl, out var l) || !l.Contains(v.Adres)) continue;
            // bepaalt deze wissel ook de uitgang aan de andere kant van de melder?
            var anders = _k.Stappen.Where(x => !x.Afgeleid && !x.Terug && x.Melder == v.Melder && x.Richting == v.Richting.Om() && x.Uitkomst > 0).ToList();
            var perUitkomst = anders.GroupBy(x => x.Uitkomst).Select(g => g.Select(x => x.Stand.Contains(v.Adres)).Distinct().ToList()).ToList();
            bool bepaaltAndereKant = perUitkomst.Count >= 2 && perUitkomst.All(st => st.Count == 1) && perUitkomst.Select(st => st[0]).Distinct().Count() == 2;
            if (!bepaaltAndereKant) continue;
            int viaAnders = anders.Where(x => x.Via > 0).GroupBy(x => x.Via).OrderByDescending(g => g.Sum(x => x.Aantal)).Select(g => g.Key).FirstOrDefault();
            if (viaAnders <= 0) continue;
            _k.VerwijderRelevant(v.Via, v.Melder, v.Richting, v.Adres);
            _k.MaakRelevant(viaAnders, v.Melder, v.Richting.Om(), v.Adres);
            bool kortAfb = v.Afbuigend == StapUitkomst.Kortsluiting;
            int weg = _k.Stappen.RemoveAll(x => x.Via == v.Via && x.Melder == v.Melder && x.Richting == v.Richting && x.Uitkomst == StapUitkomst.Kortsluiting && x.Stand.Contains(v.Adres) == kortAfb);
            _log.Info($"Wissel {v.Adres} ligt aan de kant van melder {v.Melder} waar de loc vanaf {v.Via} binnenkomt (hij bepaalt ook {v.Melder} {v.Richting.Om().Tekst()}); "
                    + $"vastgelegd bij 'na melder {v.Melder} ({v.Richting.Om().Tekst()})', {weg} verklaarde kortsluiting(en) weggehaald (BUG #426, nog niet getest op de baan).");
        }
    }

    /// <summary>BUG #630: hoort vondst v (één stand nog onbekend) bij een wissel waar twee takken samenkomen? Dat is zo als er bij dezelfde melder en richting
    /// een vondst van dezelfde wissel vanaf een andere melder is, waarbij de stand die hier bekend is kortsluiting gaf en de andere stand naar dezelfde melder leidde.</summary>
    private bool Samenvoeging630(WisselVondst2 v)
    {
        int? bekend = v.Rechtdoor ?? v.Afbuigend;
        if (bekend is not > 0) return false;
        bool rechtdoorBekend = v.Rechtdoor is not null;
        return _k.Vondsten.Any(w => w != v && w.Adres == v.Adres && w.Melder == v.Melder && w.Richting == v.Richting && w.Via > 0 && w.Via != v.Via
            && (rechtdoorBekend ? w.Rechtdoor == StapUitkomst.Kortsluiting && w.Afbuigend == bekend
                                : w.Afbuigend == StapUitkomst.Kortsluiting && w.Rechtdoor == bekend));
    }

    /// <summary>BUG #421: de proefstand voor een 'andersom'-taak: de wissel (en de volgers van de overloopset) in de andere stand dan bij de eerdere rit.</summary>
    private Dictionary<int, bool> AndersomStand(Taak t)
    {
        bool nieuw = !t.A!.Stand.Contains(t.Vondst!.Adres);
        var stand = new Dictionary<int, bool> { [t.Vondst.Adres] = nieuw };
        foreach (var (vo, dv) in Volgers(t.Vondst.Adres, nieuw)) stand[vo] = dv;
        // WAT (BUG #595): bij een wissel die alleen van achteren gevonden is ook de andere wissels die daarvoor afbuigend moesten staan (de stand van de vondst)
        // in de proefstand zetten. WAAROM (kopsporenbaan vuil start 12): wissel 19 ligt achter de afbuigende tak van wissel 20; de proef 25 -> 17 met alleen
        // wissel 19 om kwam bij 31 uit (wissel 20 rechtdoor) en het kopspoor 27-28-20 werd nooit gevonden.
        if (Environment.GetEnvironmentVariable("ZONDER595") != "1" && !(t.Vondst.Rechtdoor > 0 && t.Vondst.Afbuigend > 0))
            foreach (var a in t.Vondst.Stand.Where(a => a != t.Vondst.Adres && !stand.ContainsKey(a)))
            {
                stand[a] = true;
                foreach (var (vo, dv) in Volgers(a, true)) stand.TryAdd(vo, dv);
            }
        return stand;
    }
    internal readonly Dictionary<string, int> _andersomMislukt421 = new();
    /// <summary>BUG #424: adressen die bij de laatste stap van een proef al in de proefstand mogen (alleen tijdens een 'andersom'/'na de kortsluitproef'-rit).</summary>
    private readonly HashSet<int> _vrijNaM424 = new();
    /// <summary>BUG #421: hoe vaak een tegenspraak-taak al begonnen is (de gewone teller wordt bij nieuws leeggemaakt, BUG #394).</summary>
    private readonly Dictionary<string, int> _tegenspraakPogingen421 = new();
    /// <summary>BUG #432: true nadat de loc gezocht moest worden (geen melder bezet); de eerste stap van de volgende rit wordt dan niet vastgelegd.</summary>
    private bool _startOnzeker432;
    /// <summary>BUG #434: true zodra de verkenning vastliep; dan telt 'de loc kwam hier andersom binnen' pas als bekende uitgang als er ook een stap vanuit is.</summary>
    private bool _strengeUitgang434;
    /// <summary>BUG #421: mislukte pogingen per taak over de hele verkenning.</summary>
    private readonly Dictionary<string, int> _mislukTotaal421 = new();

    /// <summary>WAT: alle melders die via bekende stappen (in welke richting of stand dan ook) met melder <paramref name="m"/> verbonden zijn.
    /// WAAROM (BUG #445): een fysiek gescheiden traject is zo te herkennen: er is nooit een stap tussen de twee delen gereden.</summary>
    private HashSet<int> VerbondenMet445(int m)
    {
        var buren = new Dictionary<int, HashSet<int>>();
        void Voeg(int a, int b) { if (a <= 0 || b <= 0 || a == b) return; (buren.TryGetValue(a, out var x) ? x : buren[a] = new()).Add(b); (buren.TryGetValue(b, out var y) ? y : buren[b] = new()).Add(a); }
        foreach (var s in _k.Stappen) { Voeg(s.Melder, s.Uitkomst); Voeg(s.Via, s.Melder); }
        var gezien = new HashSet<int>();
        if (m <= 0) return _k.Melders.ToHashSet();   // plek onbekend: niets uitsluiten (zoals vroeger)
        var rij = new Queue<int>(); rij.Enqueue(m); gezien.Add(m);
        while (rij.Count > 0) foreach (var n in buren.GetValueOrDefault(rij.Dequeue()) ?? new HashSet<int>()) if (gezien.Add(n)) rij.Enqueue(n);
        return gezien;
    }

    // ================================================================ taak: uitweg zoeken (fase 5)

    /// <summary>WAT: na melder m gaf elke stand tot nu toe kortsluiting. Alle andere adressen tegelijk omzetten en het nog eens proberen; lukt het dan,
    /// dan zoekt de tegenspraak-taak uit welk adres de uitweg geeft. WAAROM: één proef laat zien of er überhaupt een uitweg met een ander adres is.</summary>
    /// <summary>BUG #556: is deze kortsluit-waarneming verklaard door een gevonden wissel bij dezelfde melder en richting (in deze stand kortsluiting, in de andere een melder)?</summary>
    private bool KortsluitingVerklaard556(StapWaarneming s)
        => _k.Vondsten.Any(v => v.Melder == s.Melder && v.Richting == s.Richting
            && (s.Stand.Contains(v.Adres) ? v.Afbuigend == StapUitkomst.Kortsluiting && v.Rechtdoor > 0 : v.Rechtdoor == StapUitkomst.Kortsluiting && v.Afbuigend > 0));

    private async Task<bool> DoeUitweg(Taak t)
    {
        var a = t.A!;
        var rel = _k.RelevantInKnoop(t.Melder, t.Richting);
        var stand = rel.ToDictionary(x => x, x => a.Stand.Contains(x));
        // WAT (BUG #556): een al gevonden wissel van deze knoop waarvan bekend is dat één stand hier kortsluiting geeft, krijgt de andere stand (ook wat de
        // kortsluitproef hier aanwees). WAAROM (log 15-12 15:05-15:07): direct nadat wissel 24 na 129 (achteruit) gevonden was (afbuigend = kortsluiting),
        // hield de uitweg-proef de gevonden wissels in de stand van de oude kortsluit-waarneming, dus wissel 24 afbuigend: dezelfde kortsluiting nog eens.
        if (Environment.GetEnvironmentVariable("ZONDER556") != "1")
        {
            foreach (var x in rel)
            {
                var v = _k.Vondsten.FirstOrDefault(w => w.Adres == x && w.Melder == t.Melder && w.Richting == t.Richting);
                if (v is null) continue;
                if (v.Afbuigend == StapUitkomst.Kortsluiting && v.Rechtdoor != StapUitkomst.Kortsluiting) stand[x] = false;
                else if (v.Rechtdoor == StapUitkomst.Kortsluiting && v.Afbuigend != StapUitkomst.Kortsluiting) stand[x] = true;
            }
            foreach (var (x, v) in _k.ProefOplossingenBij(t.Melder, t.Richting)) if (rel.Contains(x)) stand[x] = v;
        }
        var flips = _adressen.Where(x => !rel.Contains(x)).ToHashSet();
        foreach (var x in flips) stand[x] = !a.Stand.Contains(x);
        _log.Stap($"Uitweg na melder {t.Melder}: alle adressen buiten de bekende wissels van die knoop omgezet (behalve wat nodig is om er te komen).");
        // 'zacht': wat de weg ernaartoe nodig heeft (bijv. wissel 5 afbuigend om bij 129 te komen) gaat voor
        var u = await Proef(t.Via, t.Melder, t.Richting, stand, uitweg: true, herstel: new Dictionary<int, bool>(), zacht: flips);
        if (u is null) return false;
        if (u == StapUitkomst.Kortsluiting)
        {
            _log.Vondst($"Na melder {t.Melder} ({t.Richting.Tekst()}, vanaf {t.Via}) is met geen enkel ander adres een uitweg: die kant is (in deze richting) niet berijdbaar.");
            if (!_k.Overgeslagen.Contains(t.Sleutel)) _k.Overgeslagen.Add(t.Sleutel);
            // WAT: onthouden dat hier geen uitweg is, zodat dezelfde taak niet steeds terugkomt. WAAROM (BUG #420, Marco 14-11 15:22: "je bent na 35 minuten nog
            // steeds deze 2 blokken aan het meten"): elke uitweg-taak vond onderweg via de kortsluitproef iets nieuws, en daardoor werd de lijst met
            // overgeslagen taken gewist (#394). Zo kwamen "uitweg na 10" en "uitweg na 4" steeds opnieuw, op de binnenring, terwijl daar echt geen uitweg is.
            // BUG #428: niet als de kortsluitproef hier een oplossing aanwees (log 25-11 08:59: "na melder 24 (achteruit) is met geen enkel ander adres een uitweg",
            // terwijl wissel 9 rechtdoor en motor 13 afbuigend de kortsluiting ophieven; daarna stopte de verkenning met 2 melders)
            // BUG #446: wel als er vanuit deze melder in deze richting al een doorgang bekend is (log 16:49: uitweg na 4 achteruit, terwijl wissel 9 afbuigend
            // naar 129 al bekend was); anders kwam de taak na elk nieuwtje terug en reed hij steeds dezelfde kortsluiting.
            bool doorgang446 = _k.Stappen.Any(s => s.Melder == t.Melder && s.Richting == t.Richting && s.Uitkomst > 0);
            if (ProefOplossingen428(t.Melder, t.Richting).Count == 0 || (doorgang446 && Environment.GetEnvironmentVariable("ZONDER446B") != "1")) _k.GeenUitweg.Add(t.Sleutel);
        }
        // WAT (BUG #638): is er wél een uitweg gevonden, dan is deze taak ook klaar en komt hij niet terug (de oude kortsluit-waarneming blijft staan, dus
        // anders werd dezelfde taak steeds opnieuw gemaakt). WAAROM (controle Marco 23-12 09:08-09:17+): "een uitweg zoeken na melder 8 (vooruit)" gaf elke
        // keer melder 15 en begon 33 s later opnieuw (een lus van tientallen keren).
        else if (Environment.GetEnvironmentVariable("ZONDER638") != "1") _k.GeenUitweg.Add(t.Sleutel);
        return true;
    }

    // ================================================================ taak: blok bepalen

    private async Task<bool> DoeBlok(Taak t)
    {
        if (!await VoerPlanUit(t.Plan!)) return false;
        await BlokProefAlsNodig();
        if (_k.Blokken.ContainsKey(t.Melder)) return true;
        // WAT (BUG #565): lukte de blokproef voor deze melder al eerder niet (meestal: de loc kan er niet netjes alleen op gezet worden, de sectie is te kort),
        // dan het blok volgens de vaste TM-H-indeling (#562) overnemen in plaats van het steeds opnieuw te proberen. Het staat in het log als voorspeld.
        // WAAROM (log 16-12 09:32-09:35): drie keer achter elkaar "het Dinamo-blok van melder 388 bepalen": telkens schoot de loc door naar 655, parkeerde
        // terug naar 395 en begon opnieuw.
        _blokMislukt565[t.Melder] = _blokMislukt565.GetValueOrDefault(t.Melder) + 1;
        if (_blokMislukt565[t.Melder] >= 2 && Environment.GetEnvironmentVariable("ZONDER565") != "1"
            && Kennis2.VoorspelBlok562(t.Melder) is int vb && vb > 0 && AlleBlokken().Contains(vb))
        {
            _k.Blokken[t.Melder] = vb;
            _log.Vondst($"Melder {t.Melder}: de blokproef lukte twee keer niet (de loc staat er niet netjes alleen op). Volgens de vaste indeling van de TM-H hoort hij bij Dinamo-blok {vb}; dat wordt overgenomen (voorspeld, BUG #565, nog niet getest op de baan).");
            return true;
        }
        return false;
    }

    /// <summary>BUG #565: hoe vaak de blokproef per melder niet lukte.</summary>
    private readonly Dictionary<int, int> _blokMislukt565 = new();

    // ================================================================ afronden (fase 7)

    /// <summary>WAT: de baankaart opbouwen en controleren of alles af is. WAAROM: zelfde kaart als module 1, dus rapport en schema's werken direct.</summary>
    private void Afronden()
    {
        _fase = "Afronden";
        // WAT (BUG #567): melders waarvan het Dinamo-blok aan het eind nog niet met een blokproef bepaald is (meestal omdat de loc er niet heen kon), krijgen het
        // blok volgens de vaste indeling van de TM-H (#562). Ze staan als 'voorspeld' in het logboek en als waarschuwing in de kaart en het rapport.
        // WAAROM (Marco 16-12 12:24: "dit is weer zonde van mijn tijd om uit te zoeken waar die blokken fysiek zitten"): van 12 melders stond aan het eind
        // "Dinamo-blok niet bepaald". De indeling klopte met alle 30 blokproeven van de Miniworld-baan en 26 van de 28 op deze baan; voor melder 4, 8, 15 en
        // 16 gaf ook module 1 op 15-12 precies het voorspelde blok.
        if (_hw.LocCommandoVereistBlok && Environment.GetEnvironmentVariable("ZONDER567") != "1")
        {
            var voorspeld567 = new List<string>();
            foreach (var m in _k.Melders.Where(m => !_k.Blokken.ContainsKey(m)).OrderBy(x => x).ToList())
            {
                int vb = Kennis2.VoorspelBlok562(m);
                if (vb <= 0 || !AlleBlokken().Contains(vb)) continue;
                _k.Blokken[m] = vb;
                if (!_k.VoorspeldeBlokken567.Contains(m)) _k.VoorspeldeBlokken567.Add(m);
                voorspeld567.Add($"{m} -> blok {vb}");
            }
            if (voorspeld567.Count > 0)
            {
                _log.Vondst($"Dinamo-blok voorspeld uit de indeling van de TM-H (nog niet met een blokproef bevestigd): {string.Join(", ", voorspeld567)} (BUG #567, nog niet getest op de baan).");
                var w567 = $"Dinamo-blok voorspeld (geen blokproef, de loc kwam er niet): melder {string.Join(", ", _k.VoorspeldeBlokken567.OrderBy(x => x).Select(x => $"{x} -> blok {_k.Blokken[x]}"))}.";
                _status.Kaart.Waarschuwingen.RemoveAll(x => x.StartsWith("Dinamo-blok voorspeld"));
                _status.Kaart.Waarschuwingen.Add(w567);
            }
        }
        ProjecteerKaart();
        var k = _status.Kaart;
        var zonderBlok = _hw.LocCommandoVereistBlok ? k.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer).OrderBy(x => x).ToList() : new List<int>();
        // BUG #404: ook niet voltooid als er (na de herkansing) meer dan 2 taken overgeslagen zijn (09:20:48: 8 taken binnen een halve seconde twee keer mislukt en
        // overgeslagen, toch "voltooid"). Eén of twee overgeslagen taken komen ook in een complete verkenning voor (bijv. een uitweg na een kortsluiting die er echt
        // niet is); die staan als open punt in het rapport.
        // BUG #421 (simulatie start 25 'streng': 'voltooid' met 17 van de 23 melders): een overgeslagen verkenningstaak betekent dat er achter een melder
        // nog onbekende baan ligt; dan is de verkenning nooit af.
        var onverkend421 = _k.Overgeslagen.Where(x => x.StartsWith("V|")).ToList();
        // WAT (BUG #684): ook een verkenningstaak die nog open staat (niet gedaan, niet overgeslagen) betekent onbekende baan. WAAROM (simulatie stroomloos
        // hartstuk, start 25): na de vraag van #675 werden alle overgeslagen taken weer opengezet; konden ze daarna niet gepland worden, dan stond er niets meer
        // in 'Overgeslagen' en meldde de verkenning 'voltooid' met 16 van de 23 melders.
        if (Environment.GetEnvironmentVariable("ZONDER684") != "1")
            foreach (var t684 in Kandidaten(Soort.Verken)) if (!onverkend421.Contains(t684.Sleutel)) onverkend421.Add(t684.Sleutel);
        // BUG #424 (Marco 18-11 10:03 "waarom stop je dan als je dat al weet?"): overgeslagen extra controles ('andersom', 'na de kortsluitproef') tellen niet
        // mee; die voegen alleen een bevestiging toe aan een al bekende wissel.
        int overgeslagen424 = _k.Overgeslagen.Count(x => !x.StartsWith("N|") && !x.StartsWith("A|"));
        // BUG #426: een onbekende tak achter een wissel (P-taak) die niet gereden kon worden: dan is de verkenning niet af
        var onbekendeTak426 = _k.Vondsten.Where(v => !KruisMotoren().Contains(v.Adres) && ((v.Rechtdoor > 0 && v.Afbuigend == StapUitkomst.Kortsluiting) || (v.Afbuigend > 0 && v.Rechtdoor == StapUitkomst.Kortsluiting))
            && !_k.Stappen.Any(x => !x.Afgeleid && x.Melder == (v.Afbuigend > 0 ? v.Afbuigend : v.Rechtdoor) && x.Richting == v.Richting.Om() && x.Stand.Contains(v.Adres) != (v.Afbuigend > 0))
            && !_k.Vondsten.Any(w => w.Adres == v.Adres && w.Rechtdoor > 0 && w.Afbuigend > 0)).Select(v => v.Adres).Distinct().ToList();
        // WAT (BUG #590): een gevonden wissel waarvan één tak nog "nog niet gereden" is, betekent dat daar nog onbekende baan kan liggen: dan is de verkenning
        // niet af. WAAROM (simulatie kopsporen, vuil spoor, start 12): wissel 7 "afbuigend: nog niet gereden" en toch 'voltooid', terwijl het kopspoor
        // 416-408 daarachter nooit gevonden was.
        var halveWissel590 = Environment.GetEnvironmentVariable("ZONDER590A") == "1" ? new List<int>()
            : _k.Vondsten.Where(v => (v.Rechtdoor is null || v.Afbuigend is null) && !KruisMotoren().Contains(v.Adres)
                && v.Rechtdoor != v.Afbuigend
                // (niet als dezelfde ingang de tak al heeft, of als de wissel ergens als splitsing met twee melders bekend is: dan zijn beide takken bekend en is
                // de halve vondst een ruisvondst; simulatie kopsporen vuil start 17: 22/22 melders en toch 'niet af' door "7 na melder 26")
                && !_k.Vondsten.Any(w => w.Adres == v.Adres && w.Melder == v.Melder && w.Richting == v.Richting && w.Rechtdoor is not null && w.Afbuigend is not null)
                && !_k.Vondsten.Any(w => w.Adres == v.Adres && w.Rechtdoor > 0 && w.Afbuigend > 0 && w.Rechtdoor != w.Afbuigend)
                // (ook niet als dezelfde wissel al vlak ervoor gevonden is, op de overgang via -> melder van deze vondst: een wissel ligt maar op één plek, dus is
                // dit hetzelfde wisselgebied en een ruisvondst; simulatie kopsporen vuil start 12: "1 na 15 vanaf 4" naast "1 na 4: rechtdoor 15")
                && !_k.Vondsten.Any(w => w != v && w.Adres == v.Adres && w.Richting == v.Richting && w.Melder == v.Via && (w.Rechtdoor == v.Melder || w.Afbuigend == v.Melder)))
                .Select(v => v.Adres).Distinct().ToList();
        if (Environment.GetEnvironmentVariable("DEBUG590") == "1") foreach (var dv in _k.Vondsten) _log.Info($"DEBUG590 {dv.Adres} via {dv.Via} m {dv.Melder} {dv.Richting} rd {dv.Rechtdoor} af {dv.Afbuigend}");
        if (halveWissel590.Count > 0) _log.Waarschuwing($"Van wissel {string.Join(", ", halveWissel590)} is een tak nog niet gereden: de verkenning is nog niet af (BUG #590).");
        // WAT (BUG #663): staan er nog tegenstrijdige waarnemingen open (na dezelfde melder in dezelfde richting twee uitkomsten, nog niet uitgezocht), dan ligt
        // daar een wissel die nog niet gevonden is: dan is de verkenning niet af. WAAROM (voorbeeldbaan Timesaver, start 21): "21 -> 22" en (met alle adressen
        // om) "21 -> 25" bleven open omdat de uitzoekrit niet te plannen was, en toch stond er 'voltooid' met 0 van de 4 wissels.
        var open663 = Environment.GetEnvironmentVariable("ZONDER663") == "1" ? new List<string>() : Kandidaten(Soort.Tegenspraak).Where(t => !_k.Overgeslagen.Contains(t.Sleutel)).Select(t => t.Omschrijving).ToList();
        // (overgeslagen tegenspraak telt niet mee, zoals vóór #663: meetellen gaf in de simulatie 4 complete kaarten 'NIET af' door ruis bij de kruiswissel)
        // ook bij een melder vlak na een stootjuk (via 0, maar één ingang): die worden (nog) niet als taak uitgezocht, maar betekenen wel een onbekende wissel
        if (Environment.GetEnvironmentVariable("ZONDER663") != "1")
            foreach (var g in _k.Stappen.Where(x => !x.Afgeleid && x.Via == 0 && x.Uitkomst > 0).GroupBy(x => (x.Melder, x.Richting)))
                if (g.Select(x => x.Uitkomst).Distinct().Count() >= 2 && _k.Stappen.Any(x => x.Melder == g.Key.Melder && x.Richting == g.Key.Richting.Om() && x.Uitkomst == StapUitkomst.Doodlopend)
                    && !_k.Vondsten.Any(v => v.Melder == g.Key.Melder && v.Richting == g.Key.Richting))
                    open663.Add($"na melder {g.Key.Melder} ({g.Key.Richting.Tekst()}, vlak na een stootjuk): {string.Join(" of ", g.Select(x => StapUitkomst.Tekst(x.Uitkomst)).Distinct())}");
        if (open663.Count > 0) _log.Waarschuwing($"De verkenning is nog NIET af: {open663.Count} tegenstrijdige waarneming(en) niet uitgezocht ({string.Join("; ", open663.Take(3))}) (BUG #663, nog niet getest op de baan).");
        k.Voltooid = zonderBlok.Count == 0 && _locKwijt402 is null && _onbereikbaar == 0 && overgeslagen424 <= 2 && onverkend421.Count == 0 && halveWissel590.Count == 0
            && _k.Definitief592.Count == 0   // BUG #592: een stuk waar de loc steeds kwijtraakte is niet verkend
            && open663.Count == 0;
        // (een niet gereden onbekende tak houdt 'voltooid' niet tegen: in de simulatie bleek die vaak geen nieuwe tak te hebben; alleen een melding)
        if (onbekendeTak426.Count > 0) _log.Info($"Achter wissel {string.Join(", ", onbekendeTak426)} is de stand vanaf de andere kant nog niet gereden (BUG #426).");
        // WAT (BUG #456): een Engelse wissel heeft aan elke kant twee poten. Is van de kruiswisselmelder aan de ene kant maar één buur bekend en aan de andere kant
        // twee, dan is er een poot nooit gereden: dat komt als waarschuwing in de kaart en het rapport.
        // WAAROM (kaart Marco 29-11 18:43, 'voltooid'): de poot 24 <-> 8 (motor 13 afbuigend + wissel 14 afbuigend) ontbrak; daardoor kwam er in Modeltreinbesturing ook
        // geen relatie en wisselstraat 8 <-> 4. Het houdt 'voltooid' (nog) niet tegen: de verkenner kan die poot nog niet zelf vinden (zie Kandidaten, MET456).
        foreach (var km in k.KruisMidden.Count == 1 ? k.KruisMidden : new List<int>())   // alleen als de kaart de kruiswissel eenduidig kent
        {
            int v456 = _k.KantBuren(km, Richting.Vooruit).Count, a456 = _k.KantBuren(km, Richting.Achteruit).Count;
            if (Math.Max(v456, a456) < 2 || v456 == a456) continue;
            var w456 = $"Kruiswissel bij melder {km}: aan de ene kant {Math.Max(v456, a456)} poten bekend, aan de andere kant maar {Math.Min(v456, a456)}. Een poot is waarschijnlijk nooit gereden (BUG #456); de wisselstraten door de kruiswissel zijn dan niet compleet.";
            if (!k.Waarschuwingen.Contains(w456)) k.Waarschuwingen.Add(w456);
            _log.Waarschuwing(w456);
        }
        if (onverkend421.Count > 0) _log.Waarschuwing($"De verkenning is nog NIET af: achter melder {string.Join(", ", onverkend421.Select(x => x.Split('|')[1]))} is nog niet verkend (BUG #421).");
        if (overgeslagen424 > 2) _log.Waarschuwing($"De verkenning is nog NIET af: {overgeslagen424} taken zijn overgeslagen (BUG #404).");
        // BUG #402: niet voltooid als de loc kwijt is of als er nog taken zijn die niet te plannen waren
        if (_locKwijt402 is not null && !k.Waarschuwingen.Contains(_locKwijt402)) k.Waarschuwingen.Add(_locKwijt402);
        if (_onbereikbaar > 0)
        {
            var w402 = $"De verkenning is nog NIET af: {_onbereikbaar} taak/taken konden vanaf melder {_k.LocMelder} niet gepland worden (BUG #402).";
            if (!k.Waarschuwingen.Contains(w402)) k.Waarschuwingen.Add(w402);
            _log.Waarschuwing(w402);
        }
        if (zonderBlok.Count > 0)
        {
            var w = $"De verkenning is nog NIET af: van melder {string.Join(", ", zonderBlok)} is het Dinamo-blok niet bepaald.";
            if (!k.Waarschuwingen.Contains(w)) k.Waarschuwingen.Add(w);
            _log.Waarschuwing(w);
        }
        foreach (var a in _adressen.Where(a => !_k.IsGevonden(a)))
        {
            var open = _k.GerichteOvergangen.Where(p => !_k.IsGetest(a, p.Van, p.Naar)).Select(p => $"{p.Van}>{p.Naar}").ToList();
            if (open.Count > 0) _log.Info($"Adres {a}: nog niet getest op {string.Join(", ", open)}.");
        }
        foreach (var s in _k.Overgeslagen)
        {
            var w = $"Module 2: taak overgeslagen: {LeesbareTaak425(s)}.";   // BUG #425: leesbaar in plaats van de interne sleutel
            if (!k.Waarschuwingen.Contains(w)) k.Waarschuwingen.Add(w);
        }
        _fase = k.Voltooid ? "Voltooid" : "Gestopt (tussenstand)";
        _bezig = "";
        _log.Vondst($"Resultaat module 2: {k.Melders.Count} melders, {k.Wissels.Count(w => w.Waarnemingen.Count > 0)} wissels, {k.Kopsporen.Count} doodlopende einden, " +
                    $"{k.AdressenZonderEffect.Count} adressen zonder effect, {_k.Ritten} ritten, {_k.Kortsluitingen} kortsluitingen.");
    }

    /// <summary>BUG #384: laatste keer dat de kaart tijdens een rit bewaard is (hoogstens elke 5 s).</summary>
    private DateTime _laatsteLiveBewaard = DateTime.MinValue;

    private void BewaarNu()
    {
        try { ProjecteerKaart(); } catch (Exception ex) { _log.Waarschuwing($"Kaart bijwerken mislukte: {ex.Message}"); }
        _status.Kaart.Bijgewerkt = _klok.Nu;
        _status.Module2 = _k;
        _status.Module = 2;
        try { Bewaren?.Invoke(_status); }
        catch (Exception ex) { _log.Waarschuwing($"Voortgang bewaren mislukte: {ex.Message}"); }
        SchrijfLive667();   // BUG #667
        BewaarErvaring668();   // BUG #668
        MeldVoortgang();
    }

    private void MeldVoortgang()
    {
        int teTesten = _adressen.Count(a => !_k.IsGevonden(a));
        VoortgangGewijzigd?.Invoke(new VerkenVoortgang(_gepauzeerd ? "Gepauzeerd" : _fase, _bezig, _k.Ritten, 0,
            _k.Melders.Count(), _adressen.Count(a => _k.IsGevonden(a)), teTesten, _k.Kortsluitingen,
            // BUG #589 (Marco 17-12: "het aantal kopsporen/stootjukken bovenin tellen"): elk einde (melder + richting) waar echt doodlopend is gezien
            _k.Stappen.Where(x => x.Uitkomst == StapUitkomst.Doodlopend && !x.Afgeleid && !_k.Spookmelders.Contains(x.Melder)).Select(x => (x.Melder, x.Richting)).Distinct().Count()));
    }
}

/// <summary>Een route kon niet gepland worden (geen veilige plek om een wissel om te zetten, of geen bekende weg).</summary>
public class PlanFout : Exception { public PlanFout(string m) : base(m) { } }
