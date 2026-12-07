using System.Windows.Threading;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  MEETRIT "SECTIELENGTES METEN" (BUG #505, Marco 7-12 16:37: "om de sectielengtes te meten de loc op 1 vaste snelheid in 1 richting laten
//  doorrijden tot je alle secties van het (deel)traject hebt gemeten")
//
//  WAT: één geijkte loc rijdt op één vaste stap, altijd in dezelfde rijrichting, zonder te stoppen door de blokken. De routekeuze komt uit
//  MeetritPlanner505 (nooit keren, voorkeur voor ongemeten secties). Bij elk nieuw blok worden de wissels naar het volgende blok gezet; is dat volgende
//  blok een wisselblok (alleen wissels, zoals blok 9, #502), dan meteen ook de wissels erna, zodat er nooit een wissel onder de loc omgaat.
//  Elke overgang van melder A naar de aangrenzende melder B geeft lengte A = snelheid (stappentabel) x tijd; die gaat naar SectielengteLeerder
//  (na 3 metingen die goed overeenkomen wordt de lengte ingevuld; een door Marco ingevulde lengte wordt nooit overschreven).
//  Stopt vanzelf: alles gemeten, geen vervolgblok, 30 s geen melder, 30 minuten verstreken, noodstop/kortsluiting, of de gebruiker stopt.
//  WAAROM: bij gewoon automatisch rijden remt en stopt de loc in elk blok; daardoor werden maar weinig secties op constante snelheid gemeten (#469).
//  De meetrit is GEEN gewone rit (geen RijdendeTrein): MainWindow stuurt de melders tijdens de meetrit rechtstreeks hierheen (geen spookmeldingen).
// =====================================================================================================================
public partial class TreinrouteWindow
{
    private sealed class Meetrit505Staat
    {
        public required Trein Loc;
        public required int Stap;
        public required bool Vooruit;
        public required double CmPerSeconde;
        public required MeetritPlanner505 Planner;
        public required Blok Start;
        public Blok Huidig = null!;
        public Blok? Vorig;
        public Blok? Volgend;
        public Blok? VolgendNa;          // alleen als 'Volgend' een wisselblok is: het blok erna (wissels al gezet)
        public int? LaatsteMelder;
        public DateTime LaatsteMelderTijd = DateTime.Now;
        public DateTime ConstantSinds = DateTime.MaxValue;   // vanaf hier rijdt de loc op de vaste stap (na het optrekken)
        public DateTime Begin = DateTime.Now;
        public readonly List<int> RecenteMelders = new();
        public int Metingen;
        public readonly Dictionary<int, double> Voor = new();   // lengte per melder bij het begin (voor de samenvatting)
        public DispatcherTimer? Bewaking;
        public bool Rijdt;
        public string? StopNaWisselblok;   // stoppen zodra de loc het wisselblok uit is (nooit stilstaan op wissels)
    }

    private Meetrit505Staat? _meetrit505;

    /// <summary>BUG #505: true zolang er een meetrit loopt. MainWindow stuurt de melders dan naar <see cref="Meetrit505Melder"/>.</summary>
    public bool Meetrit505Actief => _meetrit505 != null;

    /// <summary>BUG #505: wordt aangeroepen als de meetrit klaar is (met een samenvatting voor de gebruiker).</summary>
    public event Action<string>? Meetrit505Klaar;

    private const double Meetrit505AanloopSeconden = 3.0;     // optrekken (decoder CV3) + marge: daarna pas meten
    private const double Meetrit505GeenMelderSeconden = 30.0;
    private const double Meetrit505MaxMinuten = 30.0;

    /// <summary>
    /// WAT (BUG #505): start de meetrit. Geeft null als hij gestart is, anders de reden waarom niet (voor een melding aan de gebruiker).
    /// </summary>
    public string? StartMeetrit505(Trein loc, Blok startblok, int stap, bool vooruit)
    {
        if (_meetrit505 != null) return "Er loopt al een meetrit.";
        if (_actieveTreinen.Count > 0) return "Er rijden nog treinen. Stop eerst alle ritten; tijdens de meetrit mag alleen de meetloc rijden.";
        if (loc.DecoderAdres <= 0) return $"'{loc.Omschrijving}' heeft geen decoderadres.";
        double v = Remplanner.CmPerSeconde(loc.Stappentabel, loc.StappentabelSchaal, stap);
        if (!loc.GebruikGeijkteSnelheid || v <= 0) return $"'{loc.Omschrijving}' is niet geijkt (of stap {stap} heeft geen snelheid in de stappentabel). Ijk de loc eerst.";
        var planner = new MeetritPlanner505(_blokBeheerder, vooruit, (vorig, huidig, kandidaat) =>
            !_blokBeheerder.IsGeblokkeerdVoorRit(kandidaat) && PadIsFysiekHaalbaar(huidig, kandidaat) && !WisselBotstMetHeenweg505(vorig, huidig, kandidaat));
        var volgend = planner.KiesVolgend(null, startblok);
        if (volgend is null) return $"Vanuit blok {startblok.Nummer} is er in deze rijrichting ({(vooruit ? "vooruit" : "achteruit")}) geen blok om naartoe te rijden zonder te keren. Kies de andere rijrichting.";
        var bereikbaar = planner.Bereikbaar(startblok);
        int teMeten = bereikbaar.Sum(MeetritPlanner505.Tekort);
        if (teMeten == 0) return $"Alle secties van de blokken die in deze richting bereikbaar zijn ({string.Join(", ", bereikbaar.OrderBy(b => b.Nummer).Select(b => b.Nummer))}) hebben al een lengte.";

        var s = new Meetrit505Staat { Loc = loc, Stap = stap, Vooruit = vooruit, CmPerSeconde = v, Planner = planner, Start = startblok, Huidig = startblok };
        foreach (var m in bereikbaar.SelectMany(b => b.Bezetmeldpunten)) s.Voor[m.MeldernNummer] = m.LengteCm;
        _meetrit505 = s;
        planner.Bezocht(startblok);
        Log($"=== MEETRIT sectielengtes gestart: '{loc.Omschrijving}' vanaf blok {startblok.Nummer}, stap {stap} ({v:0.0} cm/s), {(vooruit ? "vooruit" : "achteruit")}; " +
            $"bereikbare blokken {string.Join(", ", bereikbaar.OrderBy(b => b.Nummer).Select(b => b.Nummer))}, nog {teMeten} sectie(s) te meten (BUG #505, nog niet getest op de baan) ===");
        ZetVolgendeVoor505(s, volgend, eersteStap: true);

        // eerst wachten tot de wissels klaar zijn (hoogstens 90 s, zoals #499/#504), daarna rijden
        var start = DateTime.Now;
        var wacht = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        wacht.Tick += (_, _) =>
        {
            if (_meetrit505 != s) { wacht.Stop(); return; }
            if (_hardwareBeheerder.WisselsNogBezig && (DateTime.Now - start).TotalSeconds < 90) return;
            wacht.Stop();
            StuurSnelheid505(s, s.Stap);
            s.Rijdt = true;
            s.ConstantSinds = DateTime.Now.AddSeconds(Meetrit505AanloopSeconden);
            s.LaatsteMelderTijd = DateTime.Now;
            s.Bewaking = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            s.Bewaking.Tick += (_, _) => Bewaak505(s);
            s.Bewaking.Start();
        };
        wacht.Start();
        return null;
    }

    /// <summary>BUG #505: de meetrit stoppen (loc op 0 op alle blokken), met de reden in het log en een samenvatting.</summary>
    public void StopMeetrit505(string reden, bool locAlGestopt = false)
    {
        if (_meetrit505 is not Meetrit505Staat s) return;
        _meetrit505 = null;
        s.Bewaking?.Stop();
        if (!locAlGestopt) StuurSnelheid505(s, 0);
        foreach (var b in new[] { s.Volgend, s.VolgendNa })
            if (b != null && _blokBeheerder.IsGereserveerd(b)) _blokBeheerder.ZetGereserveerd(b, false);
        s.Loc.LaatsteRichtingVooruit = s.Vooruit;
        s.Loc.LaatsteRichtingBlokNummer = s.Huidig.Nummer;
        var nieuw = s.Voor.Where(kv => VindMeldpunt505(kv.Key) is Bezetmeldpunt m && m.LengteCm > 0 && Math.Abs(m.LengteCm - kv.Value) >= 1)
            .Select(kv => $"melder {kv.Key}: {VindMeldpunt505(kv.Key)!.LengteCm:0} cm").ToList();
        var open = s.Voor.Keys.Where(k => VindMeldpunt505(k) is Bezetmeldpunt m && !MeetritPlanner505.SectieKlaar(m)).OrderBy(k => k).ToList();
        string samenvatting = $"Meetrit gestopt: {reden}\n\n{s.Metingen} metingen in {(DateTime.Now - s.Begin).TotalMinutes:0.0} minuten. De loc staat in blok {s.Huidig.Nummer}." +
            (nieuw.Count > 0 ? $"\n\nIngevuld: {string.Join(", ", nieuw)}." : "\n\nGeen nieuwe lengtes ingevuld.") +
            (open.Count > 0 ? $"\nNog niet gemeten: melder {string.Join(", ", open)}." : "");
        Log($"=== MEETRIT gestopt: {reden}. {samenvatting.Replace("\n", " ")} (BUG #505) ===");
        Meetrit505Klaar?.Invoke(samenvatting);
    }

    /// <summary>
    /// WAT (BUG #505): een melder van de hardware tijdens de meetrit. Bezet: meten (als de vorige melder de aangrenzende sectie was en de loc al op de
    /// vaste stap reed) en, als de melder bij het volgende blok hoort, dat blok inrijden en het blok daarna kiezen. Vrij: niets.
    /// </summary>
    public void Meetrit505Melder(int melder, bool bezet)
    {
        if (_meetrit505 is not Meetrit505Staat s || !bezet || !s.Rijdt) return;
        var nu = DateTime.Now;
        // stuiteren van een melder die de loc net al gehad heeft: negeren
        if (s.RecenteMelders.Contains(melder)) return;

        bool InBlok(Blok? b) => b != null && b.Bezetmeldpunten.Any(m => m.MeldernNummer == melder);
        // een melder van het blok dat de loc net verlaten heeft (de achterkant, of stuiteren): niets mee doen
        if (InBlok(s.Vorig) && !InBlok(s.Huidig) && !InBlok(s.Volgend) && !InBlok(s.VolgendNa)) return;
        bool verwacht = InBlok(s.Huidig) || InBlok(s.Volgend) || InBlok(s.VolgendNa);
        if (!verwacht)
        {
            StopMeetrit505($"melder {melder} meldde zich, maar die hoort niet bij blok {s.Huidig.Nummer} of het volgende blok {s.Volgend?.Nummer}. Controleer waar de loc is");
            return;
        }

        // meten: lengte van de vorige sectie = snelheid x tijd
        if (s.LaatsteMelder is int vorige && Aangrenzend469(vorige, melder) && s.LaatsteMelderTijd >= s.ConstantSinds && VindMeldpunt505(vorige) is Bezetmeldpunt punt)
        {
            double dt = (nu - s.LaatsteMelderTijd).TotalSeconds;
            double lengte = s.CmPerSeconde * dt;
            s.Metingen++;
            Log($"[Meetrit] Sectie melder {vorige} -> {melder}: {dt:0.00} s x {s.CmPerSeconde:0.0} cm/s = {lengte:0} cm (BUG #505).");
            if (SectielengteLeerder.Verwerk(punt, lengte) is string melding) Log($"[Meetrit] {melding}");
        }
        s.LaatsteMelder = melder;
        s.LaatsteMelderTijd = nu;
        s.RecenteMelders.Add(melder);
        while (s.RecenteMelders.Count > 3) s.RecenteMelders.RemoveAt(0);

        // een nieuw blok ingereden? (een gedeelde melder van het huidige blok telt niet als nieuw blok)
        Blok? nieuw = InBlok(s.Volgend) && !InBlok(s.Huidig) ? s.Volgend
                    : InBlok(s.VolgendNa) && !InBlok(s.Huidig) && !InBlok(s.Volgend) ? s.VolgendNa : null;
        if (nieuw is null) return;
        if (nieuw == s.VolgendNa && s.Volgend is Blok overgeslagen)
        {
            // het wisselblok werd niet gemeld (gemiste melder): gewoon doorschuiven
            Log($"[Meetrit] Blok {overgeslagen.Nummer} gaf geen melding; de loc is al in blok {nieuw.Nummer} (BUG #505).");
            BlokIngereden505(s, overgeslagen);
        }
        BlokIngereden505(s, nieuw);
    }

    /// <summary>BUG #505: de loc is blok 'nieuw' ingereden: locpositie bijwerken, klaar-controle, en het blok daarna kiezen en de wissels zetten.</summary>
    private void BlokIngereden505(Meetrit505Staat s, Blok nieuw)
    {
        if (_blokBeheerder.IsGereserveerd(nieuw)) _blokBeheerder.ZetGereserveerd(nieuw, false);
        if (_blokBeheerder.LocOpBlok(s.Huidig) == s.Loc) _blokBeheerder.VerwijderLoc(s.Huidig);
        _blokBeheerder.PlaatsLoc(nieuw, s.Loc);
        s.Vorig = s.Huidig;
        s.Huidig = nieuw;
        s.Planner.Bezocht(nieuw);
        Blok? vooraf = s.VolgendNa;
        s.Volgend = null;
        s.VolgendNa = null;

        string? stopReden = s.StopNaWisselblok;
        if (stopReden is null && s.Planner.AllesGemeten(s.Start))
            stopReden = "alle secties van de bereikbare blokken zijn gemeten";
        if (stopReden is null && (DateTime.Now - s.Begin).TotalMinutes > Meetrit505MaxMinuten)
            stopReden = $"de meetrit duurde langer dan {Meetrit505MaxMinuten:0} minuten";
        if (stopReden != null && KortBlok505(nieuw) && vooraf != null && s.StopNaWisselblok is null)
            s.StopNaWisselblok = stopReden;   // niet op de wissels stilstaan: eerst het wisselblok uit
        else if (stopReden != null)
        {
            StopMeetrit505($"{stopReden} (de loc stopt in blok {nieuw.Nummer})");
            return;
        }
        if (vooraf != null)
        {
            // het wisselblok is ingereden; het blok erna was al gekozen en de wissels staan al goed
            s.Volgend = vooraf;
            if (!_blokBeheerder.IsGereserveerd(vooraf)) _blokBeheerder.ZetGereserveerd(vooraf, true);
            if (KortBlok505(vooraf)) ZetVolgendeVoor505(s, vooraf, eersteStap: false, alleenNa: true);
            return;
        }
        var volgend = s.Planner.KiesVolgend(s.Vorig, nieuw);
        if (volgend is null)
        {
            StopMeetrit505($"vanuit blok {nieuw.Nummer} is er geen vrij blok meer in deze rijrichting (zonder keren)");
            return;
        }
        ZetVolgendeVoor505(s, volgend, eersteStap: false);
    }

    /// <summary>BUG #505: 'volgend' wordt het volgende blok: reserveren en de wissels zetten. Is het een wisselblok, dan meteen ook het blok erna
    /// kiezen en die wissels zetten (de loc mag niet op het wisselblok staan als die omgaan, #502).</summary>
    private void ZetVolgendeVoor505(Meetrit505Staat s, Blok volgend, bool eersteStap, bool alleenNa = false)
    {
        if (!alleenNa)
        {
            s.Volgend = volgend;
            _blokBeheerder.ZetGereserveerd(volgend, true);
            int n = ZetWisselsTussenBlokken(s.Huidig, volgend, forceer: eersteStap, via: s.Vorig, locOpVan: true);
            Log($"[Meetrit] Volgende blok: {s.Huidig.Nummer} -> {volgend.Nummer} ({n} wisselcommando('s)) (BUG #505).");
        }
        if (!KortBlok505(volgend)) return;
        var na = s.Planner.KiesVolgend(s.Huidig, volgend);
        if (na is null) return;   // geen uitgang: bij het inrijden van het wisselblok stopt de meetrit
        s.VolgendNa = na;
        _blokBeheerder.ZetGereserveerd(na, true);
        int n2 = ZetWisselsTussenBlokken(volgend, na, via: s.Huidig);
        Log($"[Meetrit] Wissel-/kruiswisselblok {volgend.Nummer}: wissels alvast gezet voor {s.Huidig.Nummer} -> {volgend.Nummer} -> {na.Nummer} ({n2} commando('s)) (BUG #505/#502).");
    }

    /// <summary>BUG #505: elke seconde: te lang geen melder? Dan stoppen (de loc is ergens blijven staan of een melder werkt niet).</summary>
    private void Bewaak505(Meetrit505Staat s)
    {
        if (_meetrit505 != s) { s.Bewaking?.Stop(); return; }
        if ((DateTime.Now - s.LaatsteMelderTijd).TotalSeconds > Meetrit505GeenMelderSeconden)
            StopMeetrit505($"al {Meetrit505GeenMelderSeconden:0} s geen enkele melder (laatste: {s.LaatsteMelder?.ToString() ?? "geen"}); de loc staat mogelijk stil of een melder werkt niet");
    }

    /// <summary>BUG #505: de vaste stap (of 0) naar de loc op ALLE blokken en kruiswissel-rijstroomadressen: er rijdt maar één loc, dus nergens een gat
    /// in de rijstroom bij een blokovergang.</summary>
    private void StuurSnelheid505(Meetrit505Staat s, int stap)
    {
        bool vooruitHw = s.Loc.OmgekeerdeRijrichting ? !s.Vooruit : s.Vooruit;
        _hardwareBeheerder.VerwijderWachtendeSnelheidscommandosVoor(s.Loc.DecoderAdres);
        foreach (var b in _blokBeheerder.Blokken)
            _hardwareBeheerder.StuurLocSnelheidCommando(s.Loc.DecoderAdres, stap, vooruitHw, b.Nummer, s.Loc.DecoderStappen);
        foreach (int k in AlleKruiswisselRijAdressen())
            _hardwareBeheerder.StuurLocSnelheidCommando(s.Loc.DecoderAdres, stap, vooruitHw, k, s.Loc.DecoderStappen);
    }

    /// <summary>BUG #505: zou de stap huidig -> kandidaat een wissel anders moeten zetten dan op de weg vorig -> huidig (waar de loc nog op kan staan)?
    /// Dan is het terugrijden langs dezelfde wissel: niet kiezen.</summary>
    private bool WisselBotstMetHeenweg505(Blok? vorig, Blok huidig, Blok kandidaat)
    {
        if (vorig is null) return false;
        var heen = WisselsOpWeg495(vorig, huidig);
        return WisselsOpWeg495(huidig, kandidaat).Any(x => heen.Any(h => h.Wissel == x.Wissel && h.Stand != x.Stand));
    }

    /// <summary>BUG #505: een blok dat alleen uit wissels bestaat (wisselblok 9, #502) of alleen uit de kruiswissel (blok 8, #456): daar mag geen wissel
    /// omgaan terwijl de loc erop staat en daar stopt de meetrit nooit. De uitgang wordt dus al gekozen en gezet vóórdat de loc erin rijdt.</summary>
    private bool KortBlok505(Blok b) => IsDoorrijblok502(b) || IsKruisblok456(b);

    private Bezetmeldpunt? VindMeldpunt505(int melder) =>
        _blokBeheerder.Blokken.SelectMany(b => b.Bezetmeldpunten).FirstOrDefault(m => m.MeldernNummer == melder);
}
