namespace Baanverkenner.Kern;

/// <summary>BUG #455: sectielengtes meten met een geijkte loc over een met module 2 verkende baan (zie Sectielengtes.cs).</summary>
public partial class BaanVerkenner2
{
    /// <summary>De vaste rijstap van de meetrit (null = gewone verkensnelheid).</summary>
    private int? _meetStap455;
    /// <summary>Tijdens de meetrit: alle bruikbare doorgangen. Null = er wordt niet gemeten.</summary>
    private List<SectieDoorgang>? _doorgangen455;

    /// <summary>WAT: na elke rit de doorgangen op de meetstap bewaren (zie Sectielengtes.UitRit).</summary>
    private void VerzamelDoorgangen455(RitUitslag2 res, Richting h)
    {
        if (res.Gepauzeerd455 || _doorgangen455 is null) return;
        _doorgangen455.AddRange(Sectielengtes.UitRit(res.Reeks, res.Binnen455, DecoderVooruit(h), _meetStap455));
        _treinlengte471?.AddRange(Treinlengte.UitRit(res.Reeks, res.Binnen455, res.Vrij471, DecoderVooruit(h), _meetStap455));   // BUG #471
    }

    /// <summary>BUG #471: tijdens het meten van de treinlengte alle grensovergangen. Null = er wordt geen treinlengte gemeten.</summary>
    private List<TreinlengteMeting>? _treinlengte471;
    /// <summary>BUG #473: tijdens de treinlengte-meetrit: na hoeveel seconden zonder nieuwe melder de loc 'stil lijkt te staan' (null = de instelling).</summary>
    private double? _stilGrens473;

    /// <summary>BUG #471: de sectielengtes uit dezelfde ritten als de laatste treinlengtemeting (komen gratis mee; niet gebruikt voor de treinlengte).</summary>
    public SectieMetingResultaat? LaatsteSectieMeting471 { get; private set; }

    /// <summary>
    /// WAT: meet de lengte van de trein (zie Treinlengte.cs). Per stap in <paramref name="stappen"/>: de loc rijdt de langste stuk(ken) baan zonder omkeren,
    /// van het ene eind naar het andere, op die vaste stap; elke grens die hij op constante snelheid passeert is een meting. Zijn er na een rit nog geen
    /// <paramref name="metingenPerStap"/> metingen, dan nog een rit (meestal gewoon terug). Daarna beide methodes en, bij twee stappen, de correctie voor
    /// de vrijmeld-vertraging. <paramref name="sectielengtes"/> = bekende lengtes (melder -> cm) voor methode 2.
    /// WAAROM (Marco 1-12 13:14: "je kan toch gewoon van het begin naar het einde rijden en dan ben je klaar"): de eerste versie gebruikte de meetrit van
    /// de sectielengtes (#455), die elke overgang los afrijdt met een aanloop; voor de treinlengte is dat nergens voor nodig. Twee stappen omdat Dinamo
    /// 'vrij' later meldt dan 'bezet': met twee snelheden is die vertraging van de lengte te scheiden. Er wordt niets in de kaart veranderd.
    /// </summary>
    public async Task<TreinlengteResultaat> MeetTreinlengte471(IjkResultaat ijk, IReadOnlyList<int> stappen, int metingenPerStap, IReadOnlyDictionary<int, double>? sectielengtes, CancellationToken token)
    {
        _token = token;
        _hw.BezetmeldingGewijzigd += _monitor.Ontvang;
        _hw.KortsluitingStatusGewijzigd += KortsluitStatus;
        _treinlengte471 = new();
        _doorgangen455 = new();   // de sectiedoorgangen komen gratis mee (zelfde ritten), zie LaatsteSectieMeting471
        int genoeg = Math.Max(1, metingenPerStap);
        var t0 = _klok.Nu;
        int ritten = 0;
        try
        {
            await Voorbereiden();
            NormaliseerAchteren426();
            _fase = "Treinlengte";
            _k.ProefInEis429 = true;
            _alleBlokken473 = new();   // BUG #473: rijstroom op alle blokken
            foreach (var stap in stappen.Distinct())
            {
                _meetStap455 = Math.Max(1, stap);
                // BUG #473: hoe lang de loc over een sectie mag doen voordat hij 'stil lijkt te staan': 4 m op deze stap (zie Rijd)
                _stilGrens473 = Sectielengtes.Snelheid(ijk, stap, null) is double v473 && v473 > 0 ? 400 / v473 : null;
                _log.Stap($"Treinlengte: meten op stap {stap}, van het ene eind van de baan naar het andere (BUG #471, nog niet getest op de baan).");
                var gereden = new HashSet<Toestand>();
                for (int poging = 0; poging < 6 && _treinlengte471.Count(x => x.Stap == stap) < genoeg; poging++)
                {
                    _token.ThrowIfCancellationRequested();
                    await PauzeMoment();
                    if (!await LocNetjes412()) { _log.Waarschuwing("Treinlengte: de loc is kwijt; de meting stopt."); goto Klaar; }
                    var plan = LangsteRit471(gereden);
                    if (plan is null) { _log.Waarschuwing("Treinlengte: geen route zonder omkeren van minstens 4 melders gevonden."); break; }
                    gereden.Add(plan.Doel);
                    int voor = _treinlengte471.Count, kortNu = _k.Kortsluitingen;
                    _log.Stap($"Treinlengte: rit naar {plan.Doel.M} ({plan}).");
                    try { await VoerPlanUit(plan); ritten++; }
                    catch (PlanFout pf) { _log.Waarschuwing($"Treinlengte: {pf.Message}"); }
                    if (_k.Kortsluitingen > kortNu) _log.Waarschuwing("Treinlengte: kortsluiting tijdens de rit.");
                    _log.Stap($"Treinlengte: {_treinlengte471.Count - voor} grens(zen) gemeten, op stap {stap} nu {_treinlengte471.Count(x => x.Stap == stap)} van de {genoeg}.");
                    BewaarNu();
                }
            }
            Klaar:
            await Stop();
            LaatsteSectieMeting471 = Sectielengtes.Bereken(_doorgangen455, ijk, "treinlengte-meetrit", _klok.Nu, minMetingen: 1);
            var r = Treinlengte.Bereken(_treinlengte471, ijk, sectielengtes, $"meetrit op stap {string.Join(" en ", stappen.Distinct())}", _klok.Nu);
            r.Opmerkingen.Insert(0, $"{_treinlengte471.Count} grensovergangen gemeten in {ritten} rit(ten), {(_klok.Nu - t0).TotalMinutes:0} minuten.");
            _log.Vondst($"Treinlengte: {(r.VoorstelCm is double v ? $"{v:0} cm" : "niet te bepalen")} (BUG #471, nog niet getest op de baan).");
            return r;
        }
        catch (OperationCanceledException)
        {
            try { NoodstopZonderWachten(); } catch { }
            throw;
        }
        finally
        {
            _k.ProefInEis429 = false;
            _meetStap455 = null;
            _alleBlokken473 = null;
            _stilGrens473 = null;
            _treinlengte471 = null;
            _doorgangen455 = null;
            _hw.BezetmeldingGewijzigd -= _monitor.Ontvang;
            _hw.KortsluitingStatusGewijzigd -= KortsluitStatus;
            _fase = "Klaar";
        }
    }

    /// <summary>
    /// WAT: het plan met het langste stuk dat de loc in één keer (zonder omkeren of tussenstop) rijdt, vanaf waar hij nu staat. Kandidaten: alle plekken die
    /// de kaart kent; eerst grof gesorteerd op het laatste stuk zonder omkeren in de kortste route, daarvan de beste 12 echt gepland (wissels, veilige
    /// plekken). Een plek waar de loc in deze ronde al naartoe reed telt alleen als er niets anders is. Minstens 4 melders, anders null.
    /// WAAROM: hoe langer het stuk, hoe meer grenzen op constante snelheid (de eerste twee en de laatste tellen niet: optrekken en afremmen).
    /// </summary>
    private Plan? LangsteRit471(HashSet<Toestand> gereden)
    {
        var kaart = Dijkstra();
        int Staart(List<PlanStap> pad) { int n = 0; for (int i = pad.Count - 1; i >= 0 && (i == 0 || !pad[i].Omkeer); i--) n++; return n; }
        int LangsteBeen(Plan p) => p.Benen.Count == 0 ? 0 : p.Benen.Max(b => b.Melders.Count);
        var kandidaten = kaart.Kosten.Where(kv => kv.Value > 0).Select(kv => (T: kv.Key, Staart: Staart(Pad(kaart, kv.Key)), Kosten: kv.Value))
            .Where(x => x.Staart >= 3).OrderBy(x => gereden.Contains(x.T)).ThenByDescending(x => x.Staart).ThenBy(x => x.Kosten).Take(12).ToList();
        Plan? beste = null; int besteLengte = 0; bool besteGereden = true;
        foreach (var k in kandidaten)
        {
            var p = PlanNaar(kaart, k.T);
            if (p is null || !VeiligOmkeren455(p)) continue;
            int l = LangsteBeen(p);
            bool g = gereden.Contains(k.T);
            if (l < 4) continue;
            if (beste is null || (besteGereden && !g) || (besteGereden == g && (l > besteLengte || (l == besteLengte && p.Kosten < beste.Kosten))))
            { beste = p; besteLengte = l; besteGereden = g; }
        }
        return beste;
    }

    private bool VeiligOmkeren455(Plan plan) => plan.Stappen.Where((s, i) => s.Omkeer && i > 0).All(s =>   // omkeren waar de loc nu al stilstaat mag
        ProefPlek(s.Van) && _k.KantBuren(s.Van, Richting.Vooruit).Count <= 1 && _k.KantBuren(s.Van, Richting.Achteruit).Count <= 1
        && !(_k.SoloTijd.TryGetValue(s.Van, out var solo) && solo > 0 && solo < 2.0));

    /// <summary>WAT: een plek twee melders vóór melder <paramref name="m"/> (in richting <paramref name="r"/>, via bekende stappen) waar de loc kan beginnen,
    /// zodat hij bij melder m al een hele sectie op de meetstap gereden heeft. Null als zo'n plek niet bekend is (dan zonder aanloop).</summary>
    private Toestand? Aanloop455(int m, Richting r)
    {
        foreach (var p1 in _k.Stappen.Where(s => s.Uitkomst == m && s.Richting == r && !s.Afgeleid && s.Melder > 0).Select(s => s.Melder).Distinct())
            // alleen een gewone, niet te korte sectie (ProefPlek): op een korte sectie naast een wissel (zoals 4 naast 129) gaf parkeren en omkeren in de
            // simulatie kortsluiting
            foreach (var p2 in _k.Stappen.Where(s => s.Uitkomst == p1 && s.Richting == r && !s.Afgeleid && s.Melder > 0 && s.Melder != m && ProefPlek(s.Melder)).Select(s => s.Melder).Distinct())
                foreach (var p3 in _k.Stappen.Where(s => s.Uitkomst == p2 && s.Richting == r && !s.Afgeleid && s.Melder > 0 && s.Melder != p1).Select(s => s.Melder).Distinct())
                    return new Toestand(p2, p3, r);
        return null;
    }

    /// <summary>
    /// WAT: de meetrit. De loc rijdt alle bekende overgangen van de baan (zoals de controle, met de routeplanner en de bekende wisselstanden) op de vaste
    /// <paramref name="stap"/>, en dat <paramref name="herhalingen"/> keer, steeds voor de overgangen waarvan de sectie nog te weinig metingen heeft.
    /// Daarna wordt per sectie de lengte berekend met de snelheid uit <paramref name="ijk"/>.
    /// WAAROM (Marco 29-11 13:07): de lengte van alle secties weten zonder meetlint. Een lage vaste stap (standaard 8) omdat dan de Dinamo-cyclus van 0,2 s
    /// en een iets te laat gemelde melder het minst uitmaken, en de loc veilig door de wissels rijdt. De wissels worden gezet zoals de verkenning ze kent.
    /// Er wordt niets in de kaart of het ijktraject veranderd; dat gebeurt pas na bevestiging (scherm).
    /// </summary>
    public async Task<SectieMetingResultaat> MeetSectielengtes455(IjkResultaat ijk, int stap, int herhalingen, CancellationToken token)
    {
        _token = token;
        _hw.BezetmeldingGewijzigd += _monitor.Ontvang;
        _hw.KortsluitingStatusGewijzigd += KortsluitStatus;
        _meetStap455 = Math.Max(1, stap);
        _doorgangen455 = new();
        var t0 = _klok.Nu;
        try
        {
            await Voorbereiden();
            NormaliseerAchteren426();
            _fase = "Sectiemeting";
            _k.ProefInEis429 = true;
            var alle = _k.Stappen.Where(s => s.Uitkomst > 0 && !s.Afgeleid).Select(s => (Van: s.Melder, Naar: s.Uitkomst, R: s.Richting)).Distinct().ToList();
            _log.Stap($"Sectiemeting: {alle.Count} bekende overgangen, {herhalingen} keer, op stap {_meetStap455} (BUG #455, nog niet getest op de baan).");
            // hoeveel metingen heeft de sectie 'Van' als de loc naar 'Naar' doorrijdt (in deze richting)?
            int Gemeten(int van, int naar) => _doorgangen455.Count(d => d.Melder == van && d.Naar == naar);
            for (int ronde = 1; ronde <= herhalingen * 2; ronde++)
            {
                var doelen = alle.Where(o => Gemeten(o.Van, o.Naar) < herhalingen).ToHashSet();
                if (doelen.Count == 0) break;
                _log.Stap($"Sectiemeting ronde {ronde}: nog {doelen.Count} overgang(en) met te weinig metingen.");
                var gedaan = new HashSet<(int, int, Richting)>();
                for (int poging = 0; poging < 3 * doelen.Count + 10; poging++)
                {
                    _token.ThrowIfCancellationRequested();
                    await PauzeMoment();
                    if (!await LocNetjes412()) { _log.Waarschuwing("Sectiemeting: de loc is kwijt; de meting stopt."); goto Klaar; }
                    var open = doelen.Where(o => !gedaan.Contains(o) && Gemeten(o.Van, o.Naar) < herhalingen).ToList();
                    if (open.Count == 0) break;
                    var kaart = Dijkstra();
                    // de dichtstbijzijnde, maar niet een doel waar de loc al precies staat (kosten 0, zie #452)
                    var kand = open.Select(o => (O: o, Doel: new Toestand(o.Naar, o.Van, o.R)))
                        .Where(x => kaart.Kosten.TryGetValue(x.Doel, out var kk) && kk > 0).OrderBy(x => kaart.Kosten[x.Doel]).FirstOrDefault();
                    if (kand.Doel.M == 0)
                    {
                        // niets bereikbaar (of alleen waar de loc al staat): die overgangen deze ronde overslaan
                        foreach (var o in open) gedaan.Add(o);
                        break;
                    }
                    gedaan.Add(kand.O);
                    int kortNu = _k.Kortsluitingen;
                    // WAT: eerst naar een aanloopplek twee melders vóór de sectie (zie Aanloop455), dan pas naar het doel.
                    // WAAROM: een sectie telt alleen als de loc er al een hele sectie op de meetstap reed; begon de rit vlak ervoor, dan was hij nog aan het optrekken.
                    if (Aanloop455(kand.O.Van, kand.O.R) is Toestand aanloop && !Hier.Equals(aanloop) && kaart.Kosten.ContainsKey(aanloop)
                        && (PlanNaar(kaart, aanloop) is { } planA) && VeiligOmkeren455(planA))
                    {
                        try { await VoerPlanUit(planA); }
                        catch (PlanFout pf) { _log.Waarschuwing($"Sectiemeting (aanloop): {pf.Message}"); }
                        if (!await LocNetjes412()) { _log.Waarschuwing("Sectiemeting: de loc is kwijt; de meting stopt."); goto Klaar; }
                        kaart = Dijkstra();
                        if (!kaart.Kosten.ContainsKey(kand.Doel)) continue;
                    }
                    var plan = PlanNaar(kaart, kand.Doel, VervolgEis429(kand.Doel)) ?? PlanNaar(kaart, kand.Doel);
                    if (plan is null || !VeiligOmkeren455(plan)) continue;
                    // WAT: moet de loc (ook na de aanloop) op melder 'Van' zelf omkeren, dan wordt die sectie toch niet gemeten (de rit begint daar): overslaan.
                    // WAAROM (simulatie met optrekvertraging): omkeren op de korte melder 4 na het parkeren gaf kortsluiting, omdat de loc door de remweg al op
                    // wissel 9 stond; en het leverde geen meting op.
                    if (plan.Stappen.Count > 0 && plan.Stappen[^1].Omkeer)
                    {
                        _log.Info($"Sectiemeting: {kand.O.Van} -> {kand.O.Naar} kan vanaf hier alleen met omkeren op melder {kand.O.Van}; overgeslagen (daar is niets te meten).");
                        continue;
                    }
                    try { await VoerPlanUit(plan); }
                    catch (PlanFout pf) { _log.Waarschuwing($"Sectiemeting: {pf.Message}"); }
                    if (_k.Kortsluitingen > kortNu) _log.Waarschuwing($"Sectiemeting: kortsluiting op weg naar {kand.O.Van} -> {kand.O.Naar}; die rit telt niet mee.");
                    BewaarNu();
                }
            }
            Klaar:
            await Stop();
        }
        catch (OperationCanceledException)
        {
            try { NoodstopZonderWachten(); } catch { }
            throw;
        }
        finally
        {
            _k.ProefInEis429 = false;
            _meetStap455 = null;
            _hw.BezetmeldingGewijzigd -= _monitor.Ontvang;
            _hw.KortsluitingStatusGewijzigd -= KortsluitStatus;
            _fase = "Klaar";
        }
        var uitslag = Sectielengtes.Bereken(_doorgangen455, ijk, $"meetrit op stap {stap}", _klok.Nu, minMetingen: herhalingen);
        uitslag.Opmerkingen.Insert(0, $"{_doorgangen455.Count} doorgangen gemeten in {(_klok.Nu - t0).TotalMinutes:0} minuten.");
        _doorgangen455 = null;
        _log.Vondst($"Sectiemeting klaar: {uitslag.Secties.Count} secties (BUG #455, nog niet getest op de baan).");
        return uitslag;
    }
}
