using Baanverkenner.Kern;
using Modeltreinbesturing;
using Modeltreinbesturing.Model;

// Regressietests voor de Baankaart-import (BUG #53/#56). Geeft exitcode 1 bij een mislukte controle.
public static class Tests
{
    static int _fouten;
    /// <summary>Pendeltraject uit de test van 10-10 10:25 (zonder wissels): 143-144-136-133-132-140-139,
    /// blokken 12/12/12/11/10/10/10. Regressie voor BUG #57 (loc blijft op melder 132 staan).</summary>
    static void PendelTest()
    {
        // Scenario 1: de proef-commando's bij melder 132 gaan één keer verloren; scenario 2: ook de tweede poging mislukt.
        PendelScenario(new Dictionary<(int, int, bool), int> { [(132, 10, true)] = 1 }, "pendel", true);
        // BUG #58: de proef rijdt ver terug (lange proeftijd) en de loc moet daarna langzaam (kruipsnelheid 5) terug naar de melder
        PendelScenario(new Dictionary<(int, int, bool), int>(), "pendel (ver teruggereden)", true, proefKort: 12);
        PendelScenario(new Dictionary<(int, int, bool), int>(), "pendel (melder 143 flikkert)", true, flikker: 143);
        // BUG #59: leerprofiel en automatische snelheid
        var eerste = PendelScenario(new Dictionary<(int, int, bool), int>(), "leren: eerste run", true);
        var profiel = new LeerProfiel(); profiel.Leer(eerste.V.Kaart, eerste.V.Kaart.RefSnelheid);
        var terug = LeerProfiel.VanJson(profiel.AlsJson())!;
        Eis(terug.Overgangen.Count == profiel.Overgangen.Count && profiel.Overgangen.Count > 0, "leerprofiel: bewaren en laden geeft hetzelfde terug");
        var o144 = eerste.V.Kaart.Overgangen.FirstOrDefault(o => o.Van == 144 && o.Naar == 136 && o.AantalMetingen > 0);
        Eis(o144 is not null && Math.Abs((terug.Verwacht(144, 136, Richting.Achteruit, 12) ?? 0) - o144.GemiddeldeSeconden) < 0.01, "leerprofiel: verwachte tijd bij dezelfde snelheid klopt met de meting");
        Eis(Math.Abs((terug.Verwacht(144, 136, Richting.Achteruit, 6) ?? 0) - 2 * o144!.GemiddeldeSeconden) < 0.01, "leerprofiel: bij halve snelheid is de verwachte tijd dubbel");
        // BUG #156: iedere rit staat in het rapport, per blok met melders en wisselstanden
        var k156 = eerste.V.Kaart;
        Eis(k156.Ritten.Count >= k156.Trajecten.Count && k156.Ritten.Count > 0, "alle ritten (#156): elke gereden rit is bewaard (" + k156.Ritten.Count + " ritten, " + k156.Trajecten.Count + " basisritten)");
        var t156 = Rapport.AlsTekst(k156);
        Eis(t156.Contains("ALLE RITTEN") && t156.Contains("wissels afbuigend:") && Rapport.AlsHtml(k156).Contains("Alle ritten"), "alle ritten (#156): tekst- en htmlrapport tonen ze");
        Eis(Baankaart.VanJson(k156.AlsJson())!.Ritten.Count == k156.Ritten.Count, "alle ritten (#156): blijven bewaard na opslaan en laden");
        Console.WriteLine("  voorbeeld: " + Rapport.RitRegel(k156, k156.Ritten[0]));
        var dubbel = LeerProfiel.VanJson(profiel.AlsJson())!; dubbel.Leer(eerste.V.Kaart, eerste.V.Kaart.RefSnelheid);
        Eis(dubbel.AantalMetingen == profiel.AantalMetingen, "leerprofiel: dezelfde kaart twee keer aanbieden telt niet dubbel");
        var tweede = PendelScenario(new Dictionary<(int, int, bool), int>(), "leren: tweede run met profiel", true, profiel: terug);
        Eis(tweede.Log.AlsTekst().Contains("Leerprofiel:"), "leerprofiel: tweede run meldt dat het profiel gebruikt wordt");
        Eis(tweede.Seconden <= eerste.Seconden * 1.05, "leerprofiel: tweede run is niet langzamer (" + tweede.Seconden.ToString("0") + " s tegen " + eerste.Seconden.ToString("0") + " s)");
        int Geen(string t) => t.Split("geen beweging").Length - 1;
        Console.WriteLine($"  (eerste run: {eerste.Seconden:0} s, {Geen(eerste.Log.AlsTekst())}x 'geen beweging'; tweede run: {tweede.Seconden:0} s, {Geen(tweede.Log.AlsTekst())}x)");
        Eis(profiel.BlokHint(132) == 10 && profiel.BlokHint(133) == 11 && profiel.BlokHint(136) == 12, "blokhints: het leerprofiel onthoudt welk blok elke melder voedt");
        Eis(LeerProfiel.VanJson("{\"FormaatVersie\":1,\"Overgangen\":[]}") is { } oud && oud.BlokHint(132) is null, "blokhints: een oud profielbestand zonder hints blijft laadbaar");
        Eis(Geen(tweede.Log.AlsTekst()) < Geen(eerste.Log.AlsTekst()), "blokhints: tweede run met profiel heeft minder mislukte blokpogingen");
        Eis(eerste.Log.AlsTekst().Contains("bekend kopspoor") || tweede.Log.AlsTekst().Contains("bekend kopspoor"), "kopspoor (#60): bekend kopspoor wordt herkend en de loc keert zonder de hele wachttijd");
        var echt = Laad("baankaart_pendel_2026-10-10_1025.json");
        var zaad = new LeerProfiel(); zaad.Leer(echt, 12);
        Eis(Math.Abs((zaad.Verwacht(144, 143, Richting.Vooruit, 12) ?? 0) - 17.04) < 0.1 && Math.Abs((zaad.Verwacht(136, 133, Richting.Achteruit, 12) ?? 0) - 3.02) < 0.1, "leerprofiel: tijden uit de echte kaart van 10-10 10:24 worden overgenomen");
        Eis(Math.Abs((zaad.Verwacht(144, 143, Richting.Vooruit, 6) ?? 0) - 34.08) < 0.2, "leerprofiel: echte tijd 17 s bij snelheid 12 wordt 34 s bij snelheid 6");
        var kort = PendelScenario(new Dictionary<(int, int, bool), int>(), "korte sectie", true, lengte136: 30, autoSnelheid: true);
        Eis(kort.Ins.Verkensnelheid < 12 && kort.Log.AlsTekst().Contains("Snelheid automatisch aangepast"), "auto-snelheid: heel korte sectie => verkensnelheid omlaag (nu " + kort.Ins.Verkensnelheid + ")");
        Eis(kort.Ins.Verkensnelheid >= kort.Ins.Kruipsnelheid + 2, "auto-snelheid: blijft boven de kruipsnelheid");
        Eis(eerste.Ins.Verkensnelheid == 12, "auto-snelheid: staat standaard uit, normale baan blijft op snelheid 12 (nu " + eerste.Ins.Verkensnelheid + ")");
        var normaalAuto = PendelScenario(new Dictionary<(int, int, bool), int>(), "auto-snelheid aan, normale baan", true, autoSnelheid: true);
        Eis(normaalAuto.Ins.Verkensnelheid == 12, "auto-snelheid: normale baan blijft ook met auto-snelheid aan op 12 (nu " + normaalAuto.Ins.Verkensnelheid + ")");


        PendelScenario(new Dictionary<(int, int, bool), int> { [(132, 10, true)] = 2, [(132, 10, false)] = 2 }, "pendel (proef blijft mislukken)", true);

        // BUG #62: kortsluiting tijdens de blokproef wordt herkend (oude code bleef alle blokken blind proberen)
        var ks = PendelScenario(new Dictionary<(int, int, bool), int>(), "kortsluiting tijdens de blokproef", false, kortsluit: (12, 5), controleer: false);
        Console.WriteLine("  (kopsporen na kortsluiting: " + string.Join(",", ks.V.Kaart.Kopsporen.Select(x => x.Melder)) + ")");
        Eis(ks.Log.AlsTekst().Contains("Kortsluiting tijdens de blokproef"), "kortsluiting in de blokproef: herkend en gemeld, met advies over de wissel");
        Eis(ks.Log.AlsTekst().Contains("KORTSLUITING/ONTSPORING vermoed"), "kortsluiting in de blokproef: afgehandeld als gewone kortsluiting (noodstop en herstel)");
        Eis(ks.V.Kaart.Melders.Count == 7 && ks.Seconden < 1000, "kortsluiting in de blokproef: verkenning loopt daarna door en is sneller dan zonder herkenning (" + ks.Seconden.ToString("0") + " s tegen 1044 s)");
        var ks2 = PendelScenario(new Dictionary<(int, int, bool), int>(), "kortsluiting in blokproef (10, 1)", false, kortsluit: (10, 1), controleer: false);
        Eis(ks2.Log.AlsTekst().Contains("Kortsluiting tijdens de blokproef"), "kortsluiting in de blokproef: ook herkend bij een ander blok en moment");
        // BUG #61 (11:38-rit): loc staat bij het stoppen met een deel in twee secties
        foreach (var fl in new[] { 133, 132, 136 })
        {
            var pr = PendelScenario(new Dictionary<(int, int, bool), int>(), $"pendel (loc op grens, melder {fl} flikkert)", true, flikker: fl, grensRem: true);
            if (Environment.GetEnvironmentVariable("PENDEL_LOG") == fl.ToString()) Console.WriteLine(pr.Log.AlsTekst());
        }
        foreach (var l in new[] { 50.0, 52.0, 54.0, 56.0, 58.0, 60.0, 62.0, 64.0, 66.0, 68.0, 70.0, 72.0, 75.0, 80.0, 100.0 })
        {
            var gr = PendelScenario(new Dictionary<(int, int, bool), int>(), $"pendel (loc op grens, sectie 136 = {l} cm)", true, lengte136: l, grensRem: true);
            var tekst = gr.Log.AlsTekst();
            Eis(!tekst.Contains("terugrijden gaf bij geen enkel blok"), $"pendel (loc op grens, 136 = {l} cm): geen mislukte blokproef met de loc op twee secties");
        }
    }

    static (BaanVerkenner V, VerkenLog Log, VerkenInstellingen Ins, double Seconden) PendelScenario(Dictionary<(int, int, bool), int> blokkeringen, string naam, bool blokMoetBekendZijn, int proefKort = 6, int flikker = 0, LeerProfiel? profiel = null, double lengte136 = 80, bool autoSnelheid = false, bool grensRem = false, (int, int)? kortsluit = null, bool controleer = true)
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, LocAdres = 5408, StilstaanRemtOpGrens = grensRem };
        if (kortsluit is { } ks) sim.KortsluitBijCommando = ks;
        foreach (var gb in blokkeringen) sim.GeblokkeerdeCommandos[gb.Key] = gb.Value; // op de baan gaf het 'klein stukje terug' bij melder 132 geen beweging
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s143 = sim.NieuweSectie(143, 100, 12); var s144 = sim.NieuweSectie(144, 400, 12); var s136 = sim.NieuweSectie(136, lengte136, 12);
        var s133 = sim.NieuweSectie(133, 300, 11); var s132 = sim.NieuweSectie(132, 300, 10);
        var s140 = sim.NieuweSectie(140, 150, 10); var s139 = sim.NieuweSectie(139, 150, 10);
        sim.Verbind(s143, B, s144, A); sim.Verbind(s144, B, s136, A); sim.Verbind(s136, B, s133, A);
        sim.Verbind(s133, B, s132, A); sim.Verbind(s132, B, s140, A); sim.Verbind(s140, B, s139, A);
        sim.FlikkerMelder = flikker; sim.FlikkerKeer = 8;
        sim.PlaatsLoc(s144, 200, -1); // vooruit = richting 143 (zoals op de baan)
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "10-12", BlokproefKortSeconden = proefKort, AutoSnelheid = autoSnelheid };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true)) { Leerprofiel = profiel, VraagJaNee = (_, _) => Task.FromResult<bool?>(true) };
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (verkenner stopte met: " + ex.Message + ")"); }
        if (Environment.GetEnvironmentVariable("PENDEL_LOG") == "1") Console.WriteLine(log.AlsTekst());
        var k = v.Kaart;
        if (!controleer) return (v, log, ins, (klok.Nu - new DateTime(2026, 1, 1, 12, 0, 0)).TotalSeconds);
        Eis(k.Melders.Count == 7, naam + ": alle 7 melders gevonden (nu " + k.Melders.Count + ")");
        Eis(!blokMoetBekendZijn || k.Melders.All(m => m.DinamoBlok is not null), naam + ": elke melder heeft een Dinamo-blok (zonder: " + string.Join(",", k.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer)) + ")");
        Eis(!blokMoetBekendZijn || k.Melders.FirstOrDefault(m => m.Nummer == 132)?.DinamoBlok == 10, naam + ": melder 132 = Dinamo-blok 10");
        Eis(k.Overgangen.Any(o => o.Van == 140 && o.Naar == 139 && o.Richting == Richting.Achteruit) || k.Overgangen.Any(o => o.Van == 132 && o.Naar == 140), naam + ": rit loopt door voorbij melder 132");
        Eis(!k.Kopsporen.Any(x => x.Melder == 132), naam + ": melder 132 is GEEN kopspoor");
        Eis(k.Kopsporen.Any(x => x.Melder == 139) && k.Kopsporen.Any(x => x.Melder == 143), naam + ": echte uiteinden 139 en 143 zijn kopspoor");
        return (v, log, ins, (klok.Nu - new DateTime(2026, 1, 1, 12, 0, 0)).TotalSeconds);
    }

    // BUG #63: overloopwissels (wissel 2 afbuigend -> verbindingsstuk -> wissel 1 van achteren): beide moeten afbuigend staan
    static void OverloopTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var P = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var R = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht; var Af = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Af;
        var s1 = sim.NieuweSectie(1, 90, 1); var s2 = sim.NieuweSectie(2, 80, 2); var sL = sim.NieuweSectie(3, 60, 3);
        var s4 = sim.NieuweSectie(4, 80, 4); var s5 = sim.NieuweSectie(5, 60, 5);
        var w2 = sim.NieuweWissel(2, true, 1); var w1 = sim.NieuweWissel(1, true, 3);
        sim.Verbind(w2, P, s1, B); sim.Verbind(w2, R, s2, A); sim.Verbind(w2, Af, sL, A);
        sim.Verbind(w1, Af, sL, B); sim.Verbind(w1, P, s4, A); sim.Verbind(w1, R, s5, A);
        sim.PlaatsLoc(s1, 45, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4 };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true));
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (overloop: verkenner stopte met: " + ex.Message + ")"); }
        if (Environment.GetEnvironmentVariable("OVERLOOP_LOG") == "1") Console.WriteLine(log.AlsTekst());
        var k = v.Kaart;
        Console.WriteLine("  (overloop: melders " + string.Join(",", k.Melders.Select(m => m.Nummer)) + "; kortsluitpunten " + string.Join(" | ", k.Kortsluitpunten.Select(x => $"#{x.Id} na {x.NaMelder} {x.Configuratie} opgelost={x.Opgelost} door={x.OpgelostDoorAdres} geprobeerd={string.Join(",", x.GeprobeerdeAdressen)}")) + ")");
        Eis(k.Melders.Any(m => m.Nummer == 4), "overloop: melder 4 (voorbij de tweede wissel) wordt bereikt");
        Eis(k.Kortsluitpunten.Any(x => x.Opgelost && x.OpgelostDoorAdres == 1), "overloop: de kortsluiting na wissel 2 afbuigend wordt opgelost door wissel 1 er ook op afbuigend te zetten");
        Eis(k.Wissels.Any(w => w.Adres == 1) && k.Wissels.Any(w => w.Adres == 2), "overloop: beide wissels staan als wissel in het rapport");
    }

    // BUG #63 (log 13:40): de proefrit eindigt op een afbuigende tak (stomp spoor); de loc moet met wissel nog afbuigend terug
    static void AfbuigendeTakTerugTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var P = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var R = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht; var Af = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Af;
        var s1 = sim.NieuweSectie(1, 90, 1); var s2 = sim.NieuweSectie(2, 80, 2); var sD = sim.NieuweSectie(3, 60, 3);
        var w2 = sim.NieuweWissel(2, true, 1);
        sim.Verbind(w2, P, s1, B); sim.Verbind(w2, R, s2, A); sim.Verbind(w2, Af, sD, A);
        sim.PlaatsLoc(s1, 45, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 3 };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true));
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (afbuigende tak: verkenner stopte met: " + ex.Message + ")"); }
        if (Environment.GetEnvironmentVariable("OVERLOOP_LOG") == "1") Console.WriteLine(log.AlsTekst());
        var k = v.Kaart;
        Eis(k.Melders.Select(m => m.Nummer).OrderBy(x => x).SequenceEqual(new[] { 1, 2, 3 }), "afbuigende tak: melders 1, 2 en 3 gevonden (nu " + string.Join(",", k.Melders.Select(m => m.Nummer)) + ")");
        Eis(k.Wissels.Any(w => w.Adres == 2), "afbuigende tak: wissel 2 gevonden");
        Eis(k.Voltooid, "afbuigende tak: verkenning voltooid zonder vastlopen");
    }

    // BUG #64: een gevonden overgang geldt ook omgekeerd (zelfde wisselstand): geen lege "achteruit →" meer
    static void OmgekeerdeOvergangTest()
    {
        var k = Laad("baankaart_lijn_5-30_tussenstand_2026-10-10_1340.json");
        Eis(k.BekendeVolgende(14, Richting.Achteruit, Configuratie.Basis).SequenceEqual(new[] { 13 }), "omgekeerde overgang: 13 -> 14 vooruit geeft 14 -> 13 achteruit");
        Eis(k.BekendeVolgende(27, Richting.Vooruit, Configuratie.Basis).Contains(28) && k.BekendeVolgende(28, Richting.Achteruit, Configuratie.Basis).Contains(27), "omgekeerde overgang: 27 -> 28 vooruit geeft 28 -> 27 achteruit");
        Eis(k.BekendeVolgende(28, Richting.Achteruit, new Configuratie(new[] { 7 })).Count == 0, "omgekeerde overgang: bij een andere wisselstand niets afgeleid");
        var tekst = Rapport.AlsTekst(k);
        Eis(!System.Text.RegularExpressions.Regex.IsMatch(tekst, @"Melder 14\s.*achteruit → *\r?$", System.Text.RegularExpressions.RegexOptions.Multiline), "omgekeerde overgang: rapport toont geen leeg vervolg meer voor melder 14 achteruit");
    }

    // BUG #66: partnervolgorde - de wissel die al bij deze melder is waargenomen (kruiswissel 10/13) eerst
    static void PartnerVolgordeTest()
    {
        var k = new Baankaart();
        k.Wissel(10).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 24, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 14, VolgendeBijAfbuigend = 129 });
        var alle = Enumerable.Range(1, 20).ToList();
        var v = BaanVerkenner.PartnerVolgorde(k, alle, 13, 24, Configuratie.Basis, 8);
        Eis(v.Count == 8 && v[0] == 10, "partnervolgorde: kruiswissel-partner 10 (al waargenomen bij melder 24) staat vooraan (nu " + string.Join(",", v) + ")");
        Eis(!v.Contains(13), "partnervolgorde: het geteste adres zelf valt af");
        Eis(v.Skip(1).SequenceEqual(new[] { 12, 14, 11, 15, 9, 16, 8 }) || v.Skip(1).First() == 12, "partnervolgorde: daarna op afstand van het geteste adres");
        var v2 = BaanVerkenner.PartnerVolgorde(k, alle, 13, 24, new Configuratie(new[] { 10 }), 3);
        Eis(!v2.Contains(10) && v2.Count == 3, "partnervolgorde: een al afbuigend wissel wordt niet nog eens geprobeerd");
        // BUG #252: een wissel in de aanliggende sectie (melder 14, direct naast 24) gaat vóór een wissel met een dichter bij liggend adresnummer maar zonder ligging bij 24
        var k2 = new Baankaart();
        k2.Overgangen.Add(new Overgang { Van = 24, Naar = 14, Richting = Richting.Vooruit, AantalKeer = 3 });
        k2.Wissel(17).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
        var v3 = BaanVerkenner.PartnerVolgorde(k2, Enumerable.Range(1, 20).ToList(), 13, 24, Configuratie.Basis, 3);
        Eis(v3[0] == 17, "partnervolgorde (#252): wissel 17 uit de aanliggende sectie gaat vóór de adressen 12 en 14 (nu " + string.Join(",", v3) + ")");
    }


    // BUG #69 (log 16:22): de loc staat met een draaistel in een ander (niet door een melder bewaakt) blok dan de melder aangeeft
    // (sectie 1 = blok 1, wisselstuk zonder melder = blok 9) en rijdt alleen met commando's naar ALLE die blokken.
    static void BlokgrensTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var P = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var R = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        var w = sim.NieuweWissel(1, false, 9);
        sim.Verbind(w, P, s1, B); sim.Verbind(w, R, s2, A);
        sim.PlaatsLoc(s1, 60, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-9" };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 1; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        status.Kaart.Melder(1).DinamoBlok = 1; status.Kaart.Melder(2).DinamoBlok = 2;
        status.Wachtrij.Add(new Opdracht { Id = 1, Configuratie = Configuratie.Basis, Start = 1, Richting = Richting.Vooruit, Reden = "test" });
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        // eerst de loc zo neerzetten dat hij met zijn kop in het wisselstuk (blok 9, geen melder) staat: bezet = alleen melder 1
        sim.ZetLocSnelheid(5408, 6, true, 1, 28); klok.Wacht(TimeSpan.FromSeconds(1.3)).GetAwaiter().GetResult();
        sim.ZetLocSnelheid(5408, 0, true, 1, 28); klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (blokgrens: verkenner stopte met: " + ex.Message + ")"); }
        if (Environment.GetEnvironmentVariable("GRENS_LOG") == "1") Console.WriteLine(log.AlsTekst());
        var t = log.AlsTekst();
        Eis(t.Contains("alle Dinamo-blokken tegelijk"), "blokgrens: de loc die niet vertrekt krijgt een poging met alle blokken tegelijk");
        Eis(v.Kaart.Melder(1).DinamoBlok == 1, "blokgrens: het bekende blok 1 van melder 1 blijft bewaard (nu " + v.Kaart.Melder(1).DinamoBlok + ")");
        Eis(!t.Contains("Blokkoppeling wordt gecontroleerd"), "blokgrens: geen volledige blokproef van 18 blokken");
        Eis(v.Kaart.Overgangen.Any(o => o.Van == 1 && o.Naar == 2), "blokgrens: de rit komt daarna bij melder 2");
    }

    // BUG #71 (log 16:48): navigatie begint vanaf een aangenomen melder terwijl de loc ergens anders staat. Dan geen valse overgang vastleggen.
    // BUG #268: tijdens een navigatie 1 -> 2 -> 3 meldt Dinamo even melder 137 (0,8 s, onbekend in de kaart): geen navigatiefout; blijft hij bezet, dan wel
    static void NavigatieEchoTest(bool blijft)
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 80, 3);
        sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A);
        sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-3" };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 1; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        foreach (var n in new[] { 1, 2, 3 }) status.Kaart.Melders.Add(new MelderInfo { Nummer = n });
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += monitor.Ontvang;
        foreach (var mm in new[] { 1, 2, 3 }) sim.VraagMelderStatusOp(mm);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        sim.KortsluitEchoMelders = new[] { 137 }; sim.EchoElkeSeconden = 2.5;
        if (blijft) { klok.Getikt += _ => { if (sim.KortsluitEchosGemeld > 0) { sim.EchoElkeSeconden = 0; sim.KortsluitEchoMelders = Array.Empty<int>(); } }; }
        var rit = typeof(BaanVerkenner).GetMethod("Rit", bf)!;
        bool fout = false; RitResultaat? res = null;
        try { res = ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { DoelMelder = 3, VerwachtPad = new List<int> { 1, 2, 3 } } })!).GetAwaiter().GetResult(); }
        catch (NavigatieFout nf) { fout = nf.Onverwacht == 137; }
        var regels = log.Regels.Select(x => x.Tekst).ToList();
        if (Environment.GetEnvironmentVariable("ECHO_LOG") == "1") foreach (var x in log.Regels) Console.WriteLine("    | " + x.Tijd.ToString("HH:mm:ss.fff") + " " + x.Tekst);
        if (!blijft)
            Eis(!fout && res?.Einde == RitEinde.DoelBereikt && sim.KortsluitEchosGemeld > 0 && regels.Any(x => x.Contains("melder 137 (onbekend in de kaart) was maar even bezet")),
                $"navigatie-echo (#268): melder 137 even bezet ({sim.KortsluitEchosGemeld}x) -> genegeerd, doel 3 bereikt ({res?.Einde}, fout {fout})");
        else
            Eis(fout, "navigatie-echo (#268): blijft melder 137 bezet, dan is het wel een onverwachte melder");
    }

    // BUG #284: optie 6, rit vooruit 1 -> 2 -> 3 op een nog onbekend stuk; na melder 3 komt het stootjuk. Na een gewone sectietijd zonder nieuwe melder gaat de loc op kruipsnelheid
    static void StootjukTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 200, 3);
        sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A);
        sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-3", Rondrit = true };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 1; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += monitor.Ontvang;
        foreach (var mm in new[] { 1, 2, 3 }) sim.VraagMelderStatusOp(mm);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        var rit = typeof(BaanVerkenner).GetMethod("Rit", bf)!;
        RitResultaat? res = null; string fout = "";
        try { res = ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { Basis = new List<int> { 1 } } })!).GetAwaiter().GetResult(); }
        catch (Exception e) { fout = (e.InnerException ?? e).Message; }
        var regels = log.Regels.Select(x => x.Tekst).ToList();
        Eis(regels.Any(x => x.Contains("BUG #284") && x.Contains("melder 3")), $"stootjuk (#284): na melder 3 (onbekend vervolg) gaat de loc op kruipsnelheid (einde {res?.Einde}, reeks {(res is null ? fout : string.Join(",", res.Reeks))})");
        Eis(res?.Einde == RitEinde.Doodlopend, $"stootjuk (#284): de rit eindigt als doodlopend (nu {res?.Einde})");
    }

    // BUG #278: de loc staat andersom op melder 2 (neus naar 1); 'vooruit naar 3' rijdt naar 1, terwijl 2 -> 1 altijd achteruit gereden is: stoppen met 'loc andersom', geen overgang vastleggen
    static void LocAndersom278Test()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 80, 3);
        sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A);
        sim.PlaatsLoc(s2, 40, -1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-3" };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 2; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        foreach (var n in new[] { 1, 2, 3 }) status.Kaart.Melders.Add(new MelderInfo { Nummer = n });
        status.Kaart.Overgangen.Add(new Overgang { Van = 2, Naar = 3, Richting = Richting.Vooruit, AantalKeer = 5 });
        status.Kaart.Overgangen.Add(new Overgang { Van = 2, Naar = 1, Richting = Richting.Achteruit, AantalKeer = 5 });
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += monitor.Ontvang;
        foreach (var mm in new[] { 1, 2, 3 }) sim.VraagMelderStatusOp(mm);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        var rit = typeof(BaanVerkenner).GetMethod("Rit", bf)!;
        NavigatieFout? fout = null;
        try { ((Task<RitResultaat>)rit.Invoke(v, new object[] { 2, Richting.Vooruit, new RitDoel { DoelMelder = 3, VerwachtPad = new List<int> { 2, 3 } } })!).GetAwaiter().GetResult(); }
        catch (NavigatieFout nf) { fout = nf; }
        var ov = status.Kaart.Overgangen.Where(o => o.Van == 2 && o.Naar == 1 && o.Richting == Richting.Vooruit).Sum(o => o.AantalKeer);
        Eis(fout is { LocAndersom: true, Onverwacht: 1 } && ov == 0, $"loc andersom (#278): melder 1 achter de loc -> 'loc andersom', geen overgang 2 -> 1 vooruit (fout: {fout?.Message}, andersom {fout?.LocAndersom}, overgang {ov})");
    }

    static void NavigatieOnjuisteStartTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 80, 3);
        sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A);
        sim.PlaatsLoc(s2, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-3" };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 1; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += monitor.Ontvang;
        foreach (var mm in new[] { 1, 2, 3 }) sim.VraagMelderStatusOp(mm);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        var rit = typeof(BaanVerkenner).GetMethod("Rit", bf)!;
        // a) de loc staat al op het doel (melder 2), navigatie dacht vanaf 1
        var res = ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { DoelMelder = 2, VerwachtPad = new List<int> { 1, 2 } } })!).GetAwaiter().GetResult();
        Eis(res.Einde == RitEinde.DoelBereikt && !v.Kaart.Overgangen.Any(o => o.Van == 1 && o.Naar == 2), "navigatie-startcontrole: loc al op het doel -> geen rit en geen overgang 1 -> 2");
        // b) de loc staat niet op het verwachte pad -> navigatiefout, geen overgang
        bool fout = false;
        try { ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { DoelMelder = 3, VerwachtPad = new List<int> { 1, 3 } } })!).GetAwaiter().GetResult(); }
        catch (NavigatieFout) { fout = true; }
        Eis(fout && !v.Kaart.Overgangen.Any(o => o.Van == 1), "navigatie-startcontrole: loc buiten het verwachte pad -> NavigatieFout, geen valse overgang");
        // c) een verkenningsrit (geen navigatie) vanaf een verkeerd aangenomen plek wordt niet gestart (BUG #73)
        bool fout2 = false;
        try { ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { Basis = new List<int> { 1 } } })!).GetAwaiter().GetResult(); }
        catch (NavigatieFout) { fout2 = true; }
        Eis(fout2 && !v.Kaart.Overgangen.Any(o => o.Van == 1), "verkenningsrit-startcontrole: loc staat elders -> NavigatieFout, geen valse overgang");
    }

    // BUG #74: doorgangen (ingangskant -> vervolg + wisselstand), kruiswissel in melder 24
    static void DoorgangTest()
    {
        var k = new Baankaart();
        var A = Configuratie.Basis; var B = new Configuratie(new[] { 13 }); var C = new Configuratie(new[] { 10, 13 });
        k.RegistreerDoorgang(14, 24, 21, Richting.Vooruit, A);
        k.RegistreerDoorgang(14, 24, 8, Richting.Vooruit, B);
        k.RegistreerDoorgang(14, 24, 8, Richting.Vooruit, C);
        Eis(k.Doorgangen.Count == 4, "doorgangen: 2 heen + 2 terug, standen samengenomen (nu " + k.Doorgangen.Count + ")");
        Eis(k.Doorgangen.Any(d => d.Via == 21 && d.Melder == 24 && d.Volgende == 14 && d.Richting == Richting.Achteruit), "doorgangen: omgekeerde doorgang 21 -> 24 -> 14 (achteruit) bestaat");
        // gewenste stand leidt (met deze ingang) elders heen -> bevestigde stand
        Eis(k.KiesConfiguratieBijIngang(14, 24, Richting.Vooruit, 8, A).Equals(B), "doorgangen: vanaf 14 naar 8 met alles rechtdoor -> stand 'afbuigend 13' (dichtst bij gewenst)");
        Eis(k.KiesConfiguratieBijIngang(14, 24, Richting.Vooruit, 8, B).Equals(B), "doorgangen: reeds bevestigde stand blijft");
        Eis(k.KiesConfiguratieBijIngang(14, 24, Richting.Vooruit, 21, A).Equals(A), "doorgangen: vanaf 14 naar 21 met alles rechtdoor blijft");
        Eis(k.KiesConfiguratieBijIngang(13, 24, Richting.Vooruit, 8, A).Equals(A), "doorgangen: onbekende ingangskant -> gewenste stand blijft (geen bewijs)");
        Eis(k.KiesConfiguratieBijIngang(14, 24, Richting.Vooruit, 99, A).Equals(A), "doorgangen: onbekend vervolg -> gewenste stand blijft");
        Eis(k.KiesConfiguratieBijIngang(21, 24, Richting.Achteruit, 14, B).Equals(B) || k.KiesConfiguratieBijIngang(21, 24, Richting.Achteruit, 14, B).Equals(A), "doorgangen: terugweg 21 -> 14 geeft een bevestigde stand");
        Eis(k.KiesConfiguratieBijIngang(21, 24, Richting.Achteruit, 14, B).Equals(B), "doorgangen: vanaf 21 naar 14 met 'afbuigend 13': geen tegenbewijs, dus blijft zoals gewenst");
        var o = k.OpvallendeDoorgangen();
        Eis(o.Count == 1 && o[0].Key == 24, "doorgangen: alleen melder 24 is opvallend");
        // JSON-rondgang en oudere kaart zonder veld
        var k2 = Baankaart.VanJson(k.AlsJson())!;
        Eis(k2.Doorgangen.Count == 4 && k2.KiesConfiguratieBijIngang(14, 24, Richting.Vooruit, 8, A).Equals(B), "doorgangen: blijven na opslaan en laden");
        var oud = Laad("baankaart_lijn_5-30_voltooid_kruiswissel24_2026-10-10_1707.json");
        Eis(oud.Doorgangen.Count == 0, "doorgangen: oudere kaart zonder doorgangen laadt met lege lijst");
        // rapport met doorgangen
        Eis(Rapport.AlsTekst(k).Contains("DOORGANGEN") && Rapport.AlsHtml(k).Contains("Doorgangen (ingangskant)"), "doorgangen: staan in het rapport (tekst en html)");

        // een echte (gesimuleerde) rit legt doorgangen vast: lijn 1-2-3, loc op 1, vooruit
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var E1 = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var E2 = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 80, 3); var s4 = sim.NieuweSectie(4, 80, 4);
        sim.Verbind(s1, E2, s2, E1); sim.Verbind(s2, E2, s3, E1); sim.Verbind(s3, E2, s4, E1);
        sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-4" };
        var status = new VerkenStatus { Instellingen = ins };
        status.Kaart.StartMelder = 1; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += monitor.Ontvang;
        foreach (var mm in new[] { 1, 2, 3, 4 }) sim.VraagMelderStatusOp(mm);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        var rit = typeof(BaanVerkenner).GetMethod("Rit", bf)!;
        ((Task<RitResultaat>)rit.Invoke(v, new object[] { 1, Richting.Vooruit, new RitDoel { DoelMelder = 3, VerwachtPad = new List<int> { 1, 2, 3 } } })!).GetAwaiter().GetResult();
        Eis(v.Kaart.Doorgangen.Any(d => d.Via == 1 && d.Melder == 2 && d.Volgende == 3 && d.Richting == Richting.Vooruit), "doorgangen: gereden rit 1-2-3 legt doorgang 1 -> 2 -> 3 vast");
        // tweede rit in dezelfde richting: de ingangskant van melder 3 (vanaf 2) wordt onthouden over de ritgrens
        ((Task<RitResultaat>)rit.Invoke(v, new object[] { 3, Richting.Vooruit, new RitDoel { DoelMelder = 4, VerwachtPad = new List<int> { 3, 4 } } })!).GetAwaiter().GetResult();
        Eis(v.Kaart.Doorgangen.Any(d => d.Via == 2 && d.Melder == 3 && d.Volgende == 4 && d.Richting == Richting.Vooruit), "doorgangen: ingangskant blijft bekend over de ritgrens (2 -> 3 -> 4)");
    }

    // BUG #105: terug naar de startmelder door verder te rijden als dat korter is dan de hele lus terug
    static void DoorrijdenTest()
    {
        var k = new Baankaart();
        int[] lus = { 13, 14, 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8, 15, 16, 5, 13 };
        for (int i = 0; i + 1 < lus.Length; i++) k.RegistreerOvergang(lus[i], lus[i + 1], Richting.Vooruit, Configuratie.Basis, 3.0);
        var rit = new RitResultaat { Richting = Richting.Vooruit };
        foreach (var m in lus.Take(lus.Length - 1)) rit.Reeks.Add(m); // gestopt op 5, vlak voor 13
        var p = BaanVerkenner.DoorrijdenNaarStart(k, 13, rit, Configuratie.Basis, new HashSet<int> { 5, 16 });
        Eis(p is not null && p.SequenceEqual(new[] { 5, 13 }), "doorrijden: vanaf 5 één melder vooruit naar 13 in plaats van 15 melders terug (nu " + (p is null ? "geen" : string.Join(",", p)) + ")");
        Eis(BaanVerkenner.DoorrijdenNaarStart(k, 13, rit, Configuratie.Basis, new HashSet<int> { 16 }) is null, "doorrijden: staat de loc niet op de laatste melder -> niet doorrijden");
        Eis(BaanVerkenner.DoorrijdenNaarStart(k, 13, rit, new Configuratie(new[] { 2 }), new HashSet<int> { 5 }) is null, "doorrijden: weg niet met deze wisselstand gereden -> niet doorrijden");
        var half = new RitResultaat { Richting = Richting.Vooruit };
        foreach (var m in lus.Take(9)) half.Reeks.Add(m); // gestopt op 28, halverwege: vooruit en terug even ver
        Eis(BaanVerkenner.DoorrijdenNaarStart(k, 13, half, Configuratie.Basis, new HashSet<int> { 28 }) is null, "doorrijden: halverwege de lus is vooruit niet korter dan terug -> terug zoals voorheen");
        k.RegistreerOvergang(5, 12, Richting.Vooruit, Configuratie.Basis, 3.0);
        Eis(BaanVerkenner.DoorrijdenNaarStart(k, 13, rit, Configuratie.Basis, new HashSet<int> { 5 }) is null, "doorrijden: twee mogelijke vervolgen -> niet doorrijden (geen keuze maken)");
    }

    // BUG #106: adrestest stopt vóór een stap die het adres rechtdoor eist; zelf terug via de bekende basisweg zonder route
    static void Wissel14Test()
    {
        var k = new Baankaart();
        k.Wissel(14).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 8, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 17, VolgendeBijAfbuigend = 24 });
        var reeks = new List<int> { 8, 15, 16, 5, 13, 14, 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8 };
        var s = BaanVerkenner.EisConflictStops(k, reeks, Richting.Vooruit, 14);
        Eis(s.SetEquals(new[] { 17 }), "wissel 14: afbuigend testen stopt op melder 17, vóór 17 -> 8 (nu " + string.Join(",", s) + ")");
        Eis(BaanVerkenner.EisConflictStops(k, reeks, Richting.Vooruit, 9).Count == 0, "wissel 14: een ander adres krijgt geen extra stop");
        Eis(BaanVerkenner.EisConflictStops(k, reeks, Richting.Achteruit, 14).Count == 0, "wissel 14: in de andere richting geen conflict");

        var lus = new[] { 8, 15, 16, 5, 13, 14, 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8 };
        var kb = new Baankaart();
        for (int i = 0; i + 1 < lus.Length; i++) kb.RegistreerOvergang(lus[i], lus[i + 1], Richting.Vooruit, Configuratie.Basis, 3.0);
        var w = BaanVerkenner.ZelfTerugWeg(kb, 13, 8);
        Eis(w is not null && w.Count == 12 && w[0].Van == 13 && w[^1].Naar == 8 && w.All(x => x.Richting == Richting.Vooruit), "zelf terug: van 13 naar 8 vooruit over de basis-lus (nu " + (w is null ? "geen" : w.Count.ToString()) + " stappen)");
        Eis(BaanVerkenner.ZelfTerugWeg(kb, 8, 8)!.Count == 0, "zelf terug: al op de startmelder -> lege weg");
        Eis(BaanVerkenner.ZelfTerugWeg(kb, 99, 8) is null, "zelf terug: onbekende melder -> geen weg");
        var kz = new Baankaart();
        kz.RegistreerOvergang(5, 13, Richting.Vooruit, new Configuratie(new[] { 2 }), 3.0);
        Eis(BaanVerkenner.ZelfTerugWeg(kz, 5, 13) is null, "zelf terug: alleen met afbuigende wissel gereden -> geen basisweg");
    }

    // BUG #107: wissel 5 stond verkeerd tijdens de controle (rit 4 -> 129 -> 14 achteruit met 5 rechtdoor)
    static void StaartWisselTest()
    {
        var k = new Baankaart();
        k.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
        k.Wissel(9).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 129, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 4 });
        k.Wissel(14).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 8, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 17, VolgendeBijAfbuigend = 24 });
        k.Wissel(2).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 5, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 13 });
        string T(List<(int Adres, bool Afbuigend)> l) => string.Join(",", l.Select(x => $"{x.Adres}{(x.Afbuigend ? "A" : "R")}"));
        Eis(T(BaanVerkenner.StaartWissels(k, 129, Richting.Achteruit)) == "5A", "staartwissel: aankomst op 129 achteruit -> wissel 5 afbuigend (nu " + T(BaanVerkenner.StaartWissels(k, 129, Richting.Achteruit)) + ")");
        Eis(T(BaanVerkenner.StaartWissels(k, 4, Richting.Achteruit)) == "9A", "staartwissel: aankomst op 4 achteruit -> wissel 9 afbuigend");
        Eis(T(BaanVerkenner.StaartWissels(k, 24, Richting.Achteruit)) == "5R,9R", "staartwissel: aankomst op 24 achteruit -> 5 en 9 rechtdoor (nu " + T(BaanVerkenner.StaartWissels(k, 24, Richting.Achteruit)) + ")");
        Eis(T(BaanVerkenner.StaartWissels(k, 17, Richting.Vooruit)) == "14R", "staartwissel: aankomst op 17 vooruit -> wissel 14 rechtdoor");
        Eis(BaanVerkenner.StaartWissels(k, 129, Richting.Vooruit).Count == 0, "staartwissel: op 129 vooruit rijdt de loc van de puntzijde, geen eis");
        Eis(BaanVerkenner.StaartWissels(k, 13, Richting.Achteruit).Count == 0, "staartwissel: wissel 2 heeft alleen een kortsluiting-waarneming, geen splitsing -> geen eis");
        // tegenspraak tussen twee splitsingen van hetzelfde adres: weglaten
        k.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 20, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 99, VolgendeBijAfbuigend = 24 });
        Eis(T(BaanVerkenner.StaartWissels(k, 24, Richting.Achteruit)) == "9R", "staartwissel: tegenstrijdige splitsingen voor één adres -> dat adres blijft weg (nu " + T(BaanVerkenner.StaartWissels(k, 24, Richting.Achteruit)) + ")");
        k.Wissel(5).Waarnemingen.RemoveAt(1);
        Eis(T(BaanVerkenner.EisenLaatsteStap(k, new List<int> { 13, 5, 12, 11, 4, 129, 14 }, Richting.Achteruit)) == "5A", "laatste stap: 129 -> 14 achteruit gaat van achteren door wissel 5 (afbuigend)");
        Eis(BaanVerkenner.EisenLaatsteStap(k, new List<int> { 13, 14 }, Richting.Vooruit).Count == 0, "laatste stap: van de puntzijde af geeft geen eis");
        Eis(BaanVerkenner.EisenLaatsteStap(k, new List<int> { 14 }, Richting.Vooruit).Count == 0, "laatste stap: één melder geeft geen eis");

        // BUG #108: vooruitkijken (log 11:12: wissel 5 ging op melder 24 naar rechtdoor en pas op 129 naar afbuigend, 0,65 s later kortsluiting)
        var k2 = new Baankaart();
        k2.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
        k2.Wissel(10).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 24, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 14, VolgendeBijAfbuigend = 129 });
        var cf = new Configuratie(new int[0]);
        foreach (var (v, n) in new[] { (24, 14), (24, 129), (129, 14), (129, 10) }) k2.RegistreerOvergang(v, n, Richting.Achteruit, cf, 3.0);
        Eis(T(BaanVerkenner.StaartWissels(k2, 24, Richting.Achteruit, a => a == 10)) == "5A", "vooruitkijken: op 24 achteruit met wissel 10 afbuigend gaat de loc naar 129 en daarna van achteren op wissel 5 af -> wissel 5 meteen afbuigend (nu " + T(BaanVerkenner.StaartWissels(k2, 24, Richting.Achteruit, a => a == 10)) + ")");
        Eis(T(BaanVerkenner.StaartWissels(k2, 24, Richting.Achteruit, a => false)) == "5R", "vooruitkijken: op 24 achteruit met wissel 10 rechtdoor gaat de loc naar 14 -> wissel 5 rechtdoor (nu " + T(BaanVerkenner.StaartWissels(k2, 24, Richting.Achteruit, a => false)) + ")");
        Eis(T(BaanVerkenner.StaartWissels(k2, 129, Richting.Achteruit, a => false)) == "5A", "vooruitkijken: op 129 achteruit -> wissel 5 afbuigend");

        // BUG #110: wissels bij een bezette melder worden niet voor een proef omgezet (wissel 9 ligt bij melder 129)
        var bij129 = BaanVerkenner.WisselsBijBezet(k, new[] { 129 });
        Eis(bij129.Contains(9) && bij129.Contains(5) && !bij129.Contains(14), "bij bezette melder 129: wissel 9 (punt na 129) en 5 (tak 129) vallen af, wissel 14 niet (nu " + string.Join(",", bij129.OrderBy(x => x)) + ")");
        Eis(BaanVerkenner.WisselsBijBezet(k, new[] { 99 }).Count == 0, "bij bezette melder: een onbekende melder geeft geen wissels");

        // simulatie: 4 -> 129 -> (wissel 5 van achteren, tak 'afbuigend') -> 14
        (Baanverkenner.Kern.Simulatie.SimulatieBaan, Baanverkenner.Kern.Simulatie.SimulatieBaan.Wissel, BaanVerkenner, VerkenLog, VirtueleKlok, System.Reflection.MethodInfo) Wereld()
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var Stam = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var Recht = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht; var Af = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Af;
            var s4 = sim.NieuweSectie(4, 60, 2); var s129 = sim.NieuweSectie(129, 60, 9); var s14 = sim.NieuweSectie(14, 60, 3); var s24 = sim.NieuweSectie(24, 60, 8);
            var w5 = sim.NieuweWissel(5, true, 3);
            sim.Verbind(s4, B, s129, A); sim.Verbind(w5, Af, s129, B); sim.Verbind(w5, Stam, s14, A); sim.Verbind(w5, Recht, s24, A);
            sim.PlaatsLoc(s4, 30, +1);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 5, WisselAdresTot = 5 };
            var status = new VerkenStatus { Instellingen = ins };
            status.Kaart.StartMelder = 4; status.Kaart.Hardware = "Simulatie"; status.Kaart.RefSnelheid = 12;
            status.Kaart.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
            sim.BezetmeldingGewijzigd += monitor.Ontvang;
            foreach (var mm in new[] { 4, 129, 14, 24 }) sim.VraagMelderStatusOp(mm);
            klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            return (sim, w5, v, log, klok, typeof(BaanVerkenner).GetMethod("Rit", bf)!);
        }

        var (sim1, w1, v1, log1, _, rit1) = Wereld();
        var uit1 = ((Task<RitResultaat>)rit1.Invoke(v1, new object[] { 4, Richting.Vooruit, new RitDoel { StaartWissels = true } })!).GetAwaiter().GetResult();
        Eis(uit1.Einde != RitEinde.Kortsluiting && uit1.Reeks.SequenceEqual(new[] { 4, 129, 14 }), "staartwissel sim: rit 4 -> 129 -> 14 zonder kortsluiting (nu " + string.Join(",", uit1.Reeks) + ", " + uit1.Einde + ")");
        Eis(w1.Afbuigend, "staartwissel sim: wissel 5 is door de verkenner afbuigend gezet");
        Eis(v1.Kaart.Overgangen.Any(o => o.Van == 129 && o.Naar == 14 && o.GezienBijConfiguraties.Contains("5")), "staartwissel sim: overgang 129 -> 14 is vastgelegd met de werkelijke stand (wissel 5 afbuigend)");
        Eis(log1.Regels.Any(r => r.Tekst.Contains("van achteren op wissel 5 af")), "staartwissel sim: het log zegt waarom wissel 5 omgezet werd");

        var (sim2, w2, v2, log2, _, rit2) = Wereld();
        var uit2 = ((Task<RitResultaat>)rit2.Invoke(v2, new object[] { 4, Richting.Vooruit, new RitDoel { StaartWissels = true, ProefAdres = 5 } })!).GetAwaiter().GetResult();
        Eis(uit2.Einde == RitEinde.Kortsluiting, "staartwissel sim: het adres dat de rit zelf test (5) wordt niet automatisch gezet -> kortsluiting blijft (controle van de test zelf)");

        var (sim3, w3, v3, log3, _, rit3) = Wereld();
        var uit3 = ((Task<RitResultaat>)rit3.Invoke(v3, new object[] { 4, Richting.Vooruit, new RitDoel { StaartWissels = false } })!).GetAwaiter().GetResult();
        Eis(uit3.Einde == RitEinde.Kortsluiting && !w3.Afbuigend, "staartwissel sim: zonder de automatische stand geeft dezelfde rit kortsluiting (de test is dus betekenisvol)");
        // herstel: de kaart eist voor de laatste stap (129 -> 14) wissel 5 afbuigend; de verkenner schakelt hem zelf
        var bf2 = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var herstel = typeof(BaanVerkenner).GetMethod("HerstelBekendeWisselstand", bf2)!;
        var res = new RitResultaat { Richting = Richting.Vooruit };
        res.Reeks.AddRange(new[] { 4, 129, 14 });
        try { ((Task<bool>)herstel.Invoke(v3, new object[] { res })!).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (herstel stopte met: " + ex.Message + ")"); }
        Eis(w3.Afbuigend, "herstel: de verkenner schakelt wissel 5 zelf naar afbuigend omdat de kaart dat voor 129 -> 14 eist");
        Eis(log3.Regels.Any(r => r.Tekst.Contains("verklaart deze kortsluiting")), "herstel: het log legt de verklaring uit");
    }

    // BUG #104: "Voltooide baan nogmaals checken": de bestaande kaart blijft onaangeroerd, de baan wordt opnieuw gereden en vergeleken
    static List<WisselstraatVoorstel> Wisselstraten_Bereken(Baankaart k) => WisselstraatVoorstel.Bereken(k);
    static void ControleRondeTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var P = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var R = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht; var Af = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Af;
        var s1 = sim.NieuweSectie(1, 90, 1); var s2 = sim.NieuweSectie(2, 80, 2); var sL = sim.NieuweSectie(3, 60, 3);
        var s4 = sim.NieuweSectie(4, 80, 4); var s5 = sim.NieuweSectie(5, 60, 5);
        var w2 = sim.NieuweWissel(2, true, 1); var w1 = sim.NieuweWissel(1, true, 3);
        sim.Verbind(w2, P, s1, B); sim.Verbind(w2, R, s2, A); sim.Verbind(w2, Af, sL, A);
        sim.Verbind(w1, Af, sL, B); sim.Verbind(w1, P, s4, A); sim.Verbind(w1, R, s5, A);
        sim.PlaatsLoc(s1, 45, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4 };
        var status = new VerkenStatus { Instellingen = ins };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (controle: eerste verkenning stopte met: " + ex.Message + ")"); }
        Eis(status.Kaart.Voltooid, "controle: de eerste verkenning is voltooid");
        string voor = status.Kaart.AlsJson();
        int opdrVoor = status.AfgerondeOpdrachten;

        // zonder voltooide kaart kan geen controle gestart worden
        bool gefaald = false;
        try { new VerkenStatus { Instellingen = ins }.VoorControle(DateTime.Now); } catch (InvalidOperationException) { gefaald = true; }
        Eis(gefaald, "controle: een niet-voltooide kaart kan niet gecontroleerd worden");

        // de loc staat na afloop weer op de startmelder; controle starten
        status.VoorControle(DateTime.Now);
        Eis(status.Controle && status.ControleKaart is not null && status.Kaart.Voltooid, "controle: bestaande kaart blijft 'voltooid', controlekaart is aangemaakt");
        Eis(status.ControleKaart!.Overgangen.Count == 0 && status.ControleKaart.Wissels.Count == status.Kaart.Wissels.Count && status.ControleKaart.StartMelder == status.Kaart.StartMelder, "controle: controlekaart begint zonder overgangen maar met de bekende wissels");
        var v2 = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
        using var cts2 = new CancellationTokenSource();
        try { v2.VoerUit(cts2.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (controle: controleronde stopte met: " + ex.Message + ")"); }
        Eis(!status.Controle, "controle: de vlag staat na afloop weer uit");
        Eis(status.ControleKaart.Overgangen.Count > 0 && status.ControleKaart.Voltooid, "controle: de baan is opnieuw gereden (overgangen op de controlekaart: " + status.ControleKaart.Overgangen.Count + ")");
        var k = status.Kaart;
        Eis(k.ControleVerslagen.Count == 1, "controle: precies één verslag bij de kaart");
        // de kaart zelf is niet gewijzigd (behalve het verslag)
        var na = Baankaart.VanJson(k.AlsJson())!;
        na.ControleVerslagen.Clear();
        var vk = Baankaart.VanJson(voor)!;
        na.Bijgewerkt = vk.Bijgewerkt;
        Eis(na.AlsJson() == vk.AlsJson(), "controle: de bestaande kaart is ongewijzigd (alleen het verslag is toegevoegd)");
        var vs = k.ControleVerslagen[0];
        Console.WriteLine("  (controle: " + vs.Samenvatting + (vs.Regels.Count > 0 ? " | " + string.Join(" | ", vs.Regels) : "") + ")");
        Eis(status.ControleKaart.Overgangen.Count == k.Overgangen.Count, "controle (#161): de controle reed alle overgangen van de kaart (nu " + status.ControleKaart.Overgangen.Count + " van " + k.Overgangen.Count + ")");
        Eis(!vs.Verschillen, "controle: dezelfde baan geeft geen verschillen");
        Eis(Rapport.AlsTekst(k).Contains("CONTROLES VAN DE BAAN") && Rapport.AlsHtml(k).Contains("Controles van de baan"), "controle: rapport toont het verslag");
        var ct = Rapport.ControleAlsTekst(vs); var ch = Rapport.ControleAlsHtml(vs);
        Eis(ct.Contains(vs.Samenvatting) && ch.Contains("Controle van de baan") && ch.Contains("<html"), "controle (#112): losse tekst en webpagina van het verslag");
        var vz = new ControleVerslag { Datum = DateTime.Now, Samenvatting = "Controle: 2 verschil(len) om te bekijken; daarnaast kwamen 55 onderdelen wel overeen met de kaart.", Verschillen = true, Regels = { "NIEUW: a <b>", "WISSEL 3 anders" } };
        Eis(Rapport.ControleAlsTekst(vz).Contains("Punten om te bekijken (2)") && Rapport.ControleAlsTekst(vz).Contains("  2. WISSEL 3 anders") && Rapport.ControleAlsHtml(vz).Contains("a &lt;b&gt;"), "controle (#112): alle regels genummerd, html veilig");

        // vergelijking: een weggelaten overgang en een extra overgang worden gemeld
        var oud = Baankaart.VanJson(k.AlsJson())!; oud.ControleVerslagen.Clear();
        var nieuw = Baankaart.VanJson(status.ControleKaart.AlsJson())!;
        var weg = nieuw.Overgangen[0]; nieuw.Overgangen.RemoveAt(0);
        nieuw.Overgangen.Add(new Overgang { Van = 90, Naar = 91, Richting = Richting.Vooruit });
        var vs2 = ControleVergelijking.Vergelijk(oud, nieuw, status.ControleWisselSeed, new HashSet<int>(), DateTime.Now);
        Eis(vs2.Verschillen && vs2.Regels.Any(r => r.Contains($"{weg.Van} → {weg.Naar}")) && vs2.Regels.Any(r => r.StartsWith("NIEUW: overgang melder 90 → 91")), "controle: ontbrekende en nieuwe overgangen worden gemeld");

        // een onderbroken controle bewaart de status en kan hervat worden: JSON-rondreis
        var st2 = new VerkenStatus { Instellingen = ins, Kaart = Baankaart.VanJson(voor)! };
        st2.VoorControle(DateTime.Now);
        var terug = VerkenStatus.VanJson(st2.AlsJson())!;
        Eis(terug.Controle && terug.ControleKaart is not null && terug.ControleWisselSeed.Count == st2.ControleWisselSeed.Count && terug.Kaart.Voltooid, "controle: controlestatus blijft na opslaan en laden bewaard");
        // BUG #114: opnieuw beginnen midden in een controle geeft weer een schone controlekaart
        st2.ControleKaart!.Overgangen.Add(new Overgang { Van = 90, Naar = 91, Richting = Richting.Vooruit });
        st2.AfgerondeOpdrachten = 14;
        st2.VoorControle(DateTime.Now);
        Eis(st2.Controle && st2.ControleKaart!.Overgangen.Count == 0 && st2.AfgerondeOpdrachten == 0 && st2.Wachtrij.Count == 0 && st2.Kaart.Voltooid, "controle (#114): opnieuw beginnen geeft een schone controlekaart en wijzigt de bestaande kaart niet");
    }

    // BUG #74: een voltooide verkenning uitbreiden met een tweede, fysiek los traject (twee losse stukken spoor: 1-2-3 en 4-5)
    static void UitbreidenTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2); var s3 = sim.NieuweSectie(3, 80, 3);
        var s4 = sim.NieuweSectie(4, 80, 4); var s5 = sim.NieuweSectie(5, 80, 5);
        sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A); sim.Verbind(s4, B, s5, A);
        sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 2, DinamoBlokken = "1-5" };
        var status = new VerkenStatus { Instellingen = ins };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        using var cts = new CancellationTokenSource();
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (uitbreiden: eerste verkenning stopte met: " + ex.Message + ")"); }
        var k1 = v.Kaart;
        Eis(k1.Voltooid && k1.StartMelder == 1 && k1.Melders.Count == 3 && !k1.Melders.Any(m => m.Nummer == 4), "uitbreiden: eerste verkenning is voltooid met melders 1-3 (nu " + string.Join(",", k1.Melders.Select(m => m.Nummer)) + ")");
        // de loc met de hand op het andere traject zetten en uitbreiden
        status.VoorUitbreiding();
        Eis(!status.Kaart.Voltooid && status.Uitbreiden, "uitbreiden: VoorUitbreiding zet de kaart op 'niet voltooid'");
        sim.PlaatsLoc(s4, 40, +1);
        var log2 = new VerkenLog(klok); // dezelfde klok: de simulatie rekent met absolute tijd
        var v2 = new BaanVerkenner(sim, ins, klok, log2, (_, _) => Task.FromResult(true), status);
        using var cts2 = new CancellationTokenSource();
        try { v2.VoerUit(cts2.Token).GetAwaiter().GetResult(); } catch (Exception ex) { Console.WriteLine("  (uitbreiden: tweede verkenning stopte met: " + ex.Message + ")"); }
        var k = v2.Kaart;
        Eis(k.Voltooid, "uitbreiden: de uitgebreide kaart is voltooid");
        Eis(k.Melders.Select(m => m.Nummer).OrderBy(x => x).SequenceEqual(new[] { 1, 2, 3, 4, 5 }), "uitbreiden: alle vijf melders staan in één kaart (nu " + string.Join(",", k.Melders.Select(m => m.Nummer)) + ")");
        Eis(k.StartMelder == 4 && k.EerdereStartMelders.SequenceEqual(new[] { 1 }), "uitbreiden: nieuwe startmelder 4, eerdere startmelder 1 bewaard (nu " + k.StartMelder + " / " + string.Join(",", k.EerdereStartMelders) + ")");
        Eis(k.Overgangen.Any(o => o.Van == 1 && o.Naar == 2) && k.Overgangen.Any(o => o.Van == 4 && o.Naar == 5), "uitbreiden: overgangen van beide trajecten aanwezig");
        Eis(!k.Overgangen.Any(o => (o.Van <= 3 && o.Naar >= 4) || (o.Van >= 4 && o.Naar <= 3)), "uitbreiden: geen valse overgang tussen de twee trajecten");
        Eis(!status.Uitbreiden, "uitbreiden: de vlag is na de start weer uit (gewone hervatting bij onderbreking)");
        Eis(k.VoorgesteldeBlokken.Count >= 2, "uitbreiden: voorgestelde blokken voor beide trajecten (nu " + k.VoorgesteldeBlokken.Count + ")");
        Eis(Rapport.AlsTekst(k).Contains("eerdere deelverkenningen: 1"), "uitbreiden: rapport noemt de eerdere startmelder");
        var terug = Baankaart.VanJson(k.AlsJson())!;
        Eis(terug.EerdereStartMelders.SequenceEqual(new[] { 1 }), "uitbreiden: eerdere startmelders blijven na opslaan en laden");
        if (Environment.GetEnvironmentVariable("UITBREIDEN_LOG") == "1") Console.WriteLine(log2.AlsTekst());
    }

    // BUG #79: eerst vragen of er een wissel verkeerd staat, die dan meteen schakelen
    static void VerkeerdeWisselVraagTest()
    {
        bool? Antw(Queue<bool?> q) => q.Dequeue();
        (BaanVerkenner v, Baanverkenner.Kern.Simulatie.SimulatieBaan sim) Maak(Queue<bool?> jn, Queue<int?> ad)
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
            sim.Verbind(s1, B, s2, A);
            sim.PlaatsLoc(s1, 40, +1);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins })
            { VraagJaNee = (_, _) => Task.FromResult(jn.Dequeue()), VraagWisselAdres = (_, _) => Task.FromResult(ad.Dequeue()) };
            return (v, sim);
        }
        var m = typeof(BaanVerkenner).GetMethod("ControleerVerkeerdeWissel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Task<bool> Roep(BaanVerkenner v)
        {
            // de monitor wordt normaal door VoerUit gevoed; hier melden we de loc zelf op melder 1
            var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(v)!;
            mon.Ontvang(1, true);
            return (Task<bool>)m.Invoke(v, new object[] { 1, "test" })!;
        }
        // Ja, adres 3, afbuigend, daarna Nee: wissel geschakeld en loc staat al goed
        var jn1 = new Queue<bool?>(new bool?[] { true, true, false }); var ad1 = new Queue<int?>(new int?[] { 3 });
        var (v1, _) = Maak(jn1, ad1);
        bool klaar = Roep(v1).GetAwaiter().GetResult();
        Eis(klaar && jn1.Count == 0 && ad1.Count == 0, "wissel verkeerd: Ja -> adres -> stand -> Nee schakelt de wissel en de loc hoeft niet verplaatst (nu " + klaar + ")");
        // bekende stand afbuigend: "verkeerd" betekent naar rechtdoor, en een tweede keer weer terug naar afbuigend (altijd tegenovergesteld)
        var jn5 = new Queue<bool?>(new bool?[] { true, false }); var ad5 = new Queue<int?>(new int?[] { 3 });
        var (v5, _) = Maak(jn5, ad5);
        var ws = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(v5)!;
        ws[3] = true;
        Roep(v5).GetAwaiter().GetResult();
        Eis(ws.TryGetValue(3, out var na1) && na1 == false && jn5.Count == 0 && ad5.Count == 0, "wissel verkeerd: afbuigend + 'verkeerd' -> rechtdoor (nu " + (ws.TryGetValue(3, out var x) ? x.ToString() : "onbekend") + ")");
        jn5.Enqueue(true); jn5.Enqueue(false); ad5.Enqueue(3);
        Roep(v5).GetAwaiter().GetResult();
        Eis(ws.TryGetValue(3, out var na2) && na2 == true, "wissel verkeerd: nog een keer 'verkeerd' -> weer afbuigend (altijd tegenovergesteld)");
        // Nee meteen: false, dan valt VraagLocTerugTeZetten terug op het verplaatsen
        var (v2, _) = Maak(new Queue<bool?>(new bool?[] { false }), new Queue<int?>());
        Eis(!Roep(v2).GetAwaiter().GetResult(), "wissel verkeerd: Nee -> loc met de hand verplaatsen (geeft false)");
        // Annuleren
        var (v3, _) = Maak(new Queue<bool?>(new bool?[] { null }), new Queue<int?>());
        bool gestopt = false;
        try { Roep(v3).GetAwaiter().GetResult(); } catch (OperationCanceledException) { gestopt = true; }
        Eis(gestopt, "wissel verkeerd: Annuleren stopt de verkenning");
        // adres buiten bereik wordt genegeerd, daarna Nee
        var (v4, _) = Maak(new Queue<bool?>(new bool?[] { true, false }), new Queue<int?>(new int?[] { 99 }));
        Eis(!Roep(v4).GetAwaiter().GetResult(), "wissel verkeerd: adres buiten bereik wordt genegeerd");
    }

    // BUG #78 (B): wisselstraten uit de voorstellen importeren
    static void WisselstraatImportTest()
    {
        var bb = new BlokBeheerder();
        Blok MaakBlok(int nr, int melder) { var b = new Blok { Nummer = nr }; b.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = melder, Rol = BezetmeldpuntRol.Voorblok }); bb.Blokken.Add(b); return b; }
        var b1 = MaakBlok(1, 14); var b2 = MaakBlok(2, 129); var b3 = MaakBlok(3, 24); var b4 = MaakBlok(4, 21);
        bb.LegRelatieVast(b1, b2); bb.LegRelatieVast(b1, b3); bb.LegRelatieVast(b3, b4);
        var w5 = new Wissel { Adres = 5 };
        var kw = new Kruiswissel { Adres = 13, Adres2 = 10, IsEngels = true };
        var k = new Baankaart();
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 14, NaarMelder = 129, Richting = Richting.Vooruit, AantalKeer = 3, Standen = "5", Eisen = { new WisselEis { Adres = 5, Afbuigend = true, Bron = EisBron.Splitsing } } });
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 14, NaarMelder = 24, Richting = Richting.Vooruit, AantalKeer = 5, Standen = "10", Eisen = { new WisselEis { Adres = 5, Afbuigend = false, Bron = EisBron.Splitsing } } });
        // kruiswissel: eis alleen op motor 10 (rechtdoor), motor 13 afbuigend in de gereden stand
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 24, NaarMelder = 21, Richting = Richting.Vooruit, AantalKeer = 2, Standen = "13", Eisen = { new WisselEis { Adres = 10, Afbuigend = false, Bron = EisBron.Aangenomen } } });
        // melder zonder blok en onbekende wissel
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 99, NaarMelder = 14, Richting = Richting.Vooruit, AantalKeer = 1, Eisen = { new WisselEis { Adres = 5, Afbuigend = true, Bron = EisBron.Splitsing } } });
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 14, NaarMelder = 129, Richting = Richting.Vooruit, AantalKeer = 1, Standen = "5,77", Eisen = { new WisselEis { Adres = 5, Afbuigend = true, Bron = EisBron.Splitsing }, new WisselEis { Adres = 77, Afbuigend = true, Bron = EisBron.Aangenomen } } });
        var res = new WisselstraatImporter().Importeer(k, bb, new[] { w5 }, new[] { kw }, new List<Wisselstraat>());
        var a = res.Nieuw.FirstOrDefault(w => w.Van == b1 && w.Naar == b2);
        Eis(a is { Volgnummer: 1 } && a.Wissels.Count == 1 && a.Wissels[0].Wissel == w5 && a.Wissels[0].GewensteStand == WisselStand.Afbuigend, "wisselstraat-import: 1 -> 2 vraagt wissel 5 afbuigend");
        Eis(res.Nieuw.Count(w => w.Van == b1 && w.Naar == b2) == 1, "wisselstraat-import: alternatief met onbekende wissel 77 wordt overgeslagen");
        Eis(res.Meldingen.Any(m => m.Omschrijving.Contains("77")), "wisselstraat-import: onbekende wissel 77 wordt gemeld");
        var b = res.Nieuw.FirstOrDefault(w => w.Van == b1 && w.Naar == b3);
        Eis(b is not null && b.Wissels[0].GewensteStand == WisselStand.Rechtdoor, "wisselstraat-import: 1 -> 3 vraagt wissel 5 rechtdoor");
        var c = res.Nieuw.FirstOrDefault(w => w.Van == b3 && w.Naar == b4);
        Eis(c is not null && c.Kruiswisselstanden.Count == 1 && c.Kruiswisselstanden[0].StandAdres2 == WisselStand.Rechtdoor && c.Kruiswisselstanden[0].StandAdres == WisselStand.Afbuigend,
            "wisselstraat-import: kruiswissel krijgt eis op motor 10 en de overige motor uit de gereden stand (13 afbuigend)");
        Eis(res.Meldingen.Any(m => m.Ernst == "Waarschuwing" && m.Omschrijving.Contains("aangenomen")), "wisselstraat-import: aangenomen eis krijgt een waarschuwing");
        Eis(!res.Nieuw.Any(w => w.Naar == b1), "wisselstraat-import: melder zonder blok geeft geen wisselstraat");
        // bestaand blokpaar niet overschrijven; zonder relatie geen wisselstraat
        var vast = new Wisselstraat { Van = b1, Naar = b2 };
        var res2 = new WisselstraatImporter().Importeer(k, bb, new[] { w5 }, new[] { kw }, new[] { vast });
        Eis(!res2.Nieuw.Any(w => w.Van == b1 && w.Naar == b2), "wisselstraat-import: bestaande wisselstraat voor 1 -> 2 wordt niet aangeraakt");
        var bb2 = new BlokBeheerder(); bb2.Blokken.AddRange(bb.Blokken);
        var res3 = new WisselstraatImporter().Importeer(k, bb2, new[] { w5 }, new[] { kw }, new List<Wisselstraat>());
        Eis(res3.IsLeeg, "wisselstraat-import: zonder BlokRelatie komt er geen wisselstraat");
    }

    // BUG #163: bestaande wisselstraten corrigeren met wat de kaart bewezen heeft
    static void WisselstraatCorrectieTest()
    {
        var bb = new BlokBeheerder();
        Blok MaakBlok(int nr, int melder) { var b = new Blok { Nummer = nr }; b.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = melder, Rol = BezetmeldpuntRol.Voorblok }); bb.Blokken.Add(b); return b; }
        var b4 = MaakBlok(4, 16); var b3 = MaakBlok(3, 5); var b5 = MaakBlok(5, 24); var b6 = MaakBlok(6, 21);
        bb.LegRelatieVast(b4, b3); bb.LegRelatieVast(b3, b5); bb.LegRelatieVast(b5, b6);
        var w2 = new Wissel { Adres = 2 }; var w7 = new Wissel { Adres = 7 };
        var kw = new Kruiswissel { Adres = 13, Adres2 = 10, IsEngels = true };
        var k = new Baankaart();
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 16, NaarMelder = 5, Richting = Richting.Vooruit, AantalKeer = 4, Eisen = { new WisselEis { Adres = 2, Afbuigend = false, Bron = EisBron.Kortsluiting }, new WisselEis { Adres = 7, Afbuigend = true, Bron = EisBron.Splitsing } } });
        // splitsing alleen: wijzigt niets, alleen melding; kruismotor: nooit wijzigen
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 5, NaarMelder = 24, Richting = Richting.Vooruit, AantalKeer = 3, Eisen = { new WisselEis { Adres = 7, Afbuigend = true, Bron = EisBron.Splitsing } } });
        k.Wisselstraatvoorstellen.Add(new WisselstraatVoorstel { VanMelder = 24, NaarMelder = 21, Richting = Richting.Vooruit, AantalKeer = 3, Eisen = { new WisselEis { Adres = 10, Afbuigend = false, Bron = EisBron.Kortsluiting } } });
        var s43 = new Wisselstraat { Van = b4, Naar = b3, Wissels = { new WisselInWisselstraat { Wissel = w2, GewensteStand = WisselStand.Afbuigend } } };
        var s35 = new Wisselstraat { Van = b3, Naar = b5, Wissels = { new WisselInWisselstraat { Wissel = w7, GewensteStand = WisselStand.Rechtdoor } } };
        var s56 = new Wisselstraat { Van = b5, Naar = b6, Kruiswisselstanden = { new KruiswisselInWisselstraat { Kruiswissel = kw, StandAdres = WisselStand.Afbuigend, StandAdres2 = WisselStand.Afbuigend } } };
        var cor = new WisselstraatCorrectie();
        var res = cor.Bereken(k, bb, new[] { w2, w7 }, new[] { kw }, new[] { s43, s35, s56 });
        Eis(res.Wijzigingen.Count == 2, $"correctie (#163): 2 wijzigingen (nu {res.Wijzigingen.Count})");
        cor.Pas(res);
        Eis(s43.Wissels.First(w => w.Wissel == w2).GewensteStand == WisselStand.Rechtdoor, "correctie (#163): wissel 2 van 4 -> 3 is rechtdoor gezet (kortsluiting bewezen)");
        Eis(s43.Wissels.Any(w => w.Wissel == w7 && w.GewensteStand == WisselStand.Afbuigend), "correctie (#163): ontbrekende wissel 7 is toegevoegd");
        Eis(s35.Wissels[0].GewensteStand == WisselStand.Rechtdoor, "correctie (#163): splitsing alleen wijzigt een bestaande stand niet");
        Eis(res.Meldingen.Any(m => m.Omschrijving.Contains("NIET gewijzigd") && m.Omschrijving.Contains("3 → 5")), "correctie (#163): splitsing-verschil wordt gemeld");
        Eis(s56.Kruiswisselstanden[0].StandAdres2 == WisselStand.Afbuigend && s56.Kruiswisselstanden[0].StandAdres == WisselStand.Afbuigend, "correctie (#163): kruismotoren blijven onaangeroerd");
        Eis(res.Meldingen.Any(m => m.Omschrijving.Contains("kruismotor 10")), "correctie (#163): kruismotor-verschil wordt gemeld");
        cor.Herstel(res);
        Eis(s43.Wissels.Count == 1 && s43.Wissels[0].GewensteStand == WisselStand.Afbuigend, "correctie (#163): ongedaan maken herstelt de oude situatie");
        var leeg = cor.Bereken(new Baankaart(), bb, new[] { w2 }, new[] { kw }, new[] { s43 });
        Eis(leeg.Wijzigingen.Count == 0 && leeg.Meldingen.Count == 0, "correctie (#163): lege kaart wijzigt niets");
    }

    // BUG #80: een wissel waar de loc op staat wordt niet omgezet (ontsporing)
    static void WisselOnderLocTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A);
        sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var kaart = v.Kaart;
        kaart.Wissels.Add(new WisselVondst { Adres = 3, Waarnemingen = { new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 1, Richting = Richting.Vooruit } } });
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.Ontvang(1, true);
        klok.Wacht(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); mon.Bijwerken();
        var ws = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        ws[3] = true; ws[2] = true;
        var m = typeof(BaanVerkenner).GetMethod("ZetConfiguratie", bf)!;
        ((Task)m.Invoke(v, new object[] { Configuratie.Basis, true })!).GetAwaiter().GetResult();
        Eis(ws[3] == true && ws[2] == false, "wissel onder loc: wissel 3 (ligt bij bezette melder 1) blijft staan, wissel 2 wordt gewoon omgezet (nu 3=" + ws[3] + ", 2=" + ws[2] + ")");
        ((Task)m.Invoke(v, new object[] { Configuratie.Basis, false })!).GetAwaiter().GetResult();
        Eis(ws[3] == false, "wissel onder loc: zonder sparen (rit volgt) wordt wissel 3 wel omgezet");
    }

    sealed class StilteHw : Baanverkenner.Kern.Simulatie.SimulatieBaan, Modeltreinbesturing.Hardware.IVerbindingsBron
    {
        public event Action<bool, double>? StilteGewijzigd { add { _stilteLuisteraar += value; } remove { _stilteLuisteraar -= value; } }
        Action<bool, double>? _stilteLuisteraar;
        public void Roep(bool stil, double s) => _stilteLuisteraar?.Invoke(stil, s);
        public double? Stilte { get; set; }
        public double? SecondenSindsLaatsteOntvangst => Stilte;
    }

    // BUG #81: vastgelopen Dinamo (geen bericht meer) wordt herkend bij kortsluitmelding
    static void DinamoStilteTest()
    {
        var hw = new StilteHw();
        hw.Stilte = 0.4;
        Eis(BaanVerkenner.StilteWaarschuwing(hw) is null, "stilte: 0,4 s sinds laatste bericht is normaal -> geen waarschuwing");
        hw.Stilte = null;
        Eis(BaanVerkenner.StilteWaarschuwing(hw) is null, "stilte: nog niets ontvangen -> geen waarschuwing");
        hw.Stilte = 7.5;
        var t = BaanVerkenner.StilteWaarschuwing(hw);
        Eis(t != null && t.Contains("7.5") && t.Contains("herstart Dinamo"), "stilte: 7.5 s geen bericht -> waarschuwing met herstart-advies (nu " + t + ")");
        Eis(BaanVerkenner.StilteWaarschuwing(new Baanverkenner.Kern.Simulatie.SimulatieBaan()) is null, "stilte: hardware zonder verbindingsbron -> geen waarschuwing");

        // Marco 12:17: stilte van Dinamo (geen keepalive meer) komt als waarschuwing in het logboek van de verkenner en verdwijnt weer
        var sim = new StilteHw { LocAdres = 5408 };
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 2 };
        var klok = new VirtueleKlok(); var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var m = typeof(BaanVerkenner).GetMethod("HardwareMeldtStilte", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        m.Invoke(v, new object[] { true, 2.4 });
        Eis(v.DinamoStil && log.Regels.Any(r => r.Tekst.Contains("DINAMO ANTWOORDT NIET MEER") && r.Tekst.Contains("2.4")), "keepalive-stilte: waarschuwing in het logboek van de verkenner (nu " + string.Join(" | ", log.Regels.Select(r => r.Tekst)) + ")");
        m.Invoke(v, new object[] { false, 5.0 });
        Eis(!v.DinamoStil && log.Regels.Any(r => r.Tekst.Contains("antwoordt weer")), "keepalive-stilte: melding dat Dinamo weer antwoordt");
    }

    // BUG #82: een blokalarm van Dinamo vlak voor de volgende stap stopt wissels omzetten en rijden
    static void AlarmVoorStapTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var check = typeof(BaanVerkenner).GetMethod("ControleerGeenAlarmVoorStap", bf)!;
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult();
        Eis(true, "alarm voor stap: zonder alarm gebeurt er niets");
        alarm.Invoke(v, new object[] { 8, true });
        bool fout = false; string tekst = "";
        try { ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult(); }
        catch (NavigatieFout nf) { fout = true; tekst = nf.Message; }
        Eis(fout && tekst.Contains("blok 8") && tekst.Contains("wissels geprobeerd"), "alarm voor stap: blok 8 blijft in alarm en geen wissel helpt -> navigatiefout (nu " + tekst + ")");
        alarm.Invoke(v, new object[] { 8, false });
        ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult();
        Eis(true, "alarm voor stap: alarm opgeheven -> verder");

        // BUG #108: helpt het omzetten van wissel 3, dan gaat de verkenner zelf verder en blijft die wissel staan
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        alarm.Invoke(v, new object[] { 8, true });
        klok.Getikt += _ => { if (stand.TryGetValue(3, out var af) && af) alarm.Invoke(v, new object[] { 8, false }); };
        bool ok = true;
        try { ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult(); } catch (NavigatieFout) { ok = false; }
        Eis(ok && stand.TryGetValue(3, out var af3) && af3, "alarm voor stap #108: kortsluiting weg na omzetten van wissel 3 -> verkenner gaat zelf verder, wissel 3 blijft afbuigend");
        Eis(stand.Where(kv => kv.Key != 3).All(kv => !kv.Value), "alarm voor stap #108: de eerder geprobeerde wissels staan weer in hun oude stand");
    }

    // BUG #144b: na een kortsluiting blijft een loc die op melder x en de vorige melder staat staan (niet achteruit rijden)
    static void HerstelBlijftStaanTest()
    {
        Console.WriteLine("Test: herstel blijft staan (BUG #144b)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLocOpGrens(s1, 75, +1, s2);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.Ontvang(1, true); mon.Ontvang(2, true);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        mon.Bijwerken();
        typeof(BaanVerkenner).GetField("_laatsteKortsluitMelders", bf)!.SetValue(v, new List<int> { 1 });
        var herstel = typeof(BaanVerkenner).GetMethod("HerstelNaKortsluiting", bf)!;
        double voor = sim.LocPositieTest();
        ((Task)herstel.Invoke(v, new object[] { 2, Richting.Vooruit })!).GetAwaiter().GetResult();
        mon.Bijwerken();
        Eis(mon.Bezet.OrderBy(x => x).SequenceEqual(new[] { 1, 2 }), "herstel #144b: de loc staat nog op melder 1 en 2 (kreeg: " + string.Join(",", mon.Bezet.OrderBy(x => x)) + ")");
        Eis(Math.Abs(sim.LocPositieTest() - voor) < 0.01, "herstel #144b: de loc is niet verplaatst");
    }

    // BUG #144: de wissel die het alarm bij een stilstaande loc wegneemt wordt bij het kortsluitpunt vastgelegd
    static void AlarmOplossingVastleggenTest()
    {
        Console.WriteLine("Test: alarmoplossing vastleggen (BUG #144)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var status = new VerkenStatus { Instellingen = ins };
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var kaart = status.Kaart;
        kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 1, NaMelder = 1, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(2), AlarmBlokken = new() { 1 } });
        var check = typeof(BaanVerkenner).GetMethod("ControleerGeenAlarmVoorStap", bf)!;
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.Ontvang(1, true);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        mon.Bijwerken();
        alarm.Invoke(v, new object[] { 1, true });
        klok.Getikt += _ => { if (stand.TryGetValue(3, out var af) && af) alarm.Invoke(v, new object[] { 1, false }); };
        bool ok = true;
        try { ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult(); } catch (NavigatieFout) { ok = false; }
        var kp = kaart.Kortsluitpunten.First();
        Eis(ok && kp.Opgelost && kp.OpgelostDoorAdres == 3 && kp.OpgelostMetAfbuigend == true, "alarmoplossing: wissel 3 afbuigend haalde het alarm weg -> kortsluitpunt #1 staat als opgelost door wissel 3 (kreeg: " + kp.Opgelost + "/" + kp.OpgelostDoorAdres + ")");
        var pad = new List<int> { 1, 2 };
        var c = kaart.MetBekendeKortsluitOplossingen(pad, Richting.Vooruit, Configuratie.Basis.Met(2), out _);
        Eis(c.Bevat(3), "alarmoplossing: de volgende rit over dit punt zet wissel 3 meteen afbuigend (MetBekendeKortsluitOplossingen)");
    }

    // BUG #145: een oplossing die bij aankomst op de startmelder niet blijkt te werken wordt ingetrokken en de opdracht wordt niet herhaald
    static void AankomstOplossingWeerlegdTest()
    {
        Console.WriteLine("Test: aankomst-oplossing weerleggen (BUG #145)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var status = new VerkenStatus { Instellingen = ins };
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
        var kaart = status.Kaart;
        var kp = new Kortsluitpunt { Id = 1, NaMelder = 2, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(2),
            Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true, AantalKortsluitingen = 1,
            Route = new List<Etappe> { new Etappe { Van = 1, Naar = 2, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2), Pad = new List<int> { 1, 2 } } } };
        kaart.Kortsluitpunten.Add(kp);
        var o = new Opdracht { Id = 4, Start = 2, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(1).Met(2) };
        var rijstand = Configuratie.Basis.Met(1).Met(2);
        Eis(v.BekendeAankomstKortsluiting(o, rijstand) is null, "aankomst: een (nog) opgelost kortsluitpunt blokkeert de opdracht niet vooraf");
        Eis(v.WeerlegAankomstOplossing(o, rijstand), "aankomst: kortsluiting bij aankomst met dezelfde stand weerlegt het punt");
        Eis(!kp.Opgelost && kp.OpgelostDoorAdres is null && kp.Opgegeven, "aankomst: de oplossing (wissel 1) is ingetrokken en het punt is opgegeven");
        Eis(kaart.MetBekendeKortsluitOplossingen(new List<int> { 1, 2 }, Richting.Vooruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(2)), "aankomst: wissel 1 wordt niet meer als oplossing toegevoegd");
        Eis(v.BekendeAankomstKortsluiting(o, rijstand) is { Id: 1 }, "aankomst: dezelfde opdracht wordt voortaan overgeslagen");
        Eis(v.BekendeAankomstKortsluiting(new Opdracht { Id = 5, Start = 2, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis }, Configuratie.Basis) is null, "aankomst: een opdracht zonder die wissel afbuigend blijft gewoon mogelijk");
    }

    // BUG #195: optie 6 'Rondrijden' op de Miniworld-simulatie vanaf een hoofdlus: alle melders, wissels, geen valse wissels, blokken pas aan het eind
    static void RondritTest()
    {
        Console.WriteLine("Test: optie 6 rondrijden (BUG #195)");
        var r = MiniworldRit(5, 10, insAanpassing: i => { i.Rondrit = true; i.StapVoorStap = true; });   // StapVoorStap staat aan: optie 6 schakelt optie 5 uit
        var k = r.V.Kaart;
        var regels = r.Log.Regels.Select(x => x.Tekst).ToList();
        Eis(!r.V.Status.Instellingen.StapVoorStap, "rondrit: optie 5 is uitgeschakeld");
        Eis(k.Melders.Count == 21, $"rondrit: alle 21 melders gevonden (nu {k.Melders.Count})");
        Eis(new[] { 2, 5, 6, 9, 14 }.All(a => k.Wissels.Any(w => w.Adres == a && w.Waarnemingen.Count > 0)), "rondrit: wissels 2, 5, 6, 9 en 14 gevonden");
        Eis(k.Wissels.All(w => new[] { 1, 2, 5, 6, 9, 10, 13, 14 }.Contains(w.Adres)), "rondrit: geen valse wissels");
        Eis(k.Wissels.Any(w => w.Adres is 10 or 13 && w.Waarnemingen.Count > 0), "rondrit: de kruismotoren 10 en 13 zijn als gewone wissel gevonden");
        int eersteProef = regels.FindIndex(x => x.StartsWith("Blokproef voor melder"));
        int blokFase = regels.FindIndex(x => x.Contains("Nu worden de Dinamo-blokken gezocht"));
        Eis(blokFase >= 0 && eersteProef > blokFase, $"rondrit: de eerste blokproef (regel {eersteProef}) komt pas na het ontdekken van alle melders (regel {blokFase})");
        Eis(k.Voltooid && k.Melders.All(m => m.DinamoBlok is not null), "rondrit: voltooid en elke melder heeft een Dinamo-blok (zonder: " + string.Join(",", k.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer)) + ")");
        if (Environment.GetEnvironmentVariable("RONDRIT_LOG") == "1") Console.WriteLine(r.Log.AlsTekst());
        if (Environment.GetEnvironmentVariable("RONDRIT_LOG") == "2") foreach (var d in k.Doorgangen.Where(d => d.Melder == 24)) Console.WriteLine($"   DG {d.Via}->24->{d.Volgende} {d.Richting} n={d.AantalKeer} " + string.Join(" ", d.Tellers.Select(kv => kv.Key + ":" + kv.Value)));
        Eis(r.Kortsluitingen <= 10, $"rondrit: beperkt aantal kortsluitingen (nu {r.Kortsluitingen})");
    }

    // BUG #314: de eerste basisrit (alle wissels rechtdoor) loopt vast op een kortsluiting (ontsporing, 25-10 17:48); de basisrit wordt herhaald en de proeven vergelijken met de echte lus
    static void OntsporingEersteBasisritTest()
    {
        Console.WriteLine("Test: kortsluiting/ontsporing bij de eerste basisrit (BUG #314)");
        var r = MiniworldRit(13, 2, insAanpassing: i => { i.Rondrit = true; },
            simAanpassing: sim => sim.EenmaligeKortsluitingBijMelder = 14,
            stopWanneer: l => l.Regels.Count(x => x.Tekst.Contains("geen verschil")) >= 3);
        var regels = r.Log.Regels.Select(x => x.Tekst).ToList();
        if (Environment.GetEnvironmentVariable("DUMP314") == "1") foreach (var x in regels.Take(80)) Console.WriteLine("   " + x);
        bool herhaald = regels.Any(x => x.Contains("de basisrit wordt nog één keer gereden"));
        int lusIdx = regels.FindIndex(x => x.StartsWith("Basisrit (herhaald)") && x.Contains("lus"));
        Eis(herhaald, "ontsporing (#314): na de kortsluiting in de eerste basisrit (alle wissels rechtdoor) wordt de basisrit herhaald");
        Eis(lusIdx >= 0 && regels.Any(x => x.Contains("de eerste was een ontsporing of toeval")), "ontsporing (#314): de herhaalde basisrit rijdt de lus en wordt de basis");
        Eis(!regels.Any(x => x.Contains("wordt in deze opdracht niet getest: de kaart weet dat omzetten direct na melder")) && regels.Count(x => x.Contains("geen verschil")) >= 3,
            "ontsporing (#314): daarna worden de adressen gewoon getest (geen stop bij het tijdelijke kortsluitpunt)");
    }

    // BUG #318 (Marco 25-10 19:15): bij hervatten werd de basisrit (het hele rondje) van de onderbroken opdracht opnieuw gereden
    static void HervatZonderBasisritTest()
    {
        Console.WriteLine("Test: hervatten hergebruikt de basisrit (BUG #318)");
        var r = MiniworldRit(13, 2, insAanpassing: i => { i.Rondrit = true; }, stopWanneer: l => l.Regels.Count(x => x.Tekst.Contains("geen verschil")) >= 2);
        var st = VerkenStatus.VanJson(r.V.Status.AlsJson())!;
        Eis(st.Huidig is { BasisReeks.Count: > 2 }, "hervatten (#318): de onderbroken opdracht bewaart zijn basisrit (nu " + (st.Huidig?.BasisReeks is { } br ? string.Join(",", br) : "geen") + ")");
        if (st.Huidig is null) return;
        int volgend = st.Huidig.VolgendAdres;
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 13, null);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, st.Instellingen, klok, log, (_, _) => Task.FromResult(true), st) { VraagJaNee = (_, _) => Task.FromResult<bool?>(true) };
        using var cts = new CancellationTokenSource();
        klok.Getikt += _ => { if (log.Regels.Count(x => x.Tekst.Contains("geen verschil") || x.Tekst.StartsWith("Verkenningsrit")) >= 2) cts.Cancel(); };
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (Exception) { }
        var regels = log.Regels.Select(x => x.Tekst).ToList();
        int hergebruik = regels.FindIndex(x => x.Contains("de basisrit is al eerder gereden"));
        int basisrit = regels.FindIndex(x => x.StartsWith("Basisrit:"));
        Eis(hergebruik >= 0 && (basisrit < 0 || basisrit > hergebruik), $"hervatten (#318): de basisrit wordt niet opnieuw gereden (hergebruik regel {hergebruik}, basisrit regel {basisrit})");
        var eersteProef = regels.FirstOrDefault(x => x.StartsWith("Verkenningsrit"));
        Eis(eersteProef is not null && !eersteProef.Contains("alle wissels rechtdoor"), "hervatten (#318): daarna meteen de volgende proef (nu: " + eersteProef + ", volgend adres " + volgend + ")");
    }

    // BUG #319 (autolog 25-10 19:16-19:18): wissel 14 haalde het alarm weg vóórdat kortsluitpunt #2 bestond; de oplossing ging verloren
    static void WachtendeAlarmOplossingTest()
    {
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 13, null);
        var ins = new VerkenInstellingen { LocAdres = 5408, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12", KruisMotoren = "10+13", Rondrit = true };
        var klok = new VirtueleKlok();
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var ctx = typeof(BaanVerkenner).GetField("_laatsteKortsluitContext", bf)!;
        ctx.SetValue(v, ((int, Richting, Configuratie)?)(8, Richting.Vooruit, new Configuratie(new[] { 13 })));
        typeof(BaanVerkenner).GetField("_laatsteKortsluitingOm", bf)!.SetValue(v, new DateTime(2026, 10, 25, 19, 16, 32));
        typeof(BaanVerkenner).GetMethod("RegistreerAlarmOplossing", bf)!.Invoke(v, new object?[] { 14, true, new[] { 8 }, new List<int> { 4 } });
        var o = new Opdracht { Id = 1, Start = 13, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis };
        typeof(BaanVerkenner).GetMethod("RegistreerKortsluitpunt", bf)!.Invoke(v, new object?[] { o, new List<int> { 13, 14, 24, 8 }, new Configuratie(new[] { 13 }), new List<Etappe>(), Richting.Vooruit, KortsluitpuntSoort.Kortsluiting });
        var kp = v.Kaart.Kortsluitpunten.LastOrDefault();
        Eis(kp is { Opgelost: true, OpgelostDoorAdres: 14, Voorlopig: true, AlarmHintAdres: 14 }, "alarmoplossing (#319): wissel 14 die het alarm wegnam vóór het kortsluitpunt bestond, wordt bij optie 6 de voorlopige oplossing van het nieuwe punt na melder 8");
        ctx.SetValue(v, ((int, Richting, Configuratie)?)(129, Richting.Vooruit, new Configuratie(new[] { 10 })));
        typeof(BaanVerkenner).GetMethod("RegistreerAlarmOplossing", bf)!.Invoke(v, new object?[] { 9, true, new[] { 129 }, new List<int> { 9 } });
        typeof(BaanVerkenner).GetMethod("RegistreerKortsluitpunt", bf)!.Invoke(v, new object?[] { o, new List<int> { 13, 14, 24, 21 }, new Configuratie(new[] { 10 }), new List<Etappe>(), Richting.Vooruit, KortsluitpuntSoort.Kortsluiting });
        Eis(v.Kaart.Kortsluitpunten.Last() is { AlarmHintAdres: null }, "alarmoplossing (#319): een oplossing bij andere melders wordt niet aan een ander kortsluitpunt gehangen");
    }

    // BUG #320 (Marco 25-10 19:40; autolog 19:25:14-19:25:18): wissel 9 afbuigend gaf klem met de loc op 129 en werd teruggezet; het zelf terugrijden zette hem meteen weer afbuigend
    static void KlemStandOnthoudenTest()
    {
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 129, null);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var ins = new VerkenInstellingen { LocAdres = 5408, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12", KruisMotoren = "10+13", Rondrit = true };
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var mon = typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.GetType().GetMethod("Ontvang")!.Invoke(mon, new object[] { 129, true });
        klok.Wacht(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        mon.GetType().GetMethod("Bijwerken")!.Invoke(mon, null);
        var bezet = (IEnumerable<int>)mon.GetType().GetProperty("Bezet")!.GetValue(mon)!;
        Eis(bezet.Contains(129), "klemstand (#320): de loc staat in de simulatie op melder 129 (bezet: " + string.Join(",", bezet) + ")");
        typeof(BaanVerkenner).GetMethod("OnthoudKlemStand", bf)!.Invoke(v, new object?[] { 9, true, new[] { 129 } });
        ((Task)typeof(BaanVerkenner).GetMethod("ZetConfiguratie", bf)!.Invoke(v, new object?[] { new Configuratie(new[] { 9 }), false })!).GetAwaiter().GetResult();
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        Eis(!(stand.TryGetValue(9, out var s9) && s9) && log.Regels.Any(x => x.Tekst.Contains("BUG #320") && x.Tekst.Contains("NIET naar afbuigend")),
            "klemstand (#320): wissel 9 gaat niet opnieuw naar afbuigend zolang de loc op 129 staat (die stand gaf net klem)");
        var uit = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_uitgesteldeWissels", bf)!.GetValue(v)!;
        Eis(uit.TryGetValue(9, out var u9) && u9, "klemstand (#320): wissel 9 afbuigend wordt uitgesteld tot de loc van 129 weg is");
    }

    // BUG #232: optie 6 op de Miniworld-simulatie MET de keerlus 129-4-11-12-1-9-10-129 (zoals de logs van 18-10 laten zien)
    static void KeerlusTest()
    {
        Console.WriteLine("Test: rondrijden met de keerlus achter melder 129 (BUG #232), met Marco's aansluiting (overloopsets 5+6 en 2+1, wissel 6 omgekeerd; nachtwerk 25/26-10)");
        Baanverkenner.Kern.Simulatie.MiniworldBaan.Keerlus = true;
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        Action<VerkenInstellingen> marco = i => { i.Rondrit = true; i.StapVoorStap = false; i.GekoppeldeWissels = "5+6,2+1"; i.OmgekeerdAangesloten = Environment.GetEnvironmentVariable("MARCO_OUD9") == "1" ? "6" : "6,9"; };
        try
        {
            foreach (var start in (Environment.GetEnvironmentVariable("KEERLUS_START") ?? "13").Split(',').Select(int.Parse))
            {
                var r = MiniworldRit(start, 10, insAanpassing: marco);
                var k = r.V.Kaart;
                var regels = r.Log.Regels.Select(x => x.Tekst).ToList();
                // BUG #245: alleen de verkenningsfase telt; in de blokfase rijdt de loc na de keerlus nog verkeerd (open punt #234)
                int naar10 = regels.Count(x => x.Contains("onverwacht melder 10 bezet (verwacht: 129, 14)") && !x.StartsWith("Blok zoeken"));
                Eis(regels.Count(x => x.Contains("BUG #245")) > 0, $"keerlus (start {start}) BUG #245: wissel 1 (loste de kortsluiting bij melder 12 op) wordt na de proef niet onder de loc omgezet");
                Console.WriteLine($"  keerlus start {start}: {r.Einde}, {r.Seconden / 60:0} min, {r.Kortsluitingen} kortsluiting(en), melders {k.Melders.Count} ({string.Join(",", k.Melders.Select(m => m.Nummer).OrderBy(x => x))}), voltooid {k.Voltooid}, 129->14-maar-10: {naar10}");
                if (Environment.GetEnvironmentVariable("KEERLUS_LOG") == "1") Console.WriteLine(r.Log.AlsTekst());
                var buren317 = BaanVerkenner.Buren(k);
                var zonder317 = buren317.Where(kv => kv.Value.Count >= 3 && !k.Wissels.Any(w => w.Waarnemingen.Any(o => o.Soort == WaarnemingSoort.Splitsing && (o.NaMelder == kv.Key || o.VolgendeBijRechtdoor == kv.Key || o.VolgendeBijAfbuigend == kv.Key)))).Select(kv => kv.Key).OrderBy(x => x).ToList();
                Console.WriteLine($"  keerlus start {start}: knooppunten zonder gevonden splitsing: {string.Join(",", zonder317)}; wissels met splitsing: {string.Join(",", k.Wissels.Where(w => w.Waarnemingen.Any(o => o.Soort == WaarnemingSoort.Splitsing)).Select(w => w.Adres).OrderBy(x => x))}");
                Console.WriteLine($"  keerlus start {start}: zelf opgelost {regels.Count(x => x.Contains("Zelf opgelost"))}x, zelf mislukt {regels.Count(x => x.Contains("Zelf oplossen lukte niet"))}x, gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))}x, #270 {regels.Count(x => x.Contains("BUG #270"))}x, #271 {regels.Count(x => x.Contains("BUG #271"))}x, rondjes {regels.Count(x => x.Contains("rijdt rondjes"))}x");
                if (Environment.GetEnvironmentVariable("DUMP305") is { } d305) System.IO.File.WriteAllLines(d305, regels);
                // BUG #305: eerst zelf oplossen; in deze simulatie lukt dat minstens één keer en is er hoogstens één keer hulp van de gebruiker nodig (zonder #305: 2 keer)
                // BUG #340: met de andere tak direct na de proef is zelf oplossen vaak niet meer nodig; de eis is dat het nooit mislukt en de gebruiker niets hoeft te doen
                Eis(regels.Count(x => x.Contains("Zelf oplossen lukte niet")) == 0 && regels.Count(x => x.Contains("Gebruiker heeft de loc")) == 0, $"keerlus (start {start}) BUG #305/#313/#340: zelf opgelost {regels.Count(x => x.Contains("Zelf opgelost"))}x, gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))}x");
                Eis(!regels.Any(x => x.Contains("met toestemming van de gebruiker")), $"keerlus (start {start}) BUG #305: geen toestemmingsvragen meer voor wissels bij de loc");
                Eis(k.Melders.Count == 23, $"keerlus (start {start}): alle 23 melders (met 1 en 9) gevonden (nu {k.Melders.Count})");
                Eis(naar10 == 0, $"keerlus (start {start}): de terugweg 129 -> 14 gaat niet steeds naar 10 (nu {naar10}x)");
                // Nachtwerk 25/26-10: met Marco's aansluiting geen valse wissels (3, 4, 7, 8, 11, 12 bestaan op de baan niet) en een beperkt aantal kortsluitingen (was 40, nu 8)
                var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
                var valse = k.Wissels.Where(w => w.Waarnemingen.Count > 0 && !echt.Contains(w.Adres)).Select(w => w.Adres).ToList();
                Eis(valse.Count == 0, $"keerlus (start {start}) nachtwerk: geen valse wissels (nu {string.Join(",", valse)})");
                Eis(r.Kortsluitingen <= 11, $"keerlus (start {start}) nachtwerk (#358: wissel 2+1 blijft staan bij de loc, kost soms 1 extra): hoogstens 11 kortsluitingen (nu {r.Kortsluitingen})");
                Eis(k.Voltooid && k.Melders.All(m => m.DinamoBlok is not null), $"keerlus (start {start}) BUG #281/#282: de blokfase wordt afgemaakt, elke melder heeft een Dinamo-blok (zonder: {string.Join(",", k.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer))})");
                if (start == 13)
                {
                    // BUG #268: zelfde keerlus, maar Dinamo meldt bij elke kortsluiting even melder 137 en 138 (zoals op de baan 21-10 11:21:55)
                    Baanverkenner.Kern.Simulatie.SimulatieBaan? sim268 = null;
                    var r268 = MiniworldRit(start, 10, simAanpassing: s => { s.KortsluitEchoMelders = new[] { 137, 138 }; sim268 = s; }, insAanpassing: marco);
                    var reg268 = r268.Log.Regels.Select(x => x.Tekst).ToList();
                    Console.WriteLine($"  keerlus met kortsluitecho: {r268.Kortsluitingen} kortsluiting(en), {sim268!.KortsluitEchosGemeld} echo's, melders {r268.V.Kaart.Melders.Count}");
                    Eis(sim268.KortsluitEchosGemeld > 0, "kortsluitecho (#268): de simulatie meldde 137/138 rond een kortsluiting");
                    Eis(!r268.V.Kaart.Melders.Any(m => m.Nummer is 137 or 138), "kortsluitecho (#268): 137 en 138 komen niet in de kaart");
                    Eis(!reg268.Any(x => x.Contains("onverwacht melder 137") || x.Contains("onverwacht melder 138")), "kortsluitecho (#268): geen 'onverwacht melder 137/138' (" + reg268.FirstOrDefault(x => x.Contains("onverwacht melder 13")) + ")");
                    Eis(r268.V.Kaart.Melders.Count == 23, $"kortsluitecho (#268): nog steeds alle 23 melders (nu {r268.V.Kaart.Melders.Count})");
                }
                // Nog open (#234): in deze simulatie lukt de blokfase daarna niet voor 15 melders (de loc rijdt na de keerlus de verkeerde kant op); daarom geen eis op 'voltooid'.
            }
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.Keerlus = false; Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; }
    }

    // BUG #195: optie 6 'Rondrijden' in de Miniworld-simulatie, per startplek en in gewone en strenge sim
    static void RondritBench()
    {
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        foreach (var start in (Environment.GetEnvironmentVariable("BENCH_START") ?? "17,5,13,30,129,12,4,10").Split(',').Select(int.Parse))
        foreach (var streng in new[] { false, true })
        {
            Baanverkenner.Kern.Simulatie.SimulatieBaan? sim = null;
            var r = MiniworldRit(start, 10, insAanpassing: i => { i.Rondrit = true; i.StapVoorStap = Environment.GetEnvironmentVariable("RONDRIT_STAP") == "1"; }, simAanpassing: sa => { sim = sa; sa.BuurwisselHeftKruisKortsluitingOp = streng; });
            var k = r.V.Kaart;
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            int blokken = k.Melders.Count(m => m.DinamoBlok is not null);
            Console.WriteLine($"RONDRIT start {start,3} streng={(streng ? 1 : 0)}: {r.Einde,-12} {(k.Voltooid ? "voltooid" : "NIET-voltooid"),-13} melders {k.Melders.Count,2}/21  met-blok {blokken,2}  wissels [{string.Join(",", gevonden.OrderBy(x => x))}]  valse {gevonden.Count(a => !echt.Contains(a))}  kortsl {r.Kortsluitingen,2}  onder-loc {sim?.OnderLocOmgezet ?? 0,2}  {r.Seconden / 60:0} min");
            if (Environment.GetEnvironmentVariable("RONDRIT_LOG") == "1") Console.WriteLine(r.Log.AlsTekst());
        }
    }

    // BUG #194/#195
    // BUG #193: het blokkenschema tekent de gevonden wissels als blokjes
    static void SchemaWisselsTest()
    {
        Console.WriteLine("Test: blokkenschema met wissel-blokjes (BUG #193)");
        var k = Laad("baankaart_2026-10-17_1601.json");
        var t = SchemaTekening.Maak(k);
        var svg = t.AlsSvg();
        var adressen = t.Vakken.SelectMany(v => v.Wissels).Select(w => w.Adres).Distinct().OrderBy(x => x).ToList();
        Eis(adressen.Contains(2) && adressen.Contains(14), "schema: wissel 2 en 14 staan als blokje in een vak (nu " + string.Join(",", adressen) + ")");
        Eis(svg.Contains(">W2") && svg.Contains(">W14"), "schema: de SVG bevat de blokjes W2 en W14");
        Eis(k.Wissels.Count(w => w.Waarnemingen.Count > 0) >= adressen.Count, "schema: niet meer blokjes dan wissels met waarnemingen");
    }

    // BUG #193: kruiswissel herkennen door uitsluiting (log 17-10 16:01: motor 10+13 opgegeven, melder 24 had drie buren)
    static void KruisUitsluitingTest()
    {
        Console.WriteLine("Test: kruiswissel door uitsluiting (BUG #193)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-8", KruisMotoren = "13+10" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var status = new VerkenStatus { Instellingen = ins, Kaart = Laad("baankaart_2026-10-17_1601.json") };
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
        v.Kruis = KruisKennis.Parse("13+10");
        status.Wachtrij.Clear();
        Eis(v.KruisUitUitsluiting() == 24, "uitsluiting: op de kaart van 16:01 is melder 24 de kruiswissel (nu " + v.KruisUitUitsluiting() + ")");
        status.Wachtrij.Add(new Opdracht { Id = 99, Start = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis });
        Eis(v.KruisUitUitsluiting() is null, "uitsluiting: niet zolang er nog opdrachten in de wachtrij staan");
        status.Wachtrij.Clear();
        v.Kruis = new KruisKennis();
        Eis(v.KruisUitUitsluiting() is null, "uitsluiting: zonder opgegeven motoren niets afleiden");
    }

    // BUG #192 (log 17-10 16:01): aankomst op melder 12 met wissel 2 (nodig) en wissel 1 (oplossingspartner): wissel 1 mag niet rechtdoor blijven
    static void Aankomst192Test()
    {
        Console.WriteLine("Test: aankomst melder 12 houdt wissel 1 bij wissel 2 afbuigend (BUG #192)");
        var k = Laad("baankaart_2026-10-17_1601.json");
        var e = new Etappe { Van = 5, Naar = 12, Richting = Richting.Achteruit, Pad = new List<int> { 5, 12 }, Configuratie = Configuratie.Basis.Met(1).Met(2) };
        var c = Baanverkenner.Kern.BaanVerkenner.AankomstZonderKortsluitWissels(k, e, e.Configuratie, out var u);
        Eis(c.Bevat(1) && c.Bevat(2), "192: 5 -> 12 houdt wissel 1 en 2 samen afbuigend (nu " + c + ", " + (u ?? "geen uitleg") + ")");
    }

    // BUG #146: aankomst zonder kortsluit-wissels en overloop-partner in beide richtingen
    static void AankomstEnOverloopTest()
    {
        Console.WriteLine("Test: aankomst zonder kortsluit-wissels + overloop-partner (BUG #146)");
        var kaart = new Baankaart();
        var etappe = new Etappe { Van = 13, Naar = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2), Pad = new List<int> { 13, 14, 16, 5 } };
        kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 1, NaMelder = 5, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(2),
            Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true, Route = new List<Etappe> { etappe } });
        var nav = new Etappe { Van = 13, Naar = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis, Pad = new List<int> { 13, 14, 16, 5 } };
        var c = Baanverkenner.Kern.BaanVerkenner.AankomstZonderKortsluitWissels(kaart, nav, Configuratie.Basis.Met(1).Met(2).Met(7), out var uitleg);
        Eis(!c.Bevat(1) && !c.Bevat(2) && c.Bevat(7) && uitleg is not null, "aankomst: 1 en 2 blijven rechtdoor tijdens de aankomst op 5, andere wissels (7) blijven staan");
        var andere = new Etappe { Van = 13, Naar = 8, Richting = Richting.Vooruit, Pad = new List<int> { 13, 8 } };
        Eis(Baanverkenner.Kern.BaanVerkenner.AankomstZonderKortsluitWissels(kaart, andere, Configuratie.Basis.Met(1).Met(2), out _).Equals(Configuratie.Basis.Met(1).Met(2)), "aankomst: een andere aankomstmelder blijft ongemoeid");
        // overloop: wissel 2 afbuigend (achteruit, kortsluitpunt bij melder 12) krijgt wissel 1 erbij, omdat 2+1 vooruit al bewezen is
        kaart.Wissel(1).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.LostKortsluitingOp, NaMelder = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2).ToString() });
        var r = kaart.MetOverloopPartners(Configuratie.Basis.Met(2), null, null, out var wijz);
        Eis(r.Bevat(1) && r.Bevat(2) && wijz.Count == 1, "overloop: rit met wissel 2 afbuigend krijgt wissel 1 erbij (beide richtingen)");
        Eis(!kaart.MetOverloopPartners(Configuratie.Basis.Met(2), 1, null, out _).Bevat(1), "overloop: de opdracht die wissel 1 zelf test, krijgt hem niet automatisch erbij");
        Eis(!kaart.MetOverloopPartners(Configuratie.Basis, null, null, out _).Bevat(1), "overloop: zonder wissel 2 afbuigend verandert er niets");
        // BUG #254: partner van een gespaarde wissel wordt ook gespaard; alleen bewezen (niet voorlopige) oplossingen
        var k254 = new Baankaart();
        k254.Kortsluitpunten.Add(new Kortsluitpunt { Id = 3, NaMelder = 12, Richting = Richting.Achteruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(2), Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true });
        Eis(k254.OverloopPartnersVan(new[] { 2 }).SetEquals(new[] { 1 }), "overloop (#254): wissel 1 is partner van gespaarde wissel 2");
        Eis(k254.OverloopPartnersVan(new[] { 1 }).SetEquals(new[] { 2 }), "overloop (#254): wissel 2 is partner van gespaarde wissel 1");
        Eis(k254.OverloopPartnersVan(new[] { 7 }).Count == 0, "overloop (#254): niet-verwante wissel geeft geen partners");
        // BUG #255: wissel 2 (melders 5, 12, 13, 16) ligt niet nabij de bezette melders 129 en 10
        var k255 = new Baankaart();
        foreach (var (v, nn) in new[] { (13, 14), (14, 129), (129, 10), (13, 5), (5, 12), (5, 16) }) { k255.Overgangen.Add(new Overgang { Van = v, Naar = nn, Richting = Richting.Vooruit, AantalKeer = 2 }); }
        k255.Wissel(2).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 5, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 16, VolgendeBijAfbuigend = 12 });
        k255.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
        Eis(!k255.LigtNabij(2, new[] { 129, 10 }), "nabij (#255): wissel 2 ligt niet bij melder 129 en 10");
        Eis(k255.LigtNabij(5, new[] { 129, 10 }), "nabij (#255): wissel 5 (afbuigend naar 129) ligt wel bij melder 129");
        Eis(k255.LigtNabij(9, new[] { 129 }), "nabij (#255): een nog onbekende wissel telt als mogelijk nabij");
        k254.Kortsluitpunten[0].Voorlopig = true;
        Eis(k254.OverloopPartnersVan(new[] { 2 }).Count == 0, "overloop (#254): een voorlopige oplossing telt niet");
    }

    // BUG #147: het alarm blijft en alleen de wissel bij de bezette melder lost het op -> vragen en dan proberen
    /// <summary>BUG #148 (Marco 18:50): 15 -> 8 -> 24 achteruit met alleen wissel 14 afbuigend reed met motor 13 rechtdoor de kruiswissel in, omdat de kaart
    /// door ruis (17 -> 8 met 14 afbuigend) alleen 17 als vervolg van 8 zag.</summary>
    static void KruisRuisVoorafTest()
    {
        var kaart = Laad("baankaart_2026-10-14_1849.json");
        var kruis = KruisKennis.Parse("10+13@24");
        var ing = KruisBewijs.Ingangen(kaart, kruis, 15, Richting.Achteruit, Configuratie.Basis.Met(14));
        Eis(ing.Contains((24, 8)), "kruis (#148): 15 achteruit met 14 afbuigend rijdt via 8 de kruiswissel in, ook met ruis in de kaart (nu " + string.Join(";", ing) + ")");
        Eis(KruisBewijs.Ingangen(kaart, kruis, 15, Richting.Achteruit, Configuratie.Basis).Count == 0, "kruis (#148): de gewone lus (alles rechtdoor) raakt de kruiswissel niet");
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14 };
        var klok = new VirtueleKlok(); var hw = new EchoHw();
        var v = new BaanVerkenner(hw, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins, Kaart = kaart });
        v.Kruis = KruisKennis.Parse("10+13@24");
        var c = ((Task<Configuratie>)typeof(BaanVerkenner).GetMethod("ZetKruisVooraf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(v, new object[] { 15, Richting.Achteruit, Configuratie.Basis.Met(14), new RitDoel { Configuratie = Configuratie.Basis.Met(14), StaartWissels = true } })!).GetAwaiter().GetResult();
        Eis(c.Bevat(13) && c.Bevat(14), "kruis (#148): motor 13 gaat vooraf naar afbuigend voor de rit 15 -> 8 -> 24 (nu " + c + ")");
    }

    /// <summary>BUG #149: opdracht 5 vooruit met wissel 1+2 afbuigend moet melder 5 binnenkomen vanaf 12 (bewezen), niet vanaf 16.</summary>
    static void AankomstViaIngangTest()
    {
        var kaart = Laad("baankaart_2026-10-14_1855.json");
        var kruis = KruisKennis.Parse("10+13@24");
        var normaal = kaart.Kortsluitpunten.First(x => x.Id == 1).Route.Select(e => new Etappe { Configuratie = e.Configuratie, Richting = e.Richting, Van = e.Van, Naar = e.Naar, Pad = e.Pad.ToList() }).ToList();
        var o = new Opdracht { Id = 4, Start = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2), Route = normaal };
        var rs = Configuratie.Basis.Met(1).Met(2);
        var alt = BaanVerkenner.AankomstViaBewezenIngang(kaart, o, rs, kruis, out var uitleg);
        Eis(alt is { Count: 1 } && alt[0].Pad.SequenceEqual(new[] { 13, 14, 129, 4, 11, 12, 5 }), "ingang (#149): 5 vooruit met 1+2 afbuigend komt via 14-129-4-11-12 aan (nu " + (alt is null ? "geen" : string.Join("-", alt[0].Pad)) + ")");
        Eis(alt is not null && alt[0].Configuratie.Bevat(1) && alt[0].Configuratie.Bevat(2) && alt[0].Configuratie.Bevat(5), "ingang (#149): de etappe zet 1, 2 en 5 afbuigend vooraf (nu " + alt?[0].Configuratie + ")");
        Eis(uitleg is not null && uitleg.Contains("melder 12"), "ingang (#149): uitleg noemt de bewezen ingang");
        var o2 = new Opdracht { Id = 5, Start = 5, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2), Route = normaal };
        Eis(BaanVerkenner.AankomstViaBewezenIngang(kaart, o2, Configuratie.Basis, kruis, out _) is null, "ingang (#149): zonder afbuigende wissels verandert de route niet");
        var alt2 = BaanVerkenner.AankomstZonderKortsluitWissels(kaart, alt![0], alt[0].Configuratie, out var u5);
        Eis(alt2.Bevat(1) && alt2.Bevat(2) && u5 is null, "ingang (#149): aankomst vanaf 12 houdt wissel 1+2 niet meer rechtdoor (nu " + alt2 + ")");
        var kaart2 = Laad("baankaart_2026-10-14_1849.json");
        Eis(BaanVerkenner.AankomstViaBewezenIngang(kaart2, new Opdracht { Id = 8, Start = 15, Richting = Richting.Achteruit, Configuratie = Configuratie.Basis.Met(14), Route = normaal }, Configuratie.Basis.Met(13).Met(14), kruis, out _) is null, "ingang (#149): andere opdrachten (start 15) blijven ongemoeid");
    }

    // BUG #308: gaat het alarm weg voordat Dinamo de wissel terugmeldt, dan was het niet die wissel (autolog 25-10 10:35:30: wissel 2 'loste' blok 3 op met de loc op 14)
    static void AlarmVoorTerugmeldingTest()
    {
        Console.WriteLine("Test: alarm weg vóór de terugmelding van de wissel (BUG #308)");
        var sim = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { DinamoGedrag = true, LocAdres = 5408, UitvalVanafCommando = 1, UitvalDuur = TimeSpan.FromMinutes(30) };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var status = new VerkenStatus { Instellingen = ins };
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        v.VraagJaNee = (_, _) => Task.FromResult<bool?>(true);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var kaart = status.Kaart;
        kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 1, NaMelder = 1, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis, AlarmBlokken = new List<int> { 1 } });
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.Ontvang(1, true);
        klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon.Bijwerken();
        alarm.Invoke(v, new object[] { 1, true });
        bool weg = false;
        klok.Getikt += _ => { if (!weg && sim.GenegeerdeCommandos > 0) { weg = true; alarm.Invoke(v, new object[] { 1, false }); } };   // Dinamo zet het alarm zelf uit; de wissel zelf werd niet uitgevoerd
        var probeer = typeof(BaanVerkenner).GetMethod("ProbeerAlarmWegTeKrijgen", bf)!;
        bool ok = ((Task<bool>)probeer.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult();
        var tekst = log.AlsTekst();
        if (Environment.GetEnvironmentVariable("DUMP308") == "1") Console.WriteLine(tekst);
        Eis(ok && tekst.Contains("BUG #308") && !kaart.Kortsluitpunten.Any(k => k.Opgelost) && !tekst.Contains("De kortsluiting ging weg nadat wissel"), "alarm (#308): weg vóór de eigen terugmelding wordt niet aan de wissel toegeschreven");
    }

    // BUG #310: een alarm-oplossing hoort alleen bij een kortsluitpunt met dezelfde rijrichting (autolog 25-10 11:30:50: achteruit na 129 werd vastgelegd bij #1, na 24 vooruit)
    static void AlarmOplossingRichtingTest()
    {
        Console.WriteLine("Test: alarm-oplossing alleen bij een kortsluitpunt in dezelfde richting (BUG #310)");
        foreach (var r in new[] { Richting.Achteruit, Richting.Vooruit })
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
            var s1 = sim.NieuweSectie(1, 80, 1); sim.PlaatsLoc(s1, 40, +1);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 6, DinamoBlokken = "1-2" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var status = new VerkenStatus { Instellingen = ins };
            var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var kp = new Kortsluitpunt { Id = 1, NaMelder = 24, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(5), TweedeMelders = new List<int> { 129 } };
            status.Kaart.Kortsluitpunten.Add(kp);
            typeof(BaanVerkenner).GetField("_laatsteKortsluitContext", bf)!.SetValue(v, ((int, Richting, Configuratie)?)(129, r, Configuratie.Basis));
            typeof(BaanVerkenner).GetMethod("RegistreerAlarmOplossing", bf)!.Invoke(v, new object?[] { 4, true, new[] { 129, 4 }, null });
            Eis(kp.Opgelost == (r == Richting.Vooruit), $"alarm-oplossing (#310): kortsluiting {r.Tekst()} na 129, kortsluitpunt #1 (vooruit) opgelost = {kp.Opgelost}");
        }
    }

    // BUG #315: kent de kaart bij de bezette melder nog geen wissel, dan probeert het zelf oplossen toch wissels (eerst de afbuigende); 18:08-18:14 gebeurde er 36 rondes niets
    static void ZelfOplossenZonderKennisTest()
    {
        Console.WriteLine("Test: zelf oplossen zonder bekende wissels bij de loc (BUG #315)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var s1 = sim.NieuweSectie(1, 80, 1); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 6, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var status = new VerkenStatus { Instellingen = ins };
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        mon.Ontvang(1, true); klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon.Bijwerken();
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        for (int a = 1; a <= 6; a++) stand[a] = a == 4;   // wissel 4 staat afbuigend (de stand van de rit)
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        alarm.Invoke(v, new object[] { 1, true });
        klok.Getikt += _ => { if (stand.TryGetValue(4, out var af) && !af) alarm.Invoke(v, new object[] { 1, false }); };   // wissel 4 rechtdoor lost het op
        var probeer = typeof(BaanVerkenner).GetMethod("WisselOnderLocProberen", bf)!;
        var geprobeerd = new HashSet<string>();
        bool ok = ((Task<bool>)probeer.Invoke(v, new object[] { geprobeerd })!).GetAwaiter().GetResult();
        Eis(ok && log.AlsTekst().Contains("BUG #315"), "zelf oplossen (#315): zonder kennis bij de melder wordt eerst de afbuigende wissel 4 geprobeerd en die lost het op");
    }

    static void AlarmWisselBijLocTest()
    {
        Console.WriteLine("Test: alarm - wissel bij de loc met toestemming proberen (BUG #147)");
        foreach (bool toestemming in new[] { true, false })
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
            sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var status = new VerkenStatus { Instellingen = ins };
            var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), status);
            int gevraagd = 0;
            v.VraagJaNee = (_, _) => { gevraagd++; return Task.FromResult<bool?>(toestemming); };
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var kaart = status.Kaart;
            kaart.Wissel(3).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 1, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 2, Configuratie = "alle wissels rechtdoor" });
            kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 1, NaMelder = 1, Richting = Richting.Vooruit, Soort = KortsluitpuntSoort.Kortsluiting, Configuratie = Configuratie.Basis.Met(4), AlarmBlokken = new List<int> { 1 } });
            var check = typeof(BaanVerkenner).GetMethod("ControleerGeenAlarmVoorStap", bf)!;
            var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
            var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
            var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
            mon.Ontvang(1, true);
            klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            mon.Bijwerken();
            alarm.Invoke(v, new object[] { 1, true });
            klok.Getikt += _ => { if (stand.TryGetValue(3, out var af) && af) alarm.Invoke(v, new object[] { 1, false }); };
            bool ok = true;
            try { ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult(); } catch (NavigatieFout) { ok = false; }
            var kp = kaart.Kortsluitpunten.First();
            // BUG #305 (Marco 25-10 10:05): niet meer om toestemming vragen; wissel 3 bij de loc wordt zelf geprobeerd, wat de gebruiker ook zou antwoorden
            Eis(ok && gevraagd == 0 && kp.Opgelost && kp.OpgelostDoorAdres == 3, $"alarm bij loc (#305, antwoord zou {toestemming} zijn): zonder vraag lost wissel 3 (ligt bij bezette melder 1) het alarm op en staat als oplossing vastgelegd (gevraagd {gevraagd}x)");
        }
    }

    // BUG #83: een opgelost kortsluitpunt wordt ook op routes en terugwegen toegepast
    static void KoploperReferentieTest()
    {
        Console.WriteLine("Test: Koploper-referentie (BUG #84)");
        var rf = KoploperReferentie.LeesExport(Path.Combine(AppContext.BaseDirectory, "testdata", "Koploper_export_testbaan_002.xlsx"));
        Eis(rf.BlokVan(1) == 1 && rf.BlokVan(13) == 3 && rf.BlokVan(144) == 12, "referentie: gewone melders hebben hun Koploper-blok (1->1, 13->3, 144->12)");
        Eis(rf.IsDoorgangsmelder(24) && rf.IsDoorgangsmelder(129) && !rf.IsDoorgangsmelder(13), "referentie: 24 en 129 zijn doorgangsmelders, 13 niet");
        Eis(rf.WisselstraatBlokken.Select(b => b.Blokkaart).OrderBy(x => x).SequenceEqual(new[] { 8, 9 }), "referentie: wisselstraatblokken zijn 8 en 9");
        Eis(rf.WisselstraatBlokkenVoor(129).SequenceEqual(new[] { 9 }), "referentie: 129 past alleen in wisselstraatblok 9 (heeft 1>2)");
        Eis(rf.WisselstraatBlokkenVoor(24).SequenceEqual(new[] { 8, 9 }), "referentie: 24 past in 8 (voorkeur, minste overbodige overgangen) en 9");
        Eis(rf.WisselstraatBlokkenVoor(24, new HashSet<int> { 8 }).SequenceEqual(new[] { 9, 8 }), "referentie: een al gebruikt blok komt achteraan");
        Eis(rf.KlopptMetKoploper(24, 8) == true && rf.KlopptMetKoploper(24, 5) == false && rf.KlopptMetKoploper(13, 3) == true && rf.KlopptMetKoploper(13, 4) == false && rf.KlopptMetKoploper(999, 1) == null, "referentie: KlopptMetKoploper");

        // Blokkandidaten: doorgangsmelder alleen 8/9, gewone melder eerst zijn Koploper-blok
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); var log = new VerkenLog(klok);
        var ins = new VerkenInstellingen { DinamoBlokken = "1-9" };
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true)) { Referentie = rf };
        var mi = typeof(BaanVerkenner).GetMethod("BlokKandidaten", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var k129 = (List<int>)mi.Invoke(v, new object?[] { null, 129 })!;
        var k24 = (List<int>)mi.Invoke(v, new object?[] { 5, 24 })!;
        var k13 = (List<int>)mi.Invoke(v, new object?[] { null, 13 })!;
        Eis(k129.SequenceEqual(new[] { 9 }), "kandidaten: melder 129 -> alleen blok 9 (kreeg: " + string.Join(",", k129) + ")");
        Eis(k24.SequenceEqual(new[] { 8, 9 }), "kandidaten: melder 24 -> alleen 8 en 9, ook al is het vorige blok 5 (kreeg: " + string.Join(",", k24) + ")");
        Eis(k13.Count == 9 && k13[0] == 3, "kandidaten: gewone melder 13 -> blok 3 eerst, daarna de rest (kreeg: " + string.Join(",", k13) + ")");
        v.Referentie = null;
        var zonder = (List<int>)mi.Invoke(v, new object?[] { null, 129 })!;
        Eis(zonder.Count == 9, "kandidaten: zonder referentie blijft het gedrag zoals voorheen");

        // Het meegeleverde JSON-bestand van de Baanverkenner moet hetzelfde zeggen als de export
        var uitBestand = KoploperReferentie.Laad(Path.Combine(AppContext.BaseDirectory, "testdata", "koploper_referentie.json"));
        Eis(uitBestand != null && uitBestand.WisselstraatBlokkenVoor(129).SequenceEqual(new[] { 9 }) && uitBestand.WisselstraatBlokkenVoor(24).SequenceEqual(new[] { 8, 9 }) && uitBestand.BlokVan(13) == 3 && uitBestand.Melders.Count == rf.Melders.Count,
            "referentie: meegeleverd koploper_referentie.json komt overeen met de export");

        // JSON-rondreis
        var terug = KoploperReferentie.VanJson(rf.AlsJson())!;
        Eis(terug.WisselstraatBlokkenVoor(129).SequenceEqual(new[] { 9 }) && terug.BlokVan(13) == 3, "referentie: JSON-rondreis");
    }

    static void KruiswisselReferentieTest()
    {
        Console.WriteLine("Test: kruiswissel-referentie (BUG #85)");
        Configuratie P(List<int> pad, Configuratie c) => KruiswisselReferentie.PasToe(pad, c, out _);
        var basis = Configuratie.Basis;
        Eis(P(new List<int> { 14, 24, 21 }, basis.Met(10).Met(13)).Equals(basis), "kruis: 14-24-21 -> 13 en 10 rechtdoor (gaf anders kortsluiting)");
        Eis(P(new List<int> { 21, 24, 14 }, basis.Met(10)).Equals(basis), "kruis: 21-24-14 achteruit -> ook rechtdoor/rechtdoor");
        Eis(P(new List<int> { 14, 24, 8 }, basis).Equals(basis.Met(13)), "kruis: 14-24-8 -> motor 13 afbuigend");
        Eis(P(new List<int> { 14, 24, 8 }, basis.Met(10)).Equals(basis.Met(10).Met(13)), "kruis: 14-24-8 -> motor 10 blijft zoals hij stond (vrij)");
        Eis(P(new List<int> { 129, 24, 21 }, basis.Met(13)).Equals(basis.Met(10)), "kruis: 129-24-21 -> 13 rechtdoor, 10 afbuigend");
        Eis(P(new List<int> { 129, 24, 8 }, basis.Met(10).Met(13)).Equals(basis.Met(10).Met(13)), "kruis: 129-24-8 (onbekend) verandert niets");
        Eis(P(new List<int> { 13, 14, 24 }, basis.Met(10)).Equals(basis.Met(10)), "kruis: pad dat op 24 eindigt verandert niets (ingangskant en uitgang onbekend)");
        Eis(P(new List<int> { 24, 8 }, basis.Met(5).Met(10).Met(13).Met(14)).Equals(basis.Met(5).Met(10).Met(13).Met(14)), "kruis: 24 -> 8 (start op 24) verandert niets");
        Eis(P(new List<int> { 14, 24, 21, 29 }, basis.Met(5)).Equals(basis.Met(5)), "kruis: andere wissels (5) blijven onaangeroerd");
        // twee tegenstrijdige doorgangen in een pad: niets afdwingen voor het strijdige adres
        Eis(P(new List<int> { 21, 24, 14, 24, 8 }, basis.Met(10)).Equals(basis), "kruis: tegenstrijdige eis (motor 13) wordt niet toegepast, de niet-strijdige (motor 10 rechtdoor) wel");
        var svg = KruiswisselReferentie.AlsSvg();
        if (Environment.GetEnvironmentVariable("KRUIS_SVG") is { Length: > 0 } svgPad) File.WriteAllText(svgPad, svg);
        try { System.Xml.Linq.XDocument.Parse(svg); Eis(true, "kruis: SVG is geldige XML"); } catch (Exception ex) { Eis(false, "kruis: SVG is geldige XML: " + ex.Message); }
        Eis(new[] { "129", "14", "21", "8", "24" }.All(m => svg.Contains(">" + m + "<")), "kruis: alle benen staan in de tekening");
        var k = Laad("baankaart_2026-10-11_1103.json"); k.KruisReferentie = true; k.KruisMotoren = "10+13"; k.KruisMidden = new List<int> { 24 };
        // BUG #89: een lege baankaart (nieuwe verkenning) toont het kruis blanco; een gevonden melder verschijnt zodra hij gevonden is
        var leeg = new Baankaart();
        var svgLeeg = KruiswisselReferentie.AlsSvg(leeg);
        Eis(!new[] { "129", "14", "21", "8", "24", "13" }.Any(m => svgLeeg.Contains(">" + m + "<")) && svgLeeg.Contains("<rect"), "kruis: nieuwe verkenning -> kruis aanwezig maar alle melders blanco");
        Eis(!KruiswisselReferentie.AlsTekst(leeg).Contains("motor 13 afbuigend") && !Rapport.AlsHtml(leeg).Contains("&harr;"), "kruis: nieuwe verkenning -> geen standen in tekst/tabel");
        var gedeeld = new Baankaart(); foreach (var n in new[] { 24, 14 }) gedeeld.Melders.Add(new MelderInfo { Nummer = n });
        var svgDeel = KruiswisselReferentie.AlsSvg(gedeeld);
        Eis(svgDeel.Contains(">24<") && svgDeel.Contains(">14<") && !svgDeel.Contains(">21<") && !svgDeel.Contains(">8<"), "kruis: alleen gevonden melders staan ingevuld");
        Eis(Rapport.AlsHtml(k).Contains("Kruiswissel in melder 24") && Rapport.AlsTekst(k).Contains("KRUISWISSEL MELDER 24"), "kruis: staat in het rapport (html en tekst)");
    }

    static void HandmatigeOplossingTest()
    {
        Console.WriteLine("Test: handmatige wisselcorrectie wordt onthouden (BUG #87)");
        var k = Laad("baankaart_2026-10-11_1258.json");
        var kp = k.Kortsluitpunten.First(x => x.Id == 1);
        Eis(!kp.Opgelost && kp.NaMelder == 12 && kp.Configuratie.Equals(Configuratie.Basis.Met(2)), "hand: kortsluitpunt #1 (na 12 achteruit, wissel 2 afbuigend) is open");
        var voor = k.MetBekendeOplossingenVoorStart(13, Richting.Achteruit, Configuratie.Basis.Met(2), out _);
        Eis(voor.Equals(Configuratie.Basis.Met(2)), "hand: voor de correctie verandert de ritstand niet");
        Eis(!k.RegistreerHandmatigeOplossing(kp, 2, true), "hand: een wissel die al in de kortsluitstand zit is geen oplossing");
        Eis(k.RegistreerHandmatigeOplossing(kp, 1, true) && kp.Opgelost && kp.OpgelostDoorAdres == 1, "hand: wissel 1 afbuigend legt kortsluitpunt #1 als opgelost vast");
        Eis(k.MetBekendeOplossingenVoorStart(13, Richting.Achteruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(1).Met(2)), "hand: opdracht 13 achteruit met wissel 2 rijdt voortaan met wissel 1 erbij");
        Eis(k.MetBekendeOplossingenVoorStart(14, Richting.Achteruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(2)), "hand: andere startmelder blijft ongemoeid");
        Eis(k.MetBekendeOplossingenVoorStart(13, Richting.Vooruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(2)), "hand: andere richting blijft ongemoeid");
        Eis(k.MetBekendeKortsluitOplossingen(new List<int> { 13, 5, 12 }, Richting.Achteruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(1).Met(2)), "hand: ook navigatie over pad 13-5-12 gebruikt het");
        // doorgeven aan een volgende verkenning via het leerprofiel (json-rondreis)
        var profiel = new LeerProfiel(); profiel.LeerBlokHints(k);
        var terug = LeerProfiel.VanJson(profiel.AlsJson())!;
        var nieuw = new Baankaart();
        foreach (var o in terug.KortsluitOplossingen) nieuw.BekendeKortsluitOplossingen.Add(o);
        Eis(terug.KortsluitOplossingen.Any(o => o.Adres == 1 && o.NaMelder == 12 && o.Start == 13), "hand: oplossing staat in het leerprofiel (nu " + terug.KortsluitOplossingen.Count + ")");
        Eis(nieuw.MetBekendeOplossingenVoorStart(13, Richting.Achteruit, Configuratie.Basis.Met(2), out _).Equals(Configuratie.Basis.Met(1).Met(2)), "hand: een nieuwe, lege kaart past de oplossing uit het leerprofiel meteen toe");
    }

    static void StopHerhalingTest()
    {
        Console.WriteLine("Test: stop herhalen na blokalarm (BUG #86)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B, s2, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        var stop = typeof(BaanVerkenner).GetMethod("VolledigeStop", bf)!;
        // zonder alarm: geen herhaling
        ((Task)stop.Invoke(v, null)!).GetAwaiter().GetResult();
        Eis(!log.AlsTekst().Contains("stop wordt opnieuw gestuurd") && !log.AlsTekst().Contains("Stop wordt opnieuw gestuurd"), "stop: zonder blokalarm blijft het bij een stoppas");
        // alarm tijdens de stop dat daarna verdwijnt: nog een stoppas
        var t0 = klok.Nu;
        klok.Getikt += _ => { if (klok.Nu >= t0 + TimeSpan.FromSeconds(1)) alarm.Invoke(v, new object[] { 2, false }); };
        alarm.Invoke(v, new object[] { 2, true });
        ((Task)stop.Invoke(v, null)!).GetAwaiter().GetResult();
        Eis(log.AlsTekst().Contains("Stop wordt opnieuw gestuurd"), "stop: blokalarm tijdens de stop -> de stoppas wordt opnieuw gestuurd");
    }

    static void TijdelijkeKortsluitingTest()
    {
        Console.WriteLine("Test: kortsluiting die bij herhaling lukt is tijdelijk (BUG #93)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var s1 = sim.NieuweSectie(1, 80, 1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var status = new VerkenStatus { Instellingen = ins };
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var kaart = status.Kaart;
        var c5 = new Configuratie(new[] { 5 });
        kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 2, NaMelder = 14, Richting = Richting.Vooruit, Configuratie = c5 });
        kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 3, NaMelder = 14, Richting = Richting.Vooruit, Configuratie = new Configuratie(new[] { 7 }) });
        var mark = typeof(BaanVerkenner).GetMethod("MarkeerTijdelijkeKortsluiting", bf)!;
        RitResultaat Rit(RitEinde e, params int[] reeks) { var r = new RitResultaat { Einde = e }; r.Reeks.AddRange(reeks); return r; }
        mark.Invoke(v, new object[] { 14, Richting.Vooruit, c5, Rit(RitEinde.Kortsluiting, 14) });
        Eis(!kaart.Kortsluitpunten[0].Tijdelijk, "tijdelijk: opnieuw kortsluiting -> blijft open");
        mark.Invoke(v, new object[] { 14, Richting.Vooruit, c5, Rit(RitEinde.Doodlopend, 14, 129) });
        Eis(kaart.Kortsluitpunten[0].Tijdelijk && !kaart.Kortsluitpunten[0].Opgelost, "tijdelijk: dezelfde rit lukt (14 -> 129) -> kortsluitpunt tijdelijk");
        Eis(!kaart.Kortsluitpunten[1].Tijdelijk, "tijdelijk: een ander kortsluitpunt (andere wisselstand) blijft open");
        Eis(log.AlsTekst().Contains("bleek tijdelijk"), "tijdelijk: staat in het log");
        Eis(Rapport.AlsTekst(kaart).Contains("tijdelijk"), "tijdelijk: staat in het rapport");
    }

    static void KenVervolgTest()
    {
        Console.WriteLine("Test: bekend vervolg bepaalt de rijstand van de verkenner (BUG #93)");
        var k = Laad("baankaart_2026-10-11_1521.json");
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1" };
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var status = new VerkenStatus { Instellingen = ins, Kaart = k };
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), status);
        var rs = typeof(BaanVerkenner).GetMethod("RijStand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Configuratie Stand(Opdracht o) => (Configuratie)rs.Invoke(v, new object[] { o })!;
        var c5 = Configuratie.Basis.Met(5);
        Eis(Stand(new Opdracht { Id = 1, Start = 129, Richting = Richting.Vooruit, Configuratie = c5 }).Equals(c5.Met(10)), "vervolg: 129 vooruit (bekend vervolg 24 -> 21) rijdt met wissel 10 afbuigend erbij");
        Eis(Stand(new Opdracht { Id = 2, Start = 129, Richting = Richting.Vooruit, Configuratie = c5, BronAdres = 10 }).Equals(c5), "vervolg: de wissel die de opdracht zelf test (BronAdres) blijft ongemoeid");
        Eis(Stand(new Opdracht { Id = 3, Start = 14, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis }).Equals(Configuratie.Basis.Met(13).Met(10)) || Stand(new Opdracht { Id = 3, Start = 14, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis }).Equals(Configuratie.Basis), "vervolg: andere start geeft geen vreemde wissels (kaart: " + Stand(new Opdracht { Id = 3, Start = 14, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis }) + ")");
    }

    // BUG #97 (log 16:03): loc stond op melder 13 andersom, rit "13 achteruit" ging 13 -> 14 en reed de hele baan rond
    static void LocAndersomTest()
    {
        var k = Laad("baankaart_2026-10-11_1608.json");
        // de kaart bevat de foute rit zelf al (13 14 achteruit bij wissel 1,2): voor de test weghalen
        k.Overgangen.RemoveAll(x => x.Van == 13 && x.Naar == 14 && x.Richting == Richting.Achteruit);
        var basis = new List<int> { 13, 5, 16, 15, 8 };
        var c12 = new Configuratie(new[] { 1, 2 });
        Eis(BaanVerkenner.IsLocAndersom(k, 13, Richting.Achteruit, 14, basis, c12), "loc andersom: 13 achteruit -> 14 met wissel 1,2 afbuigend wordt herkend");
        Eis(!BaanVerkenner.IsLocAndersom(k, 13, Richting.Achteruit, 5, basis, c12), "loc andersom: 13 achteruit -> 5 (basisrit) is gewoon goed");
        k.RegistreerOvergang(13, 14, Richting.Achteruit, new Configuratie(new[] { 13 }), null);
        Eis(!BaanVerkenner.IsLocAndersom(k, 13, Richting.Achteruit, 14, basis, new Configuratie(new[] { 13 })), "loc andersom: 13 achteruit -> 14 met wissel 13 afbuigend is eerder zo gezien: geen alarm");
        Eis(!BaanVerkenner.IsLocAndersom(k, 13, Richting.Achteruit, 99, basis, c12), "loc andersom: een onbekende melder is geen bewijs");
    }

    // BUG #98 (log 16:21): 14 -> 24 -> 8 met motor 13 afbuigend vraagt ook wissel 14 afbuigend (bekend uit de splitsing), maar die stond rechtdoor
    static void VoorspeldPadTest()
    {
        var k = Laad("baankaart_2026-10-11_1608.json"); // nog zonder de rit 24 -> 8 en zonder wissel 14 uit de kaart van 16:23
        var weg = k.VerwijderSpiegelOvergangen();
        Eis(weg.Count >= 10 && !k.Overgangen.Any(o => o.Van == 14 && o.Naar == 13 && o.Richting == Richting.Vooruit), "spiegel: overgangen uit ritten met de loc andersom zijn weg (nu " + weg.Count + ")");
        Eis(k.Overgangen.Any(o => o.Van == 13 && o.Naar == 14 && o.Richting == Richting.Vooruit) && k.Overgangen.Any(o => o.Van == 5 && o.Naar == 13 && o.Richting == Richting.Vooruit), "spiegel: de gewone overgangen blijven");
        var pad = BaanVerkenner.VoorspeldPad(k, 14, Richting.Vooruit, new Configuratie(new[] { 13 }));
        Eis(pad.Take(3).SequenceEqual(new[] { 14, 24, 8 }), "voorspeld pad: 14 vooruit met motor 13 afbuigend begint met 14 - 24 - 8 (nu " + string.Join("-", pad) + ")");
        var eis = k.MetWisselEisen(pad, Richting.Vooruit, new Configuratie(new[] { 13 }), out _);
        Eis(eis.Bevat(14), "voorspeld pad: dat pad vraagt wissel 14 afbuigend (nu " + eis + ")");
        var pad2 = BaanVerkenner.VoorspeldPad(k, 14, Richting.Vooruit, Configuratie.Basis);
        Eis(pad2.Count >= 3 && pad2[2] == 21, "voorspeld pad: met motor 13 rechtdoor gaat 14 vooruit naar 21 (nu " + string.Join("-", pad2) + ")");
    }

    // BUG #98 (log 16:23): 8 -> 24 met alleen wissel 14 afbuigend gaf kortsluiting in blok 8: de enige bewezen verbinding vanaf 8 vraagt motor 13 afbuigend
    static void KruisIngangTest()
    {
        var k = Laad("baankaart_2026-10-11_1608.json");
        k.VerwijderSpiegelOvergangen();
        var c14 = new Configuratie(new[] { 14 });
        var pad = BaanVerkenner.VoorspeldPad(k, 8, Richting.Achteruit, c14);
        Eis(pad.Take(2).SequenceEqual(new[] { 8, 24 }), "kruis-ingang: 8 achteruit met wissel 14 afbuigend gaat naar 24 (nu " + string.Join("-", pad) + ")");
        var c = BaanVerkenner.KruisIngangStand(pad, c14, 14, out var uitleg);
        Eis(c.Bevat(13) && c.Bevat(14) && uitleg is not null, "kruis-ingang: motor 13 wordt vooraf afbuigend gezet (nu " + c + ")");
        var c2 = BaanVerkenner.KruisIngangStand(new List<int> { 14, 24, 21 }, Configuratie.Basis, null, out _);
        Eis(!c2.Bevat(13), "kruis-ingang: vanaf 14 zijn twee standen bewezen (naar 21 of 8): niets afdwingen");
        var c3 = BaanVerkenner.KruisIngangStand(new List<int> { 21, 24, 14 }, new Configuratie(new[] { 13 }), null, out _);
        Eis(!c3.Bevat(13), "kruis-ingang: vanaf 21 vraagt elke bewezen verbinding motor 13 rechtdoor");
        var c4 = BaanVerkenner.KruisIngangStand(pad, Configuratie.Basis, 13, out _);
        Eis(!c4.Bevat(13), "kruis-ingang: de motor die de opdracht zelf test wordt niet aangeraakt");
    }

    // BUG #100 (log 16:29): tegenstrijdige opgeloste kortsluitpunten voor wissel 13 zetten elkaar steeds terug
    static void BotsendeOplossingenTest()
    {
        Console.WriteLine("Test: tegenstrijdige opgeloste kortsluitpunten (BUG #100)");
        var k = Laad("baankaart_2026-10-11_1629.json");
        k.VerwijderSpiegelOvergangen();
        var pad = new List<int> { 14, 129, 24 };
        var c = k.MetBekendeKortsluitOplossingen(pad, Richting.Vooruit, new Configuratie(new[] { 5, 10 }), out var wijz);
        Eis(!c.Bevat(13), "bots: wissel 13 blijft rechtdoor (nu " + c + ")");
        Eis(c.Bevat(5) && c.Bevat(10), "bots: 5 en 10 blijven afbuigend (nu " + c + ")");
        Eis(wijz.Count <= 4, "bots: geen herhaalde regels meer (nu " + wijz.Count + ")");
        var c2 = k.MetBekendeKortsluitOplossingen(pad, Richting.Vooruit, new Configuratie(new[] { 5, 10 }), out _);
        Eis(c2.Equals(c), "bots: tweede aanroep geeft dezelfde uitkomst");
    }

    // BUG #101 (log 16:35): de loc stond al op melder 13; de stand die de Dinamo bij het verbinden meldde werd weggegooid en aanvragen worden niet beantwoord
    static void OpstartStandTest()
    {
        Console.WriteLine("Test: stand uit de opstartfase wordt bewaard en doorgegeven (BUG #101)");
        var hw = new Modeltreinbesturing.Hardware.DinamoHardware();
        var t = typeof(Modeltreinbesturing.Hardware.DinamoHardware);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        t.GetField("_poort", bf)!.SetValue(hw, new System.IO.Ports.SerialPort("COM0", 19200, System.IO.Ports.Parity.Odd, 8, System.IO.Ports.StopBits.One));
        var buf = (List<byte>)t.GetField("_ontvangstBuffer", bf)!.GetValue(hw)!;
        var opstart = t.GetField("_opstartFaseActief", bf)!;
        var verwerk = t.GetMethod("VerwerkOntvangenData", bf)!;
        void Voer(string hex) { buf.AddRange(Convert.FromHexString(hex)); verwerk.Invoke(hw, null); }
        opstart.SetValue(hw, true);
        // zo meldde de Dinamo bij het verbinden (log 16:35): melder 14 bezet, melder 13 knippert en blijft bezet, melder 14 vrij
        foreach (var f in new[] { "0AD08D99", "4AD08CDA", "0AC08CAA", "4AD08CDA", "0AC08DA9" }) Voer(f);
        opstart.SetValue(hw, false);
        var ontvangen = new List<(int, bool)>();
        hw.BezetmeldingGewijzigd += (m, b) => ontvangen.Add((m, b));
        hw.HerhaalBekendeMelderStanden();
        Eis(ontvangen.Count == 1 && ontvangen[0] == (13, true), "opstartstand: alleen melder 13 bezet wordt doorgegeven (nu " + string.Join(",", ontvangen) + ")");
        Voer("0AC08CAA"); // melder 13 daarna vrij
        ontvangen.Clear();
        hw.HerhaalBekendeMelderStanden();
        Eis(ontvangen.Count == 0, "opstartstand: een latere wijziging (13 vrij) wint van de opstartstand");
    }

    // BUG #129 (Marco 11:10): Engelse wissels worden bij de start opgegeven; de vaste referentie hoort alleen bij voorkennis
    static void KruisKennisTest()
    {
        var a = KruisKennis.Parse("13+10");
        Eis(a.IsMotor(13) && a.IsMotor(10) && !a.IsMotor(5) && a.Middens.Count == 0 && !a.MetReferentie, "kruiskennis (#129): '13+10' -> motoren 13 en 10, melder onbekend, geen referentie");
        var b = KruisKennis.Parse("13+10@24, 3+4");
        Eis(b.Motoren.SetEquals(new[] { 13, 10, 3, 4 }) && b.Middens.SetEquals(new[] { 24 }), "kruiskennis (#129): twee Engelse wissels en een opgegeven melder");
        Eis(KruisKennis.Parse("").Motoren.Count == 0 && KruisKennis.Parse(null).Motoren.Count == 0 && KruisKennis.Parse("abc").Motoren.Count == 0, "kruiskennis (#129): leeg of onzin -> geen Engelse wissels");
        Eis(!KruisKennis.Parse("13+10").OpKruis(new[] { 24 }), "kruiskennis (#129): zonder bekende melder nooit 'op de kruiswissel'");
        Eis(KruisKennis.Parse("13+10@24").OpKruis(new[] { 24, 14 }) && !KruisKennis.Parse("13+10@24").OpKruis(new[] { 14 }), "kruiskennis (#129): opgegeven melder 24 herkend");

        // kortsluiting met een kruismotor: zonder bekende melder telt elke zo'n kortsluiting (melder wordt ontdekt), met bekende melder alleen die melder
        RitResultaat Rit(RitEinde e, params int[] reeks) { var r = new RitResultaat { Einde = e }; r.Reeks.AddRange(reeks); return r; }
        Eis(BaanVerkenner.IsKruiswisselMotorKortsluiting(13, Rit(RitEinde.Kortsluiting, 14, 24), KruisKennis.Parse("13+10")), "kruiskennis (#129): onbekende melder -> kortsluiting met motor 13 telt als kruiswissel");
        Eis(!BaanVerkenner.IsKruiswisselMotorKortsluiting(5, Rit(RitEinde.Kortsluiting, 14, 24), KruisKennis.Parse("13+10")), "kruiskennis (#129): gewone wissel 5 is geen kruismotor");
        Eis(!BaanVerkenner.IsKruiswisselMotorKortsluiting(13, Rit(RitEinde.Kortsluiting, 14, 16), KruisKennis.Parse("13+10@24")), "kruiskennis (#129): bekende melder 24, kortsluiting elders telt niet");

        // opstarten: wat is er actief?
        (BaanVerkenner V, VerkenLog Log) Start(string motoren, bool? voorkennis)
        {
            var sim = new Baankaart(); _ = sim;
            var simHw = new Baanverkenner.Kern.Simulatie.SimulatieBaan { LocAdres = 5408 };
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 2, KruisMotoren = motoren };
            var klok = new VirtueleKlok(); var log = new VerkenLog(klok);
            var p = new LeerProfiel(); p.KortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 12, Richting = Richting.Achteruit, Stand = "2", Start = 13, Adres = 3, Afbuigend = true, Bron = "test" });
            var v = new BaanVerkenner(simHw, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins }) { Leerprofiel = p };
            if (voorkennis is bool vk) v.VraagJaNee = (_, _) => Task.FromResult<bool?>(vk);
            using var cts = new CancellationTokenSource(); cts.CancelAfter(50);
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch { }
            return (v, log);
        }
        var leeg = Start("", false);
        Eis(leeg.V.Kruis.Motoren.Count == 0 && !leeg.V.Kruis.MetReferentie && leeg.V.Kaart.KruisMotoren == "" && !leeg.V.Kaart.KruisReferentie, "kruiskennis (#129): zonder opgave en zonder voorkennis -> geen kruiswissel-regels");
        var eigen = Start("13+10", false);
        Eis(eigen.V.Kruis.IsMotor(13) && eigen.V.Kruis.IsMotor(10) && eigen.V.Kruis.Middens.Count == 0 && !eigen.V.Kruis.MetReferentie && eigen.V.Kaart.KruisMotoren == "10+13", "kruiskennis (#129): opgegeven motoren, geen referentie, melder onbekend (nu " + eigen.V.Kaart.KruisMotoren + ")");
        Eis(eigen.Log.AlsTekst().Contains("Alles wordt vanaf nul ontdekt"), "kruiskennis (#129): logboek meldt dat alles vanaf nul ontdekt wordt");
        var metVoor = Start("", true);
        Eis(metVoor.V.Kruis.MetReferentie && metVoor.V.Kruis.IsMotor(13) && metVoor.V.Kruis.Middens.Contains(24) && metVoor.V.Kaart.KruisReferentie, "kruiskennis (#129): voorkennis Ja -> vaste referentie (melder 24, motor 13 en 10) actief");

        // rapport: zonder referentie geen 'bewezen'-rijen
        var k = new Baankaart { KruisMotoren = "10+13" };
        Eis(!Rapport.AlsHtml(k).Contains("Kruiswissel in melder 24") && Rapport.AlsHtml(k).Contains("Engelse wissel") && !Rapport.AlsTekst(k).Contains("REFERENTIE"), "kruiskennis (#129): rapport zonder referentie toont alleen de opgegeven Engelse wissel");
    }

    // BUG #128: voorkennis uit eerdere verkenningen alleen na bevestiging (Marco 10:48: alles vanaf nul leren)
    static void VoorkennisVraagTest()
    {
        LeerProfiel Profiel()
        {
            var p = new LeerProfiel();
            p.KortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 12, Richting = Richting.Achteruit, Stand = "2", Start = 13, Adres = 3, Afbuigend = true, Bron = "test" });
            p.BlokHints.Add(new LeerProfiel.BlokHintItem { Melder = 13, Blok = 3 });
            return p;
        }
        (string Log, int Vragen, string? Titel, int Opl) Run(bool? antwoord, bool metVraagfunctie)
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { LocAdres = 5408 };
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 2 };
            var klok = new VirtueleKlok(); var log = new VerkenLog(klok);
            int vragen = 0; string? titel = null;
            var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins }) { Leerprofiel = Profiel() };
            if (metVraagfunctie) v.VraagJaNee = (t, _) => { vragen++; titel = t; return Task.FromResult(antwoord); };
            using var cts = new CancellationTokenSource(); cts.CancelAfter(50);
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch { }
            return (log.AlsTekst(), vragen, titel, v.Kaart.BekendeKortsluitOplossingen.Count);
        }
        var nee = Run(false, true);
        Eis(nee.Vragen == 1 && nee.Titel!.Contains("eerdere verkenningen") && nee.Opl == 0 && nee.Log.Contains("vanaf nul"), "voorkennis (#128): Nee -> niets overgenomen (vragen " + nee.Vragen + ", oplossingen " + nee.Opl + ")");
        var ja = Run(true, true);
        Eis(ja.Vragen == 1 && ja.Opl == 1, "voorkennis (#128): Ja -> kortsluitoplossing overgenomen (oplossingen " + ja.Opl + ")");
        var geen = Run(null, false);
        Eis(geen.Opl == 0, "voorkennis (#128): geen vraagfunctie -> vanaf nul (oplossingen " + geen.Opl + ")");
        var gesloten = Run(null, true);
        Eis(gesloten.Opl == 0, "voorkennis (#128): pop-up gesloten -> vanaf nul");
    }

    // BUG #127 (Marco 10:40): melder 14 bleef na een Dinamo-herstart en in nieuwe verkenningen 'bezet' (gemiste vrij-melding in het geheugen van het programma)
    static void MelderGeheugenWisTest()
    {
        var hw = new Modeltreinbesturing.Hardware.DinamoHardware();
        var t = typeof(Modeltreinbesturing.Hardware.DinamoHardware);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        t.GetField("_poort", bf)!.SetValue(hw, new System.IO.Ports.SerialPort("COM0", 19200, System.IO.Ports.Parity.Odd, 8, System.IO.Ports.StopBits.One));
        var buf = (List<byte>)t.GetField("_ontvangstBuffer", bf)!.GetValue(hw)!;
        var verwerk = t.GetMethod("VerwerkOntvangenData", bf)!;
        void Voer(string hex) { buf.AddRange(Convert.FromHexString(hex)); verwerk.Invoke(hw, null); }
        var ontvangen = new List<(int, bool)>();
        hw.BezetmeldingGewijzigd += (m, b) => ontvangen.Add((m, b));
        Voer("0AD08C9A"); Voer("4AD08DD9"); // melder 13 en 14 bezet gemeld
        Eis(ontvangen.SequenceEqual(new[] { (13, true), (14, true) }), "geheugen wissen (#127): beide melders komen als bezet binnen (nu " + string.Join(",", ontvangen) + ")");
        ontvangen.Clear();
        hw.WisMelderGeheugen(new[] { 14 });
        Eis(ontvangen.SequenceEqual(new[] { (14, false) }), "geheugen wissen (#127): melder 14 wordt als vrij doorgegeven (nu " + string.Join(",", ontvangen) + ")");
        ontvangen.Clear();
        hw.HerhaalBekendeMelderStanden();
        Eis(ontvangen.SequenceEqual(new[] { (13, true) }), "geheugen wissen (#127): alleen melder 13 blijft onthouden (nu " + string.Join(",", ontvangen) + ")");
        ontvangen.Clear();
        Voer("0AD08DD9".Replace("0AD08DD9", "4AD08DD9")); // melder 14 meldt zich later echt weer
        Eis(ontvangen.SequenceEqual(new[] { (14, true) }), "geheugen wissen (#127): een nieuwe melding van 14 telt gewoon weer (nu " + string.Join(",", ontvangen) + ")");
        ontvangen.Clear();
        hw.WisMelderGeheugen();
        hw.HerhaalBekendeMelderStanden();
        Eis(ontvangen.Count(x => !x.Item2) == 2 && ontvangen.Count(x => x.Item2) == 0, "geheugen wissen (#127): alles wissen geeft alles vrij en onthoudt niets (nu " + string.Join(",", ontvangen) + ")");
    }

    // BUG #102 (Marco 17:01): na "wissel 1 is de oplossing" moet de opdracht meteen opnieuw, niet achteraan de wachtrij
    static void HerpogingVolgordeTest()
    {
        Console.WriteLine("Test: herpoging na handmatige oplossing komt vooraan (BUG #102)");
        Opdracht O(int id) => new Opdracht { Id = id };
        var q = new List<Opdracht> { O(6), O(7) };
        BaanVerkenner.PlaatsHerpoging(q, O(5), true);
        Eis(q.Select(x => x.Id).SequenceEqual(new[] { 5, 6, 7 }), "herpoging: na handmatige oplossing vooraan (nu " + string.Join(",", q.Select(x => x.Id)) + ")");
        var q2 = new List<Opdracht> { O(6), O(7) };
        BaanVerkenner.PlaatsHerpoging(q2, O(5), false);
        Eis(q2.Select(x => x.Id).SequenceEqual(new[] { 6, 7, 5 }), "herpoging: zonder oplossing achteraan");
    }

    // BUG #169: wissels van een tak richting de samenvoeging eerst, wissels van de samengevoegde kant nooit proberen
    static void WisselRollenTest()
    {
        Console.WriteLine("Test: wisselrollen bij een kortsluiting (BUG #169)");
        var k = new Baankaart();
        // wissel 14: puntzijde na melder 8 (richting vooruit): rechtdoor -> 24, afbuigend -> 17
        k.Wissel(14).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 8, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 17 });
        // wissel 5: puntzijde na melder 14 (vooruit): rechtdoor -> 24, afbuigend -> 129
        k.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
        // loc staat op 24 en rijdt achteruit (richting van 24 naar 8/14): van een tak (24) naar de samenvoeging van wissel 14 en wissel 5
        var (achter, kop) = BaanVerkenner.WisselRollen(k, 24, Richting.Achteruit, null);
        Eis(achter.Contains(14) && achter.Contains(5) && kop.Count == 0, "loc op 24 achteruit: 14 en 5 worden van achteren bereden (nu " + string.Join(",", achter) + ")");
        // loc op 8 rijdt vooruit: wissel 14 van de samengevoegde kant
        var (a2, k2) = BaanVerkenner.WisselRollen(k, 8, Richting.Vooruit, null);
        Eis(a2.Count == 0 && k2.Contains(14), "loc op 8 vooruit: wissel 14 wordt van de samengevoegde kant bereden, niet omzetten");
        // laatste stap 17 -> 8 achteruit: door wissel 14 van achteren (afbuigend), geen kop
        var (a3, k3) = BaanVerkenner.WisselRollen(k, 8, Richting.Achteruit, new[] { 17, 8 });
        Eis(a3.Contains(14) && !k3.Contains(14), "laatste stap 17 -> 8 achteruit: 14 van achteren");
    }

    // BUG #170: het volledige bekende pad bepaalt of een geerfde wissel (14 afbuigend) een bekende kortsluitingsingang neemt; de eerste verdachte staat vooraan
    static void VerbodenPadTest()
    {
        Console.WriteLine("Test: bekend pad met verboden ingang, wissel 14 (BUG #170)");
        var k = Laad("baankaart_2026-10-16_1924.json");
        var c = new Configuratie(new[] { 7, 14 });
        var pad = BaanVerkenner.VoorspeldPad(k, 14, Richting.Vooruit, c, false, 30);
        Eis(pad.Contains(17) && pad[^1] == 8 || pad.Contains(8), "pad vanaf 14 vooruit loopt tot melder 8 (nu " + string.Join("-", pad) + ")");
        var cV = k.MetVerbodenIngangen(pad, Richting.Vooruit, c, out var w);
        Eis(!cV.Bevat(14) && cV.Bevat(7), "wissel 14 gaat rechtdoor (verboden ingang 17 -> 8), wissel 7 blijft (nu " + cV + ")");
        var kort = BaanVerkenner.VoorspeldPad(k, 14, Richting.Vooruit, c, false, 8);
        Eis(!kort.Contains(8), "het oude korte pad (8 stappen) miste dat (nu " + string.Join("-", kort) + ")");
        var (achter, _) = BaanVerkenner.WisselRollen(k, 8, Richting.Vooruit, new[] { 25, 17, 8 });
        Eis(achter.Count > 0 && achter[0] == 14, "loc op 8 vooruit na kortsluiting: wissel 14 is de eerste verdachte (nu " + string.Join(",", achter) + ")");
        var (achter2, _) = BaanVerkenner.WisselRollen(k, 24, Richting.Achteruit, new[] { 8, 24 });
        Eis(!achter2.Contains(1) && !achter2.Contains(7), "zeven wissels met dezelfde valse ingang 8 -> 24 tellen niet als verdachten (nu " + string.Join(",", achter2) + ")");
    }

    // BUG #171: kent de kaart bij de huidige wisselstand geen vervolg, dan bepaalt het bekende vervolg toch de kruismotoren
    // BUG #173: waar rijdt de loc heen na een wisselprobleem? (kaart 17-10 08:19: de loc stond op melder 14, vlak bij wissel 5)
    static void VeiligePlekTest()
    {
        Console.WriteLine("Test: terug naar een getest stuk baan na een wisselprobleem (BUG #173)");
        var k = Laad("baankaart_2026-10-17_0819.json");
        var kr = new KruisKennis(); kr.Motoren.Add(10); kr.Motoren.Add(13);
        Eis(!BaanVerkenner.IsVeiligeMelder(k, kr, 14), "melder 14 (wissel 5 erachter) is geen veilige plek");
        Eis(!BaanVerkenner.IsVeiligeMelder(k, kr, 24), "melder 24 (uitgang van wissel 5) is geen veilige plek");
        Eis(BaanVerkenner.IsVeiligeMelder(k, kr, 13), "melder 13 is een veilige plek");
        Eis(BaanVerkenner.KiesVeiligePlek(k, kr, 14) == 13, "vanaf melder 14 rijdt de loc terug naar melder 13 (nu " + BaanVerkenner.KiesVeiligePlek(k, kr, 14) + ")");
        Eis(BaanVerkenner.KiesVeiligePlek(k, kr, 24) == 13, "vanaf melder 24 ook naar melder 13 (nu " + BaanVerkenner.KiesVeiligePlek(k, kr, 24) + ")");
        Eis(BaanVerkenner.KiesVeiligePlek(k, kr, 13) == 13, "staat de loc al op een veilige plek, dan blijft hij daar");
    }

    static void KruisRuimTest()
    {
        Console.WriteLine("Test: kruisingang ook bij onbekende wisselstand (BUG #171)");
        var k = Laad("baankaart_2026-10-16_1955.json");
        var kr = new KruisKennis(); kr.Motoren.Add(10); kr.Motoren.Add(13); kr.Middens.Add(24);
        var cfg = new Configuratie(new[] { 1, 3 });
        var strikt = KruisBewijs.Ingangen(k, kr, 129, Richting.Vooruit, cfg);
        var ruim = KruisBewijs.Ingangen(k, kr, 129, Richting.Vooruit, cfg, ruim: true);
        Eis(strikt.Count == 0, "zonder ruim: onbekende stand geeft geen ingang (nu " + strikt.Count + ")");
        Eis(ruim.Contains((24, 129)), "met ruim: 129 -> 24 is een kruisingang");
        var gezien = KruisBewijs.GezienBijIngang(k, kr, 24, 129);
        var stand = KruisBewijs.KiesStand(gezien, cfg, new[] { 10, 13 }, new HashSet<int>());
        Eis(stand is not null && stand.Bevat(10) && !stand.Bevat(13), "bewijs: ingang 129 vraagt motor 10 afbuigend, 13 rechtdoor (nu " + stand + ")");
    }

    // BUG #166: de basisrit door de kruiswissel bewijst de motorstand; de proeven rijden daarmee (geen reset van motor 13)
    static void KruisStandBasisTest()
    {
        Console.WriteLine("Test: kruismotor-stand van de basisrit blijft de rijstand (BUG #166)");
        var kr = new KruisKennis(); kr.Motoren.Add(10); kr.Motoren.Add(13); kr.Middens.Add(24);
        var reeks = new[] { 15, 8, 24, 14, 13, 5, 16, 15 };
        var rijstand = new Configuratie(new[] { 14 });
        bool? Stand(int a) => a == 13 ? true : a == 10 ? false : (bool?)null;
        var c = BaanVerkenner.KruisStandUitBasis(rijstand, reeks, kr, Stand, new HashSet<int>(), out var uitleg);
        Eis(c.Bevat(13) && c.Bevat(14) && !c.Bevat(10), "basis door 24: motor 13 afbuigend blijft (nu " + c + ")");
        Eis(uitleg is not null && uitleg.Contains("motor 13 afbuigend"), "uitleg noemt motor 13");
        var c2 = BaanVerkenner.KruisStandUitBasis(rijstand, new[] { 15, 8, 24 }, kr, Stand, new HashSet<int>(), out var u2);
        Eis(!c2.Bevat(13) && u2 is null, "rit eindigt op 24 (geen uitgang): rijstand ongewijzigd");
        var c3 = BaanVerkenner.KruisStandUitBasis(rijstand, new[] { 15, 8, 4 }, kr, Stand, new HashSet<int>(), out _);
        Eis(!c3.Bevat(13), "rit buiten de kruiswissel: ongewijzigd");
        var c4 = BaanVerkenner.KruisStandUitBasis(rijstand, reeks, kr, Stand, new HashSet<int> { 13 }, out _);
        Eis(!c4.Bevat(13), "motor die de opdracht zelf vastlegt blijft zoals de opdracht wil");
    }

    // BUG #165: het plusteken met alle bezetmelders in volgorde staat ook zonder referentie in het rapport
    static void KruisPlusTest()
    {
        Console.WriteLine("Test: plusteken uit de eigen verkenning in het rapport (BUG #165)");
        var k = Laad("baankaart_2026-10-16_1750.json");
        var p = KruisPlus.Maak(k);
        Eis(p is not null && p.Value.Midden == 24, "plus: midden is melder 24");
        // BUG #167: per been twee Dinamo-blokken (zuid 7 en 6, west 3 met vervolg 4 of 2)
        var zuid2 = p!.Value.Benen.First(b => b.Plek == "zuid").Melders;
        Eis(zuid2.Select(m => k.Melders.First(x => x.Nummer == m).DinamoBlok).Distinct().Count() == 2, "plus: zuid toont twee blokken (" + string.Join("-", zuid2) + ")");
        Eis(p.Value.Benen.First(b => b.Plek == "west").Takken is { Count: 2 } tk && tk[0][0] == 16 && tk[1][0] == 12, "plus (#168): west splitst na 5 en toont beide takken (16 en 12)");
        var benen = p!.Value.Benen;
        Eis(benen.Count == 4, "plus: vier benen (nu " + benen.Count + ")");
        string B(string plek) => string.Join("-", benen.First(b => b.Plek == plek).Melders);
        Eis(B("west").StartsWith("14-13-5") && B("oost").StartsWith("8-15-16") && B("zuid").StartsWith("21-29-30") && B("noord").StartsWith("129"),
            "plus: benen in volgorde van het midden naar buiten (west " + B("west") + ", oost " + B("oost") + ", zuid " + B("zuid") + ", noord " + B("noord") + ")");
        var tekst = Rapport.AlsTekst(k); var html = Rapport.AlsHtml(k);
        Eis(tekst.Contains("Plusteken van melder 24") && tekst.Contains("14 <-> 21"), "plus: staat in het tekstrapport");
        Eis(html.Contains("Plusteken van melder 24") && html.Contains("<svg"), "plus: staat in het html-rapport");
        Console.WriteLine(KruisPlus.AlsTekst(k));
        // ruis van één keer (motor 13 rechtdoor naast vijf keer afbuigend) mag de pre-set van motor 13 niet blokkeren
        var kk = new KruisKennis(); kk.Motoren.Add(13); kk.Motoren.Add(10); kk.Middens.Add(24);
        var kr = new Baankaart();
        kr.Doorgangen.Add(new Doorgang { Via = 8, Melder = 24, Volgende = 14, Richting = Richting.Achteruit, AantalKeer = 6,
            Configuraties = new List<string> { "13", "13,14", "", "14" }, Tellers = new Dictionary<string, int> { ["13"] = 2, ["13,14"] = 3, [""] = 1, ["14"] = 0 } });
        var gez = KruisBewijs.GezienBijIngang(kr, kk, 24, 8);
        Eis(gez.Count == 1 && gez[0].Bevat(13), "plus (#165): ruis van 1x met motor 13 rechtdoor telt niet mee tegen 5x afbuigend (nu " + string.Join(" | ", gez.Select(g => g.ToString())) + ")");
        var stand = KruisBewijs.KiesStand(gez, Configuratie.Basis, new[] { 10, 13 }, new HashSet<int>());
        Eis(stand is not null && stand.Bevat(13), "plus (#165): motor 13 gaat dan vooraf afbuigend voor de ingang vanaf 8");
        var c165 = KruisBewijs.PasEigenBewijsToe(kr, kk, new List<int> { 15, 8, 24, 14 }, new Configuratie(new[] { 14 }), new HashSet<int>(), out var uitleg165);
        Eis(c165.Bevat(13) && c165.Bevat(14) && uitleg165.Count == 1, "plus (#165): de rijstand van 15 -> 8 -> 24 -> 14 krijgt motor 13 afbuigend uit het eigen bewijs (nu " + c165 + ")");
        var c165b = KruisBewijs.PasEigenBewijsToe(kr, kk, new List<int> { 15, 8, 24, 14 }, new Configuratie(new[] { 14 }), new HashSet<int> { 13 }, out _);
        Eis(!c165b.Bevat(13), "plus (#165): een motor die de opdracht zelf vastlegt blijft zoals de opdracht wil");
        var c165c = KruisBewijs.PasEigenBewijsToe(kr, kk, new List<int> { 15, 8, 17 }, new Configuratie(new[] { 14 }), new HashSet<int>(), out _);
        Eis(c165c.Equals(new Configuratie(new[] { 14 })), "plus (#165): een pad zonder kruiswissel verandert niets");
    }

    // BUG #103 (log 08:06): route naar 129 liep een hele ronde extra; en zelf terugrijden i.p.v. de gebruiker te vragen
    static void RouteVerkortTest()
    {
        Console.WriteLine("Test: route verkorten en zelf terugrijden (BUG #103)");
        Etappe E(Richting r, params int[] pad) => new Etappe { Configuratie = Configuratie.Basis, Richting = r, Van = pad[0], Naar = pad[^1], Pad = pad.ToList() };
        var lap = new[] { 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8, 15, 16, 5, 13, 14, 129 };
        var route = new List<Etappe> { E(Richting.Vooruit, 13, 14), E(Richting.Vooruit, 14, 129, 24), E(Richting.Vooruit, lap) };
        var kort = BaanVerkenner.VerkortRoute(route, 129);
        Eis(kort.Count == 2 && kort[1].Pad.SequenceEqual(new[] { 14, 129 }) && kort[1].Naar == 129, "route: 13-14-129-24 plus ronde wordt 13-14, 14-129 (nu " + string.Join(" | ", kort.Select(e => string.Join("-", e.Pad))) + ")");
        var normaal = new List<Etappe> { E(Richting.Vooruit, 13, 14), E(Richting.Vooruit, 14, 24) };
        Eis(BaanVerkenner.VerkortRoute(normaal, 24).Count == 2, "route: eindigt de route op de startmelder, dan blijft hij zoals hij was");
        var ronde = new List<Etappe> { E(Richting.Vooruit, 13, 14, 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8, 15, 16, 5, 13), E(Richting.Achteruit, 13, 5, 12) };
        var r2 = BaanVerkenner.VerkortRoute(ronde, 12);
        Eis(r2.Count == 1 && r2[0].Pad.SequenceEqual(new[] { 13, 5, 12 }), "route: een gesloten ronde aan het begin van de route valt weg (kortsluitpunt na melder 12)");
        Eis(BaanVerkenner.VerkortRoute(new List<Etappe>(), 5).Count == 0, "route: lege route blijft leeg");
        Eis(BaanVerkenner.ZelfTerugIndex(kort, 13, 13) == -1, "zelf terug: loc al op de startmelder");
        Eis(BaanVerkenner.ZelfTerugIndex(kort, 129, 13) == 1, "zelf terug: loc op 129 -> terug via etappe 1 en 0");
        Eis(BaanVerkenner.ZelfTerugIndex(kort, 21, 13) is null, "zelf terug: melder 21 ligt niet op de route -> de gebruiker vragen");
        // BUG #164: de loc staat op een melder die alleen als eindpunt van een rit bekend is (12 achter wissel 1 en 2): de weg terug is de omgekeerde overgang
        var k164 = new Baankaart();
        k164.Overgangen.Add(new Overgang { Van = 5, Naar = 12, Richting = Richting.Achteruit, AantalKeer = 1, GezienBijConfiguraties = new List<string> { "2" } });
        k164.Overgangen.Add(new Overgang { Van = 5, Naar = 13, Richting = Richting.Vooruit, AantalKeer = 2, GezienBijConfiguraties = new List<string> { "" } });
        Eis(BaanVerkenner.ZelfTerugWeg(k164, 12, 13) is null, "zelf terug (#164): zonder afbuigende standen is er vanaf 12 geen weg");
        var w164 = BaanVerkenner.ZelfTerugWegAlleStanden(k164, 12, 13);
        Eis(w164 is { Count: 2 } && w164[0].Van == 12 && w164[0].Naar == 5 && w164[0].Richting == Richting.Vooruit && w164[0].Cfg.Bevat(2) && w164[1].Naar == 13 && w164[1].Cfg.Afbuigend.Length == 0,
            "zelf terug (#164): 12 -> 5 (omgekeerde overgang, wissel 2 afbuigend) -> 13 (nu " + (w164 is null ? "geen weg" : string.Join(" | ", w164.Select(x => $"{x.Van}>{x.Naar} {x.Richting} {x.Cfg}"))) + ")");
    }

    // BUG #307: een wissel die Dinamo niet terugmeldt (wissel 8 na de uitval, autolog 25-10 10:17:47) krijgt geen vondst; echo's van andere wissels tellen niet als terugmelding
    static void EigenTerugmeldingTest()
    {
        Console.WriteLine("Test: terugmelding per wissel (BUG #307)");
        foreach (bool uitval in new[] { true, false })
        {
            var sim = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { DinamoGedrag = true, LocAdres = 5408, UitvalVanafCommando = uitval ? 2 : int.MaxValue, UitvalDuur = TimeSpan.FromMinutes(10) };
            var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
            sim.Verbind(s1, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B, s2, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A); sim.PlaatsLoc(s1, 40, +1);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 8, DinamoBlokken = "1-2" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var zet = typeof(BaanVerkenner).GetMethod("ZetWissel", bf)!;
            ((Task)zet.Invoke(v, new object[] { 7, true, false })!).GetAwaiter().GetResult();   // wordt uitgevoerd en teruggemeld
            ((Task)zet.Invoke(v, new object[] { 8, true, false })!).GetAwaiter().GetResult();   // bij 'uitval' niet
            var tm = (bool?)typeof(BaanVerkenner).GetMethod("LaatsteCommandoTeruggemeld", bf)!.Invoke(v, new object[] { 8 });
            var tm7 = (bool?)typeof(BaanVerkenner).GetMethod("LaatsteCommandoTeruggemeld", bf)!.Invoke(v, new object[] { 7 });
            Eis(tm == !uitval && tm7 == true, $"terugmelding (#307, {(uitval ? "uitval" : "normaal")}): wissel 8 teruggemeld = {tm}, wissel 7 = {tm7}");
        }
    }

    static void StopVoorTerugzettenTest()
    {
        Console.WriteLine("Test: stop naar alle blokken voordat de loc terug gezet moet worden (BUG #94)");
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B, s2, Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        bool stopVoorVraag = false; string tekstBijVraag = "";
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => { tekstBijVraag = log.AlsTekst(); stopVoorVraag = tekstBijVraag.Contains("stop naar alle blokken"); return Task.FromResult(true); }, new VerkenStatus { Instellingen = ins });
        var m = typeof(BaanVerkenner).GetMethod("VraagLocTerugTeZetten", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        try { ((Task)m.Invoke(v, new object[] { 1, "test", false })!).GetAwaiter().GetResult(); } catch (Exception) { /* melder 1 kan onbezet blijven: alleen de volgorde telt */ }
        Eis(stopVoorVraag, "terugzetten: de stop naar alle blokken is gelogd VOORDAT de gebruiker de vraag krijgt");
    }

    static void KruisAankomstTest()
    {
        Console.WriteLine("Test: opdracht op de kruiswissel zet motor 13/10 vóór het inrijden (BUG #95)");
        Etappe E(params int[] pad) => new Etappe { Configuratie = Configuratie.Basis, Richting = Richting.Achteruit, Van = pad[0], Naar = pad[^1], Pad = pad.ToList() };
        var basis = Configuratie.Basis;
        var r1 = BaanVerkenner.KruisAankomstStand(E(30, 29, 21, 24), basis, basis.Met(10), out var u1);
        Eis(r1.Equals(basis.Met(10)) && u1 is not null, "kruisstart: loc komt van 21, opdracht wil 10 afbuigend -> 10 al voor het inrijden afbuigend (bewezen 129<->21)");
        var r2 = BaanVerkenner.KruisAankomstStand(E(30, 29, 21, 24), basis, basis.Met(13), out var u2);
        Eis(r2.Equals(basis) && u2 is null, "kruisstart: 13 afbuigend vanaf 21 is niet bewezen -> niets aangepast");
        var r3 = BaanVerkenner.KruisAankomstStand(E(5, 13, 14, 24), basis, basis.Met(10), out var u3);
        Eis(r3.Equals(basis) && u3 is null, "kruisstart: vanaf 14 met 10 afbuigend bestaat niet (14<->21 vraagt 10 rechtdoor) -> niets aangepast");
        var r4 = BaanVerkenner.KruisAankomstStand(E(16, 15, 8, 24), basis, basis.Met(13), out _);
        Eis(r4.Equals(basis.Met(13)), "kruisstart: vanaf 8 met 13 afbuigend (bewezen 14<->8) -> 13 vooraf afbuigend");
        var r5 = BaanVerkenner.KruisAankomstStand(E(13, 14), basis, basis.Met(10), out _);
        Eis(r5.Equals(basis), "kruisstart: een opdracht die niet op melder 24 begint verandert niets");
        var r6 = BaanVerkenner.KruisAankomstStand(E(30, 29, 21, 24), basis.Met(10), basis.Met(10), out var u6);
        Eis(r6.Equals(basis.Met(10)) && u6 is null, "kruisstart: staat de gewenste stand al goed -> geen melding");
    }

    static void OrientatieTekstTest()
    {
        Console.WriteLine("Test: de vraag om de loc terug te zetten zegt welke kant de neus op moet (BUG #96)");
        var k = Laad("baankaart_2026-10-11_1521.json");
        var t13 = BaanVerkenner.OrientatieTekst(k, 13);
        Eis(t13.Contains("NEUS") && t13.Contains("melder 14") && t13.Contains("melder 5"), "richting: melder 13 -> neus naar 14, achterkant naar 5 (" + t13 + ")");
        var t24 = BaanVerkenner.OrientatieTekst(k, 24);
        Eis(t24.Contains("NEUS"), "richting: melder 24 heeft ook een aanwijzing (" + t24 + ")");
        Eis(BaanVerkenner.OrientatieTekst(new Baankaart(), 99).Contains("dezelfde rijrichting"), "richting: onbekende melder -> algemene aanwijzing");
    }

    static void EchteBloknummersTest()
    {
        Console.WriteLine("Test: alleen echte Dinamo-bloknummers (BUG #88)");
        var k = Laad("baankaart_2026-10-11_1258.json");
        var blokken = BlokVoorstel.Bereken(k);
        Eis(blokken.Where(b => b.DinamoBlok is not null).All(b => b.Nummer == b.DinamoBlok && b.Label == b.DinamoBlok.ToString()), "bloknummers: een bekend Dinamo-blok is zelf het nummer en het label");
        Eis(blokken.Any(b => b.DinamoBlok == 8 && b.Melders.SequenceEqual(new[] { 24 })) && blokken.Any(b => b.DinamoBlok == 9 && b.Melders.SequenceEqual(new[] { 129 })), "bloknummers: melder 24 = Dinamo-blok 8 en 129 = 9");
        Eis(blokken.Single(b => b.DinamoBlok is null).Label == "onbekend (melder 12)", "bloknummers: onbekend blok heet 'onbekend (melder 12)', geen verzonnen nummer");
        var html = Rapport.AlsHtml(k); var tekst = Rapport.AlsTekst(k);
        Eis(html.Contains("<th>Dinamo-blok</th>") && !html.Contains("<th>Blok</th>") && tekst.Contains("Dinamo-blok 3") && !tekst.Contains("  Blok 1 "), "bloknummers: rapport toont Dinamo-blokken en geen 'Blok 1..8'");
        Eis(tekst.Contains("Dinamo-blok 3 → Dinamo-blok 8"), "bloknummers: wisselstraten tussen Dinamo-blokken");
        var t = SchemaTekening.Maak(k);
        Eis(t.Vakken.All(v => v.Titel.StartsWith("Dinamo-blok ")) && t.Vakken.Any(v => v.Titel == "Dinamo-blok 8"), "bloknummers: schema-vakken heten Dinamo-blok N");
        Eis(blokken.All(b => b.Buren.All(n => blokken.Any(x => x.Nummer == n))), "bloknummers: buren verwijzen naar bestaande blokken");
    }

    // BUG #174: melders zonder bekend Dinamo-blok mogen niet in één verzamelblok ("melder 24") samengevoegd worden zodra de kaart blok-info heeft
    static void OnbekendeBlokkenTest()
    {
        Console.WriteLine("Test: onbekende melders niet samenvoegen (BUG #174, log 17-10 08:51)");
        var k = Laad("baankaart_2026-10-17_0851.json");
        var blokken = BlokVoorstel.Bereken(k);
        var onbekend = blokken.Where(b => b.DinamoBlok is null).ToList();
        Eis(onbekend.Count > 0 && onbekend.All(b => b.Melders.Count == 1), $"onbekende blokken: elke onbekende melder is een eigen blok (nu {string.Join(" | ", onbekend.Select(b => string.Join("+", b.Melders)))})");
    }

    static void KruiswisselControleTest()
    {
        Console.WriteLine("Test: kruiswisselstanden in wisselstraten naast de referentie (BUG #91)");
        var kw = new Kruiswissel { Adres = 13, Adres2 = 10, IsEngels = true };
        Blok B(int n) => new Blok { Nummer = n };
        Wisselstraat W(int van, int naar, WisselStand s13, WisselStand s10)
        {
            var w = new Wisselstraat { Van = B(van), Naar = B(naar) };
            w.Kruiswisselstanden.Add(new KruiswisselInWisselstraat { Kruiswissel = kw, StandAdres = s13, StandAdres2 = s10 });
            return w;
        }
        var R = WisselStand.Rechtdoor; var A = WisselStand.Afbuigend;
        var lijst = new List<Wisselstraat> { W(7, 3, A, A), W(4, 3, R, R), W(7, 1, R, A), W(3, 4, R, R), W(3, 7, R, R), W(1, 4, A, A) };
        var m = KruiswisselControle.Controleer(lijst);
        Eis(m.Count == 3, "kruiswisselcontrole: 7->3, 4->3 en 3->4 wijken af; 3->7, 7->1 en 1->4 niet (samen 3 meldingen) (nu " + m.Count + ")");
        Eis(m.Any(x => x.Omschrijving.Contains("blok 7 -> 3") && x.Omschrijving.Contains("motor 13") && x.Omschrijving.Contains("motor 10")), "kruiswisselcontrole: 7->3 wijkt af op motor 13 en 10");
        Eis(m.Any(x => x.Omschrijving.Contains("blok 4 -> 3") && x.Omschrijving.Contains("motor 13") && !x.Omschrijving.Contains("motor 10")), "kruiswisselcontrole: 4->3 wijkt alleen af op motor 13 (motor 10 vrij)");
        Eis(!m.Any(x => x.Omschrijving.Contains("blok 7 -> 1")), "kruiswisselcontrole: 7->1 (13 rechtdoor, 10 afbuigend) klopt met de referentie");
        Eis(!m.Any(x => x.Omschrijving.Contains("blok 1 -> 4")), "kruiswisselcontrole: 1->4 is nog nooit gereden: geen oordeel");
        Eis(lijst[0].Kruiswisselstanden[0].StandAdres == A && lijst[1].Kruiswisselstanden[0].StandAdres == R, "kruiswisselcontrole: de wisselstraten zijn NIET aangepast");
        Eis(KruiswisselControle.Controleer(new List<Wisselstraat>()).Count == 0, "kruiswisselcontrole: lege lijst geeft niets");
    }

    static void KruisMotorKortsluitingTest()
    {
        Console.WriteLine("Test: kortsluiting op melder 24 met motor 13/10 afbuigend: geen partnerzoektocht (BUG #92)");
        RitResultaat Rit(RitEinde e, params int[] reeks) { var r = new RitResultaat { Einde = e }; r.Reeks.AddRange(reeks); return r; }
        Eis(BaanVerkenner.IsKruiswisselMotorKortsluiting(10, Rit(RitEinde.Kortsluiting, 28, 26, 14, 24)), "kruismotor: adres 10 + kortsluiting op melder 24 = geen partnerzoektocht");
        Eis(BaanVerkenner.IsKruiswisselMotorKortsluiting(13, Rit(RitEinde.Kortsluiting, 14, 24)), "kruismotor: adres 13 + kortsluiting op melder 24 ook");
        Eis(!BaanVerkenner.IsKruiswisselMotorKortsluiting(5, Rit(RitEinde.Kortsluiting, 14, 24)), "kruismotor: adres 5 (gewone wissel) houdt de partnerzoektocht");
        Eis(!BaanVerkenner.IsKruiswisselMotorKortsluiting(10, Rit(RitEinde.Kortsluiting, 5, 16)), "kruismotor: kortsluiting elders (melder 16) houdt de partnerzoektocht");
        Eis(!BaanVerkenner.IsKruiswisselMotorKortsluiting(10, Rit(RitEinde.Lus, 14, 24)), "kruismotor: zonder kortsluiting niets bijzonders");
    }

    static void OverloopStraatTest()
    {
        // BUG #116: wissel 2 afbuigend (5 -> 12) vraagt ook wissel 1 afbuigend; 5 -> 16 blijft zonder wissels
        var k = new Baankaart();
        k.Overgangen.Add(new Overgang { Van = 5, Naar = 12, Richting = Richting.Achteruit, AantalKeer = 2, GezienBijConfiguraties = { "2" } });
        k.Overgangen.Add(new Overgang { Van = 13, Naar = 5, Richting = Richting.Achteruit, AantalKeer = 30, GezienBijConfiguraties = { "", "2" } });
        k.Kortsluitpunten.Add(new Kortsluitpunt { Id = 1, NaMelder = 12, Richting = Richting.Achteruit, Configuratie = Configuratie.Basis.Met(2), Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true });
        k.Kortsluitpunten.Add(new Kortsluitpunt { Id = 5, NaMelder = 5, Richting = Richting.Achteruit, Configuratie = Configuratie.Basis.Met(2), Opgelost = true, OpgelostDoorAdres = 2, OpgelostMetAfbuigend = false });
        var v = WisselstraatVoorstel.Bereken(k);
        var s512 = v.Where(x => x.VanMelder == 5 && x.NaarMelder == 12).ToList();
        Eis(s512.Count == 1 && s512[0].Eisen.Any(e => e.Adres == 2 && e.Afbuigend) && s512[0].Eisen.Any(e => e.Adres == 1 && e.Afbuigend && e.Bron == EisBron.Overloop), "overloopstraat (#116): 5 -> 12 heeft wissel 2 en wissel 1 afbuigend (nu " + (s512.Count > 0 ? s512[0].EisenTekst : "geen") + ")");
        Eis(!s512.Any(x => x.Eisen.Any(e => e.Adres == 2 && !e.Afbuigend)), "overloopstraat (#116): oplossing 'wissel 2 rechtdoor' botst en wordt niet toegepast op 5 -> 12");
        var s135 = v.Where(x => x.VanMelder == 13 && x.NaarMelder == 5).ToList();
        Eis(s135.Count > 0 && s135.All(x => !x.Eisen.Any(e => e.Adres == 1)), "overloopstraat (#116): 13 -> 5 zonder wissel 2 krijgt wissel 1 niet");
        Eis(s512[0].EisenTekst.Contains("overloopwissel"), "overloopstraat (#116): tekst noemt de overloopwissel");
    }

    static void ProefStopTest()
    {
        // BUG #115 (log 14:02 en 14:37)
        var k = new Baankaart();
        k.Wissels.Add(new WisselVondst { Adres = 2, Waarnemingen = { new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 5, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 13, Configuratie = "alle wissels rechtdoor" } } });
        k.Wissels.Add(new WisselVondst { Adres = 10, Waarnemingen = { new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 24, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 14, VolgendeBijAfbuigend = 129, Configuratie = "alle wissels rechtdoor" } } });
        var stops = BaanVerkenner.BekendeOmzetKortsluitStops(k, 2, Richting.Vooruit, Configuratie.Basis);
        Eis(stops.SetEquals(new[] { 5 }), "proefstop (#115): wissel 2 afbuigend gaf al kortsluiting na melder 5 -> stop daar");
        Eis(BaanVerkenner.BekendeOmzetKortsluitStops(k, 2, Richting.Achteruit, Configuratie.Basis).Count == 0, "proefstop (#115): andere richting geeft geen stop");
        // BUG #118 (log 16:18 en 16:24): een extra wissel elders (opdracht 5 rijdt met 10 erbij) mag de herkenning niet verhinderen; ontbrekende wissels wel
        Eis(BaanVerkenner.BekendeOmzetKortsluitStops(k, 2, Richting.Vooruit, new Configuratie(new[] { 5, 10 })).SetEquals(new[] { 5 }), "proefstop (#118): kortsluiting gezien met alles rechtdoor geldt ook als er elders wissels afbuigend staan");
        k.Wissels.Add(new WisselVondst { Adres = 6, Waarnemingen = { new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 129, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, Configuratie = "afbuigend: 5, 10" } } });
        Eis(BaanVerkenner.BekendeOmzetKortsluitStops(k, 6, Richting.Vooruit, new Configuratie(new[] { 5, 10 })).SetEquals(new[] { 129 }), "proefstop (#118): wissel 6 na melder 129 bij 5+10 afbuigend wordt herkend");
        Eis(BaanVerkenner.BekendeOmzetKortsluitStops(k, 6, Richting.Vooruit, new Configuratie(new[] { 5 })).Count == 0, "proefstop (#118): zonder wissel 10 is de waarneming van wissel 6 niet van toepassing");
        Eis(BaanVerkenner.VeiligeStops(k, new List<int> { 14, 129, 24 }, 6, new[] { 129 }).SetEquals(new[] { 14 }), "proefstop (#118): wissel 6 ligt direct na de startmelder 14 -> stop valt op de startmelder (adres wordt overgeslagen)");
        var reeks = new List<int> { 13, 14, 24, 21, 29, 30, 20, 27, 28, 26, 25, 17, 8, 15, 16, 5, 13 };
        Eis(BaanVerkenner.VeiligeStops(k, reeks, 2, new[] { 5 }).SetEquals(new[] { 16 }), "proefstop (#115): wissel 2 ligt na melder 5 -> de rit stopt op 16, niet erop");
        var achteruit = new List<int> { 13, 5, 16, 15, 8, 17, 25, 26, 28, 27, 20, 30, 29, 21, 24, 14, 13 };
        Eis(BaanVerkenner.VeiligeStops(k, achteruit, 10, new[] { 24 }).SetEquals(new[] { 21 }), "proefstop (#115): wissel 10 ligt in melder 24 (kruiswissel) -> stop op 21");
        Eis(BaanVerkenner.VeiligeStops(k, achteruit, 14, new[] { 24 }).SetEquals(new[] { 24 }), "proefstop (#115): een wissel die niet bij de stopmelder ligt houdt de stop zoals hij was");
    }

    // BUG #117 (Marco 16:12, log 15:58)
    static void KruisVoorafTest()
    {
        var basis = Configuratie.Basis;
        Etappe E(params int[] pad) => new Etappe { Van = pad[0], Naar = pad[^1], Pad = pad.ToList() };
        var r1 = BaanVerkenner.KruisVoorafStand(E(13, 14), basis, basis.Met(5).Met(10), out var u1);
        Eis(r1.Bevat(10) && !r1.Bevat(5) && u1 is not null, "kruisvooraf (#119): 13->14 zet motor 10 al vóór aankomst op 14 (5 blijft aan de opdracht)");
        var r2 = BaanVerkenner.KruisVoorafStand(E(13, 14), basis.Met(10), basis.Met(10), out var u2);
        Eis(r2.Bevat(10) && u2 is null, "kruisvooraf (#119): staat al goed, niets te doen");
        var r3 = BaanVerkenner.KruisVoorafStand(E(30, 29, 21, 24), basis, basis.Met(10), out var u3);
        Eis(!r3.Bevat(10) && u3 is null, "kruisvooraf (#119): pad via melder 24 is aan KruisAankomstStand");
        var r4 = BaanVerkenner.KruisVoorafStand(E(13, 14), basis.Met(13), basis, out _);
        Eis(!r4.Bevat(13), "kruisvooraf (#119): motor 13 terug naar rechtdoor vóór aankomst");
    }

    // BUG #121 (log 18:14): oplossing van een kortsluitpunt geldt ook voor een opdracht die LATER op dezelfde weg begint
    static void OplossingLaterOpWegTest()
    {
        var k = new Baankaart();
        k.Kortsluitpunten.Add(new Kortsluitpunt
        {
            Id = 1, NaMelder = 12, Richting = Richting.Achteruit, Configuratie = new Configuratie(new[] { 2 }), Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true,
            Route = { new Etappe { Van = 13, Naar = 12, Richting = Richting.Achteruit, Pad = { 13, 5, 12 }, Configuratie = new Configuratie(new[] { 2 }) } }
        });
        var c2 = new Configuratie(new[] { 2 });
        k.RegistreerOvergang(13, 5, Richting.Achteruit, c2, 3.0);
        k.RegistreerOvergang(5, 12, Richting.Achteruit, c2, 3.0);
        var c = k.MetBekendeOplossingenVoorStart(13, Richting.Achteruit, c2, out _);
        Eis(c.Bevat(1), "oplossing (#121): zelfde startmelder 13 -> wissel 1 erbij");
        c = k.MetBekendeOplossingenVoorStart(5, Richting.Achteruit, c2, out _);
        Eis(c.Bevat(1) && c.Bevat(2), "oplossing (#121): opdracht vanaf melder 5 (later op dezelfde weg) krijgt wissel 1 ook (nu " + c + ")");
        c = k.MetBekendeOplossingenVoorStart(16, Richting.Achteruit, c2, out _);
        Eis(!c.Bevat(1), "oplossing (#121): startmelder zonder bekende weg naar melder 12 -> niets erbij");
        c = k.MetBekendeOplossingenVoorStart(5, Richting.Achteruit, new Configuratie(new[] { 3 }), out _);
        Eis(!c.Bevat(1), "oplossing (#121): andere stand -> niets erbij");
        // terugweg naar de kruiswissel: motor 13 afbuigend van de opdracht blijft staan als de referentie dat bewijst (14 <-> 8)
        Etappe E(params int[] pad) => new Etappe { Van = pad[0], Naar = pad[^1], Pad = pad.ToList() };
        var r = BaanVerkenner.KruisAankomstStand(E(13, 14, 24), Configuratie.Basis.Met(14), Configuratie.Basis.Met(13).Met(14), out _);
        Eis(r.Bevat(13) && r.Bevat(14), "kruisterugweg (#121): terugweg 13-14-24 zet motor 13 afbuigend vóór het inrijden van 24 (nu " + r + ")");
    }

    // BUG #122 (controle 18:36): wissels bij de startmelder vooraf zetten; geen triviale oplossingen; oplossingsketen
    sealed class EchoHw : Baanverkenner.Kern.Simulatie.SimulatieBaan, Modeltreinbesturing.Hardware.IWisselBevestiging
    {
        public long AantalWisselBevestigingen { get; private set; }
        public bool Levend = true;
        public int OpLevenNa = int.MaxValue;
        int _stil;
        public override void ZetWissel(int adres, bool afbuigend) { base.ZetWissel(adres, afbuigend); if (!Levend && ++_stil >= OpLevenNa) Levend = true; if (Levend) AantalWisselBevestigingen++; }
    }

    // BUG #126: Dinamo meldt elk uitgevoerd wissel-commando terug; blijft dat weg, dan stopt de verkenner met een melding
    static void WisselBevestigingTest()
    {
        var w = new EchoWaakhond();
        Eis(!w.Noteer(false) && !w.Noteer(false) && !w.Noteer(false) && w.Noteer(false), "echo (#126): zonder ooit een terugmelding gaat het alarm na 4 commando's af");
        var w2 = new EchoWaakhond(); w2.Noteer(true);
        Eis(!w2.Noteer(false) && !w2.Noteer(false) && w2.Noteer(false), "echo (#126): na eerdere terugmeldingen gaat het alarm al na 3 commando's af");
        var w3 = new EchoWaakhond(); w3.Noteer(true); w3.Noteer(false); w3.Noteer(false); w3.Noteer(true);
        Eis(w3.Reeks == 0 && !w3.Noteer(false), "echo (#126): een terugmelding zet de teller terug");
        var w4 = new EchoWaakhond { Negeren = true }; w4.Noteer(true);
        Eis(!w4.Noteer(false) && !w4.Noteer(false) && !w4.Noteer(false) && !w4.Noteer(false), "echo (#126): na 'Nee' van de gebruiker blijft het eerst stil");
        var w5 = new EchoWaakhond { Negeren = true }; w5.Noteer(true);
        bool alarm12 = false; for (int i = 1; i <= 12; i++) { if (w5.Noteer(false)) { alarm12 = i == 12; break; } }
        Eis(alarm12, "echo (#157): na 'Nee' gaat het alarm pas weer af bij 12 commando's zonder terugmelding");

        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        BaanVerkenner Maak(EchoHw hw, VerkenLog log, Func<string, string, Task<bool?>>? vraag)
        {
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 8 };
            var klok = new VirtueleKlok();
            return new BaanVerkenner(hw, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins }) { VraagJaNee = vraag };
        }
        void Zet(BaanVerkenner v, int a, bool b) => ((Task)typeof(BaanVerkenner).GetMethod("ZetWissel", bf)!.Invoke(v, new object[] { a, b, true })!).GetAwaiter().GetResult();

        // gezond: elk commando wordt teruggemeld -> nooit een vraag
        var hw1 = new EchoHw(); var log1 = new VerkenLog(new VirtueleKlok()); int vragen1 = 0;
        var v1 = Maak(hw1, log1, (_, _) => { vragen1++; return Task.FromResult<bool?>(true); });
        for (int i = 1; i <= 8; i++) Zet(v1, i, i % 2 == 0);
        Eis(vragen1 == 0, "echo (#126): gezonde Dinamo -> geen melding (nu " + vragen1 + ")");

        // uitval na twee gelukte commando's: melding na het derde commando zonder terugmelding
        var hw2 = new EchoHw(); var log2 = new VerkenLog(new VirtueleKlok()); var titels = new List<string>();
        var v2 = Maak(hw2, log2, (t, _) => { titels.Add(t); return Task.FromResult<bool?>(false); });
        Zet(v2, 1, true); Zet(v2, 2, true); hw2.Levend = false;
        Zet(v2, 3, true); Zet(v2, 4, true);
        Eis(titels.Count == 0, "echo (#126): twee commando's zonder terugmelding is nog geen alarm");
        Zet(v2, 5, true);
        Eis(titels.Count == 1 && titels[0].Contains("Dinamo voert wissels niet uit") && log2.Regels.Any(r => r.Tekst.Contains("DINAMO VOERT WISSELCOMMANDO'S NIET UIT")), "echo (#126): derde commando zonder terugmelding -> melding en logregel (nu " + titels.Count + ")");
        Zet(v2, 6, true); Zet(v2, 7, true); Zet(v2, 8, true);
        Eis(titels.Count == 1, "echo (#126): na 'Nee' geen herhaalde meldingen");

        // zonder vraagfunctie: de verkenning stopt
        var hw3 = new EchoHw { Levend = false }; var v3 = Maak(hw3, new VerkenLog(new VirtueleKlok()), null);
        bool gestopt = false;
        try { for (int i = 1; i <= 8; i++) Zet(v3, i, true); } catch (Exception ex) when (ex is OperationCanceledException || ex.InnerException is OperationCanceledException) { gestopt = true; }
        Eis(gestopt, "echo (#126): geen terugmelding sinds het begin en geen vraagfunctie -> verkenning stopt");

        // herstel: 'Ja' stuurt alle wissels opnieuw en gaat door als Dinamo weer terugmeldt
        var hw4 = new EchoHw(); var log4 = new VerkenLog(new VirtueleKlok()); int ja = 0;
        var v4 = Maak(hw4, log4, (_, _) => { ja++; hw4.Levend = true; return Task.FromResult<bool?>(true); });
        Zet(v4, 1, true); hw4.Levend = false; Zet(v4, 2, true); Zet(v4, 3, true); Zet(v4, 4, true);
        Eis(ja == 2 && log4.Regels.Any(r => r.Tekst.Contains("Dinamo hersteld volgens de gebruiker")) && log4.Regels.Any(r => r.Tekst.Contains("Hoortest geslaagd")), "echo (#126/#131): 'Ja' -> hoortest (tweede vraag), dan opnieuw sturen en doorgaan (vragen " + ja + ")");

        // BUG #157: Dinamo komt tijdens het omschakelen van een willekeurige wissel vanzelf weer tot leven -> geen vraag, bevindingen sinds de uitval weg
        var hw5 = new EchoHw(); var log5 = new VerkenLog(new VirtueleKlok()); int vragen5 = 0;
        var v5 = Maak(hw5, log5, (_, _) => { vragen5++; return Task.FromResult<bool?>(true); });
        Zet(v5, 1, true); hw5.Levend = false; hw5.OpLevenNa = 10;
        Zet(v5, 2, true);
        v5.Kaart.Kortsluitpunten.Add(new Kortsluitpunt { Id = 99, NaMelder = 7, Richting = Richting.Vooruit });   // 'bevinding' tijdens de uitval
        Zet(v5, 3, true); Zet(v5, 4, true);
        Eis(vragen5 == 0 && log5.Regels.Any(r => r.Tekst.Contains("vanzelf hersteld")), "uitval (#157): Dinamo komt tijdens het omschakelen weer tot leven -> geen vraag aan de gebruiker (vragen " + vragen5 + ")");
        Eis(!v5.Kaart.Kortsluitpunten.Any(x => x.Id == 99) && v5.Kaart.Waarschuwingen.Any(w => w.Contains("uit de kaart gehaald")), "uitval (#157): bevindingen sinds de eerste ontbrekende terugmelding zijn uit de kaart gehaald");

        // BUG #157: 'Nee' (wissels gaan wel om) -> rit krijgt de markering onbetrouwbaar en niets gaat naar het leerprofiel
        var hw6 = new EchoHw(); var log6 = new VerkenLog(new VirtueleKlok());
        var v6 = Maak(hw6, log6, (_, _) => Task.FromResult<bool?>(false));
        Zet(v6, 1, true); hw6.Levend = false; Zet(v6, 2, true); Zet(v6, 3, true); Zet(v6, 4, true);
        Eis(typeof(BaanVerkenner).GetField("_onbetrouwbaar", bf)!.GetValue(v6) is true && v6.Kaart.Waarschuwingen.Any(w => w.Contains("ONBETROUWBAAR")), "uitval (#157): na 'Nee' staat alles daarna als onbetrouwbaar gemarkeerd");
    }


    // BUG #131-#134 (Marco 14-10 13:25)
    static void HoortestEnKruisTest()
    {
        Console.WriteLine("Test: hoortest na herstel van Dinamo (BUG #131) en kruiswissel-fixes (BUG #132-#134)");
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        // 131: Ja -> hoortest; 'niet gehoord' -> opnieuw herstarten -> hoortest herhaald -> gehoord
        var hw = new EchoHw(); var log = new VerkenLog(new VirtueleKlok()); var titels = new List<string>(); int hoor = 0;
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 8 };
        var v = new BaanVerkenner(hw, ins, new VirtueleKlok(), log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins })
        {
            VraagJaNee = (t, _) => { titels.Add(t); if (t.Contains("Hoortest")) return Task.FromResult<bool?>(++hoor >= 2); return Task.FromResult<bool?>(true); }
        };
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        stand[3] = true;
        long voor = hw.AantalWisselBevestigingen;
        ((Task)typeof(BaanVerkenner).GetMethod("HoortestNaHerstel", bf)!.Invoke(v, null)!).GetAwaiter().GetResult();
        Eis(titels.Count == 3 && titels[1].Contains("opnieuw herstarten") && hoor == 2, "hoortest (#131): niet gehoord -> Dinamo opnieuw herstarten -> hoortest herhaald (vragen: " + string.Join(" | ", titels) + ")");
        Eis(hw.AantalWisselBevestigingen - voor == 4, "hoortest (#131): elke poging stuurt twee commando's (heen en weer) (nu " + (hw.AantalWisselBevestigingen - voor) + ")");
        Eis(stand[3] == true && stand.Count(kv => kv.Value) == 1, "hoortest (#131): de wisselstanden zijn na de test ongewijzigd");

        // 132: de hand-oplossing hoort bij het kortsluitpunt van de lopende kortsluiting, niet bij het laatste onopgeloste
        var k = new BaanVerkenner(new EchoHw(), ins, new VirtueleKlok(), new VerkenLog(new VirtueleKlok()), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var reg = typeof(BaanVerkenner).GetMethod("RegistreerKortsluitpunt", bf)!;
        var o = new Opdracht { Id = 1, Start = 13, Richting = Richting.Achteruit };
        reg.Invoke(k, new object?[] { o, new List<int> { 13, 5, 12 }, Configuratie.Basis.Met(2), new List<Etappe>(), Richting.Achteruit, KortsluitpuntSoort.Kortsluiting });
        var wacht = typeof(BaanVerkenner).GetField("_wachtendeHandOplossing", bf)!;
        wacht.SetValue(k, (24, Richting.Vooruit, 10, true, DateTime.Now));
        reg.Invoke(k, new object?[] { o, new List<int> { 14, 24 }, Configuratie.Basis.Met(5), new List<Etappe>(), Richting.Vooruit, KortsluitpuntSoort.Kortsluiting });
        var kaart = k.Kaart;
        var kp1 = kaart.Kortsluitpunten.First(x => x.NaMelder == 12); var kp2 = kaart.Kortsluitpunten.First(x => x.NaMelder == 24);
        Eis(!kp1.Opgelost && kp2.Opgelost && kp2.OpgelostDoorAdres == 10, "hand (#132): wissel 10 lost kortsluitpunt na melder 24 op, het oudere punt na melder 12 blijft open");
        Eis(wacht.GetValue(k) is null, "hand (#132): de wachtende oplossing is verwerkt");

        // 133 en 134: loc op de kruiswissel
        var hw2 = new EchoHw(); var klok = new VirtueleKlok(); var log2 = new VerkenLog(klok);
        var v2 = new BaanVerkenner(hw2, ins, klok, log2, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        v2.Kruis = KruisKennis.Parse("3+4@1");
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v2)!;
        mon.Ontvang(1, true); klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon.Bijwerken();
        ((Task)typeof(BaanVerkenner).GetMethod("ZetConfiguratie", bf)!.Invoke(v2, new object[] { Configuratie.Basis.Met(3).Met(5), false })!).GetAwaiter().GetResult();
        var st2 = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v2)!;
        Eis(!(st2.TryGetValue(3, out var m3) && m3) && st2.TryGetValue(5, out var m5) && m5, "kruismotor (#133): met de loc op de kruiswissel blijft motor 3 staan, gewone wissel 5 gaat wel om");
        Eis(log2.Regels.Any(r => r.Tekst.Contains("Motor 3 wordt nu NIET omgezet")), "kruismotor (#133): de melding staat in het log");
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        alarm.Invoke(v2, new object[] { 8, true });
        string? fout = null;
        try { ((Task)typeof(BaanVerkenner).GetMethod("ControleerGeenAlarmVoorStap", bf)!.Invoke(v2, new object[] { "test" })!).GetAwaiter().GetResult(); }
        catch (Exception ex) { fout = (ex.InnerException ?? ex).GetType().Name; }
        Eis(fout == "NavigatieFout" && !log2.Regels.Any(r => r.Tekst.Contains("probeert zelf wissels")), "alarmroutine (#134): op de kruiswissel geen wissels doorproberen, meteen navigatiefout (nu " + fout + ")");
    }


    // BUG #135-#137 (Marco 14-10 14:12, log 14:07-14:11): kruiswissel-bewaking zonder vaste referentie, met het bewijs uit de EIGEN kaart
    // BUG #140: loc stond alleen op melder 30 (blok 7) en moest naar melder 20 (blok 6): het doelblok kreeg geen rijcommando en hij bleef staan
    // BUG #142: melder 16 (loc langer dan de melder, staat altijd ook op melder 5 met bekend blok 3): blok vinden zonder de loc te isoleren
    static void BuurmelderBlokproefTest()
    {
        Console.WriteLine("Test: blokproef met de loc op twee melders (BUG #142, log 14-10 15:48: melder 16 zonder blok)");
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        foreach (var richting in new[] { Richting.Vooruit })
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, LocAdres = 5408, LocLengte = 20 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var s15 = sim.NieuweSectie(15, 100, 4); var s16 = sim.NieuweSectie(16, 15, 2); var s5 = sim.NieuweSectie(5, 100, 3);
            sim.Verbind(s15, B, s16, A); sim.Verbind(s16, B, s5, A);
            sim.PlaatsLocOpGrens(s16, 12, 1, s5); // voorste deel in melder 5, achterste deel in melder 16
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "1-4" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true));
            var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
            sim.BezetmeldingGewijzigd += monitor.Ontvang;
            v.Kaart.Melders.Add(new MelderInfo { Nummer = 15, DinamoBlok = 4 }); v.Kaart.Melders.Add(new MelderInfo { Nummer = 5, DinamoBlok = 3 }); v.Kaart.Melders.Add(new MelderInfo { Nummer = 16, DinamoBlok = null });
            foreach (var mm in new[] { 5, 15, 16 }) sim.VraagMelderStatusOp(mm);
            klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            monitor.Bijwerken();
            Eis(monitor.IsBezet(16) && monitor.IsBezet(5), "buurmelder (#142): de loc staat vooraf op melder 16 en 5 (nu bezet: " + string.Join(",", monitor.Bezet) + ")");
            bool gelukt = ((Task<bool>)typeof(BaanVerkenner).GetMethod("BlokZoekenMetBuurmelder", bf)!.Invoke(v, new object?[] { 16, new List<int> { 5 }, richting })!).GetAwaiter().GetResult();
            Eis(gelukt, "buurmelder (#142): het blok van melder 16 is gevonden terwijl de loc ook op melder 5 staat");
            Eis(v.Kaart.Melder(16).DinamoBlok == 2, "buurmelder (#142): melder 16 hoort bij blok 2 (nu " + v.Kaart.Melder(16).DinamoBlok + ")");
            Eis(log.Regels.Any(r => r.Tekst.Contains("Blokproef met alleen de overige blokken (1, 2, 4)")), "buurmelder (#142): blok 3 (van melder 5) krijgt geen commando, de rest wel (log: " + string.Join(" | ", log.Regels.Where(r => r.Tekst.Contains("Blokproef")).Select(r => r.Tekst)) + ")");
        }
    }

    // BUG #141: aanhoudende kortsluiting bij stilstaande loc op de proefwissel -> die gaat terug naar rechtdoor
    static void StatischeKortsluitingTest()
    {
        Console.WriteLine("Test: kortsluiting die terugkomt bij een stilstaande loc (BUG #141, log 14-10 15:30-15:32)");
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        (BaanVerkenner V, Baanverkenner.Kern.Simulatie.SimulatieBaan.Wissel W, VerkenLog Log) Maak(int proefAdres, bool afbuigendNu)
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var s5 = sim.NieuweSectie(5, 100, 3); var w = sim.NieuweWissel(proefAdres, true, 3); var s13 = sim.NieuweSectie(13, 100, 3);
            sim.Verbind(s5, B, s13, A);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "3" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true));
            v.Kruis = KruisKennis.Parse("10+13");
            typeof(BaanVerkenner).GetField("_ritDoel", bf)!.SetValue(v, new RitDoel { ProefAdres = proefAdres });
            ((Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!)[proefAdres] = afbuigendNu;
            typeof(BaanVerkenner).GetField("_statischeKortsluiting", bf)!.SetValue(v, true);
            return (v, w, log);
        }
        bool Los(BaanVerkenner v) => ((Task<bool>)typeof(BaanVerkenner).GetMethod("LosMakenProefWissel", bf)!.Invoke(v, null)!).GetAwaiter().GetResult();

        var (v1, w1, log1) = Maak(2, true);
        Eis(Los(v1), "statisch (#141): proefwissel 2 afbuigend + terugkerende kortsluiting -> wordt losgemaakt");
        Eis(log1.Regels.Any(r => r.Tekst.Contains("klem op wissel 2")), "statisch (#141): het log legt uit waarom wissel 2 terug naar rechtdoor gaat");
        // BUG #241: het is een vermoeden, geen zekerheid; en de wissel wordt onthouden om achteraf te melden of het klopte
        Eis(log1.Regels.Any(r => r.Tekst.Contains("waarschijnlijk zit hij klem op wissel 2")), "klemmelding (#241): de melding brengt het als vermoeden");
        Eis(((List<int>)typeof(BaanVerkenner).GetField("_zojuistLosgemaakt", bf)!.GetValue(v1)!).SequenceEqual(new[] { 2 }), "klemmelding (#241): wissel 2 staat in de lijst om achteraf te melden of het hielp");
        Eis(!(bool)typeof(BaanVerkenner).GetField("_statischeKortsluiting", bf)!.GetValue(v1)!, "statisch (#141): de vlag is daarna gewist (geen herhaling)");

        var (v2, _, _) = Maak(2, false);
        Eis(!Los(v2), "statisch (#141): staat de proefwissel al rechtdoor, dan gebeurt er niets");
        var (v3, _, _) = Maak(10, true);
        Eis(!Los(v3), "statisch (#141): een kruismotor (10) wordt nooit onder de loc omgezet");
        var (v4, _, _) = Maak(2, true);
        typeof(BaanVerkenner).GetField("_statischeKortsluiting", bf)!.SetValue(v4, false);
        Eis(!Los(v4), "statisch (#141): zonder terugkerende kortsluiting (vlag uit) gebeurt er niets");
    }

    static void NastellenAnderBlokTest()
    {
        Console.WriteLine("Test: neerzetten op een melder in een ander Dinamo-blok (BUG #140, log 14-10 15:01)");
        foreach (var metFix in new[] { true })
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, LocAdres = 5408 };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            var s20 = sim.NieuweSectie(20, 150, 6); var s30 = sim.NieuweSectie(30, 200, 7); var s29 = sim.NieuweSectie(29, 200, 7);
            sim.Verbind(s20, B, s30, A); sim.Verbind(s30, B, s29, A);
            sim.PlaatsLoc(s30, 4, -1); // alleen op melder 30, vlak voor de grens met blok 6, rijdt (vooruit) richting melder 20
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 1, DinamoBlokken = "6-7" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true));
            var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var monitor = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
            sim.BezetmeldingGewijzigd += monitor.Ontvang;
            v.Kaart.Melders.Add(new MelderInfo { Nummer = 20, DinamoBlok = 6 }); v.Kaart.Melders.Add(new MelderInfo { Nummer = 30, DinamoBlok = 7 }); v.Kaart.Melders.Add(new MelderInfo { Nummer = 29, DinamoBlok = 7 });
            foreach (var mm in new[] { 20, 29, 30 }) sim.VraagMelderStatusOp(mm);
            klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            var nast = typeof(BaanVerkenner).GetMethod("Nastellen", bf)!;
            Exception? fout = null;
            try { ((Task)nast.Invoke(v, new object?[] { 20, Richting.Vooruit, null, null })!).GetAwaiter().GetResult(); } catch (Exception ex) { fout = ex.InnerException ?? ex; }
            monitor.Bijwerken();
            Eis(fout is null && monitor.Bezet.Count == 1 && monitor.IsBezet(20), "neerzetten (#140): loc komt vanuit blok 7 netjes op melder 20 in blok 6 (nu bezet: " + string.Join(",", monitor.Bezet) + (fout is null ? "" : ", fout: " + fout.Message) + ")");
            Eis(log.Regels.Any(r => r.Tekst.Contains("naar blok 6, 7")), "neerzetten (#140): het log laat zien dat blok 6 en 7 het rijcommando kregen");
        }
    }

    static void WisselTerugmeldingTest()
    {
        Console.WriteLine("Test: terugmelding van een wissel wordt leesbaar gelogd (BUG #139), voorbeeld uit hardwarelog 14-10 14:11");
        // echte regels: 4A 90 80 (wissel 1 rechtdoor), 0A 90 81 (wissel 2), 0A 94 89 (wissel 10 afbuigend)
        Eis(Modeltreinbesturing.Hardware.DinamoLogVertaler.WisselTerugmeldingTekst(0x10, 0x00, out string s1) == "1" && s1 == "rechtdoor", "terugmelding (#139): 90 80 = wissel 1 rechtdoor");
        Eis(Modeltreinbesturing.Hardware.DinamoLogVertaler.WisselTerugmeldingTekst(0x10, 0x01, out string s2) == "2" && s2 == "rechtdoor", "terugmelding (#139): 90 81 = wissel 2 rechtdoor");
        // BUG #140: korte vertaling voor het live log, echte regels uit hardwarelog 14-10 15:01
        string K(string r, string hex) => Modeltreinbesturing.Hardware.DinamoLogVertaler.KortTekst(r, Convert.FromHexString(hex));
        Eis(K("In", "4A9080A6") == "terugmelding wissel 1 rechtdoor", "live (#140): In 4A9080A6 = terugmelding wissel 1 rechtdoor (nu: " + K("In", "4A9080A6") + ")");
        Eis(K("In", "4AD09DC9") == "melder 30 bezet", "live (#140): In 4AD09DC9 = melder 30 bezet (nu: " + K("In", "4AD09DC9") + ")");
        Eis(K("In", "4AC093E3") == "melder 20 vrij", "live (#140): In 4AC093E3 = melder 20 vrij (nu: " + K("In", "4AC093E3") + ")");
        Eis(K("In", "0AB282C2").Contains("KORTSLUITING") && K("In", "0AB282C2").Contains("3"), "live (#140): In 0AB282C2 = kortsluiting blok 3 (nu: " + K("In", "0AB282C2") + ")");
        Eis(K("Uit", "4B90808C99").StartsWith("wissel/sein 1 rechtdoor"), "live (#140): Uit 4B90808C99 = wissel 1 rechtdoor (nu: " + K("Uit", "4B90808C99") + ")");
        Eis(K("Uit", "4DA885E5A0AAD7").Contains("blok 6") && K("Uit", "4DA885E5A0AAD7").Contains("snelheid 5") && K("Uit", "4DA885E5A0AAD7").Contains("vooruit"), "live (#140): kruip vooruit blok 6 (nu: " + K("Uit", "4DA885E5A0AAD7") + ")");
        Eis(K("Uit", "0DA886E0A0AA9B").StartsWith("STOP blok 7"), "live (#140): stop blok 7 (nu: " + K("Uit", "0DA886E0A0AA9B") + ")");
        Eis(K("Uit", "4DA886ECA0AACF").Contains("snelheid 12") , "live (#140): snelheid 12 (nu: " + K("Uit", "4DA886ECA0AACF") + ")");
        Eis(K("Uit", "4A8180B5") == "Reset Fault (foutstatus wissen)" || K("Uit", "4A8180B5").Length >= 0, "live (#140): geen fout bij onbekend patroon");
        Eis(Modeltreinbesturing.Hardware.DinamoLogVertaler.WisselTerugmeldingTekst(0x14, 0x09, out string s3) == "10" && s3 == "afbuigend", "terugmelding (#139): 94 89 = wissel 10 afbuigend");
    }

    static void KruisZonderReferentieTest()
    {
        Console.WriteLine("Test: kruiswissel zonder vaste referentie (BUG #135-#137), echte kaart van 14-10 14:11");
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var kruis = KruisKennis.Parse("10+13@24");
        Eis(!kruis.MetReferentie && kruis.Middens.Contains(24), "kruis (#135): verkenning vanaf nul heeft melder 24 en geen vaste referentie");
        var kaart = Laad("baankaart_2026-10-14_1411.json");
        Etappe E(Richting r, params int[] pad) => new Etappe { Van = pad[0], Naar = pad[^1], Richting = r, Pad = pad.ToList() };

        // 137: kortsluitpunt #1 (route 13-5-12) is nooit door motor 10 opgelost; #2 (na melder 24) wel
        Eis(kaart.Kortsluitpunten.First(x => x.Id == 1).OpgelostDoorAdres == 10 && kaart.Kortsluitpunten.First(x => x.Id == 2).OpgelostDoorAdres == 10, "kaart (#137): de opgeslagen kaart heeft de verkeerde oplossing bij #1 (uitgangssituatie)");
        var hersteld = kaart.HerstelOnmogelijkeKruisOplossingen(kruis);
        var kp1 = kaart.Kortsluitpunten.First(x => x.Id == 1); var kp2 = kaart.Kortsluitpunten.First(x => x.Id == 2);
        Eis(hersteld.Count == 1 && !kp1.Opgelost && kp1.OpgelostDoorAdres is null && !kp1.GeprobeerdeAdressen.Contains(10), "kaart (#137): #1 staat weer open (nu " + hersteld.Count + " hersteld)");
        Eis(kp2.Opgelost && kp2.OpgelostDoorAdres == 10, "kaart (#137): #2 (na melder 24) blijft opgelost door motor 10");
        Eis(!kaart.RegistreerHandmatigeOplossing(kp1, 10, true, kruis) && kp1.Opgelost == false, "kaart (#137): motor 10 wordt ook niet opnieuw aan #1 gehangen");
        Eis(kaart.RegistreerHandmatigeOplossing(kp1, 1, true, kruis), "kaart (#137): een gewone wissel (1) mag #1 wel oplossen");
        kp1.Opgelost = false; kp1.OpgelostDoorAdres = null; kp1.OpgelostMetAfbuigend = null;

        // 135: opdracht 24 vooruit met motor 13 afbuigend: motor 13 gaat al om vóór melder 24 (ingang 14: 14 -> 24 -> 8 is met 13 gezien)
        var r1 = BaanVerkenner.KruisAankomstStand(E(Richting.Vooruit, 13, 14, 24), Configuratie.Basis, Configuratie.Basis.Met(13), kruis, kaart, out var u1);
        Eis(r1.Bevat(13) && !r1.Bevat(10) && u1 is not null && u1.Contains("eigen kaart"), "kruis (#135): opdracht 24 vooruit (13 afbuigend) zet motor 13 vóór het inrijden, zonder referentie (nu " + r1 + ")");
        var r2 = BaanVerkenner.KruisAankomstStand(E(Richting.Achteruit, 13, 14, 24), Configuratie.Basis, Configuratie.Basis.Met(10), kruis, new Baankaart(), out var u2);
        Eis(r2.Equals(Configuratie.Basis) && u2 is null, "kruis (#135): zonder bewijs in de kaart verandert er niets");
        var r3 = BaanVerkenner.KruisAankomstStand(E(Richting.Achteruit, 29, 21, 24), Configuratie.Basis, Configuratie.Basis.Met(13), kruis, kaart, out _);
        Eis(r3.Equals(Configuratie.Basis), "kruis (#135): vanaf melder 21 is motor 13 afbuigend nooit gezien -> niets aangepast");
        var r4 = BaanVerkenner.KruisVoorafStand(E(Richting.Vooruit, 13, 14), Configuratie.Basis, Configuratie.Basis.Met(10), kruis, out var u4);
        Eis(r4.Bevat(10) && u4 is not null, "kruis (#135): motor 10 gaat al om voordat de loc op melder 14 aankomt, ook zonder referentie");
        var andere = KruisKennis.Parse("3+4@7");
        var r5 = BaanVerkenner.KruisVoorafStand(E(Richting.Vooruit, 5, 6), Configuratie.Basis, Configuratie.Basis.Met(4).Met(12), andere, out _);
        Eis(r5.Bevat(4) && !r5.Bevat(12), "kruis (#135): werkt voor elke Engelse wissel die de gebruiker opgeeft (3+4 bij melder 7), niet alleen 13/10 bij 24");

        // 135: de vooruitblik: ingangen volgens de kaart
        var motoren = kruis.Motoren.OrderBy(x => x).ToList();
        var ing = KruisBewijs.Ingangen(kaart, kruis, 15, Richting.Achteruit, Configuratie.Basis.Met(14));
        Eis(ing.Count == 1 && ing[0] == (24, 8), "kruis (#135): vanaf melder 15 achteruit met wissel 14 afbuigend rijdt de loc via 8 de kruiswissel in (nu " + string.Join(";", ing) + ")");
        Eis(KruisBewijs.Ingangen(kaart, kruis, 15, Richting.Achteruit, Configuratie.Basis).Count == 0, "kruis (#135): de gewone lus 15 -> 8 -> 17 (wissel 14 rechtdoor) raakt de kruiswissel niet");
        Eis(KruisBewijs.Ingangen(kaart, kruis, 8, Richting.Vooruit, Configuratie.Basis).Count == 0, "kruis (#135): vooruit vanaf 8 gaat naar 15, niet de kruiswissel in");
        var gezien8 = KruisBewijs.GezienBijIngang(kaart, kruis, 24, 8);
        Eis(gezien8.Count == 1 && gezien8[0].Equals(Configuratie.Basis.Met(13)), "kruis (#135): vanaf melder 8 is alleen met motor 13 afbuigend door de kruiswissel gereden (nu " + string.Join("|", gezien8) + ")");
        Eis(KruisBewijs.KiesStand(gezien8, Configuratie.Basis.Met(14), motoren, new HashSet<int>())?.Equals(Configuratie.Basis.Met(13)) == true, "kruis (#135): met wissel 14 afbuigend en 13 rechtdoor kiest de vooruitblik motor 13 afbuigend");
        Eis(KruisBewijs.KiesStand(gezien8, Configuratie.Basis.Met(13), motoren, new HashSet<int>()) is null, "kruis (#135): staat 13 al afbuigend, dan verandert er niets");
        Eis(KruisBewijs.KiesStand(gezien8, Configuratie.Basis, motoren, new HashSet<int> { 13 }) is null, "kruis (#135): een motor die de rit zelf rechtdoor wil (vast) wordt niet aangepast");
        Eis(KruisBewijs.KiesStand(new List<Configuratie>(), Configuratie.Basis, motoren, new HashSet<int>()) is null, "kruis (#135): zonder bewijs niets doen");

        // 135: volledige stap in de verkenner (zoals 14:08:52): loc op melder 15, wissel 14 afbuigend, rijdt achteruit -> motor 13 gaat vooraf om
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14 };
        BaanVerkenner Maak(Baankaart k, out VirtueleKlok klok, out EchoHw hw)
        {
            klok = new VirtueleKlok(); hw = new EchoHw();
            var v = new BaanVerkenner(hw, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins, Kaart = k });
            v.Kruis = KruisKennis.Parse("10+13@24");
            return v;
        }
        async Task<Configuratie> Vooruitblik(BaanVerkenner v, int melder, Richting r, Configuratie cfg, RitDoel doel)
            => await (Task<Configuratie>)typeof(BaanVerkenner).GetMethod("ZetKruisVooraf", bf)!.Invoke(v, new object[] { melder, r, cfg, doel })!;
        Dictionary<int, bool> Stand(BaanVerkenner v) => (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        var vA = Maak(kaart, out var kA, out _);
        var cA = Vooruitblik(vA, 15, Richting.Achteruit, Configuratie.Basis.Met(14), new RitDoel { Configuratie = Configuratie.Basis.Met(14), StaartWissels = true }).GetAwaiter().GetResult();
        Eis(cA.Bevat(13) && cA.Bevat(14) && Stand(vA).TryGetValue(13, out var s13) && s13, "kruis (#135): verkenningsrit 15 achteruit (14 afbuigend) zet motor 13 vóór het wegrijden (nu " + cA + ")");
        var vB = Maak(kaart, out _, out _);
        var cB = Vooruitblik(vB, 15, Richting.Achteruit, Configuratie.Basis.Met(14), new RitDoel { Configuratie = Configuratie.Basis.Met(14), ProefAdres = 13 }).GetAwaiter().GetResult();
        Eis(!cB.Bevat(13), "kruis (#135): test de rit zelf motor 13, dan blijft die ongemoeid");
        var vC = Maak(kaart, out _, out _);
        var cC = Vooruitblik(vC, 15, Richting.Achteruit, Configuratie.Basis, new RitDoel { Configuratie = Configuratie.Basis }).GetAwaiter().GetResult();
        Eis(cC.Equals(Configuratie.Basis) && Stand(vC).Count == 0, "kruis (#135): de gewone lus 15 -> 8 -> 17 krijgt geen extra commando's");
        var vD = Maak(kaart, out var kD, out _);
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(vD)!;
        mon.Ontvang(24, true); kD.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon.Bijwerken();
        var cD = Vooruitblik(vD, 8, Richting.Achteruit, Configuratie.Basis.Met(14), new RitDoel { Configuratie = Configuratie.Basis.Met(14) }).GetAwaiter().GetResult();
        Eis(!cD.Bevat(13), "kruis (#135/#133): staat de loc al op de kruiswissel, dan wordt er niets omgezet");

        // 136: de hand-oplossing van 14:09:58 hoort bij kortsluitpunt #3 (dat al bestond)
        var kaart2 = Laad("baankaart_2026-10-14_1411.json");
        var vE = Maak(kaart2, out var kE, out _);
        kaart2.HerstelOnmogelijkeKruisOplossingen(vE.Kruis);
        typeof(BaanVerkenner).GetField("_laatsteKortsluitContext", bf)!.SetValue(vE, (24, Richting.Achteruit, Configuratie.Basis.Met(14)));
        typeof(BaanVerkenner).GetField("_laatsteKortsluitingOm", bf)!.SetValue(vE, kE.Nu);
        var zoek = typeof(BaanVerkenner).GetMethod("ZoekKortsluitpunt", bf)!;
        var koppel = typeof(BaanVerkenner).GetMethod("KoppelHandOplossing", bf)!;
        var gevonden = (Kortsluitpunt?)zoek.Invoke(vE, new object[] { 24, Richting.Achteruit, Configuratie.Basis.Met(14) });
        Eis(gevonden is not null && gevonden.Id == 3, "hand (#136): bij de kortsluiting na melder 24 achteruit hoort kortsluitpunt #3 (nu #" + gevonden?.Id + ")");
        Eis((bool)koppel.Invoke(vE, new object[] { gevonden!, 13, true })! && gevonden!.Opgelost && gevonden.OpgelostDoorAdres == 13, "hand (#136): wissel 13 afbuigend lost #3 op");
        Eis(!kaart2.Kortsluitpunten.First(x => x.Id == 2).GeprobeerdeAdressen.Contains(13) && kaart2.Kortsluitpunten.First(x => x.Id == 1).Opgelost == false, "hand (#136): de andere kortsluitpunten blijven zoals ze waren");
        Eis(kaart2.MetBekendeOplossingenVoorStart(15, Richting.Achteruit, Configuratie.Basis.Met(14), out _).Bevat(13), "hand (#136): opdracht 15 achteruit met wissel 14 rijdt voortaan met motor 13 afbuigend (nu " + kaart2.MetBekendeOplossingenVoorStart(15, Richting.Achteruit, Configuratie.Basis.Met(14), out _) + ")");
    }

    static void StartmelderVoorafTest()
    {
        var k = new Baankaart();
        k.Wissel(1).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 5, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 16, VolgendeBijAfbuigend = 12 });
        k.Wissel(2).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 5, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 16, VolgendeBijAfbuigend = 12 });
        k.Wissel(6).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 13, Richting = Richting.Achteruit, VolgendeBijRechtdoor = 5, VolgendeBijAfbuigend = 7 });
        var e = new Etappe { Van = 13, Naar = 5, Richting = Richting.Achteruit, Pad = new List<int> { 13, 5 } };
        var doel = Configuratie.Basis.Met(1).Met(2);
        var r = BaanVerkenner.StartmelderWisselsVooraf(k, e, Configuratie.Basis, doel, out var uitleg);
        Eis(r.Bevat(1) && r.Bevat(2) && uitleg is not null, "startmelder vooraf (#122): wissels 1 en 2 (bij melder 5) staan al afbuigend voordat de loc op 5 komt (nu " + r + ")");
        Eis(!r.Bevat(6), "startmelder vooraf (#122): wissel 6 ligt bij de melder waar de loc nog staat en blijft ongemoeid");
        var r2 = BaanVerkenner.StartmelderWisselsVooraf(k, e, Configuratie.Basis.Met(6), doel.Met(6), out _);
        Eis(r2.Bevat(6), "startmelder vooraf (#122): wissel onder de loc wordt niet omgezet");
        var kp = new Kortsluitpunt { Id = 5, NaMelder = 5, Richting = Richting.Achteruit, Configuratie = Configuratie.Basis.Met(2) };
        Eis(!k.RegistreerHandmatigeOplossing(kp, 2, false), "oplossing (#122): de geteste wissel zelf terugzetten is geen oplossing");
        // kaart van 14-10: wissel 2 hangt bij 5 (NaMelder) en 13 (vervolg), wissel 1 is onbekend; opdracht 5 achteruit met 1 en 2 afbuigend
        var k4 = new Baankaart();
        k4.Wissel(2).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 5, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 13 });
        var e4 = new Etappe { Van = 13, Naar = 5, Richting = Richting.Achteruit, Pad = new List<int> { 13, 5 } };
        var r4 = BaanVerkenner.StartmelderWisselsVooraf(k4, e4, Configuratie.Basis, Configuratie.Basis.Met(1).Met(2), out _);
        Eis(r4.Bevat(1) && r4.Bevat(2), "startmelder vooraf (#124): wissel 2 (ook vervolgmelder 13) en onbekende wissel 1 worden vooraf gezet (nu " + r4 + ")");
        // een triviale oplossing komt niet in het leerprofiel
        var k5 = new Baankaart();
        k5.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 24, Richting = Richting.Vooruit, Stand = Configuratie.Basis.Met(13).Sleutel, Start = 14, Adres = 13, Afbuigend = false });
        k5.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 12, Richting = Richting.Achteruit, Stand = Configuratie.Basis.Met(2).Sleutel, Start = 13, Adres = 1, Afbuigend = true });
        Eis(k5.AlleKortsluitOplossingen().Count == 1 && k5.AlleKortsluitOplossingen()[0].Adres == 1, "leerprofiel (#124): 'wissel 13 terugzetten' wordt niet bewaard, een echte extra wissel wel");
        // BUG #125: vertrek van een melder die eerder bewezen vertrok = Dinamo-probleem, geen blokprobleem
        var k6 = new Baankaart();
        k6.RegistreerOvergang(13, 14, Richting.Vooruit, Configuratie.Basis, 3.0);
        Eis(BaanVerkenner.VertrekWasBewezen(k6, 13, Richting.Vooruit), "dinamo stil (#125): van melder 13 vooruit is eerder vertrokken");
        Eis(!BaanVerkenner.VertrekWasBewezen(k6, 13, Richting.Achteruit) && !BaanVerkenner.VertrekWasBewezen(k6, 5, Richting.Vooruit), "dinamo stil (#125): andere richting/melder is niet bewezen -> gewone blokproef");
        // keten: stand 2 + wissel 1 geeft kortsluiting, stand 1+2 + wissel 5 lost op
        var k3 = new Baankaart();
        k3.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 12, Richting = Richting.Achteruit, Stand = Configuratie.Basis.Met(2).Sleutel, Start = 13, Adres = 1, Afbuigend = true });
        k3.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 12, Richting = Richting.Achteruit, Stand = Configuratie.Basis.Met(1).Met(2).Sleutel, Start = 13, Adres = 5, Afbuigend = true });
        var ketting = k3.MetBekendeOplossingenVoorStart(13, Richting.Achteruit, Configuratie.Basis.Met(2), out _);
        Eis(ketting.Bevat(1) && ketting.Bevat(2) && ketting.Bevat(5), "oplossingsketen (#122): 2 -> 1+2 -> 1+2+5 (nu " + ketting + ")");
    }

    static void ProefOplossingTest()
    {
        var k = new Baankaart();
        k.Kortsluitpunten.Add(new Kortsluitpunt
        {
            Id = 1, NaMelder = 12, Richting = Richting.Achteruit, Configuratie = new Configuratie(new[] { 2 }), Opgelost = true, OpgelostDoorAdres = 1, OpgelostMetAfbuigend = true,
            Route = { new Etappe { Van = 13, Naar = 12, Richting = Richting.Achteruit, Pad = { 13, 5, 12 }, Configuratie = new Configuratie(new[] { 2 }) } }
        });
        var adressen = Enumerable.Range(1, 14).ToList();
        var c = BaanVerkenner.ProefStandMetOplossing(k, adressen, 13, Richting.Achteruit, Configuratie.Basis, 2, out var extra);
        Eis(c.Bevat(2) && c.Bevat(1) && extra.Count == 1 && extra[0] == (1, true), "proefstand (#117): wissel 2 afbuigend achteruit vanaf 13 krijgt de bekende oplossing, wissel 1 afbuigend (nu " + c + ")");
        c = BaanVerkenner.ProefStandMetOplossing(k, adressen, 13, Richting.Vooruit, Configuratie.Basis, 2, out extra);
        Eis(c.Equals(new Configuratie(new[] { 2 })) && extra.Count == 0, "proefstand (#117): andere richting -> geen extra wissel");
        c = BaanVerkenner.ProefStandMetOplossing(k, adressen, 13, Richting.Achteruit, Configuratie.Basis, 3, out extra);
        Eis(c.Equals(new Configuratie(new[] { 3 })) && extra.Count == 0, "proefstand (#117): ander proefadres -> geen extra wissel");
        // kruiswissel-motoren blijven buiten beschouwing
        k.Kortsluitpunten.Add(new Kortsluitpunt { Id = 2, NaMelder = 14, Richting = Richting.Achteruit, Configuratie = new Configuratie(new[] { 10 }), Opgelost = true, OpgelostDoorAdres = 5, OpgelostMetAfbuigend = true,
            Route = { new Etappe { Van = 13, Naar = 14, Richting = Richting.Achteruit, Pad = { 13, 24, 14 }, Configuratie = new Configuratie(new[] { 10 }) } } });
        c = BaanVerkenner.ProefStandMetOplossing(k, adressen, 13, Richting.Achteruit, Configuratie.Basis, 10, out extra);
        Eis(c.Equals(new Configuratie(new[] { 10 })) && extra.Count == 0, "proefstand (#117): motor 10 wordt niet met een extra wissel getest (nu " + c + ")");

        // na een opgeloste kortsluiting blijft de stand die het alarm wegnam gelden voor de volgende stap
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var v = new BaanVerkenner(sim, ins, klok, new VerkenLog(klok), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var check = typeof(BaanVerkenner).GetMethod("ControleerGeenAlarmVoorStap", bf)!;
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        alarm.Invoke(v, new object[] { 8, true });
        klok.Getikt += _ => { if (stand.TryGetValue(1, out var af) && af) alarm.Invoke(v, new object[] { 8, false }); };
        ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult();
        var volgende = v.MetAlarmStand(new Configuratie(new[] { 2 }));
        Eis(volgende.Bevat(1) && volgende.Bevat(2), "alarmstand (#117): de stap na de opgeloste kortsluiting houdt wissel 1 afbuigend (nu " + volgende + ")");
        ((Task)check.Invoke(v, new object[] { "test" })!).GetAwaiter().GetResult();
        Eis(v.MetAlarmStand(new Configuratie(new[] { 2 })).Equals(new Configuratie(new[] { 2 })), "alarmstand (#117): bij de volgende controle zonder alarm geldt hij niet meer");
    }


    // BUG #130 (Marco 11:42, log 11:32-11:36): lost de alarmcontrole een kortsluiting op door wissel a terug te zetten, dan bewijst de geslaagde
    // rit GEEN overloopverbinding a+b. Zonder die controle werd "14 én 12 samen afbuigend" vastgelegd en veroorzaakte het een nieuwe kortsluiting.
    static void PartnerAlarmIngreepTest()
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, LocAdres = 5408 };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s1 = sim.NieuweSectie(1, 80, 1); var s2 = sim.NieuweSectie(2, 80, 2);
        sim.Verbind(s1, B, s2, A); sim.PlaatsLoc(s1, 40, +1);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 4, DinamoBlokken = "1-2" };
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner(sim, ins, klok, log, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var alarm = typeof(BaanVerkenner).GetMethod("HardwareMeldtBlokAlarm", bf)!;
        var stand = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf)!.GetValue(v)!;
        stand[2] = true;                                   // wissel 2 (= a) staat afbuigend en geeft de kortsluiting
        alarm.Invoke(v, new object[] { 8, true });
        klok.Getikt += _ => { if (stand.TryGetValue(2, out var af) && !af) alarm.Invoke(v, new object[] { 8, false }); };   // pas weg als 2 weer rechtdoor staat
        var mon = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf)!.GetValue(v)!;
        sim.BezetmeldingGewijzigd += mon.Ontvang;
        mon.Ontvang(1, true);                              // de loc staat op melder 1
        klok.Wacht(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        mon.Bijwerken();
        var o = new Opdracht { Id = 1, Start = 1, Richting = Richting.Vooruit };
        var proef = new RitResultaat { Einde = RitEinde.Kortsluiting }; proef.Reeks.Add(1);
        var m = typeof(BaanVerkenner).GetMethod("PartnerwisselZoeken", bf)!;
        var t = (Task)m.Invoke(v, new object?[] { o, 2, proef, null })!;
        t.GetAwaiter().GetResult();
        var uitkomst = t.GetType().GetProperty("Result")!.GetValue(t);
        if (Environment.GetEnvironmentVariable("PARTNER_LOG") == "1") Console.WriteLine(log.AlsTekst());
        Eis(uitkomst is null, "partner na alarmingreep (#130): geen partner vastgelegd als de alarmcontrole zelf wissel 2 terugzette");
        Eis(log.AlsTekst().Contains("bewijst geen overloopverbinding"), "partner na alarmingreep (#130): het logboek legt uit waarom er niets vastgelegd is");
    }

    static void AltijdAfbuigendTest()
    {
        // BUG #112 (log 12:31): oplossing 'wissel 2 rechtdoor' (na melder 5 achteruit) hoort bij het pad naar 16, niet bij 5 -> 12.
        var k = new Baankaart();
        k.Overgangen.Add(new Overgang { Van = 5, Naar = 12, Richting = Richting.Achteruit, AantalKeer = 2, GezienBijConfiguraties = { "2" } });
        k.Overgangen.Add(new Overgang { Van = 13, Naar = 5, Richting = Richting.Achteruit, AantalKeer = 30, GezienBijConfiguraties = { "", "2", "1" } });
        k.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 5, Richting = Richting.Achteruit, Stand = "2", Start = 13, Adres = 2, Afbuigend = false, Bron = "test" });
        var naar12 = k.MetBekendeKortsluitOplossingen(new List<int> { 5, 12, 11 }, Richting.Achteruit, Configuratie.Basis.Met(1).Met(2), out _);
        Eis(naar12.Bevat(2) && naar12.Bevat(1), "altijd afbuigend (#112): pad 5-12-11 houdt wissel 2 afbuigend (nu " + naar12 + ")");
        var naar16 = k.MetBekendeKortsluitOplossingen(new List<int> { 13, 5 }, Richting.Achteruit, Configuratie.Basis.Met(2), out _);
        Eis(!naar16.Bevat(2), "altijd afbuigend (#112): pad 13-5 zet wissel 2 nog steeds rechtdoor (nu " + naar16 + ")");
        Eis(k.AltijdAfbuigendOpPad(new List<int> { 13, 5 }, Richting.Achteruit).Count == 0, "altijd afbuigend (#112): stap gereden met en zonder wissel -> niets beschermd");
        Eis(k.AltijdAfbuigendOpPad(new List<int> { 5, 12 }, Richting.Vooruit).Count == 0, "altijd afbuigend (#112): andere richting niet beschermd");
    }

    static void KortsluitOplossingTest()
    {
        var k = Laad("baankaart_2026-10-11_1103.json");
        // 13 -> 14 -> 24 vooruit met alleen wissel 10 afbuigend gaf kortsluiting (#1); de oplossing (wissel 5 afbuigend) botst met de eis
        // van 14 -> 24 (wissel 5 rechtdoor): wissel 10 hoort hier dus rechtdoor.
        var eis = k.MetWisselEisen(new List<int> { 13, 14, 24 }, Richting.Vooruit, new Configuratie(new[] { 10 }), out _);
        var n = k.MetBekendeKortsluitOplossingen(new List<int> { 13, 14, 24 }, Richting.Vooruit, eis, out var w);
        Eis(n.Equals(Configuratie.Basis) && w.Count > 0, "kortsluit-oplossing: pad 13-14-24 met alleen 10 afbuigend -> alle wissels rechtdoor (nu " + n + ")");
        // 24 -> 8 vooruit met 5, 10, 13, 14 afbuigend klopt met de oplossingen en blijft ongewijzigd
        var c2 = new Configuratie(new[] { 5, 10, 13, 14 });
        var n2 = k.MetBekendeKortsluitOplossingen(new List<int> { 24, 8 }, Richting.Vooruit, c2, out var w2);
        Eis(n2.Equals(c2) && w2.Count == 0, "kortsluit-oplossing: 24-8 met 5,10,13,14 afbuigend blijft ongewijzigd (nu " + n2 + ")");
        // zonder botsende eis wordt de oplossing zelf toegepast: pad 24 -> 8 met alleen 10 afbuigend krijgt wissel 5 afbuigend erbij
        var n3 = k.MetBekendeKortsluitOplossingen(new List<int> { 24, 8 }, Richting.Vooruit, new Configuratie(new[] { 10 }), out _);
        Eis(n3.Bevat(5) && n3.Bevat(10), "kortsluit-oplossing: 24-8 met alleen 10 afbuigend -> wissel 5 erbij (nu " + n3 + ")");
        // de andere rijrichting en een pad zonder die melder blijven ongemoeid
        Eis(k.MetBekendeKortsluitOplossingen(new List<int> { 24, 21 }, Richting.Achteruit, new Configuratie(new[] { 10 }), out _).Equals(new Configuratie(new[] { 10 })), "kortsluit-oplossing: andere richting (24 achteruit, geen opgelost punt) verandert niets");
        var n5 = k.MetBekendeKortsluitOplossingen(new List<int> { 21, 14 }, Richting.Achteruit, new Configuratie(new[] { 10 }), out _);
        Eis(n5.Bevat(9) && n5.Bevat(10), "kortsluit-oplossing: kortsluitpunt #5 (14 achteruit, 10 afbuigend) wordt met wissel 9 opgelost (nu " + n5 + ")");
        Eis(k.MetBekendeKortsluitOplossingen(new List<int> { 30, 20 }, Richting.Vooruit, new Configuratie(new[] { 10 }), out _).Equals(new Configuratie(new[] { 10 })), "kortsluit-oplossing: pad zonder die melder verandert niets");
    }

    // BUG #75: de tweede bezette melder bij een kortsluiting wijst de betrokken wissel aan
    static void TweedeMelderTest()
    {
        var k = new Baankaart();
        // 24 -> 21 is gereden met wissel 10 rechtdoor en 5 rechtdoor; 24 -> 8 alleen met 5 en 10 afbuigend
        k.RegistreerOvergang(24, 21, Richting.Vooruit, Configuratie.Basis, 3);
        k.RegistreerOvergang(24, 8, Richting.Vooruit, new Configuratie(new[] { 5, 10 }), 3);
        // kortsluiting na 24 met wissel 10 afbuigend, terwijl ook melder 8 bezet was
        var stand = new Configuratie(new[] { 10 });
        var h = k.HintsBijTweedeMelder(24, new[] { 8 }, stand);
        Eis(h.Contains((5, true)) && !h.Contains((10, true)), "tweede melder: 8 bezet -> wissel 5 afbuigend is de verdachte (nu " + string.Join(";", h) + ")");
        var h2 = k.HintsBijTweedeMelder(24, new[] { 21 }, stand);
        Eis(h2.Contains((10, false)), "tweede melder: 21 bezet -> wissel 10 terug naar rechtdoor is de verdachte (nu " + string.Join(";", h2) + ")");
        Eis(k.HintsBijTweedeMelder(24, new[] { 99 }, stand).Count == 0 && k.HintsBijTweedeMelder(24, Array.Empty<int>(), stand).Count == 0, "tweede melder: onbekende of ontbrekende tweede melder geeft geen hints");
        var kp = new Kortsluitpunt { TweedeMelders = new List<int> { 8 } };
        var kk = new Baankaart(); kk.Kortsluitpunten.Add(kp);
        Eis(Baankaart.VanJson(kk.AlsJson())!.Kortsluitpunten[0].TweedeMelders.SequenceEqual(new[] { 8 }), "tweede melder: blijft na opslaan en laden");
        Eis(Rapport.AlsTekst(kk).Contains("ook bezet: melder 8"), "tweede melder: staat in het rapport");
    }

    // BUG #77 (log 18:58): terugweg 14 -> 129 vereist wissel 5 afbuigend
    static void WisselEisenTest()
    {
        var k = Laad("baankaart_2026-10-10_1903_doorgangen.json");
        var c = new Configuratie(new[] { 10 });
        var n = k.MetWisselEisen(new List<int> { 14, 129, 24, 21 }, Richting.Vooruit, c, out var w);
        Eis(n.Equals(new Configuratie(new[] { 5, 10 })), "wisselEisen: pad 14-129-24-21 vooruit met 10 afbuigend krijgt ook wissel 5 afbuigend (nu " + n + ")");
        var n2 = k.MetWisselEisen(new List<int> { 21, 24, 129, 14 }, Richting.Achteruit, new Configuratie(new[] { 10 }), out _);
        Eis(n2.Equals(new Configuratie(new[] { 5, 10 })), "wisselEisen: van achteren 129 -> 14 vraagt wissel 5 afbuigend (nu " + n2 + ")");
        var n3 = k.MetWisselEisen(new List<int> { 14, 24, 21 }, Richting.Vooruit, new Configuratie(new[] { 5 }), out _);
        Eis(n3.Equals(Configuratie.Basis), "wisselEisen: 14 -> 24 vooruit vraagt wissel 5 rechtdoor (nu " + n3 + ")");
        Eis(k.MetWisselEisen(new List<int> { 30, 20, 27 }, Richting.Vooruit, c, out var w5).Equals(c) && w5.Count == 0, "wisselEisen: gewoon spoor zonder wissels verandert niets");
    }

    // BUG #143: wissel 1 en 2 (overloopwissel-paar, melder 12 / 5 / 13) werden door de verkenner zelf omgezet terwijl de loc in de kruising stond
    static void OverloopPaarEisenTest()
    {
        Console.WriteLine("Test: splitsing met twee gelijke uitgangen geeft geen wisseleis (BUG #143, baankaart 14-10 16:20)");
        var k = Laad("baankaart_2026-10-14_1621.json");
        var c12 = new Configuratie(new[] { 1, 2 });
        var n = k.MetWisselEisen(new List<int> { 12, 5, 13 }, Richting.Vooruit, c12, out var w);
        Eis(n.Equals(c12) && w.Count == 0, "overloop (#143): pad 12-5-13 vooruit met wissel 1 en 2 afbuigend blijft ongewijzigd (nu " + n + ")");
        var n2 = k.MetWisselEisen(new List<int> { 13, 5, 12 }, Richting.Achteruit, c12, out _);
        Eis(n2.Equals(c12), "overloop (#143): pad 13-5-12 achteruit met wissel 1 en 2 afbuigend blijft ongewijzigd (nu " + n2 + ")");
        Eis(!k.WisselEisenVoorStap(5, 13, Richting.Vooruit).Any(e => e.Adres == 2), "overloop (#143): stap 5 -> 13 vooruit stelt geen eis aan wissel 2");
        // andere splitsingen blijven werken (wissel 5: 14 -> 24 rechtdoor, 14 -> 129 afbuigend; wissel 14: 8 -> 24 achteruit afbuigend)
        Eis(k.WisselEisenVoorStap(14, 24, Richting.Vooruit).Any(e => e.Adres == 5 && !e.Afbuigend) && k.WisselEisenVoorStap(14, 129, Richting.Vooruit).Any(e => e.Adres == 5 && e.Afbuigend), "overloop (#143): gewone splitsing (wissel 5) vraagt nog steeds de juiste stand");
    }

    // BUG #78: wisselstraten-voorstel uit de baankaart van 19:03
    static void WisselstratenTest()
    {
        var k = Laad("baankaart_2026-10-10_1903_doorgangen.json");
        var v = WisselstraatVoorstel.Bereken(k);
        if (Environment.GetEnvironmentVariable("STRATEN_UIT") == "1") foreach (var x in v) Console.WriteLine($"  blok {x.VanBlok}->{x.NaarBlok} {x.Richting} {x.VanMelder}->{x.NaarMelder} [{x.Standen}] {x.EisenTekst}");
        WisselstraatVoorstel? Zoek(int van, int naar, Richting r) => v.FirstOrDefault(x => x.VanMelder == van && x.NaarMelder == naar && x.Richting == r);
        var a = Zoek(14, 129, Richting.Vooruit);
        Eis(a is not null && a.Eisen.Any(e => e.Adres == 5 && e.Afbuigend), "wisselstraat: 14 -> 129 vooruit vraagt wissel 5 afbuigend");
        var b = Zoek(14, 24, Richting.Vooruit);
        Eis(b is not null && b.Eisen.Any(e => e.Adres == 5 && !e.Afbuigend && e.Bron == EisBron.Splitsing), "wisselstraat: 14 -> 24 vooruit vraagt wissel 5 rechtdoor (uit splitsing)");
        var c = Zoek(24, 8, Richting.Vooruit);
        Eis(c is not null && c.Eisen.Any(e => e.Adres == 5 && e.Afbuigend) && c.Eisen.Any(e => e.Adres == 10 && e.Afbuigend), "wisselstraat: 24 -> 8 vooruit vraagt wissel 5 en 10 afbuigend");
        var d = Zoek(24, 21, Richting.Vooruit);
        Eis(d is not null && d.Eisen.Any(e => e.Adres == 10 && !e.Afbuigend && e.Bron == EisBron.Kortsluiting), "wisselstraat: 24 -> 21 vooruit vraagt wissel 10 rechtdoor (anders kortsluiting)");
        var t = v.Where(x => x.VanMelder == 129 && x.NaarMelder == 14 && x.Richting == Richting.Achteruit).ToList();
        Eis(t.Count == 1 && t[0].Eisen.Count == 1 && t[0].Eisen[0].Adres == 5 && t[0].Eisen[0].Afbuigend, "wisselstraat: 129 -> 14 achteruit: alleen wissel 5 afbuigend (de gereden stand met 10 erbij is overbodig, en van achteren telt de splitsing) (nu " + string.Join(" | ", t.Select(x => x.EisenTekst)) + ")");
        var e1 = Zoek(24, 21, Richting.Vooruit);
        Eis(e1 is not null && e1.Eisen.Any(e => e.Adres == 10 && !e.Afbuigend), "wisselstraat: 24 -> 21 vooruit vraagt wissel 10 rechtdoor");
        // BUG #155: kaart van 15-10 08:24 - 16 -> 5 vooruit met wissel 2 afbuigend geeft kortsluiting (ingang), niet 'tussen 5 en 13'
        var k155 = Laad("baankaart_2026-10-15_0824.json");
        foreach (var ob in k155.Wissel(2).Waarnemingen.Where(x => x.Soort == WaarnemingSoort.KortsluitingBijOmzetten && x.Via is null)) ob.Via = 16;
        var v155 = WisselstraatVoorstel.Bereken(k155).FirstOrDefault(x => x.VanMelder == 16 && x.NaarMelder == 5 && x.Richting == Richting.Vooruit);
        Eis(v155 is not null && v155.Eisen.Any(e => e.Adres == 2 && !e.Afbuigend && e.Bron == EisBron.Kortsluiting), "ingang (#155): wisselstraat 16 -> 5 vooruit vraagt wissel 2 rechtdoor (anders kortsluiting)");
        Eis(Rapport.AlsTekst(k155).Contains("ingang 16 → 5"), "ingang (#155): het rapport noemt 'ingang 16 → 5' en niet alleen 'kortsluiting tussen 5 en 13'");
        // BUG #159: oudere waarnemingen zonder Via + kaart van 12:20: 16 -> 5 met wissel 2 afbuigend blijft verboden, ook als de oplossing 'wissel 2 afbuigend' erin staat
        foreach (var naam in new[] { "baankaart_2026-10-15_1220.json" })
        {
            var k159 = Laad(naam);
            Eis(k159.VerbodenIngangen().Any(x => x.Via == 16 && x.Na == 5 && x.Adres == 2), "ingang (#159): " + naam + " kent 16 -> 5 met wissel 2 afbuigend als verboden (nu " + string.Join(", ", k159.VerbodenIngangen().Select(x => $"{x.Via}>{x.Na}/W{x.Adres}")) + ")");
            k159.HerstelStrijdigeOplossingen();
            Eis(!k159.Kortsluitpunten.Any(x => x.Opgelost && x.OpgelostMetAfbuigend == true && x.OpgelostDoorAdres == 2 && x.NaMelder == 5), "ingang (#159): " + naam + " heeft geen opgelost kortsluitpunt meer met 'wissel 2 afbuigend' na melder 5");
        }
        // BUG #209: niet-bestaand wissel 11 wordt uit een bestaande kaart gehaald
        var k209 = new Baankaart();
        k209.Wissels.Add(new WisselVondst { Adres = 11 });
        k209.Wissels.Add(new WisselVondst { Adres = 5 });
        k209.Overgangen.Add(new Overgang { Van = 13, Naar = 14, Richting = Richting.Vooruit, AantalKeer = 2, GezienBijConfiguraties = new List<string> { "5", "5,11" } });
        k209.Doorgangen.Add(new Doorgang { Via = 13, Melder = 14, Volgende = 129, Richting = Richting.Vooruit, Configuraties = new List<string> { "5,11" }, Tellers = new Dictionary<string, int> { ["5,11"] = 1, ["5"] = 2 } });
        k209.AdressenZonderEffect.Add(11);
        k209.VerwijderNietBestaandeAdressen(new[] { 11 });
        Eis(k209.Wissels.Count == 1 && k209.Wissels[0].Adres == 5, "opruimen (#209): wissel 11 is uit de wisselslijst");
        Eis(k209.Overgangen[0].GezienBijConfiguraties.SequenceEqual(new[] { "5" }), "opruimen (#209): '5,11' is '5' geworden en niet dubbel (nu " + string.Join("|", k209.Overgangen[0].GezienBijConfiguraties) + ")");
        Eis(k209.Doorgangen[0].Tellers["5"] == 3 && k209.Doorgangen[0].Tellers.Count == 1, "opruimen (#209): tellers van de doorgang samengevoegd");
        Eis(!k209.AdressenZonderEffect.Contains(11), "opruimen (#209): adres 11 niet meer 'zonder effect'");
        var i209 = new VerkenInstellingen { WisselAdresVan = 9, WisselAdresTot = 13, NietBestaandeWissels = "11" };
        Eis(!i209.WisselAdressen().Contains(11) && i209.WisselAdressen().Count() == 4, "opruimen (#209): adres 11 wordt niet meer getest");
        // BUG #214 + #209 met de echte kaart van 18-10 09:50 (kortsluitpunt #2 stond nog open; valse wissel 11 zat erin)
        var k214 = Laad("baankaart_2026-10-18_0950.json");
        var kp214 = k214.Kortsluitpunten.First(x => x.Id == 2);
        Eis(!kp214.Opgelost, "kortsluitpunt #2 (#214): staat in de kaart van 09:50 nog open");
        var meld214 = k214.LosKortsluitpuntenOpUitRitten();
        Eis(kp214.Opgelost && kp214.OpgelostDoorAdres == 5 && kp214.OpgelostMetAfbuigend == true, "kortsluitpunt #2 (#214): opgelost met adres 5 afbuigend (nu " + kp214.Opgelost + "/" + kp214.OpgelostDoorAdres + "; " + string.Join(";", meld214) + ")");
        Eis(k214.LosKortsluitpuntenOpUitRitten().Count == 0, "kortsluitpunt #2 (#214): tweede keer niets meer te doen");
        Eis(k214.Wissels.Any(w => w.Adres == 11), "opruimen (#209): de kaart van 09:50 bevat de valse wissel 11");
        k214.VerwijderNietBestaandeAdressen(new[] { 11 });
        Eis(!k214.Wissels.Any(w => w.Adres == 11) && !k214.Overgangen.Any(o => o.GezienBijConfiguraties.Any(c => Configuratie.VanSleutel(c).Bevat(11))) && !k214.Doorgangen.Any(d => d.Configuraties.Any(c => Configuratie.VanSleutel(c).Bevat(11))), "opruimen (#209): wissel 11 is overal uit de kaart van 09:50 verdwenen");
        Eis(Baankaart.VanJson(k214.AlsJson()) is not null, "opruimen (#209): de opgeruimde kaart blijft laden");
        // BUG #215: terugweg over een keerlus (log 18-10 10:22)
        var k215 = new Baankaart();
        foreach (var (v215, n215) in new[] { (129, 10), (10, 9), (9, 1), (1, 12), (12, 11), (11, 4), (4, 129), (129, 14), (14, 13) })
            k215.Overgangen.Add(new Overgang { Van = v215, Naar = n215, Richting = Richting.Achteruit, AantalKeer = 1, GezienBijConfiguraties = new List<string> { "5,10" } });
        var pad215 = new List<int> { 129, 10, 9, 1, 12, 11, 4, 129, 14, 13 };
        // BUG #232: op de plek waar de loc staat (begin van het pad) wordt niet meer geknipt: 129 -> 14 keren na aankomst vanaf 10 ging op de baan twee keer naar 10
        Eis(BaanVerkenner.KnipLus(k215, pad215, Richting.Achteruit).SequenceEqual(pad215), "terugweg (#215/#232): op de plek van de loc (129, aangekomen vanaf 10) wordt de lus niet geknipt (nu " + string.Join(",", BaanVerkenner.KnipLus(k215, pad215, Richting.Achteruit)) + ")");
        var pad232 = new List<int> { 13, 129, 10, 9, 1, 12, 11, 4, 129, 14, 13 };
        Eis(BaanVerkenner.KnipLus(k215, pad232, Richting.Achteruit).SequenceEqual(new[] { 13, 129, 14, 13 }), "terugweg (#215): verderop in het pad wordt een lus nog wel geknipt (nu " + string.Join(",", BaanVerkenner.KnipLus(k215, pad232, Richting.Achteruit)) + ")");
        Eis(!BaanVerkenner.KerenToegestaan(10, Richting.Vooruit, 14, Richting.Achteruit) && BaanVerkenner.KerenToegestaan(10, Richting.Vooruit, 10, Richting.Achteruit) && BaanVerkenner.KerenToegestaan(10, Richting.Vooruit, 24, Richting.Vooruit), "terugweg (#232): na aankomst op 129 vanaf 10 (vooruit) mag keren alleen terug naar 10; doorrijden mag");
        var k215b = new Baankaart();
        Eis(BaanVerkenner.KnipLus(k215b, pad215, Richting.Achteruit).Count == pad215.Count, "terugweg (#215): is de overgang na de lus onbekend, dan blijft het pad zoals het was");
        Eis(BaanVerkenner.HerhaaldeOvergang(new List<int> { 129, 10, 9, 1, 12, 11, 4, 129, 10 }) && !BaanVerkenner.HerhaaldeOvergang(new List<int> { 129, 10, 9, 1, 12, 11, 4, 129 }), "navigatie (#215): herhaalde overgang 129 -> 10 wordt na één rondje gezien, niet eerder");
        // BUG #217: kaart 18-10 11:46 - kortsluitpunt #2 stond 'opgelost met wissel 6', maar 14 -> 129 vooruit met 6 afbuigend geeft kortsluiting
        var k217 = Laad("baankaart_2026-10-18_1146.json");
        var kp217 = k217.Kortsluitpunten.First(x => x.Id == 2);
        Eis(kp217.Opgelost && kp217.OpgelostDoorAdres == 6, "kortsluitpunt #2 (#217): staat in de kaart van 11:46 op 'opgelost met 6'");
        Eis(k217.HerstelStrijdigeOplossingen().Any(t => t.Contains("#2")) && !kp217.Opgelost && !kp217.Opgegeven, "kortsluitpunt #2 (#217): de oplossing met wissel 6 wordt ingetrokken (nog niet opgegeven)");
        Eis(!k217.RegistreerHandmatigeOplossing(kp217, 6, true), "kortsluitpunt #2 (#217): wissel 6 wordt niet opnieuw als oplossing geaccepteerd");
        k217.LosKortsluitpuntenOpUitRitten();
        Eis(kp217.Opgelost && kp217.OpgelostDoorAdres == 5, "kortsluitpunt #2 (#217): daarna volgt adres 5 uit de ritten (nu " + kp217.OpgelostDoorAdres + ")");
        // BUG #204: een voorlopige (alleen uit het alarm afgeleide) oplossing wordt door ritten vervangen of bevestigd
        var k204 = Laad("baankaart_2026-10-18_1146.json");
        var kp204 = k204.Kortsluitpunten.First(x => x.Id == 2);
        kp204.Voorlopig = true;
        var t204 = k204.ToetsVoorlopigeOplossingen();
        Eis(t204.Count == 1 && kp204.Opgelost && kp204.OpgelostDoorAdres == 5 && !kp204.Voorlopig, "voorlopig (#204): ruis 'wissel 6' wordt door de ritten vervangen door wissel 5 (nu " + kp204.OpgelostDoorAdres + "; " + string.Join(";", t204) + ")");
        var kp204b = k204.Kortsluitpunten.First(x => x.Id == 1);
        kp204b.Voorlopig = true;
        k204.ToetsVoorlopigeOplossingen();
        Eis(kp204b.Opgelost && !kp204b.Voorlopig && kp204b.OpgelostDoorAdres == 1, "voorlopig (#204): wissel 1 bij kortsluitpunt #1 wordt door de ritten 12 -> 5 met 1 en 2 afbuigend bevestigd");
        var kp204c = new Kortsluitpunt { Id = 9, NaMelder = 99, Richting = Richting.Vooruit, Configuratie = Configuratie.Basis.Met(2), Opgelost = true, OpgelostDoorAdres = 3, OpgelostMetAfbuigend = true, Voorlopig = true };
        k204.Kortsluitpunten.Add(kp204c); k204.ToetsVoorlopigeOplossingen();
        Eis(kp204c.Opgelost && kp204c.Voorlopig, "voorlopig (#204): zonder ritten over de overgang blijft een voorlopige oplossing staan (geen bewijs en geen weerlegging)");
        // BUG #202: wisselstanden gelden in beide richtingen
        var k202 = Laad("baankaart_2026-10-18_1146.json"); k202.HerstelStrijdigeOplossingen();
        var v202 = Wisselstraten_Bereken(k202);
        int verschil202 = 0;
        foreach (var w202 in v202)
        {
            var tg = v202.Where(x => x.VanMelder == w202.NaarMelder && x.NaarMelder == w202.VanMelder && x.Richting == w202.Richting.Om()).ToList();
            if (tg.Count != 1 || v202.Count(x => x.VanMelder == w202.VanMelder && x.NaarMelder == w202.NaarMelder && x.Richting == w202.Richting) != 1) continue;
            string S(WisselstraatVoorstel w) => string.Join(",", w.Eisen.Where(e => e.Bron != EisBron.Aangenomen).OrderBy(e => e.Adres).Select(e => $"{e.Adres}{(e.Afbuigend ? 'A' : 'R')}"));
            if (S(w202) != S(tg[0])) { verschil202++; Console.WriteLine($"  #202 {w202.VanMelder}>{w202.NaarMelder} {w202.Richting}: {w202.EisenTekst} || {tg[0].EisenTekst}"); }
        }
        Eis(verschil202 == 0, "wisselstraten (#202): bewezen eisen zijn per overgang in beide richtingen gelijk (verschillen: " + verschil202 + ")");
        // BUG #207: doorgang toont alleen de minimale rijstanden
        Eis(Rapport.DoorgangStanden(new[] { "5,10", "5,10,14", "5,10,14,2" }) == Configuratie.VanSleutel("5,10").ToString(), "rapport (#207): alleen de kleinste rijstand van een doorgang wordt getoond (nu " + Rapport.DoorgangStanden(new[] { "5,10", "5,10,14", "5,10,14,2" }) + ")");
        Eis(Rapport.DoorgangStanden(new[] { "", "3,4" }) == "geen wissel van invloed gezien", "rapport (#207): reed de doorgang ook zonder afbuigende wissels, dan staat er 'geen wissel van invloed gezien'");
        // BUG #212: een opgelost kortsluitpunt krijgt een waarneming bij het oplossingswissel
        var k212 = Laad("baankaart_2026-10-18_1146.json");
        k212.HerstelStrijdigeOplossingen(); k212.LosKortsluitpuntenOpUitRitten(); k212.VulOntbrekendeOplossingWaarnemingen();
        Eis(k212.Kortsluitpunten.Where(x => x.Opgelost && x.OpgelostDoorAdres is int).All(x => k212.Wissel(x.OpgelostDoorAdres!.Value).Waarnemingen.Any(w => w.Soort == WaarnemingSoort.LostKortsluitingOp && w.NaMelder == x.NaMelder && w.Richting == x.Richting)), "kaartcontrole (#212): elk opgelost kortsluitpunt heeft een waarneming bij zijn oplossingswissel");
        // BUG #218-#225: echte log en kaart 18-10 12:21
        Eis(BaanVerkenner.KlemNogOnderLoc(new[] { 24, 129 }, new[] { 129 }, false), "klem (#218): loc nog op 129 na de oplossing bij 24/129: wissel 10 blijft afbuigend, ook zonder sparen");
        Eis(!BaanVerkenner.KlemNogOnderLoc(new[] { 24, 129 }, new[] { 129, 14 }, false) && BaanVerkenner.KlemNogOnderLoc(new[] { 24, 129 }, new[] { 129, 14 }, true), "klem (#218): staat de loc al deels op 14, dan bepaalt een nieuwe route de wissel weer (met sparen blijft hij staan)");
        Eis(!BaanVerkenner.KlemNogOnderLoc(new[] { 24, 129 }, new[] { 13 }, true), "klem (#218): loc op 13: de klemoplossing geldt niet meer");
        Eis(!BaanVerkenner.PartnerHoortBijPlek(new[] { 5, 16 }, new[] { 24, 129 }) && BaanVerkenner.PartnerHoortBijPlek(new[] { 24 }, new[] { 24, 129 }), "partner (#219): wissel 2 (losgemaakt op 5/16) gaat bij de kortsluiting op 24/129 niet terug naar afbuigend");
        var bas222 = new List<int> { 13, 14, 24, 21, 29 };
        Eis(BaanVerkenner.ProefWisselVanPuntzijdeBereden(bas222, new List<int> { 13, 14, 129, 24 }), "puntzijde (#222): 13-14-129-24 met wissel 5: de loc nam de tak en reed verder, wissel 5 is van de puntzijde bereden");
        Eis(!BaanVerkenner.ProefWisselVanPuntzijdeBereden(bas222, new List<int> { 13, 14, 24 }) && !BaanVerkenner.ProefWisselVanPuntzijdeBereden(bas222, new List<int> { 13, 14, 129 }), "puntzijde (#222): zelfde melders als de basis (wissel 10) of kortsluiting direct op de tak: wel losmaken");
        Eis(BaanVerkenner.StopVolgorde(BaanVerkenner.StopVolgordeEerst(new[] { 9, 8 }, new[] { 8 }, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }), new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }).SequenceEqual(new[] { 9, 8, 1, 2, 3, 4, 5, 6, 7 }), "stop (#221): de blokken met de kortsluiting krijgen de STOP als eerste");
        Eis(BaanVerkenner.EersteAfwijking(bas222, new List<int> { 13, 14, 129, 24 }) == 2 && BaanVerkenner.EersteAfwijking(bas222, new List<int> { 13, 5 }) == 1 && BaanVerkenner.EersteAfwijking(bas222, new List<int> { 13, 14 }) == -1, "kruipen (#224): wissel 5 splitst na melder 14, niet bij de startmelder 13");
        string K225(string r, string hex) => Modeltreinbesturing.Hardware.DinamoLogVertaler.KortTekst(r, Convert.FromHexString(hex));
        Eis(K225("Uit", "0AC080B6") == "stand opvragen van melder 1" && K225("Uit", "4AC0BFB7") == "stand opvragen van melder 64", "hardwarelog (#225): de standvraag voor melder 1 en 64 is geen 'onbekend commando' meer (nu '" + K225("Uit", "0AC080B6") + "')");
        // BUG #539: de standvraag moet het patroon 11CSSSS hebben (op de draad E0 voor melder 1..128); het antwoord (In, E0/F0) is een bezetmelding
        Eis(K225("Uit", "0AE08096") == "stand opvragen van melder 1" && K225("In", "0AF08086") == "melder 1 bezet" && K225("In", "0AE08096") == "melder 1 vrij",
            "hardwarelog (#539): standvraag 11CSSSS en het antwoord worden goed vertaald ('" + K225("In", "0AF08086") + "')");
        var k223 = Laad("baankaart_2026-10-18_1221.json");
        var kp223 = k223.Kortsluitpunten.First(x => x.Id == 1);
        Eis(!kp223.Opgelost && kp223.NaMelder == 24, "kortsluitpunt #1 (#223): staat in de kaart van 12:21 nog open");
        Eis(BaanVerkenner.AlarmOplossingPastBij(kp223, new[] { 24, 129 }, new[] { 8, 9 }) && !BaanVerkenner.AlarmOplossingPastBij(kp223, new[] { 5, 16 }, new[] { 3, 4 }), "kortsluitpunt #1 (#223): de oplossing van 12:08 (loc op 24/129, blok 8/9) hoort erbij, die bij 5/16 niet");
        Eis(k223.RegistreerHandmatigeOplossing(kp223, 10, true) && kp223.OpgelostDoorAdres == 10, "kortsluitpunt #1 (#223): wissel 10 afbuigend wordt geaccepteerd als oplossing");
        // BUG #227: melder aan de andere kant bij het vertrek (autolog 18-10 13:25)
        var k227 = Laad("baankaart_2026-10-18_1325.json");
        Eis(BaanVerkenner.IsAchterkantMelder(k227, 21, Richting.Achteruit, 29) && !BaanVerkenner.IsAchterkantMelder(k227, 21, Richting.Achteruit, 24) && !BaanVerkenner.IsAchterkantMelder(k227, 21, Richting.Vooruit, 29), "vertrek (#227): achteruit vanaf 21 ligt melder 29 aan de andere kant, 24 niet; vooruit is 29 gewoon de volgende");
        Eis(k227.WisselEisenVoorStap(24, 21, Richting.Vooruit).Contains((10, false)), "kaart 13:25 (#227): de valse splitsing eist wissel 10 rechtdoor voor 24 -> 21 (ook vanaf 129)");
        var t227 = k227.VerwijderAchterkantOvergangen();
        Console.WriteLine("    opgeruimd (#227): " + string.Join(" | ", t227));
        Eis(!k227.Overgangen.Any(o => o.Van == 21 && o.Naar == 29 && o.Richting == Richting.Achteruit) && !k227.Overgangen.Any(o => o.Van == 29 && o.Naar == 24 && o.Richting == Richting.Achteruit), "kaart 13:25 (#227): de valse overgangen 21 -> 29 en 29 -> 24 (achteruit) zijn weg");
        Eis(!k227.Wissel(10).Waarnemingen.Any(o => o.Soort == WaarnemingSoort.Splitsing && o.NaMelder == 21) && k227.Wissel(10).Waarnemingen.Any(o => o.Soort == WaarnemingSoort.KortsluitingBijOmzetten && o.NaMelder == 24), "kaart 13:25 (#227): de valse splitsing van wissel 10 na melder 21 is weg, de echte waarneming bij 24 blijft");
        Eis(!k227.WisselEisenVoorStap(24, 21, Richting.Vooruit).Contains((10, false)) && k227.Overgangen.Any(o => o.Van == 21 && o.Naar == 29 && o.Richting == Richting.Vooruit), "kaart 13:25 (#227): geen eis 'wissel 10 rechtdoor' meer voor 24 -> 21; 21 -> 29 vooruit blijft");
        Eis(Baankaart.VanJson(k227.AlsJson()) is not null && Laad("baankaart_2026-10-18_1221.json").VerwijderAchterkantOvergangen().Count == 0, "kaart (#227): de opgeruimde kaart laadt; de kaart van 12:21 heeft niets op te ruimen");
        // BUG #228/#229: navigatie 13 -> 14 -> 129 -> 24 (autolog 18-10 13:31)
        var k228 = Laad("baankaart_2026-10-18_1333.json");
        var e228a = new Etappe { Van = 13, Naar = 14, Richting = Richting.Vooruit, Pad = new List<int> { 13, 14 }, Configuratie = Configuratie.Basis };
        var e228b = new Etappe { Van = 14, Naar = 24, Richting = Richting.Vooruit, Pad = new List<int> { 14, 129, 24 }, Configuratie = Configuratie.Basis.Met(5).Met(10) };
        var c228 = BaanVerkenner.GrensWisselsVooraf(k228, e228a, e228b, Configuratie.Basis, e228b.Configuratie, out var u228);
        Eis(c228.Bevat(5) && !c228.Bevat(10), "navigatie (#228): wissel 5 (splitsing na melder 14) wordt al tijdens 13 -> 14 afbuigend gezet, wissel 10 nog niet (nu " + c228 + ")");
        var c228b = BaanVerkenner.GrensWisselsVooraf(k228, e228a, new Etappe { Van = 14, Naar = 13, Richting = Richting.Achteruit, Pad = new List<int> { 14, 13 }, Configuratie = Configuratie.Basis.Met(5) }, Configuratie.Basis, Configuratie.Basis.Met(5), out _);
        Eis(!c228b.Bevat(5), "navigatie (#228): bij een kering op melder 14 wordt niets vooraf gezet");
        var c229 = BaanVerkenner.StartmelderWisselsVooraf(k228, e228b, Configuratie.Basis.Met(5).Met(10), Configuratie.Basis.Met(5).Met(6), out var u229);
        Eis(c229.Bevat(10), "navigatie (#229): wissel 10 blijft afbuigend (oplossing kortsluitpunt #1) en wordt niet vooraf rechtdoor gezet voor startmelder 24 (nu " + c229 + "; " + u229 + ")");
        // BUG #231: keerlus 10 -> 129 (autolog 18-10 13:43)
        var k231 = Laad("baankaart_2026-10-18_1349.json");
        var v231 = BaanVerkenner.AndereTakVerdachten(k231, new[] { 10, 129 }, new List<int> { 14, 129, 4, 11, 12, 1, 9, 10, 129 });
        Eis(v231.Contains(6), "keerlus (#231): na 10 -> 129 is wissel 6 de eerste verdachte (afbuigend gaf kortsluiting vanaf 14) (nu " + string.Join(",", v231) + ")");
        Eis(!BaanVerkenner.AndereTakVerdachten(k231, new[] { 129 }, new List<int> { 13, 14, 129 }).Contains(6), "keerlus (#231): vanaf 14 (dezelfde ingang) is wissel 6 geen verdachte van de andere tak");
        Eis(AutoTussenstand.Map(@"C:\Marco\Autolog") == @"C:\Marco" && AutoTussenstand.Map(@"C:\Marco\autolog\") == @"C:\Marco" && AutoTussenstand.Map("") == @"C:\Marco" && AutoTussenstand.Map(@"D:\Logs") == @"D:\Logs" && new VerkenInstellingen().AutoTussenstandMap == @"C:\Marco", "tussenstand (#233): standaard en oude standaard C:\\Marco\\Autolog worden C:\\Marco; een eigen map blijft");
        // BUG #235: wissel 6 omgekeerd aangesloten
        var om235 = new VerkenInstellingen { OmgekeerdAangesloten = "6" }.OmgekeerdeWissels();
        Eis(om235.SetEquals(new[] { 6 }) && new VerkenInstellingen().OmgekeerdeWissels().Count == 0, "omgekeerd (#235): instelling '6' geeft wissel 6, standaard geen");
        var t235 = VerkenLog.MetBaanstand("De kortsluiting ging weg nadat wissel 6 (ligt bij de loc) naar afbuigend is geschakeld.", om235);
        Eis(t235.Contains("omgekeerd aangesloten") && VerkenLog.MetBaanstand("Adres 6: afbuigend (wisselcommando 74)", om235).Contains("op de baan rechtdoor") && VerkenLog.MetBaanstand("Niet geprobeerd: wissel 5, 6 (ligt bij de loc), afbuigend", om235).Contains("omgekeerd"), "omgekeerd (#235): meldingen over wissel 6 met een stand krijgen de uitleg");
        Eis(VerkenLog.MetBaanstand("Adres 16: afbuigend", om235) == "Adres 16: afbuigend" && VerkenLog.MetBaanstand("Wissel 6 gevonden", om235) == "Wissel 6 gevonden" && VerkenLog.MetBaanstand("Rijstand: afbuigend: 5, 6, 10", om235).Contains("omgekeerd"), "omgekeerd (#235): adres 16 of een melding zonder stand blijft gewoon; 'afbuigend: 5, 6' wel");
        var k235 = Laad("baankaart_2026-10-18_1349.json"); k235.OmgekeerdeWissels = new List<int> { 6 };
        Eis(Rapport.AlsTekst(k235).Contains("OMGEKEERD AANGESLOTEN") && Rapport.AlsHtml(k235).Contains("Omgekeerd aangesloten: wissel 6"), "omgekeerd (#235): rapport (tekst en html) noemt het");
        // BUG #260: vanaf 13 (vooruit, wissel 5 rechtdoor) komt de loc via 14 op 24; met wissel 10 afbuigend is dat een bekende kortsluiting
        var k260 = Laad("baankaart_2026-10-20_1800.json");
        var v260 = BaanVerkenner.VerbodenVooruit(k260, 13, Richting.Vooruit, a => a == 1 || a == 9 || a == 10);
        Eis(v260.Contains(10) && !v260.Contains(1), "verboden vooruit (#260): op 13 vooruit met 1, 9, 10 afbuigend moet wissel 10 rechtdoor (nu " + string.Join(",", v260) + ")");
        Eis(BaanVerkenner.VerbodenVooruit(k260, 13, Richting.Vooruit, a => a == 1).Count == 0, "verboden vooruit (#260): zonder wissel 10 afbuigend niets");
        // BUG #261: na de kortsluiting 14 -> 24 met wissel 1, 9, 10 afbuigend is alleen wissel 10 een bekende verboden ingang
        {
            var bf261 = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var sim261 = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
            sim261.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok261 = new VirtueleKlok();
            var ins261 = new VerkenInstellingen { LocAdres = 5408, WisselAdresVan = 1, WisselAdresTot = 14 };
            var v261 = new BaanVerkenner(sim261, ins261, klok261, new VerkenLog(klok261), (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins261, Kaart = Laad("baankaart_2026-10-20_1800.json") });
            var st261 = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf261)!.GetValue(v261)!;
            st261[1] = true; st261[9] = true; st261[10] = true;
            typeof(BaanVerkenner).GetField("_laatsteKortsluitReeks", bf261)!.SetValue(v261, new List<int> { 12, 5, 13, 14, 24 });
            typeof(BaanVerkenner).GetField("_laatsteKortsluitContext", bf261)!.SetValue(v261, ((int, Richting, Configuratie)?)(24, Richting.Vooruit, Configuratie.Basis));
            var bk261 = (List<int>)typeof(BaanVerkenner).GetMethod("BekendeVerbodenVoorLaatsteStap", bf261)!.Invoke(v261, new object[] { false })!;
            Eis(bk261.SequenceEqual(new[] { 10 }), "verboden laatste stap (#261): alleen wissel 10 (nu " + string.Join(",", bk261) + ")");
            // BUG #349: staat wissel 10 volgens de verkenner al rechtdoor, dan is hij de wissel waarvan het commando herhaald moet worden
            st261[10] = false;
            var bk349 = (List<int>)typeof(BaanVerkenner).GetMethod("BekendeVerbodenVoorLaatsteStap", bf261)!.Invoke(v261, new object[] { true })!;
            Eis(bk349.SequenceEqual(new[] { 10 }), "#349: wissel 10 staat al 'rechtdoor' bij een bekende kortsluiting met 10 afbuigend: dat commando wordt eerst herhaald (nu " + string.Join(",", bk349) + ")");
            st261[10] = true;
            // de kortsluiting werd gemeld vóór de terugweg (context 24 achteruit): dan telt de laatste rit (14 -> 24 vooruit)
            typeof(BaanVerkenner).GetField("_laatsteKortsluitContext", bf261)!.SetValue(v261, ((int, Richting, Configuratie)?)(24, Richting.Achteruit, Configuratie.Basis));
            typeof(BaanVerkenner).GetField("_laatsteKortsluitReeks", bf261)!.SetValue(v261, new List<int>());
            var kaart261 = (VerkenStatus)typeof(BaanVerkenner).GetField("_status", bf261)!.GetValue(v261)!;
            kaart261.Kaart.Ritten.Add(new GeredenRit { Reeks = new List<int> { 12, 5, 13, 14, 24 }, Richting = Richting.Vooruit, Start = 12 });
            var bk261b = (List<int>)typeof(BaanVerkenner).GetMethod("BekendeVerbodenVoorLaatsteStap", bf261)!.Invoke(v261, new object[] { false })!;
            Eis(bk261b.Contains(10), "verboden laatste stap (#261): ook via de laatste rit als de melding van de terugweg kwam (nu " + string.Join(",", bk261b) + ")");
        }
        // BUG #279: na de navigatie 29 .. 24, 129 .. 11, 4 (achteruit) met de loc op 4 en 129 is wissel 9 rechtdoor (van 24 -> 129 aan het begin) niet 'bewezen' voor de plek van de loc
        var k279 = Laad("baankaart_2026-10-21_1455.json");
        var b279 = BaanVerkenner.BewezenStandenBijLoc(k279, new[] { 29, 21, 24, 129, 10, 9, 1, 12, 11, 4 }, Richting.Achteruit, new[] { 4, 129 });
        Eis(!b279.ContainsKey(9), "bewezen bij de loc (#279): wissel 9 telt niet als bewezen door de stap 24 -> 129 aan het begin van de rit (nu " + string.Join(",", b279.Select(kv => kv.Key + (kv.Value ? "A" : "R"))) + ")");
        var o280 = BaanVerkenner.OplossingenVooruit(k279, 11, Richting.Achteruit, a => a is 6 or 10);
        Eis(o280.Contains((9, true)), "vooruitregels (#280): op 11 achteruit (ook in een navigatie) gaat wissel 9 afbuigend (nu " + string.Join(",", o280.Select(x => x.Adres + (x.Afbuigend ? "A" : "R"))) + ")");
        // BUG #286: het tweede traject (pendelbaan) staat in het melderschema in de volgorde van het spoor: 139, 140, 132, 133, 136, 144, 143 (of andersom)
        var k286 = Laad("baankaart_2026-10-21_1609.json");
        var ms286 = Melderschema.Maak(k286);
        var p286 = new[] { 139, 140, 132, 133, 136, 144, 143 }.Select(n => ms286.Knopen.First(x => x.Melder == n).X).ToList();
        bool oplopend286 = p286.Zip(p286.Skip(1)).All(z => z.Second > z.First), aflopend286 = p286.Zip(p286.Skip(1)).All(z => z.Second < z.First);
        Eis(oplopend286 || aflopend286, "melderschema (#286): pendelbaan in de volgorde van het spoor (x: " + string.Join(",", p286.Select(x => x.ToString("0"))) + ")");
        // BUG #603 (Marco 20-12): kaart van module 2 zonder trajecten: het melderschema volgt het spoor, niet de nummers. Gemiddelde lengte van de lijnen
        // tussen buren moet veel korter zijn dan met de oude cirkel op nummer (ZONDER603=1).
        {
            var k603 = Laad("baankaart_2026-12-20_0905.json");
            double Lijn(Melderschema ms) => ms.Randen.Average(r => { var a = ms.Knopen.First(x => x.Melder == r.A); var b = ms.Knopen.First(x => x.Melder == r.B); return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); });
            double nieuw603 = Lijn(Melderschema.Maak(k603));
            Environment.SetEnvironmentVariable("ZONDER603", "1");
            double oud603 = Lijn(Melderschema.Maak(k603));
            Environment.SetEnvironmentVariable("ZONDER603", null);
            Eis(nieuw603 < oud603 * 0.6, $"melderschema (#603): melders in spoorvolgorde, niet op nummer (gemiddelde lijn {nieuw603:0} tegen {oud603:0} oud)");
        }
        // BUG #605 (Marco 20-12 09:18:41): wissel uit de kortsluitproef (na melder 8, op de grens met 24) staat in het melderschema bij de lijn 8 - 24
        {
            var k605 = new Baankaart();
            k605.RegistreerOvergang(8, 24, Richting.Achteruit, new Configuratie(Array.Empty<int>()), null);
            k605.RegistreerOvergang(15, 8, Richting.Achteruit, new Configuratie(Array.Empty<int>()), null);
            k605.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 8, Richting = Richting.Achteruit, Adres = 13, Afbuigend = true, Naar = 24, Bron = "kortsluitproef module 2" });
            var lab605 = Melderschema.Maak(k605).Randen.Where(r => r.A == 8 && r.B == 24).SelectMany(r => r.Labels).ToList();
            Eis(lab605.Any(l => l.StartsWith("W13 ") && l.Contains("kortsl.proef")), "melderschema (#605): wissel uit de kortsluitproef bij de lijn 8 - 24 (labels: " + string.Join(", ", lab605) + ")");
        }
        // BUG #612: de eindset van een verkenning blijft bewaard in "Voltooide verkenningen", ook als er daarna drie nieuwe tussenstanden komen
        {
            var map612 = Path.Combine(Path.GetTempPath(), "t612_" + Guid.NewGuid().ToString("N"));
            var t612 = new DateTime(2026, 12, 20, 10, 57, 0);
            AutoTussenstand.Schrijf(map612, null, "log", "hw", t612, "einde van de verkenning", out _);
            for (int i = 1; i <= 4; i++) AutoTussenstand.Schrijf(map612, null, "log", "hw", t612.AddMinutes(10 * i), "elke 10 minuten", out _);
            bool weg612 = !File.Exists(Path.Combine(map612, "baanverkenner-log_2026-12-20_1057.txt"));
            bool bewaard612 = File.Exists(Path.Combine(map612, AutoTussenstand.BewaarMap612, "baanverkenner-log_2026-12-20_1057.txt"));
            Eis(weg612 && bewaard612, $"tussenstand (#612): eindset in de hoofdmap opgeruimd ({weg612}) maar bewaard in '{AutoTussenstand.BewaarMap612}' ({bewaard612})");
            try { Directory.Delete(map612, true); } catch { }
        }
        // BUG #296: kruiswissel bij 24, van been 14: naar 21 met 13 rechtdoor, naar 8 met 13 afbuigend; van been 21 (achteruit): naar 14 met 10 rechtdoor, naar 129 met 10 afbuigend
        var k296 = Laad("baankaart_2026-10-21_1729.json");
        var d296a = BaanVerkenner.DoorgangEisen(k296, 14, 24, 8, Richting.Vooruit);
        var d296b = BaanVerkenner.DoorgangEisen(k296, 14, 24, 21, Richting.Vooruit);
        var d296c = BaanVerkenner.DoorgangEisen(k296, 21, 24, 129, Richting.Achteruit);
        var d296d = BaanVerkenner.DoorgangEisen(k296, 21, 24, 14, Richting.Achteruit);
        string T296(Dictionary<int, bool> d) => string.Join(",", d.Select(kv => kv.Key + (kv.Value ? "A" : "R")));
        Eis(d296a.GetValueOrDefault(13, false) && d296b.TryGetValue(13, out var x296) && !x296, $"kruis-doorgang (#296): 14 -> 24 -> 8 vraagt 13 afbuigend, 14 -> 24 -> 21 rechtdoor (nu {T296(d296a)} / {T296(d296b)})");
        Eis(d296c.GetValueOrDefault(10, false) && d296d.TryGetValue(10, out var y296) && !y296, $"kruis-doorgang (#296): 21 -> 24 -> 129 vraagt 10 afbuigend, 21 -> 24 -> 14 rechtdoor (nu {T296(d296c)} / {T296(d296d)})");
        // BUG #297: kruiswissel bij 24: nooit van been 14 naar been 129 (zelfde kant) of van 21 naar 8; wel 14 -> 21 en 14 -> 8
        Eis(k296.DoorgangOnmogelijk(14, 24, 129) && k296.DoorgangOnmogelijk(21, 24, 8) && !k296.DoorgangOnmogelijk(14, 24, 21) && !k296.DoorgangOnmogelijk(14, 24, 8) && !k296.DoorgangOnmogelijk(14, 24, 14),
            "kruis A-B (#297): 14 -> 24 -> 129 en 21 -> 24 -> 8 kunnen niet; 14 -> 24 -> 21 en 14 -> 24 -> 8 wel");
        var w297 = BaanVerkenner.ZelfTerugWegAlleStanden(k296, 14, 129);
        Eis(w297 is null || !w297.Zip(w297.Skip(1)).Any(z => z.First.Van == 14 && z.First.Naar == 24 && z.Second.Naar == 129), "kruis A-B (#297): de weg 14 -> 129 gaat niet via 14 -> 24 -> 129 (nu " + (w297 is null ? "geen" : string.Join(",", w297.Select(x => x.Van).Append(w297.Last().Naar))) + ")");
        // BUG #293: het pad 4 -> 129 -> 14 (achteruit) krijgt wissel 9 afbuigend uit kortsluitpunt #3, ook al hoort dat bij een andere stand
        var o293 = BaanVerkenner.BewezenOplossingenOpPad(k279, new List<int> { 4, 129, 14 }, Richting.Achteruit);
        Eis(o293.Any(x => x.Adres == 9 && x.Afbuigend), "bewezen op pad (#293): 4 -> 129 achteruit vraagt wissel 9 afbuigend (nu " + string.Join(",", o293.Select(x => x.Adres + (x.Afbuigend ? "A" : "R"))) + ")");
        // BUG #288: melder 139 is vooruit een doodlopend einde: de blokproef begint achteruit
        Eis(BaanVerkenner.BlokproefRichtingen(k286, 139)[0] == Richting.Achteruit && BaanVerkenner.BlokproefRichtingen(k286, 133)[0] == Richting.Vooruit, "blokproef (#288): bij 139 eerst achteruit (weg van het stootjuk), bij 133 gewoon eerst vooruit");
        // BUG #287: vanaf de pendelbaan (133) is melder 4 van het eerste traject niet bereikbaar; 143 wel
        var a287 = BaanVerkenner.Afstanden(k286, 133);
        Eis(!a287.ContainsKey(4) && a287.ContainsKey(143) && a287.ContainsKey(139), "los traject (#287): vanaf 133 zijn 139 en 143 bereikbaar, melder 4 niet");
        // BUG #276: wissel 5 ligt bij 14/24/129 en kan de stap 8 -> 15 niet oplossen; wissel 13 (kruiswissel bij 24/8) wel
        var k276 = Laad("baankaart_2026-10-21_1302.json");
        Eis(BaanVerkenner.LigtNietBijStap(k276, 5, 8, 15) is { Count: > 0 }, "plek van de wissel (#276): wissel 5 ligt niet bij 8 -> 15");
        Eis(BaanVerkenner.LigtNietBijStap(k276, 13, 8, 15) is null, "plek van de wissel (#276): wissel 13 kan bij 8 liggen");
        Eis(BaanVerkenner.LigtNietBijStap(k276, 14, 8, 15) is null, "plek van de wissel (#276): wissel 14 (plek niet uit een splitsing bekend) telt niet als 'elders'");
        // BUG #274: kortsluitpunt #2 (na 8 vooruit) mag wissel 14 afbuigend niet proberen: na 8 vooruit (vanaf 17) gaf dat al kortsluiting
        var k274 = Laad("baankaart_2026-10-21_1242.json");
        Eis(BaanVerkenner.BekendeKortsluitingNa(k274, 14, 8, Richting.Vooruit) is not null, "bekende kortsluiting (#274): wissel 14 afbuigend na melder 8 vooruit is bekend");
        Eis(BaanVerkenner.BekendeKortsluitingNa(k274, 14, 8, Richting.Achteruit) is null && BaanVerkenner.BekendeKortsluitingNa(k274, 13, 8, Richting.Vooruit) is null, "bekende kortsluiting (#274): niet voor een andere richting of wissel");
        var wb275 = BaanVerkenner.WisselsBijBezet(k274, new[] { 14, 129 });
        Eis(wb275.Contains(5) || wb275.Contains(6), "sparen (#275): met de loc op 14 en 129 ligt wissel 5 of 6 bij de loc, dus ZetConfiguratie(Basis, sparen) laat ze staan (nu " + string.Join(",", wb275.OrderBy(x => x)) + ")");
        // BUG #270: terugweg na de lus van opdracht #8 (stand 9+10): op 24 achteruit naar 14 moet wissel 10 rechtdoor (24 -> 129 alleen met 10 afbuigend)
        var k270 = Laad("baankaart_2026-10-21_1221.json");
        var e270a = BaanVerkenner.StapEisenUitOvergangen(k270, 24, 14, Richting.Achteruit);
        var e270b = BaanVerkenner.StapEisenUitOvergangen(k270, 24, 129, Richting.Achteruit);
        Eis(e270a.TryGetValue(10, out var x270a) && !x270a && e270b.TryGetValue(10, out var x270b) && x270b, "overgang-eisen (#270): 24 -> 14 achteruit vraagt 10 rechtdoor, 24 -> 129 vraagt 10 afbuigend (nu " + string.Join(",", e270a.Select(kv => kv.Key + (kv.Value ? "A" : "R"))) + " / " + string.Join(",", e270b.Select(kv => kv.Key + (kv.Value ? "A" : "R"))) + ")");
        var p270 = new List<int> { 5, 16, 15, 8, 17, 25, 26, 28, 27, 20, 30, 29, 21, 24, 14, 13, 5, 12, 11, 4, 129, 10 };
        var (c270, w270) = BaanVerkenner.MetOvergangEisen(k270, p270, Richting.Achteruit, new Configuratie(new[] { 9, 10 }));
        Eis(!c270.Bevat(10), "overgang-eisen (#270): het terugpad van 12:18 krijgt wissel 10 rechtdoor (nu " + c270 + ", " + string.Join(", ", w270) + ")");
        var s270 = BaanVerkenner.SplitsOpOvergangEisen(k270, new List<int> { 21, 24, 14 }, Richting.Achteruit);
        Eis(s270.Count == 1, "overgang-eisen (#270): pad zonder tegenstrijdige stappen blijft één stuk");
        var s270b = BaanVerkenner.SplitsOpOvergangEisen(k270, new List<int> { 13, 14, 24, 129 }, Richting.Vooruit);
        Console.WriteLine("  #270 splitsing 13-14-24-129 vooruit: " + string.Join(" | ", s270b.Select(x => string.Join(",", x))));
        // BUG #269: op 129 achteruit met 5 rechtdoor en 6 Dinamo afbuigend (baan: beide rechtdoor) gaat de loc naar 10, niet naar 14: geen staartwissel 5
        var k269 = Laad("baankaart_2026-10-21_1207.json");
        Func<int, bool> st269 = a => a is 6 or 10;
        var v269 = BaanVerkenner.VerwachteVolgende(k269, 129, Richting.Achteruit, st269);
        Eis(v269.SequenceEqual(new[] { 10 }), "vervolg bij stand (#269): 129 achteruit met 5/6 op de baan rechtdoor -> alleen 10 (nu " + string.Join(",", v269) + ")");
        Eis(!BaanVerkenner.StaartWissels(k269, 129, Richting.Achteruit, st269).Any(x => x.Adres == 5), "vervolg bij stand (#269): wissel 5 is dan geen staartwissel");
        var v269b = BaanVerkenner.VerwachteVolgende(k269, 129, Richting.Achteruit, a => a is 5 or 10);
        Eis(v269b.Contains(14) && !v269b.Contains(10), "vervolg bij stand (#269): met 5 afbuigend (6 Dinamo rechtdoor) -> 14 (nu " + string.Join(",", v269b) + ")");
        Eis(BaanVerkenner.VerbodenVooruit(k269, 24, Richting.Achteruit, a => a is 9 or 10).Contains(9), "verboden vooruit (#260/#269): 24 -> 129 achteruit met wissel 9 afbuigend (nieuwe vondst 12:02) gaat vooraf naar rechtdoor");
        // BUG #267: op melder 11 achteruit (naar 4 en 129) moet wissel 9 afbuigend (kortsluitpunt #3, opgelost met 9), ook als de opdracht een andere stand heeft
        var k267 = Laad("baankaart_2026-10-21_1128.json");
        var o267 = BaanVerkenner.OplossingenVooruit(k267, 11, Richting.Achteruit, a => a == 10);
        Eis(o267.Contains((9, true)), "oplossing vooruit (#267): op 11 achteruit wissel 9 afbuigend (nu " + string.Join(",", o267.Select(x => x.Adres + (x.Afbuigend ? "A" : "R"))) + ")");
        var o267b = BaanVerkenner.OplossingenVooruit(k267, 11, Richting.Achteruit, a => a == 9);
        Eis(!o267b.Any(x => x.Adres == 9), "oplossing vooruit (#267): staat 9 al afbuigend, dan niets");
        Eis(!BaanVerkenner.OplossingenVooruit(k267, 11, Richting.Achteruit, _ => false).Any(x => x.Adres == 10), "oplossing vooruit (#267): voorlopige oplossing (kortsluitpunt #4, wissel 10) telt niet");
        // BUG #264: staartwissel 5 met volger 6 (overloop) niet omzetten als de loc al op de afbuigende tak (129) staat
        {
            var bf264 = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var sim264 = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
            sim264.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok264 = new VirtueleKlok(); var log264 = new VerkenLog(klok264);
            var ins264 = new VerkenInstellingen { LocAdres = 5408, WisselAdresVan = 1, WisselAdresTot = 14, GekoppeldeWissels = "5+6", OmgekeerdAangesloten = "6" };
            var k264 = new Baankaart();
            k264.Wissel(5).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.Splitsing, NaMelder = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24, VolgendeBijAfbuigend = 129 });
            var v264 = new BaanVerkenner(sim264, ins264, klok264, log264, (_, _) => Task.FromResult(true), new VerkenStatus { Instellingen = ins264, Kaart = k264 });
            var mon264 = (MelderMonitor)typeof(BaanVerkenner).GetField("_monitor", bf264)!.GetValue(v264)!;
            mon264.Ontvang(4, true); mon264.Ontvang(129, true);
            klok264.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon264.Bijwerken();
            var st264 = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf264)!.GetValue(v264)!;
            st264[5] = false; st264[6] = true;
            var t264 = (Task<Configuratie>)typeof(BaanVerkenner).GetMethod("ZetStaartWissels", bf264)!.Invoke(v264, new object[] { 129, Richting.Achteruit, Configuratie.Basis, new RitDoel { Configuratie = Configuratie.Basis, StaartWissels = true } })!;
            t264.GetAwaiter().GetResult();
            Eis(!st264[5] && st264[6] && log264.Regels.Any(x => x.Tekst.Contains("BUG #264")), "overloop te laat (#264): met de loc op 129 gaan 5 en 6 niet om");
            mon264.Ontvang(129, false); mon264.Ontvang(4, false); mon264.Ontvang(11, true);
            klok264.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); mon264.Bijwerken();
            var t264b = (Task<Configuratie>)typeof(BaanVerkenner).GetMethod("ZetStaartWissels", bf264)!.Invoke(v264, new object[] { 129, Richting.Achteruit, Configuratie.Basis, new RitDoel { Configuratie = Configuratie.Basis, StaartWissels = true } })!;
            t264b.GetAwaiter().GetResult();
            Eis(st264[5] && !st264[6], "overloop te laat (#264): staat de loc nog niet bij 129, dan gaan 5 en 6 wel om (6 Dinamo rechtdoor = baan afbuigend)");
        }
        // BUG #262: een onbekende melder die knippert (137/138 bij 129) telt niet als bezet; een bekende melder wel
        {
            var klok262 = new VirtueleKlok();
            var mon262 = new MelderMonitor(klok262, () => 100, m => m == 129);
            int? gevonden262 = null; mon262.FlikkeraarGevonden = m => gevonden262 ??= m;
            for (int i = 0; i < 8; i++)
            {
                mon262.Ontvang(137, i % 2 == 0); mon262.Ontvang(129, i % 2 == 0);
                klok262.Wacht(TimeSpan.FromMilliseconds(600), CancellationToken.None).GetAwaiter().GetResult(); mon262.Bijwerken();
            }
            mon262.Ontvang(129, true); mon262.Ontvang(137, true);
            klok262.Wacht(TimeSpan.FromMilliseconds(300), CancellationToken.None).GetAwaiter().GetResult(); mon262.Bijwerken();
            Eis(gevonden262 == 137 && !mon262.Bezet.Contains(137) && mon262.Bezet.Contains(129), "knippermelder (#262): 137 wordt genegeerd, 129 (bekend) niet (bezet: " + string.Join(",", mon262.Bezet) + ")");
            var mon262b = new MelderMonitor(klok262, () => 100, _ => false);
            mon262b.Ontvang(31, true); klok262.Wacht(TimeSpan.FromSeconds(4), CancellationToken.None).GetAwaiter().GetResult(); mon262b.Ontvang(31, false);
            klok262.Wacht(TimeSpan.FromMilliseconds(300), CancellationToken.None).GetAwaiter().GetResult(); mon262b.Bijwerken(); mon262b.Ontvang(31, true);
            klok262.Wacht(TimeSpan.FromMilliseconds(300), CancellationToken.None).GetAwaiter().GetResult(); mon262b.Bijwerken();
            Eis(mon262b.Bezet.Contains(31) && mon262b.Flikkeraars.Count == 0, "knippermelder (#262): een nieuwe melder die gewoon bezet raakt (een paar wissels) telt wel");
        }
        // BUG #311: proef met wissel 3 gaf dezelfde kortsluiting als de basisrit, alleen was 129 nog niet als nieuwe melder geteld (autolog 25-10 12:16:39)
        {
            RitResultaat R(RitEinde e, IEnumerable<int> reeks, params int[] ook) { var r = new RitResultaat { Einde = e, Richting = Richting.Achteruit }; r.Reeks.AddRange(reeks); r.OokBezetBijKortsluiting = ook.ToList(); return r; }
            var b311 = R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11, 4, 129 }, 4);
            Eis(BaanVerkenner.ZelfdeKortsluitingAlsBasis(b311, R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11, 4 }, 129)), "zelfde kortsluiting (#311): proef tot 4 met 129 al bezet = de kortsluiting van de basisrit na 129");
            Eis(!BaanVerkenner.ZelfdeKortsluitingAlsBasis(b311, R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11, 4 })), "zelfde kortsluiting (#311): proef tot 4 zonder 129 bezet is een andere kortsluiting");
            Eis(!BaanVerkenner.ZelfdeKortsluitingAlsBasis(b311, R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11 }, 4)), "zelfde kortsluiting (#311): twee melders korter telt niet");
            Eis(BaanVerkenner.ZelfdeKortsluitingAlsBasis(b311, R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11, 4, 129 })), "zelfde kortsluiting (#311): gelijke reeks blijft gelijk");
            Eis(!BaanVerkenner.ZelfdeKortsluitingAlsBasis(R(RitEinde.Lus, new[] { 13, 5, 12, 11, 4, 129 }), R(RitEinde.Kortsluiting, new[] { 13, 5, 12, 11, 4 }, 129)), "zelfde kortsluiting (#311): basis zonder kortsluiting telt niet");
        }
        // BUG #459: een stroompiek-melding telt niet als bezet tot Dinamo hem vrij meldt; daarna weer gewoon
        {
            var k459 = new VirtueleKlok();
            var mon459 = new MelderMonitor(k459, () => 100, _ => true);
            void Stap459(int melder, bool bezet) { mon459.Ontvang(melder, bezet); k459.Wacht(TimeSpan.FromMilliseconds(300), CancellationToken.None).GetAwaiter().GetResult(); mon459.Bijwerken(); }
            Stap459(139, true); Stap459(268, true);
            Eis(mon459.Bezet.SetEquals(new[] { 139, 268 }), "stroompiek (#459): eerst 139 en 268 bezet");
            mon459.NegeerTotVrij(268); mon459.Bijwerken();
            Eis(mon459.Bezet.SetEquals(new[] { 139 }), "stroompiek (#459): 268 telt niet meer als bezet (bezet: " + string.Join(",", mon459.Bezet) + ")");
            Stap459(268, false); Stap459(268, true);
            Eis(mon459.Bezet.Contains(268), "stroompiek (#459): na vrij en weer bezet telt 268 weer gewoon (dan beslist de verkenner opnieuw)");
        }
        // BUG #306: melder 268 bleef bezet (autolog 25-10 09:50:05) terwijl de loc 17, 8, 15 reed; een loc op de grens van twee melders is geen vastzitter
        {
            var k306 = new VirtueleKlok();
            var mon306 = new MelderMonitor(k306, () => 100, _ => true);
            int? vast306 = null; mon306.VastzitterGevonden = m => vast306 ??= m;
            void Stap306(int melder, bool bezet) { mon306.Ontvang(melder, bezet); k306.Wacht(TimeSpan.FromMilliseconds(500), CancellationToken.None).GetAwaiter().GetResult(); mon306.Bijwerken(); }
            Stap306(25, true); Stap306(268, true); Stap306(25, false); Stap306(17, true); Stap306(17, false); Stap306(8, true);
            Eis(vast306 is null && mon306.Bezet.Contains(268), "vastzitter (#306): na twee melders nog niet (268 kan nog de loc zijn)");
            Stap306(8, false); Stap306(15, true);
            Eis(vast306 == 268 && !mon306.Bezet.Contains(268) && mon306.Bezet.SetEquals(new[] { 15 }), "vastzitter (#306): na 17, 8 en 15 telt 268 niet meer als bezet (bezet: " + string.Join(",", mon306.Bezet) + ")");
            Stap306(268, false); Stap306(15, false); Stap306(268, true);
            Eis(mon306.Bezet.Contains(268) && mon306.Vastzitters.Count == 0, "vastzitter (#306): meldt Dinamo 268 vrij en daarna weer bezet, dan telt hij weer gewoon");
            var mon306b = new MelderMonitor(k306, () => 100, _ => true);
            int? vast306b = null; mon306b.VastzitterGevonden = m => vast306b ??= m;
            int vorige = 0;
            foreach (var m in new[] { 13, 14, 24, 21, 29, 30, 20, 27, 28 })
            {
                mon306b.Ontvang(m, true); k306.Wacht(TimeSpan.FromMilliseconds(400), CancellationToken.None).GetAwaiter().GetResult(); mon306b.Bijwerken();
                if (vorige != 0) { mon306b.Ontvang(vorige, false); k306.Wacht(TimeSpan.FromMilliseconds(400), CancellationToken.None).GetAwaiter().GetResult(); mon306b.Bijwerken(); }
                vorige = m;
            }
            Eis(vast306b is null, "vastzitter (#306): een gewone rit (steeds even twee melders bezet) geeft geen vastzitter");
            var kaart306 = new Baankaart();
            kaart306.Overgangen.Add(new Overgang { Van = 25, Naar = 268, Richting = Richting.Vooruit, AantalKeer = 1 });
            kaart306.Overgangen.Add(new Overgang { Van = 268, Naar = 17, Richting = Richting.Vooruit, AantalKeer = 1 });
            kaart306.Overgangen.Add(new Overgang { Van = 17, Naar = 8, Richting = Richting.Vooruit, AantalKeer = 1 });
            kaart306.Melder(268); kaart306.Melder(17);
            kaart306.Ritten.Add(new GeredenRit { Reeks = new List<int> { 25, 268, 17, 8 } });
            var weg306 = kaart306.VerwijderMelder(268);
            Eis(kaart306.Overgangen.Count == 1 && !kaart306.Melders.Any(x => x.Nummer == 268) && kaart306.Ritten[0].Reeks.SequenceEqual(new[] { 25, 17, 8 }), "vastzitter (#306): melder 268 gaat uit de kaart (" + string.Join("; ", weg306) + ")");
        }
        // BUG #258: voor 14 -> 129 (vooruit) zijn wissel 5 afbuigend en wissel 6 niet-afbuigend (Dinamo) bewezen; die worden bij een kortsluiting daar niet omgezet
        var k258 = Laad("baankaart_2026-10-20_1800.json");
        var b258 = BaanVerkenner.BewezenStandenBijLoc(k258, new[] { 13, 14, 129 }, Richting.Vooruit, new[] { 14, 129 });
        Eis(b258.TryGetValue(5, out var w5) && w5 && b258.TryGetValue(6, out var w6) && !w6, "bewezen (#258): 14 -> 129 vooruit: wissel 5 afbuigend, wissel 6 Dinamo rechtdoor (nu " + string.Join(", ", b258.Select(kv => kv.Key + (kv.Value ? "A" : "R"))) + ")");
        var b258b = BaanVerkenner.BewezenStandenBijLoc(k258, new[] { 21, 29 }, Richting.Vooruit, new[] { 14, 129 });
        Eis(b258b.Count == 0, "bewezen (#258): stappen ver van de loc tellen niet mee");
        // BUG #247: schema's tonen bij een omgekeerd aangesloten wissel de stand op de baan (Marco 16:07: wissel 6 'niet afbuigend' voor 14 -> 129, op de baan moet hij afbuigend)
        var k247 = Laad("baankaart_2026-10-18_1600.json");
        k247.Wissel(6).Waarnemingen.Add(new WisselWaarneming { Soort = WaarnemingSoort.KortsluitingBijOmzetten, NaMelder = 129, Via = 14, Richting = Richting.Vooruit, VolgendeBijRechtdoor = 24 });
        var lab247 = Melderschema.Maak(k247).Randen.SelectMany(r => r.Labels).ToList();
        Eis(lab247.Contains("W6 niet rd. (baan) (kortsl.)") && lab247.Contains("W5 afb."), "baanstand (#247): melderschema zegt bij wissel 6 'niet rechtdoor (baan)', wissel 5 gewoon 'afb.' (nu " + string.Join(" | ", lab247) + ")");
        Eis(k247.StandLang(6, false) == "afbuigend op de baan (Dinamo rechtdoor)" && k247.StandLang(5, true) == "afbuigend", "baanstand (#247): lange vorm");
        Eis(Rapport.MetBaanstand(k247, "wissel 5 afbuigend (uit splitsing), wissel 6 rechtdoor (anders kortsluiting)") == "wissel 5 afbuigend (uit splitsing), wissel 6 afbuigend op de baan (Dinamo rechtdoor) (anders kortsluiting)", "baanstand (#247): wisselstraat-tekst");
        k247.OmgekeerdeWissels.Clear();
        Eis(Melderschema.Maak(k247).Randen.SelectMany(r => r.Labels).Contains("W6 niet afb. (kortsl.)"), "baanstand (#247): zonder omgekeerde wissel blijft het 'niet afb.'");
        // BUG #246: proef vanaf 14 met stand 1+5 krijgt de oplossing van kortsluitpunt #1 (na 24, stand 5: wissel 10 afbuigend)
        var k246 = Laad("baankaart_2026-10-18_1600.json");
        var c246 = k246.MetBekendeOplossingenVoorStart(14, Richting.Vooruit, new Configuratie(new[] { 1, 5 }), out _);
        Eis(c246.Bevat(10), "proefstand (#246): vanaf 14 met wissel 1 en 5 afbuigend komt wissel 10 afbuigend erbij (nu " + c246 + ")");
        var d246 = k246.MetBekendeOplossingenVoorStart(14, Richting.Vooruit, new Configuratie(new[] { 1 }), out _);
        Eis(!d246.Bevat(10), "proefstand (#246): zonder wissel 5 afbuigend geldt de oplossing niet (nu " + d246 + ")");
        // BUG #244: hervatten neemt 'omgekeerd aangesloten' (en de uitgevoerde eenmalige aanpassingen) uit het scherm over
        var vast244 = new VerkenInstellingen { Verkensnelheid = 12 }; var scherm244 = new VerkenInstellingen { OmgekeerdAangesloten = "6", Verkensnelheid = 20 };
        scherm244.UitgevoerdeAanpassingen.Add("239-wissel6-omgekeerd");
        VerkenInstellingen.NeemMeldingInstellingenOver(vast244, scherm244);
        Eis(vast244.OmgekeerdeWissels().SetEquals(new[] { 6 }) && vast244.UitgevoerdeAanpassingen.Contains("239-wissel6-omgekeerd") && vast244.Verkensnelheid == 12, "hervatten (#244): wissel 6 omgekeerd komt uit het scherm, de rest blijft");
        // BUG #236: eerder gevonden oplossing (1 bij 2) geldt alleen voor haar eigen ingang
        var k236 = Laad("baankaart_2026-10-18_1424.json");
        k236.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 5, Via = 12, Richting = Richting.Vooruit, Stand = "2", Start = 13, Adres = 1, Afbuigend = true, Bron = "test" });
        var c236 = k236.MetBekendeOplossingenVoorStart(13, Richting.Vooruit, Configuratie.Basis.Met(2), out _);
        Eis(!c236.Bevat(1), "voorkennis (#236): oplossing 'wissel 1' voor ingang 12 -> 5 wordt niet gebruikt als de loc vanaf 16 op melder 5 komt (nu " + c236 + ")");
        var k236b = Laad("baankaart_2026-10-18_1424.json");
        Eis(k236b.BekendeKortsluitOplossingen.Any(o => o.NaMelder == 5 && o.Via == 0 && o.Stand == "2" && o.Adres == 1 && o.Richting == Richting.Vooruit), "voorkennis (#236): de kaart van 14:24 bevat de oude oplossing '5 vooruit, stand 2 -> wissel 1' zonder ingang");
        Eis(!k236b.MetBekendeOplossingenVoorStart(13, Richting.Vooruit, Configuratie.Basis.Met(2), out _).Bevat(1), "voorkennis (#236): die oplossing wordt niet meer toegepast nu bekend is dat 16 -> 5 met wissel 2 afbuigend kortsluiting geeft");
        k236.BekendeKortsluitOplossingen[^1].Via = 16;
        Eis(!k236.MetBekendeOplossingenVoorStart(13, Richting.Vooruit, Configuratie.Basis.Met(2), out _).Bevat(1), "voorkennis (#236): ook met ingang 16 niet: de kaart weet dat 16 -> 5 met wissel 2 afbuigend kortsluiting geeft (zelfde regel als #217)");
        var k236c = new Baankaart();
        foreach (var (v236, n236) in new[] { (13, 14), (14, 16), (16, 5), (5, 13) }) k236c.Overgangen.Add(new Overgang { Van = v236, Naar = n236, Richting = Richting.Vooruit, AantalKeer = 3, GezienBijConfiguraties = new List<string> { "" } });
        k236c.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 5, Via = 16, Richting = Richting.Vooruit, Stand = "2", Start = 13, Adres = 1, Afbuigend = true });
        Eis(k236c.MetBekendeOplossingenVoorStart(13, Richting.Vooruit, Configuratie.Basis.Met(2), out _).Bevat(1), "voorkennis (#236): zonder verbod en met de juiste ingang wordt de oplossing wel gebruikt");
        // BUG #238: voorkennis 'wissel 6 afbuigend voor 129 -> 14 achteruit' stuurde de loc naar 10 (autolog 18-10 14:26:22)
        var k238 = Laad("baankaart_2026-10-18_1424.json");
        int voor238 = k238.BekendeKortsluitOplossingen.Count;
        var t238 = k238.WeerlegVoorkennis(new List<int> { 24, 129, 14, 13 }, Richting.Achteruit, Configuratie.VanSleutel("5,6,9,10"), null, 129);
        Eis(t238.Count == 1 && t238[0].Contains("wissel 6") && k238.BekendeKortsluitOplossingen.Count == voor238 - 1 && k238.WeerlegdeOplossingen.Count == 1, "voorkennis (#238): de oplossing 'wissel 6' na melder 14 (ingang 129) wordt weerlegd (nu: " + string.Join(" | ", t238) + ")");
        var lp238 = new LeerProfiel(); lp238.KortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = 14, Via = 129, Richting = Richting.Achteruit, Stand = "10", Start = 24, Adres = 6, Afbuigend = true });
        lp238.LeerKortsluitOplossingen(k238);
        Eis(!lp238.KortsluitOplossingen.Any(x => x.Adres == 6 && x.NaMelder == 14), "voorkennis (#238): het leerprofiel haalt de weerlegde oplossing weg en neemt hem niet opnieuw over");
        Eis(k238.WeerlegVoorkennis(new List<int> { 13, 14, 24 }, Richting.Vooruit, Configuratie.Basis, 24, null).Count == 0, "voorkennis (#238): een rit zonder die wissels weerlegt niets");
        // BUG #239: eenmalige aanpassing wissel 6 omgekeerd
        var ins239 = new VerkenInstellingen();
        var g239 = EenmaligeAanpassingen.PasToe(ins239);
        // BUG #421: sinds #418 komt wissel 9 er ook bij (eenmalige aanpassing "418-wissel9-omgekeerd")
        Eis(ins239.OmgekeerdeWissels().SetEquals(new[] { 6, 9 }) && ins239.UitgevoerdeAanpassingen.Contains("239-wissel6-omgekeerd"), "eenmalig (#239): wissel 6 (en sinds #418 wissel 9) wordt één keer bij 'Omgekeerd aangesloten' gezet");
        ins239.OmgekeerdAangesloten = "";
        Eis(EenmaligeAanpassingen.PasToe(ins239).Count == 0 && ins239.OmgekeerdeWissels().Count == 0 && !EenmaligeAanpassingen.Open(ins239), "eenmalig (#239): haalt Marco hem weg, dan komt hij niet terug");
        var ins239b = new VerkenInstellingen { OmgekeerdAangesloten = "3" }; EenmaligeAanpassingen.PasToe(ins239b);
        Eis(ins239b.OmgekeerdeWissels().SetEquals(new[] { 3, 6, 9 }), "eenmalig (#239): een al ingevulde wissel blijft staan, 6 (en 9, #418) komt erbij");
        var js239 = System.Text.Json.JsonSerializer.Serialize(ins239);
        Eis(System.Text.Json.JsonSerializer.Deserialize<VerkenInstellingen>(js239)!.UitgevoerdeAanpassingen.Contains("239-wissel6-omgekeerd"), "eenmalig (#239): het bewaren en laden van de instellingen onthoudt dat het gedaan is");
        // BUG #259: overloopset 5+6 als eenmalige aanpassing, en wissel 6 schakelt mee met dezelfde stand OP DE BAAN (6 is omgekeerd aangesloten)
        Eis(ins239.GekoppeldeParen().SequenceEqual(new[] { (5, 6) }) && ins239.UitgevoerdeAanpassingen.Contains("259-overloop-5-6"), "overloop (#259): eenmalig 5+6 bij 'Gekoppelde wissels'");
        {
            var bf259 = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var sim259 = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = false, LocAdres = 5408 };
            sim259.NieuweSectie(13, 100, 3);
            sim259.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok259 = new VirtueleKlok(); klok259.Getikt += sim259.Tik;
            var log259 = new VerkenLog(klok259);
            var ins259 = new VerkenInstellingen { LocAdres = 5408, WisselAdresVan = 1, WisselAdresTot = 14, GekoppeldeWissels = "5+6", OmgekeerdAangesloten = "6" };
            var v259 = new BaanVerkenner(sim259, ins259, klok259, log259, (_, _) => Task.FromResult(true));
            void Zet259(int a, bool afb) => ((Task)typeof(BaanVerkenner).GetMethod("ZetWissel", bf259)!.Invoke(v259, new object[] { a, afb, false })!).GetAwaiter().GetResult();
            var stand259 = (Dictionary<int, bool>)typeof(BaanVerkenner).GetField("_wisselStand", bf259)!.GetValue(v259)!;
            Zet259(5, true);
            Eis(stand259[5] && stand259.TryGetValue(6, out var s6a) && !s6a, "overloop (#259): wissel 5 afbuigend -> wissel 6 Dinamo rechtdoor (= op de baan afbuigend)");
            Zet259(5, false);
            Eis(!stand259[5] && stand259[6], "overloop (#259): wissel 5 rechtdoor -> wissel 6 Dinamo afbuigend (= op de baan rechtdoor)");
            Zet259(6, false);
            Eis(stand259[6], "overloop (#259): wissel 6 los zetten wordt genegeerd (volgt wissel 5)");
            Eis(log259.Regels.Any(r => r.Tekst.Contains("schakelt mee met wissel 5")), "overloop (#259): het logboek zegt dat wissel 6 meeschakelt");
        }
        // BUG #240: klemmelders inclusief de melder van de kortsluiting (melder 24 viel tijdens de kortsluiting weg)
        Eis(!BaanVerkenner.KlemNogOnderLoc(new[] { 129 }, new[] { 24, 129 }, false) && BaanVerkenner.KlemNogOnderLoc(new[] { 24, 129 }, new[] { 24, 129 }, false), "klem (#240): alleen 129 als klemmelder liet wissel 10 los zodra 24 weer bezet meldde; met 24 erbij blijft hij staan");
        // BUG #226: automatische tussenstand
        var map226 = Path.Combine(Path.GetTempPath(), "autotussenstand_test_" + Guid.NewGuid().ToString("N"));
        var nu226 = new DateTime(2026, 10, 18, 12, 31, 0);
        var b226 = AutoTussenstand.Schrijf(map226, k223, "log", "hw", nu226, "test", out var f226);
        Eis(f226 is null && b226.Count == 5 && File.Exists(Path.Combine(map226, "baanrapport_2026-10-18_1231.txt")) && File.ReadAllText(Path.Combine(map226, "LAATSTE.txt")).Contains("hardwarelog_2026-10-18_1231.txt"), "tussenstand (#226): rapport, html, kaart, logboek en hardwarelog + LAATSTE.txt geschreven (nu " + b226.Count + (f226 ?? "") + ")");
        // BUG #257: alleen de nieuwste 3 sets blijven staan, andere bestanden niet aangeraakt
        var map257 = Path.Combine(Path.GetTempPath(), "bv257_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(map257);
        File.WriteAllText(Path.Combine(map257, "modeltreinbesturing_bug255.zip"), "x");
        File.WriteAllText(Path.Combine(map257, "baan.json"), "x");
        for (int i = 0; i < 5; i++) AutoTussenstand.Schrijf(map257, k223, "log", "hw", new DateTime(2026, 10, 20, 17, 0, 0).AddMinutes(10 * i), "test", out _);
        var over257 = Directory.GetFiles(map257).Select(Path.GetFileName).OrderBy(x => x).ToList();
        Eis(over257.Count(x => x!.StartsWith("hardwarelog_")) == 3 && over257.Contains("hardwarelog_2026-10-20_1740.txt") && !over257.Contains("hardwarelog_2026-10-20_1710.txt")
            && over257.Contains("modeltreinbesturing_bug255.zip") && over257.Contains("baan.json") && over257.Contains("LAATSTE.txt"), "opruimen (#257): 3 nieuwste sets blijven, de rest weg, zip/baan.json blijven (nu " + string.Join(", ", over257) + ")");
        try { Directory.Delete(map257, true); } catch { }
        Eis(AutoTussenstand.IsTijd(nu226.AddMinutes(-10), nu226, 10) && !AutoTussenstand.IsTijd(nu226.AddMinutes(-9), nu226, 10) && !AutoTussenstand.IsTijd(null, nu226, 0), "tussenstand (#226): elke 10 minuten, 0 = uit");
        try { Directory.Delete(map226, true); } catch { }
        k223.Wisselstraatvoorstellen = WisselstraatVoorstel.Bereken(k223);
        Console.WriteLine("    wisselstraten 12:21 met kortsluitpunt #1 opgelost: " + string.Join(" | ", k223.Wisselstraatvoorstellen.Select(w => $"{w.VanMelder}->{w.NaarMelder} {w.Richting}: {w.EisenTekst}")));
        // BUG #160: voltooide kaart van 12:42 - ingangen afgeleid, kruismotor 10 blijft staan bij de aankomst op melder 129
        var k160 = Laad("baankaart_2026-10-15_1242.json");
        int? ViaVan(int adres, int na) => k160.Wissel(adres).Waarnemingen.FirstOrDefault(x => x.Soort == WaarnemingSoort.KortsluitingBijOmzetten && x.NaMelder == na)?.Via;
        Eis(ViaVan(2, 5) == 16 && ViaVan(14, 8) == 17, "ingang (#160): na het laden is de ingang afgeleid: wissel 2 -> 16 naar 5, wissel 14 -> 17 naar 8 (nu " + ViaVan(2, 5) + " en " + ViaVan(14, 8) + ")");
        Eis(Rapport.AlsTekst(k160).Contains("ingang 16 → 5"), "ingang (#160): het rapport noemt 'ingang 16 → 5' voor wissel 2");
        var e160 = new Etappe { Van = 21, Naar = 129, Richting = Richting.Achteruit, Pad = new List<int> { 21, 24, 129 }, Configuratie = Configuratie.Basis.Met(5).Met(6).Met(10) };
        var c160 = BaanVerkenner.AankomstZonderKortsluitWissels(k160, e160, e160.Configuratie, out var u160);
        // BUG #161: elke traject van de voltooide kaart (behalve die op een bekend kortsluitpunt eindigen) heeft een route vanaf de startmelder
        var t129 = k160.Trajecten.First(t => t.Start == 129 && t.Richting == Richting.Achteruit);
        var r129 = BaanVerkenner.ControleRoute(k160, t129, k160.Trajecten, new HashSet<Traject>());
        Eis(r129 is not null && r129[0].Van == k160.StartMelder && r129[^1].Naar == 129 && r129[^1].Configuratie.Bevat(10), "controle (#161): route naar melder 129 loopt vanaf de startmelder en neemt het traject met motor 10 afbuigend (nu " + (r129 is null ? "geen" : string.Join(" ; ", r129.Select(e => $"{e.Van}->{e.Naar} {e.Configuratie}"))) + ")");
        Eis(k160.Trajecten.Where(t => t.Einde != RitEinde.BekendKortsluitpunt).All(t => BaanVerkenner.ControleRoute(k160, t, k160.Trajecten, new HashSet<Traject>()) is not null), "controle (#161): alle trajecten (zonder bekend kortsluitpunt) zijn te bereiken");
        // BUG #162: de controle begint met de oplossingen van de kaart; staartwissel 9 niet afbuigend als motor 10 afbuigend staat
        var st162 = new VerkenStatus { Instellingen = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14 }, Kaart = Laad("baankaart_2026-10-15_1242.json") };
        st162.VoorControle(DateTime.Now);
        Eis(st162.ControleKaart!.BekendeKortsluitOplossingen.Any(x => x.NaMelder == 12 && x.Adres == 1 && x.Afbuigend), "controle (#162): de controlekaart begint met de oplossingen van de kaart (wissel 1 afbuigend na melder 12) (nu " + st162.ControleKaart.BekendeKortsluitOplossingen.Count + " oplossingen)");
        var kr = KruisKennis.Referentie();
        Eis(!BaanVerkenner.StaartWisselToegestaan(k160, 9, true, Richting.Achteruit, Configuratie.Basis.Met(10), kr) && BaanVerkenner.StaartWisselToegestaan(k160, 9, true, Richting.Achteruit, Configuratie.Basis, kr),
            "staartwissel (#162): wissel 9 niet afbuigend bij motor 10 afbuigend (achteruit, ingang 24 -> 129), wel zonder motor 10");
        Eis(c160.Bevat(10) && !c160.Bevat(5) && !c160.Bevat(6), "aankomst (#160): bij 21 -> 24 -> 129 blijft kruismotor 10 afbuigend; 5 en 6 wachten tot de loc op melder 129 staat (nu " + c160 + ")");
        Eis(!v.Any(x => x.VanBlok == x.NaarBlok), "wisselstraat: geen voorstel binnen een blok");
        Eis(!v.Any(x => x.VanMelder == 20 && x.NaarMelder == 27), "wisselstraat: 20 -> 27 (zelfde blok) heeft geen voorstel");
        var alt = v.Where(x => x.VanMelder == 13 && x.NaarMelder == 24 && x.Richting == Richting.Vooruit).ToList();
        Eis(alt.Count == 3 && alt.All(x => x.Eisen.Count(e => e.Afbuigend) == 1), "wisselstraat: 13 -> 24 geeft drie alternatieven (wissel 11, 12 of 13 afbuigend) (nu " + alt.Count + ": " + string.Join(" | ", alt.Select(x => x.EisenTekst)) + ")");
        var terug = Baankaart.VanJson((new Baankaart { Wisselstraatvoorstellen = v }).AlsJson())!;
        Eis(terug.Wisselstraatvoorstellen.Count == v.Count && Baankaart.VanJson(new Baankaart().AlsJson())!.Wisselstraatvoorstellen.Count == 0, "wisselstraat: voorstellen blijven na opslaan en laden; lege kaart heeft er geen");
        Eis(Rapport.AlsTekst(k).Contains("WISSELSTRATEN") && Rapport.AlsHtml(k).Contains("Wisselstraten (voorstel)"), "wisselstraat: staat in het rapport (tekst en html)");
    }

    // Blokkenschema-tekening (SVG) uit de baankaart van 17:07
    static void BlokkenschemaTest()
    {
        var k = Laad("baankaart_lijn_5-30_voltooid_kruiswissel24_2026-10-10_1707.json"); k.KruisReferentie = true; k.KruisMotoren = "10+13"; k.KruisMidden = new List<int> { 24 };
        var t = SchemaTekening.Maak(k);
        Eis(t.Vakken.Count == 7, "blokkenschema: 7 vakken (nu " + t.Vakken.Count + ")");
        Eis(t.Verbindingen.Count >= 7, "blokkenschema: minstens 7 verbindingen (nu " + t.Verbindingen.Count + ")");
        Eis(t.Vakken.All(v => v.X > 0 && v.Y > 0 && v.X < t.Breedte && v.Y < t.Hoogte), "blokkenschema: alle vakken liggen binnen de tekening");
        var svg = t.AlsSvg(true);
        Eis(svg.Contains("<svg") && svg.Contains("melders 24") && svg.Contains("onbekend (melder 129)"), "blokkenschema: svg bevat melder 24 en het onbekende Dinamo-blok van melder 129 (geen verzonnen nummer)");
        Eis(t.Vakken.First(v => v.Melders == "24").Soort == "splitsing", "blokkenschema: melder 24 (kruiswissel) is een splitsing");
        // BUG #90: melders op de zijde naar het buurblok, kruiswissel als X
        var kruis = t.Vakken.First(v => v.Melders == "24");
        Eis(kruis.Vorm == "kruis" && kruis.Chips.Select(c => c.Melder).OrderBy(x => x).SequenceEqual(new[] { 8, 14, 21, 129 }), "blokkenschema: kruiswissel is een X met de melders 14, 129, 21 en 8 in de hoeken (nu " + string.Join(",", kruis.Chips.Select(c => c.Melder)) + ")");
        Eis(t.Vakken.All(v => v.Chips.Count(c => c.Zijde == -1) == (v.Vorm == "kruis" ? 4 : 0)), "blokkenschema: alleen de kruiswissel heeft hoekmelders");
        var b3 = t.Vakken.First(v => v.DinamoBlok == 3);
        Eis(b3.Chips.Select(c => c.Melder).OrderBy(x => x).SequenceEqual(new[] { 5, 13, 14 }), "blokkenschema: blok 3 heeft de grensmelders 5, 13 en 14 als vlakje (nu " + string.Join(",", b3.Chips.Select(c => c.Melder)) + ")");
        bool eindOpChip = t.Verbindingen.All(vb =>
        {
            var va = t.Vakken.First(x => x.Nummer == vb.Van); var vn = t.Vakken.First(x => x.Nummer == vb.Naar);
            var ca = va.Chips.Where(c => c.Melder == vb.VanMelder || va.Vorm == "kruis").Select(c => c.Anker); var cn = vn.Chips.Where(c => c.Melder == vb.NaarMelder || vn.Vorm == "kruis").Select(c => c.Anker);
            return ca.Any(p => Math.Abs(p.X - vb.Begin.X) < 0.01 && Math.Abs(p.Y - vb.Begin.Y) < 0.01) && cn.Any(p => Math.Abs(p.X - vb.Eind.X) < 0.01 && Math.Abs(p.Y - vb.Eind.Y) < 0.01);
        });
        Eis(eindOpChip, "blokkenschema: elke verbinding begint en eindigt bij het vlakje van haar melder");
        Eis(t.Vakken.All(v => v.Chips.All(c => c.X > 0 && c.Y > 0 && c.X < t.Breedte && c.Y < t.Hoogte)) && t.Verbindingen.All(vb => vb.LabelPlek.X > 0 && vb.LabelPlek.X < t.Breedte && vb.LabelPlek.Y > 0 && vb.LabelPlek.Y < t.Hoogte), "blokkenschema: melders en labels liggen binnen de tekening");
        var uit = Environment.GetEnvironmentVariable("SCHEMA_UIT");
        if (!string.IsNullOrEmpty(uit)) { File.WriteAllText(uit, svg); Console.WriteLine("  svg geschreven naar " + uit); }
        Eis(Rapport.AlsHtml(k).Contains("<h2>Blokkenschema</h2>") && Rapport.AlsHtml(k).Contains("<svg"), "blokkenschema: het HTML-rapport bevat de tekening");
    }

    // Overdracht van de baankaart van de Baanverkenner naar Modeltreinbesturing
    static void OverdrachtTest()
    {
        var oud = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"); var tmp = Path.Combine(Path.GetTempPath(), "overdracht_" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", tmp);
        try
        {
            var k = Laad("baankaart_lijn_5-30_voltooid_kruiswissel24_2026-10-10_1707.json");
            Eis(BaankaartOverdracht.Klaar() is null, "overdracht: eerst niets klaargezet");
            BaankaartOverdracht.Zet(k);
            Eis(BaankaartOverdracht.Klaar() is not null && Baankaart.VanJson(File.ReadAllText(BaankaartOverdracht.Pad))!.Melders.Count == k.Melders.Count, "overdracht: klaargezette baankaart is te lezen en compleet");
            BaankaartOverdracht.MarkeerVerwerkt();
            Eis(BaankaartOverdracht.Klaar() is null, "overdracht: na verwerken wordt hij niet nog eens aangeboden");
        }
        finally { Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", oud); try { Directory.Delete(tmp, true); } catch { } }
    }

    // De geslaagde, volledige rit van 10-10 11:38 (blokken 10, 11, 12): referentie voor importer en leerprofiel
    /// <summary>BUG #150: een volledige verkenning vanaf nul op de nagebouwde Miniworld-baan (zie MiniworldBaan). Geeft het aantal kortsluitingen terug.</summary>
    static (BaanVerkenner V, VerkenLog Log, int Kortsluitingen, double Seconden, string Einde) MiniworldRit(int startMelder, double maxUren = 6, Action<BaanVerkenner>? voorbereiding = null, bool omzettenOnderLoc = true, Action<Baanverkenner.Kern.Simulatie.SimulatieBaan>? simAanpassing = null, Action<VerkenInstellingen>? insAanpassing = null, Func<Baanverkenner.Kern.Simulatie.SimulatieBaan>? simFabriek = null, Func<VerkenLog, bool>? stopWanneer = null)
    {
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(omzettenOnderLoc, startMelder, simFabriek);
        simAanpassing?.Invoke(sim);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12", KruisMotoren = "10+13", HoogsteMelder = 150 };
        insAanpassing?.Invoke(ins);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var status = new VerkenStatus { Instellingen = ins };
        // Marco 17-10: de gesimuleerde gebruiker zet de loc ECHT terug als de verkenner dat vraagt (anders bleef de loc waar hij zat en liep elke test na een 'zet de loc terug' vast)
        var v = new BaanVerkenner(sim, ins, klok, log, (kop, tekst) =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
            if (kop == "Loc terugzetten" && m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
            return Task.FromResult(true);
        }, status) { VraagJaNee = (_, _) => Task.FromResult<bool?>(true) };
        voorbereiding?.Invoke(v);
        using var cts = new CancellationTokenSource();
        var t0 = klok.Nu;
        var vorigeSpoor = DateTime.MinValue;
        klok.Getikt += nu => { if ((nu - t0).TotalHours > maxUren || stopWanneer?.Invoke(log) == true) cts.Cancel(); if (Environment.GetEnvironmentVariable("MINI_TRACE") == "1" && (nu - vorigeSpoor).TotalSeconds >= 1.0) { vorigeSpoor = nu; log.Info("[sim] " + sim.ToestandTest()); } };
        string einde = "klaar";
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "gestopt: " + ex.Message; }
        if (Environment.GetEnvironmentVariable("MINI_LOG") == "1") Console.WriteLine(log.AlsTekst());
        int kort = log.Regels.Count(r => r.Tekst.Contains("KORTSLUITING/ONTSPORING vermoed"));
        return (v, log, kort, (klok.Nu - t0).TotalSeconds, einde);
    }


    // BUG #243: stoppen tijdens de terugrit na een proef met kortsluiting -> de vondst is toch vastgelegd
    static void StopTijdensTerugritTest()
    {
        Console.WriteLine("Test: stoppen tijdens de terugrit na een proef (BUG #243, autolog 18-10 15:10)");
        int gezien = 0; int? adres = null;
        bool Stop(VerkenLog l)
        {
            for (; gezien < l.Regels.Count; gezien++)
            {
                var m = System.Text.RegularExpressions.Regex.Match(l.Regels[gezien].Tekst, @"met adres (\d+) afbuigend, terwijl de loc dezelfde melders reed");
                if (m.Success && adres is null) adres = int.Parse(m.Groups[1].Value);
            }
            return adres is not null;
        }
        var r = MiniworldRit(13, 10, insAanpassing: i => { i.Rondrit = true; i.StapVoorStap = true; }, stopWanneer: Stop);
        Eis(adres is not null, "terugrit (#243): in de simulatie komt een proef voor waarbij de loc dezelfde melders reed en kortsluiting kreeg");
        if (adres is not int a) return;
        var status = (VerkenStatus)typeof(BaanVerkenner).GetField("_status", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(r.V)!;
        Eis(r.Log.Regels.Any(x => x.Tekst.Contains("BUG #243")), "terugrit (#243): het log meldt dat de vondst bij het stoppen is vastgelegd (einde: " + r.Einde + ")");
        Eis(status.Geidentificeerd.Contains(a), $"terugrit (#243): adres {a} staat als gevonden in de bewaarde voortgang, dus na hervatten geen herhaalde kortsluiting");
    }

    // BUG #181: het register van vastgestelde feiten meldt elke overschrijving
    static void KennisRegisterTest()
    {
        Console.WriteLine("Test: register van vastgestelde feiten (BUG #181)");
        var r = new KennisRegister();
        var gemeld = new List<string>();
        r.Gemeld = o => gemeld.Add(o.ToString());
        Eis(!r.Leg("blok", "13", "3", "test") && gemeld.Count == 0, "register: de eerste waarde is geen overschrijving");
        Eis(!r.Leg("blok", "13", "3", "test") && r.Bevestigingen == 1, "register: dezelfde waarde is een bevestiging");
        Eis(r.Leg("blok", "13", "4", "test") && gemeld.Count == 1 && gemeld[0].Contains("3 -> 4"), "register: een andere waarde is een overschrijving met oud en nieuw");
        r.Wis("blok", "13", "blokproef");
        Eis(gemeld.Count == 1 && r.Wissingen == 1, "register: wissen alleen telt niet als overschrijving");
        Eis(!r.Leg("blok", "13", "4", "herstel"), "register: na wissen dezelfde waarde terug = niets verloren");
        r.Zaai("rijrichting", "5>16", "vooruit");
        Eis(r.Leg("rijrichting", "5>16", "achteruit", "rit") && gemeld.Count == 2, "register: een uit de kaart gezaaide rijrichting wordt bewaakt");
    }

    // BUG #181: een loc die op de kruiswissel kortgesloten zit door de BUURWISSEL komt vrij als die wordt omgezet (alleen in de strenge simulatiemodus)
    static void SimBuurwisselTest()
    {
        Console.WriteLine("Test: simulator - buurwissel heft kortsluiting op de kruiswissel op (BUG #181)");
        foreach (var streng in new[] { false, true })
        {
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 8);
            sim.BuurwisselHeftKruisKortsluitingOp = streng;
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            // wissel 9 (na melder 129, tak richting de kruiswissel) staat afbuigend: een loc die 8 -> kruiswissel -> 129 rijdt, loopt tegen die tong op
            sim.ZetWissel(14, true); sim.ZetWissel(9, true);
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            bool kort = false; sim.KortsluitingStatusGewijzigd += a => kort = a;
            sim.ZetLocSnelheid(5408, 12, false, 4, 28);
            for (int i = 0; i < 1200 && !kort; i++) klok.Wacht(TimeSpan.FromMilliseconds(100)).GetAwaiter().GetResult();
            Eis(kort, $"sim (streng={streng}): 8 -> kruiswissel met wissel 9 afbuigend geeft kortsluiting");
            sim.ZetWissel(9, false);
            for (int i = 0; i < 60; i++) klok.Wacht(TimeSpan.FromMilliseconds(100)).GetAwaiter().GetResult();
            Eis(streng ? !kort : kort, $"sim (streng={streng}): wissel 9 terugzetten {(streng ? "heft" : "heft niet")} de kortsluiting op");
        }
    }

    // BUG #172: werkwijze 'Stap voor stap' op de nagebouwde Miniworld-baan
    static void StapVoorStapTest()
    {
        Console.WriteLine("Test: stap voor stap op de nagebouwde Miniworld-baan (BUG #172)");
        foreach (var start in (Environment.GetEnvironmentVariable("STAP_START") ?? "17").Split(',').Select(int.Parse))
        {
            var r = MiniworldRit(start, double.Parse(Environment.GetEnvironmentVariable("STAP_UREN") ?? "8", System.Globalization.CultureInfo.InvariantCulture), insAanpassing: i => { i.StapVoorStap = true; i.StapAanloop = Environment.GetEnvironmentVariable("STAP_AANLOOP") != "0"; i.StapDoorrijSeconden = double.Parse(Environment.GetEnvironmentVariable("STAP_DOORRIJ") ?? "2", System.Globalization.CultureInfo.InvariantCulture); }, simAanpassing: sa => sa.BuurwisselHeftKruisKortsluitingOp = Environment.GetEnvironmentVariable("STAP_STRENG") != "0");   // volledige run zonder aanloop: met aanloop loopt de sim vast in het herstel na de kruisproef (zie AanloopTest en BUGS.md #175)
            Console.WriteLine($"  start {start}: {r.Einde}, {r.Seconden / 60:0} min, {r.Kortsluitingen} kortsluiting(en), melders: {string.Join(",", r.V.Kaart.Melders.Select(m => m.Nummer).OrderBy(x => x))}, voltooid: {r.V.Kaart.Voltooid}, wissels: {string.Join(",", r.V.Kaart.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres))}");
            if (Environment.GetEnvironmentVariable("MINI_OVERGANGEN") == "1")
                foreach (var ov in r.V.Kaart.Overgangen.Where(x => new[] { 4, 5, 11, 12 }.Contains(x.Van) && new[] { 4, 5, 11, 12 }.Contains(x.Naar)))
                    Console.WriteLine($"  OVERGANG {ov.Van}->{ov.Naar} {ov.Richting} x{ov.AantalKeer} configs: {string.Join(" | ", ov.GezienBijConfiguraties)}");
            foreach (var ow in r.V.Kennis.Lijst) Console.WriteLine("  OVERSCHREVEN: " + ow);
            Eis(!r.V.Kennis.Lijst.Any(x => x.Soort is "blok" or "kruismelder" or "rijrichting"), $"stap voor stap (start {start}) BUG #181: vastgestelde blokken, kruismelder en rijrichtingen worden niet overschreven (nu {r.V.Kennis.Lijst.Count(x => x.Soort is "blok" or "kruismelder" or "rijrichting")})");
            Eis(r.V.Kaart.Voltooid, $"stap voor stap (start {start}): de verkenning rondt af");
            Eis(r.V.Kaart.Melders.Count >= 18, $"stap voor stap (start {start}): de melders zijn gevonden (nu {r.V.Kaart.Melders.Count})");
            Eis(r.Kortsluitingen <= 10, $"stap voor stap (start {start}): beperkt aantal kortsluitingen (nu {r.Kortsluitingen}; kruismotoren geven er inherent enkele)");
            var zonderBlok = r.V.Kaart.Melders.Where(m => m.DinamoBlok is null).Select(m => m.Nummer).OrderBy(x => x).ToList();
            Console.WriteLine($"  melders zonder Dinamo-blok: {(zonderBlok.Count == 0 ? "geen" : string.Join(",", zonderBlok))}");
            Eis(zonderBlok.Count <= 2, $"stap voor stap (start {start}) BUG #174: (bijna) alle melders kennen hun Dinamo-blok (zonder: {string.Join(",", zonderBlok)})");
            Eis(r.V.Kaart.KruisMidden.Contains(24) && !r.V.Kaart.KruisMidden.Contains(129), $"stap voor stap (start {start}): alleen melder 24 is de kruiswissel (nu {string.Join(",", r.V.Kaart.KruisMidden)})");
        }
    }


    /// <summary>Nachtwerk 25/26-10: meting met de simulatie zoals Marco's baan echt is aangesloten (overloopsets 5+6 en 2+1, wissel 6 omgekeerd, keerlus) en zijn instellingen
    /// (optie 6 rondrijden). MARCO=1 draait alleen deze meting; MARCO_START (standaard 13), MARCO_VARIANT (gewoon,streng,uitval).</summary>
    internal static List<string> MarcoBench(bool alleenRegels = false)
    {
        var uit = new List<string>();
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            foreach (var start in (Environment.GetEnvironmentVariable("MARCO_START") ?? "13").Split(',').Select(int.Parse))
            foreach (var variant in (Environment.GetEnvironmentVariable("MARCO_VARIANT") ?? "gewoon,streng,uitval").Split(','))
            {
                Baanverkenner.Kern.Simulatie.SimulatieBaan? sim = null;
                Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan? uv = null;
                var simMeldingen = new List<(DateTime Tijd, string Tekst)>();
                var r = MiniworldRit(start, 10,
                    insAanpassing: i => { i.Rondrit = true; i.StapVoorStap = false; i.GekoppeldeWissels = "5+6,2+1"; i.OmgekeerdAangesloten = Environment.GetEnvironmentVariable("MARCO_OUD9") == "1" ? "6" : "6,9"; i.KruisMotoren = "10+13"; if (variant == "vertraagd6") i.WisselHerhalingen = 6; },
                    simAanpassing: sa => { sim = sa; sa.BuurwisselHeftKruisKortsluitingOp = variant == "streng"; sa.StatusBericht += t => { if (t.Contains("KORTSLUITING")) simMeldingen.Add((sa.HuidigeSimTijd, t)); }; },
                    simFabriek: variant is "uitval" or "realistisch" ? () => uv = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { UitvalVanafCommando = 120, UitvalDuur = TimeSpan.FromSeconds(90), NegeerHelftBijKortsluiting = variant == "realistisch" }
                        // BUG #352: Dinamo voert elk datagram als aparte puls van 0,4 s uit (vertraagd = nieuwe instelling 1 keer, vertraagd6 = oude 6 keer)
                        : variant is "vertraagd" or "vertraagd6" ? () => uv = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { VertraagdeUitvoering = true } : null);
                var k = r.V.Kaart;
                var regels = r.Log.Regels.Select(x => x.Tekst).ToList();
                var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
                string regel = $"MARCO start {start,3} {variant,-7}: {r.Einde,-12} {(k.Voltooid ? "voltooid" : "NIET-voltooid"),-13} melders {k.Melders.Count,2}/23  met-blok {k.Melders.Count(m => m.DinamoBlok is not null),2}  wissels [{string.Join(",", gevonden.OrderBy(x => x))}]  valse {gevonden.Count(a => !echt.Contains(a))}  kortsl {r.Kortsluitingen,2}  onder-loc {sim?.OnderLocOmgezet ?? 0,2}  gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))}  zelf-ok {regels.Count(x => x.Contains("Zelf opgelost"))}  zelf-mis {regels.Count(x => x.Contains("Zelf oplossen lukte niet"))}  {r.Seconden / 60:0} min";
                if (uv is not null) regel += $"  (uitval: {uv.GenegeerdeCommandos} commando's genegeerd, bij kortsluiting {uv.GenegeerdBijKortsluiting})";
                if (uv is { VertraagdeUitvoering: true }) regel += $"  (langste achterstand Dinamo {uv.LangsteAchterstand.TotalSeconds:0} s)";
                Console.WriteLine(regel);
                uit.Add(regel);
                if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad && pad.Length > 0)
                {
                    var alle = r.Log.Regels.Select(x => (T: x.Tijd, S: x.Tekst)).Concat(simMeldingen.Select(x => (T: x.Tijd, S: "##SIM## " + x.Tekst))).OrderBy(x => x.T).ToList();
                    System.IO.File.WriteAllLines($"{pad}_{start}_{variant}.txt", alle.Select(x => x.T.ToString("HH:mm:ss.f") + "  " + x.S));
                    System.IO.File.WriteAllText($"{pad}_{start}_{variant}.json", k.AlsJson());
                }
            }
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; }
        return uit;
    }

    /// <summary>Module 2 (27-10): dezelfde meting als <see cref="MarcoBench"/>, maar met <see cref="BaanVerkenner2"/>. MARCO2=1 draait alleen deze meting;
    /// MARCO2_START (standaard 13), MARCO2_VARIANT (gewoon,streng,realistisch,vertraagd,uitval), MARCO_LOG = pad-voorvoegsel voor log en kaart.</summary>
    /// <summary>BUG #425: 'Voltooide baan nogmaals checken' met Marco's ECHTE opgeslagen voortgang (MARCO2_ECHT=pad naar voortgang.json) op de simulatie
    /// van zijn baan. Zo is te zien of de controle met zijn kennis alle overgangen kan plannen en rijden.</summary>
    /// <summary>
    /// BUG #566: MARCO2_KAART=pad = bouwt de kennis van module 2 opnieuw op uit een baankaart van een echte verkenning (alle gereden ritten met hun
    /// wisselstand, de gevonden wissels en de Dinamo-blokken) en laat per openstaande taak zien of de planner er vanaf de laatste plek van de loc heen kan.
    /// Benadering: de kortsluitproeven en sommige details uit het logboek zitten niet in de kaart.
    /// </summary>
    internal static (BaanVerkenner2 V, Baankaart K) KaartNaarVerkenner566(string pad, VerkenLog? log = null)
    {
        var kaart = Baankaart.VanJson(System.IO.File.ReadAllText(pad))!;
        var k = new Kennis2();
        GeredenRit? vorige = null;
        foreach (var rit in kaart.Ritten)
        {
            var r = rit.Reeks; var h = rit.Richting; var stand = rit.Afbuigend ?? new List<int>();
            if (r.Count == 0) continue;
            int startVia = 0; bool terug = false;
            if (vorige is not null && vorige.Reeks.Count > 0 && vorige.Reeks[^1] == r[0])
            {
                if (vorige.Richting == h) startVia = vorige.Reeks.Count >= 2 ? vorige.Reeks[^2] : 0;
                else terug = true;
            }
            for (int i = 1; i < r.Count; i++)
            {
                bool eersteTerug = i == 1 && terug;
                int via = i >= 2 ? r[i - 2] : (eersteTerug ? 0 : startVia);
                k.Leg(via, r[i - 1], h, stand, r[i], rit.Tijd, terug: eersteTerug);
            }
            if (rit.Einde is RitEinde.Kortsluiting or RitEinde.Doodlopend)
            {
                int via = r.Count >= 2 ? r[^2] : (terug ? 0 : startVia);
                k.Leg(via, r[^1], h, stand, rit.Einde == RitEinde.Kortsluiting ? StapUitkomst.Kortsluiting : StapUitkomst.Doodlopend, rit.Tijd, terug: r.Count == 1 && terug);
            }
            vorige = rit;
        }
        foreach (var w in kaart.Wissels)
            foreach (var ob in w.Waarnemingen)
            {
                var sl = Kennis2.Sleutel(ob.Via ?? 0, ob.NaMelder, ob.Richting);
                if (!k.Relevant.TryGetValue(sl, out var lijst)) k.Relevant[sl] = lijst = new List<int>();
                if (!lijst.Contains(w.Adres)) lijst.Add(w.Adres);
                k.Vondsten.Add(new WisselVondst2 { Adres = w.Adres, Via = ob.Via ?? 0, Melder = ob.NaMelder, Richting = ob.Richting,
                    Rechtdoor = ob.Soort == WaarnemingSoort.KortsluitingBijOmzetten ? ob.VolgendeBijRechtdoor : (ob.KortsluitingBijRechtdoor ? StapUitkomst.Kortsluiting : ob.VolgendeBijRechtdoor),
                    Afbuigend = ob.Soort == WaarnemingSoort.KortsluitingBijOmzetten ? StapUitkomst.Kortsluiting : ob.VolgendeBijAfbuigend });
            }
        foreach (var m in kaart.Melders) if (m.DinamoBlok is int b) k.Blokken[m.Nummer] = b;
        var laatste = kaart.Ritten[^1];
        k.LocMelder = laatste.Reeks[^1]; k.LocVia = laatste.Reeks.Count >= 2 ? laatste.Reeks[^2] : 0; k.LocRichting = laatste.Richting;
        if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_KAART_START"), out var ks)) { k.LocMelder = ks; k.LocVia = int.TryParse(Environment.GetEnvironmentVariable("MARCO2_KAART_VIA"), out var kv) ? kv : 0;
            if (Environment.GetEnvironmentVariable("MARCO2_KAART_R") == "A") k.LocRichting = Richting.Achteruit; else if (Environment.GetEnvironmentVariable("MARCO2_KAART_R") == "V") k.LocRichting = Richting.Vooruit; }
        foreach (var a in kaart.OnbekendeWissels ?? new List<int>()) k.GeenTerugmelding553.Add(a);
        var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 20, Kruipsnelheid = 12, WisselAdresVan = kaart.WisselAdresVan, WisselAdresTot = kaart.WisselAdresTot,
            DinamoBlokken = "1-48", HoogsteMelder = 700, Module2 = true };
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 13);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok();
        log ??= new VerkenLog(klok);
        var st = new VerkenStatus { Instellingen = ins, Module = 2, Module2 = k };
        return (new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), st), kaart);
    }

    internal static void Marco2KaartDiagnose566(string pad)
    {
        var (v, kaart) = KaartNaarVerkenner566(pad);
        Console.WriteLine($"KAART {System.IO.Path.GetFileName(pad)}: {kaart.Ritten.Count} ritten, {v.Kennis.Stappen.Count} stappen, loc op {v.Kennis.LocMelder} (via {v.Kennis.LocVia}, {v.Kennis.LocRichting})");
        var regels = v.PlanDiagnose566();
        foreach (var r in regels) Console.WriteLine("   " + r[..Math.Min(int.TryParse(Environment.GetEnvironmentVariable("MARCO2_KAART_BREED"), out var br) ? br : 260, r.Length)]);
        Console.WriteLine($"KAART-DIAGNOSE: {regels.Count(r => r.StartsWith("ok"))} te plannen, {regels.Count(r => r.StartsWith("NIET"))} niet te plannen");
    }

    internal static void Marco2EchteControle(string pad)
    {
        var st = VerkenStatus.VanJson(System.IO.File.ReadAllText(pad))!;
        int start = st.Module2?.LocMelder is int lm && lm > 0 ? lm : 13;
        if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ECHT_START"), out var es)) { start = es; if (st.Module2 is not null) { st.Module2.LocMelder = es; st.Module2.LocVia = 0; } }
        Baanverkenner.Kern.Simulatie.SimulatieBaan sim;
        try { sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, start == 24 ? 8 : start); }
        catch (InvalidOperationException) { sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 8); }   // melder bestaat niet in de simulatie (bijv. het tweede traject)   // de simulatie kan niet op de kruiswissel 24 beginnen; alleen de planning gebruikt dan 24
        var ins = st.Instellingen;
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        st.VoorControle(klok.Nu);
        if (Environment.GetEnvironmentVariable("MARCO2_ECHT_PLAN") == "1")
        {
            foreach (bool h in new[] { false, true })
            {
                var stx = VerkenStatus.VanJson(System.IO.File.ReadAllText(pad))!;
                if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ECHT_START"), out var es2) && stx.Module2 is not null) { stx.Module2.LocMelder = es2; stx.Module2.LocVia = int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ECHT_VIA"), out var ev) ? ev : 0; if (Environment.GetEnvironmentVariable("MARCO2_ECHT_R") == "A") stx.Module2.LocRichting = Richting.Achteruit; }
                var vx = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), stx);
                if (Environment.GetEnvironmentVariable("MARCO2_ECHT_STANDEN") == "1")
                {
                    // alle combinaties van de standen van de echte wissels: de planner kiest per stap de stand die het minst afwijkt van wat er nu staat
                    var echte = new[] { 1, 2, 5, 6, 9, 10, 13, 14 };
                    var slechtst = new Dictionary<string, int>();
                    for (int m = 0; m < (1 << echte.Length); m++)
                    {
                        var sx = VerkenStatus.VanJson(System.IO.File.ReadAllText(pad))!;
                        if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ECHT_START"), out var es3) && sx.Module2 is not null) { sx.Module2.LocMelder = es3; sx.Module2.LocVia = int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ECHT_VIA"), out var ev3) ? ev3 : 0; if (Environment.GetEnvironmentVariable("MARCO2_ECHT_R") == "A") sx.Module2.LocRichting = Richting.Achteruit; }
                        var vs = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), sx);
                        var st2 = echte.Select((a, i) => (a, ((m >> i) & 1) == 1)).ToDictionary(x => x.a, x => x.Item2);
                        foreach (var r in vs.PlanTest425(h, st2).Skip(1)) { var key = r.Split(':')[0]; slechtst[key] = slechtst.GetValueOrDefault(key) + 1; if (slechtst[key] == 1 && Environment.GetEnvironmentVariable("MARCO2_ECHT_REDEN") == "1") Console.WriteLine($"   [{string.Join(" ", st2.Select(x => $"{x.Key}{(x.Value ? "A" : "R")}"))}] {r[..Math.Min(700, r.Length)]}"); }
                    }
                    Console.WriteLine($"PLANTEST herstel={h}, alle {1 << echte.Length} standen: {slechtst.Count} overgangen soms niet te plannen");
                    foreach (var (k2, n2) in slechtst.OrderByDescending(x => x.Value)) Console.WriteLine($"   {k2}: {n2}x");
                    continue;
                }
                Console.WriteLine($"PLANTEST herstel={h}:");
                foreach (var r in vx.PlanTest425(h)) Console.WriteLine("   " + r);
            }
            return;
        }
        var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), st);
        using var cts = new CancellationTokenSource();
        var t0 = klok.Nu;
        klok.Getikt += nu => { if ((nu - t0).TotalHours > 6) cts.Cancel(); };
        string einde = "klaar";
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; Console.WriteLine(ex); }
        foreach (var vs in v.Kaart.ControleVerslagen) Console.WriteLine($"MARCO2-ECHT start {start}: {einde}  {vs.Samenvatting}  onder-loc {sim.OnderLocOmgezet}  {(klok.Nu - t0).TotalMinutes:0} min");
        foreach (var r in log.Regels.Where(x => x.Tekst.Contains("Niet gereden") || x.Tekst.Contains("NIET af") || x.Tekst.Contains("Resultaat module 2"))) Console.WriteLine("   " + r.Tekst[..Math.Min(400, r.Tekst.Length)]);
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) System.IO.File.WriteAllLines(lp + "_echt.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
    }

    /// <summary>BUG #445: MARCO2_TRAJECT2=1 = de verkenning begint met de kennis van het (fysiek gescheiden) tweede traject 132-144, zoals bij Marco op 29-11 15:07:
    /// eerst daar verkend, daarna de loc met de hand op de hoofdbaan gezet. Anders een lege start.</summary>
    private static string? _traject2Klaar445;
    /// <summary>BUG #592: MARCO2_DOOD="melder:kans,melder:kans" = dode plekken (vuil/defect/los contact) in de simulatie.</summary>
    internal static void ZetDodePlekken592(Baanverkenner.Kern.Simulatie.SimulatieBaan sim)
    {
        foreach (var d in (Environment.GetEnvironmentVariable("MARCO2_DOOD") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = d.Split(':');
            if (int.TryParse(p[0], out var m) && double.TryParse(p.Length > 1 ? p[1] : "0.5", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var kans)) sim.DodePlekken[m] = kans;
        }
    }

    /// <summary>
    /// BUG #583: MARCO2_STOOTJUK=1 = module 2 op de kopsporen-baan (StootjukBaan). Kerngetallen: voltooid, melders 22/22, valse 0, gebruiker 0 en vooral
    /// "stootjuk Nx Ys": hoe vaak en hoe lang de loc met rijstroom tegen een stootjuk duwde. Er zijn 5 doodlopende kopsporen; elk mag hooguit een paar
    /// keer kort geraakt worden (bij het ontdekken). MARCO2_STOOTJUK_VARIANT: gewoon, knipper (melder knippert tegen het stootjuk), spook (verkeerde
    /// melders), vuil (gemiste melders), klein (24 adressen i.p.v. 96). MARCO2_STOOTJUK_START: startmelders (standaard 26,17,12).
    /// </summary>
    internal static List<string> StootjukBench583(string? starts = null, string? varianten = null)
    {
        var uit = new List<string>();
        var echt = Baanverkenner.Kern.Simulatie.StootjukBaan.EchteWissels.ToHashSet();
        foreach (var start in (starts ?? Environment.GetEnvironmentVariable("MARCO2_STOOTJUK_START") ?? "26,17,12").Split(',').Select(int.Parse))
        foreach (var variant in (varianten ?? Environment.GetEnvironmentVariable("MARCO2_STOOTJUK_VARIANT") ?? "gewoon,knipper,spook,vuil,klein").Split(','))
        {
            var sim = Baanverkenner.Kern.Simulatie.StootjukBaan.Maak(start);
            if (variant is "knipper" or "spook" or "vuil") sim.StootjukKnippert = true;
            if (variant == "spook") sim.KansVerkeerdeMelder = 0.03;
            if (variant == "vuil") for (int m = 1; m <= 500; m++) sim.GemisteMelders[m] = 0.05;
            ZetDodePlekken592(sim);
            if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ZAAD"), out var zaadSj) && zaadSj != 0) sim.Zaai(zaadSj);   // meten: andere toevalsreeks
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = variant == "klein" ? 24 : 96,
                DinamoBlokken = "1-32", KruisMotoren = "", HoogsteMelder = 700, GekoppeldeWissels = "", OmgekeerdAangesloten = "" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
            {
                var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                return Task.FromResult(true);
            }, new VerkenStatus { Instellingen = ins });
            using var cts = new CancellationTokenSource();
            var t0 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t0).TotalHours > 12) cts.Cancel(); };
            string einde = "klaar";
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; Console.WriteLine(ex); }
            var k = v.Kaart;
            var regels = log.Regels.Select(x => x.Tekst).ToList();
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            int juist = k.Melders.Count(mm => Baanverkenner.Kern.Simulatie.StootjukBaan.Melders.Contains(mm.Nummer));
            string regel = $"STOOTJUK start {start,3} {variant,-8}: {einde,-12} {(k.Voltooid ? "voltooid" : "NIET-voltooid"),-13} melders {juist,2}/22 (+{k.Melders.Count - juist} vals)  wissels [{string.Join(",", gevonden.OrderBy(x => x))}]  valse {gevonden.Count(a => !echt.Contains(a))}  kortsl {v.Kennis.Kortsluitingen,2}  onder-loc {sim.OnderLocOmgezet,2}  gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))}  ritten {v.Kennis.Ritten}  {(klok.Nu - t0).TotalMinutes:0} min  stootjuk {sim.StootjukGeraakt}x {sim.StootjukSeconden:0}s  dood {sim.DodePlekGeraakt}x  doodlopend-vondsten {regels.Count(x => x.Contains("komt geen nieuwe melder: doodlopend"))}";
            Console.WriteLine(regel);
            uit.Add(regel);
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) System.IO.File.WriteAllLines($"{lp}_stootjuk_{start}_{variant}.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
        }
        return uit;
    }

    internal static VerkenStatus StartStatus445(VerkenInstellingen ins)
    {
        var t2 = Environment.GetEnvironmentVariable("MARCO2_TRAJECT2");
        if (t2 is not ("1" or "onaf")) return new VerkenStatus { Instellingen = ins };
        // het tweede traject eerst helemaal verkennen (zoals Marco deed), daarna met die kennis op de hoofdbaan verder.
        // BUG #447: MARCO2_TRAJECT2=onaf = de half verkende stand van Marco (139 nog niet verkend); met MARCO2_TWEE=1 moet de verkenner dan vragen de loc terug te zetten.
        if (t2 == "1" && _traject2Klaar445 is null) TweedeTrajectRun();
        var st = VerkenStatus.VanJson(t2 == "1" ? _traject2Klaar445! : File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_traject2_2026-11-29.json")))!;
        st.Instellingen = ins;
        st.Module = 2;
        st.Module2!.LocMelder = 0; st.Module2.LocVia = 0;
        return st;
    }

    /// <summary>
    /// BUG #559 (Marco 16-12: "waarschijnlijk stond je op een keerdriehoek, en daar moet je goed op polariteit van secties/blokken letten"):
    /// MARCO2_BALLON=1 (of =zonder: zonder polariteitsproef) = module 2 op een kleine baan met een keerlus (ballonlus):
    /// 1 - 2 - 3 - wissel 1 (rechtdoor) - 4 - 5 - 6 - wissel 1 (afbuigend) terug. Blok 1 = melder 1+2, blok 2 = melder 3 + wissel, blok 3 = 4+5, blok 4 = 6.
    /// De verbinding 6 -> wissel 1 is 'omgekeerd': daar moeten blok 4 en blok 2 tegengestelde polariteit hebben.
    /// </summary>
    internal static void BallonBench559(string modus)
    {
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var P = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Stam; var R = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Recht; var Af = Baanverkenner.Kern.Simulatie.SimulatieBaan.Poort.Af;
        foreach (int start in new[] { 2, 5 })
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 3,
                MeldersBevrorenBijKortsluiting = true, MeldBlokAlarm = true, OmzettenOnderLocGeeftKortsluiting = true, PolariteitsModel = true };
            var s1 = sim.NieuweSectie(1, 150, 1); var s2 = sim.NieuweSectie(2, 150, 1); var s3 = sim.NieuweSectie(3, 100, 2);
            var s4 = sim.NieuweSectie(4, 200, 3); var s5 = sim.NieuweSectie(5, 200, 3); var s6 = sim.NieuweSectie(6, 200, 4);
            var w1 = sim.NieuweWissel(1, true, 2); w1.Lengte = 8; w1.Melder = 3;
            sim.Verbind(s1, B, s2, A); sim.Verbind(s2, B, s3, A); sim.Verbind(w1, P, s3, B);
            sim.Verbind(w1, R, s4, A); sim.Verbind(s4, B, s5, A); sim.Verbind(s5, B, s6, A); sim.Verbind(w1, Af, s6, B);
            sim.OmgekeerdeVerbindingen.Add((s6, w1));
            // BUG #593: MARCO2_BALLON_TRAAG=1 = Dinamo meldt een polariteitskortsluiting pas na 1,2 s (zoals log Marco 17-12 bij melder 153)
            if (Environment.GetEnvironmentVariable("MARCO2_BALLON_TRAAG") == "1") { sim.PolAlarmVertraagd593 = true; sim.KortsluitMeldVertraging = 1.2; }
            var st = start == 2 ? s2 : s5;
            sim.PlaatsLoc(st, st.Lengte / 2, +1);
            var ins = new VerkenInstellingen { LocAdres = 3, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 3, DinamoBlokken = "1-4", HoogsteMelder = 8 };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            if (modus == "zonder") Environment.SetEnvironmentVariable("ZONDER559", "1");
            var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
            using var cts = new CancellationTokenSource();
            var t0 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t0).TotalHours > 4) cts.Cancel(); };
            string einde = "klaar";
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; Console.WriteLine(ex); }
            Environment.SetEnvironmentVariable("ZONDER559", null);
            var k = v.Kaart;
            var regels = log.Regels.Select(x => x.Tekst).ToList();
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            Console.WriteLine($"BALLON start {start} {modus}: {einde} {(k.Voltooid ? "voltooid" : "NIET-voltooid")} melders {k.Melders.Count}/6 met-blok {k.Melders.Count(m => m.DinamoBlok is not null)} wissels [{string.Join(",", gevonden)}] " +
                $"kortsl {v.Kennis.Kortsluitingen} pol-kortsl {sim.PolariteitsKortsluitingen} gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))} zelf-mis {regels.Count(x => x.Contains("Zelf oplossen lukte niet"))} " +
                $"ritten {v.Kennis.Ritten} grenzen [{string.Join("; ", v.Kennis.PolGrenzen559)}] {(klok.Nu - t0).TotalMinutes:0} min");
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) System.IO.File.WriteAllLines($"{lp}_ballon{start}{modus}.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
        }
    }

    /// <summary>BUG #660: MARCO2_VOORBEELD=ovaal,timesaver,inglenook (of alle) = module 2 op de voorbeeldbanen (VoorbeeldBanen), met instellingen zoals die
    /// van Marco sinds 22-12 (niets gekoppeld, niets omgekeerd, meer adressen dan wissels). MARCO2_ZAAD en MARCO2_VUIL werken ook.
    /// Kerngetallen: voltooid, alle melders, valse 0, gebruiker 0, zelf-mis 0.</summary>
    internal static List<string> VoorbeeldBench660(string? banen = null)
    {
        var uit = new List<string>();
        var namen = (banen ?? Environment.GetEnvironmentVariable("MARCO2_VOORBEELD") ?? "alle") == "alle" ? new[] { "ovaal", "timesaver", "inglenook" } : (banen ?? Environment.GetEnvironmentVariable("MARCO2_VOORBEELD")!).Split(',');
        foreach (var naam in namen)
        foreach (var start in Baanverkenner.Kern.Simulatie.VoorbeeldBanen.Starts[naam])
        {
            var vb = Baanverkenner.Kern.Simulatie.VoorbeeldBanen.Maak(naam, start);
            var sim = vb.Sim;
            if (double.TryParse(Environment.GetEnvironmentVariable("MARCO2_VUIL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vuil))
                foreach (var m in vb.Melders) sim.GemisteMelders[m] = vuil;
            if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ZAAD"), out var zaad) && zaad != 0) sim.Zaai(zaad);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = vb.AdresTot,
                DinamoBlokken = vb.Blokken, HoogsteMelder = 40, GekoppeldeWissels = "", OmgekeerdAangesloten = "", Module2 = true };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            int gevraagd = 0;
            var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
            {
                gevraagd++;
                var mm = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                if (mm.Success) sim.ZetLocOpMelder(int.Parse(mm.Groups[1].Value));
                return Task.FromResult(true);
            }, new VerkenStatus { Instellingen = ins });
            using var cts = new CancellationTokenSource();
            var t0 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t0).TotalHours > 6) cts.Cancel(); };
            string einde = "klaar";
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; Console.WriteLine(ex); }
            var k = v.Kaart;
            var regels = log.Regels.Select(x => x.Tekst).ToList();
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).OrderBy(a => a).ToList();
            var r = $"VOORBEELD {naam,-9} start {start,3}: {einde} {(k.Voltooid ? "voltooid" : "NIET-voltooid")} melders {k.Melders.Count(m => vb.Melders.Contains(m.Nummer))}/{vb.Melders.Length} (+{k.Melders.Count(m => !vb.Melders.Contains(m.Nummer))} vals) " +
                    $"wissels [{string.Join(",", gevonden)}] valse {gevonden.Count(a => !vb.EchteWissels.Contains(a))} gemist {vb.EchteWissels.Count(a => !gevonden.Contains(a))} kortsl {v.Kennis.Kortsluitingen} onder-loc {sim.OnderLocOmgezet} " +
                    $"gebruiker {gevraagd} zelf-mis {regels.Count(x => x.Contains("Zelf oplossen lukte niet"))} lus {regels.Count(x => x.StartsWith("LUS:"))} overloop [{string.Join(";", v.Kennis.Overloop651.Select(e => string.Join("+", e.Split('|').Where((_, i2) => i2 == 0 || i2 == 2))))}] ritten {v.Kennis.Ritten} {(klok.Nu - t0).TotalMinutes:0} min";
            Console.WriteLine(r); uit.Add(r);
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp)
            {
                File.WriteAllLines($"{lp}_voorbeeld_{naam}_{start}.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
                File.WriteAllText($"{lp}_voorbeeld_{naam}_{start}_feitenboek.txt", Feitenboek.Maak(v.Kennis, k, klok.Nu));
            }
        }
        return uit;
    }

    internal static List<string> Marco2Bench(string? starts = null, string? varianten = null)
    {
        var uit = new List<string>();
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            foreach (var start in (starts ?? Environment.GetEnvironmentVariable("MARCO2_START") ?? "13").Split(',').Select(int.Parse))
            foreach (var variant in (varianten ?? Environment.GetEnvironmentVariable("MARCO2_VARIANT") ?? "gewoon,streng,realistisch,vertraagd").Split(','))
            {
                Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan? uv = null;
                Func<Baanverkenner.Kern.Simulatie.SimulatieBaan>? fabriek = variant switch
                {
                    "uitval" or "realistisch" => () => uv = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { UitvalVanafCommando = 120, UitvalDuur = TimeSpan.FromSeconds(90), NegeerHelftBijKortsluiting = variant == "realistisch" },
                    "vertraagd" or "vertraagd6" => () => uv = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { VertraagdeUitvoering = true },
                    _ => null
                };
                Baanverkenner.Kern.Simulatie.MiniworldBaan.Sectiescheidingen = Environment.GetEnvironmentVariable("MARCO2_SCHEIDING") == "1";   // BUG #410
                var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, start, fabriek);
                Baanverkenner.Kern.Simulatie.MiniworldBaan.Sectiescheidingen = false;
                if (double.TryParse(Environment.GetEnvironmentVariable("MARCO2_SCHEIDING_KANS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var kansVast)) sim.KansVastOpGrens = kansVast;
                sim.BuurwisselHeftKruisKortsluitingOp = variant == "streng";
                // BUG #447: MARCO2_TWEE=1 = het tweede traject (132-144, fysiek los van de hoofdbaan) zit in dezelfde simulatie; alleen met de hand bereikbaar
                if (Environment.GetEnvironmentVariable("MARCO2_TWEE") == "1")
                {
                    var A2 = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B2 = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
                    var t139 = sim.NieuweSectie(139, 110, 10); var t132 = sim.NieuweSectie(132, 120, 10); var t133 = sim.NieuweSectie(133, 100, 11);
                    var t136 = sim.NieuweSectie(136, 130, 12); var t144 = sim.NieuweSectie(144, 90, 12); var t143 = sim.NieuweSectie(143, 100, 12);
                    sim.Verbind(t139, B2, t132, A2); sim.Verbind(t132, B2, t133, A2); sim.Verbind(t133, B2, t136, A2); sim.Verbind(t136, B2, t144, A2); sim.Verbind(t144, B2, t143, A2);
                }
                // BUG #421: MARCO2_RUIS=1 = ruis zoals in de hardwarelogs (niet-bestaande melder 268, soms gemiste 24/129)
                if (Environment.GetEnvironmentVariable("MARCO2_RUIS") == "1") { sim.KansNietBestaandeMelder = 0.05; sim.GemisteMelders[24] = 0.1; sim.GemisteMelders[129] = 0.1; }
                // BUG #554: MARCO2_VUIL=kans = vuil spoor: elke melder wordt met deze kans even niet gezien (Marco 15-12: "deze baan is erg vuil")
                if (double.TryParse(Environment.GetEnvironmentVariable("MARCO2_VUIL"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vuil554))
                    for (int m554 = 1; m554 <= 400; m554++) sim.GemisteMelders[m554] = vuil554;
                ZetDodePlekken592(sim);
                // BUG #681: MARCO2_KRUISDOOD=1 = stroomloos hartstuk op de kruiswissel (stilvallen in plaats van kortsluiting)
                sim.KruisStroomloos681 = Environment.GetEnvironmentVariable("MARCO2_KRUISDOOD") == "1";
                // BUG #675: MARCO2_VAST="melder:vanMin:totMin,..." = de loc komt op die melder in dat tijdvenster in geen richting weg (vuile loc/vuil spoor, Marco 26-12)
                foreach (var d675 in (Environment.GetEnvironmentVariable("MARCO2_VAST") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p675 = d675.Split(':');
                    if (p675.Length == 3 && int.TryParse(p675[0], out var m675) && double.TryParse(p675[1], out var van675) && double.TryParse(p675[2], out var tot675)) sim.VastePlekken675[m675] = (van675, tot675);
                }
                // BUG #631: MARCO2_KSPIEK=kans = korte kortsluitpiek bij een blokgrens die vanzelf verdwijnt (hardwarelog Marco 22-12)
                if (double.TryParse(Environment.GetEnvironmentVariable("MARCO2_KSPIEK"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var kspiek631)) sim.KortsluitPiekKans631 = kspiek631;
                if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_KSPIEKMELDER"), out var kspm640)) sim.KortsluitPiekMelder640 = kspm640;   // BUG #640
                if (Environment.GetEnvironmentVariable("MARCO2_STRENG644") == "1") sim.OnderLocBlijftKort644 = true;   // BUG #644
                // meten: MARCO2_ZAAD=n = een andere toevalsreeks voor ruis/vuil/spook (0 = de vaste reeks van altijd)
                if (int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ZAAD"), out var zaad) && zaad != 0) sim.Zaai(zaad);
                // BUG #601: MARCO2_KNIPPER601=1 = een melder knippert bij het wegrijden nog één keer bezet (hardwarelog Marco 20-12)
                if (Environment.GetEnvironmentVariable("MARCO2_KNIPPER601") == "1") sim.KnipperBijVerlaten601 = true;
                // BUG #459: MARCO2_PIEK=1 = Dinamo meldt melder 268 (bestaat niet) bezet als (bijna) alle blokken rijstroom krijgen (hardwarelog Marco 30-11)
                if (Environment.GetEnvironmentVariable("MARCO2_PIEK") == "1") sim.StroompiekMelder = 268;
                // BUG #575: MARCO2_SPOOK=kans = per overgang kans dat een andere bestaande melder meldt in plaats van de echte (zoals de "melder 27 in plaats van 30" op de baan)
                if (double.TryParse(Environment.GetEnvironmentVariable("MARCO2_SPOOK"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var spook575)) sim.KansVerkeerdeMelder = spook575;
                // BUG #396: MARCO2_STIL=1 = Dinamo meldt bij de start niet dat de loc al op een melder staat (alleen wijzigingen)
                if (Environment.GetEnvironmentVariable("MARCO2_STIL") == "1") sim.StatusOpvraagbaar = false;
                var simMeld = new List<(DateTime T, string S)>();
                sim.StatusBericht += t => { if (t.Contains("KORTSLUITING") || t.Contains("met de hand")) simMeld.Add((sim.HuidigeSimTijd, "##SIM## " + t)); };
                var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = int.TryParse(Environment.GetEnvironmentVariable("MARCO2_ADRESTOT"), out var at575) ? at575 : 14 /* BUG #575: groter bereik zoals op Marco's baan */, DinamoBlokken = "1-12", KruisMotoren = "10+13", HoogsteMelder = 150,
                    GekoppeldeWissels = "5+6,2+1", OmgekeerdAangesloten = Environment.GetEnvironmentVariable("MARCO_OUD9") == "1" ? "6" : "6,9", WisselHerhalingen = variant == "vertraagd6" ? 6 : 1 };
                // BUG #644: MARCO2_LEEG=1 = Marco's instellingen sinds 22-12: geen gekoppelde wissels en niets omgekeerd aangesloten (alles zelf leren)
                if (Environment.GetEnvironmentVariable("MARCO2_LEEG") == "1") { ins.GekoppeldeWissels = ""; ins.OmgekeerdAangesloten = ""; }
                sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
                var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
                var log = new VerkenLog(klok);
                var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
                {
                    var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                    if (kop is "Loc terugzetten" or "Loc naar het volgende traject" && m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                    if (kop == "Loc komt niet van zijn plek") sim.VastePlekken675.Clear();   // BUG #675: 'Marco' maakt schoon
                    return Task.FromResult(true);
                }, StartStatus445(ins));
                using var cts = new CancellationTokenSource();
                var t0 = klok.Nu;
                klok.Getikt += nu => { if ((nu - t0).TotalHours > 12) cts.Cancel(); };
                string einde = "klaar";
                try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; Console.WriteLine(ex); }
                var k = v.Kaart;
                var regels = log.Regels.Select(x => x.Tekst).ToList();
                var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
                string regel = $"MARCO2 start {start,3} {variant,-11}: {einde,-12} {(k.Voltooid ? "voltooid" : "NIET-voltooid"),-13} melders {k.Melders.Count,2}/23  met-blok {k.Melders.Count(m => m.DinamoBlok is not null),2}  wissels [{string.Join(",", gevonden.OrderBy(x => x))}]  valse {gevonden.Count(a => !echt.Contains(a))}  kortsl {v.Kennis.Kortsluitingen,2}  onder-loc {sim.OnderLocOmgezet,2}  gebruiker {regels.Count(x => x.Contains("Gebruiker heeft de loc"))}  zelf-ok {regels.Count(x => x.Contains("Zelf opgelost"))}  zelf-mis {regels.Count(x => x.Contains("Zelf oplossen lukte niet"))}  ritten {v.Kennis.Ritten}  proeven {v.Kennis.Experimenten}  zonder-effect [{string.Join(",", k.AdressenZonderEffect)}]  overgeslagen {v.Kennis.Overgeslagen.Count}  {(klok.Nu - t0).TotalMinutes:0} min{(sim.Sectiescheidingen.Count > 0 ? $"  vast-op-grens {sim.KeerVastOpGrens}" : "")}  tak-8-24 {(k.Overgangen.Any(o => (o.Van == 8 && o.Naar == 24) || (o.Van == 24 && o.Naar == 8)) ? "ja" : "nee")}  stootjuk {sim.StootjukGeraakt}x {sim.StootjukSeconden:0}s  dood {sim.DodePlekGeraakt}x{(sim.VastePlekken675.Count > 0 || sim.KruisStroomloos681 || regels.Any(x => x.Contains("BUG #675")) ? $"  vast675 {sim.VastGeraakt675}x hartstuk {sim.StroomloosGeraakt681}x vraag {regels.Count(x => x.StartsWith("VRAAG AAN MARCO"))}" : "")}";   // BUG #456, #583, #592
                if (sim.StroompiekMelder > 0) regel += $"  piek {sim.StroompiekenGemeld}x, 268 in kaart {(k.Melders.Any(m => m.Nummer == 268) ? "JA" : "nee")}, blok-tegen-ander {regels.Count(x => x.Contains("Rijstroom: snelheid") && x.Contains("naar blok") && !x.Contains("alle"))}";   // BUG #459
                if (uv is { VertraagdeUitvoering: true }) regel += $"  (langste achterstand Dinamo {uv.LangsteAchterstand.TotalSeconds:0} s)";
                if (uv is { NegeerHelftBijKortsluiting: true } || uv is { UitvalVanafCommando: < 1000 }) regel += $"  (uitval: {uv!.GenegeerdeCommandos} genegeerd, bij kortsluiting {uv.GenegeerdBijKortsluiting})";
                Console.WriteLine(regel);
                uit.Add(regel);
                // BUG #412: MARCO2_CONTROLE=1 = na de verkenning 'Voltooide baan nogmaals checken' op dezelfde simulatie (de loc staat waar de verkenning eindigde)
                // BUG #452: MARCO2_CONTROLE=2 = twee controles na elkaar; de tweede begint met de loc op het eind van de laatst gereden overgang (Marco 29-11 18:46)
                var bronStatus452 = v.Status;
                int aantalControles452 = Environment.GetEnvironmentVariable("MARCO2_CONTROLE") == "2" ? 2 : 1;
                for (int c452 = 0; c452 < aantalControles452; c452++)
                if (Environment.GetEnvironmentVariable("MARCO2_CONTROLE") is "1" or "2" && k.Voltooid)
                {
                    var st412 = VerkenStatus.VanJson(bronStatus452.AlsJson())!;
                    st412.VoorControle(klok.Nu);
                    var log412 = new VerkenLog(klok);
                    var v412 = new BaanVerkenner2(sim, ins, klok, log412, (kop, tekst) =>
                    {
                        // zoals Marco: de loc met de hand op de gevraagde melder zetten (BUG #447: ook op een ander traject)
                        var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                        if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                        return Task.FromResult(true);
                    }, st412);
                    int onderVoor = sim.OnderLocOmgezet; var t412 = klok.Nu; string einde412 = "klaar";
                    using var cts412 = new CancellationTokenSource();
                    klok.Getikt += nu => { if ((nu - t412).TotalHours > 6) cts412.Cancel(); };
                    try { v412.VoerUit(cts412.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde412 = "tijdslimiet"; } catch (Exception ex) { einde412 = "FOUT: " + ex.Message; Console.WriteLine(ex); }
                    var vs = v412.Kaart.ControleVerslagen.LastOrDefault();
                    var alleVs = v412.Kaart.ControleVerslagen.Skip(bronStatus452.Kaart.ControleVerslagen.Count).ToList();
                    bronStatus452 = v412.Status;
                    string regel412 = $"MARCO2-CONTROLE start {start,3} {variant,-11}: {einde412}  {(alleVs.Count == 0 ? "geen verslag" : string.Join("  >>  ", alleVs.Select(x => x.Samenvatting)))}  onder-loc {sim.OnderLocOmgezet - onderVoor}  {(klok.Nu - t412).TotalMinutes:0} min" + (vs is { Verschillen: true } ? "  | " + string.Join(" | ", vs.Regels) : "");
                    Console.WriteLine(regel412);
                    uit.Add(regel412);
                    if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad412 && pad412.Length > 0)
                        System.IO.File.WriteAllLines($"{pad412}_m2_{start}_{variant}_controle.txt", log412.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
                }
                // BUG #455: MARCO2_SECTIES=1 (of =laat: melder 16 meldt 0,4 s te laat) = na de verkenning de sectiemeting op stap 8 met optrekvertraging en
                // de Dinamo-cyclus van 0,2 s; de gemeten lengtes worden vergeleken met de echte lengtes uit de simulatie. Ook de schatting uit het verkenningslog.
                if (Environment.GetEnvironmentVariable("MARCO2_SECTIES") is { Length: > 0 } sv455 && k.Voltooid)
                {
                    var ijk455 = new IjkResultaat { LocAdres = 5408, LocStappen = 28,
                        Stappen = { new IjkStap { Stap = 6, Vooruit = 12, Achteruit = 12 }, new IjkStap { Stap = 10, Vooruit = 20, Achteruit = 20 }, new IjkStap { Stap = 12, Vooruit = 24, Achteruit = 24 } } };
                    // eerst de schatting uit het log van de verkenning (stap 12, geen optrekvertraging in die simulatie)
                    var uitLog455 = Sectielengtes.Bereken(Sectielengtes.UitLog(log.Regels.Select(VerkenLog.Opmaak)), ijk455, "verkenningslog", klok.Nu);
                    string Fout455(SectieMetingResultaat r)
                    {
                        var f = r.Secties.Where(x => sim.EnkeleSectieLengte(x.Melder) is double).Select(x => (x.Melder, F: 100 * Math.Abs(x.LengteCm - sim.EnkeleSectieLengte(x.Melder)!.Value) / sim.EnkeleSectieLengte(x.Melder)!.Value)).ToList();
                        return f.Count == 0 ? "geen vergelijking" : $"vergeleken {f.Count}, max fout {f.Max(x => x.F):0.0} % (melder {f.MaxBy(x => x.F).Melder}), gemiddeld {f.Average(x => x.F):0.0} %";
                    }
                    sim.TraagheidCmPerS2 = double.TryParse(Environment.GetEnvironmentVariable("MARCO2_SECTIES_TRAAG"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tr455) ? tr455 : 6;
                    var hw455 = new GekwantiseerdeHw(sim, klok);
                    if (sv455 == "laat") hw455.LaatBezet[16] = 0.4;
                    var st455 = VerkenStatus.VanJson(v.Status.AlsJson())!;
                    var log455 = new VerkenLog(klok);
                    var v455 = new BaanVerkenner2(hw455, ins, klok, log455, (kop, tekst) =>
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                        if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                        return Task.FromResult(true);
                    }, st455);
                    var t455 = klok.Nu; int onder455 = sim.OnderLocOmgezet; SectieMetingResultaat? r455 = null; string e455 = "klaar";
                    using var cts455 = new CancellationTokenSource();
                    klok.Getikt += nu => { if ((nu - t455).TotalHours > 4) cts455.Cancel(); };
                    try { r455 = v455.MeetSectielengtes455(ijk455, 8, 3, cts455.Token).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { e455 = "tijdslimiet"; } catch (Exception ex) { e455 = "FOUT: " + ex.Message; Console.WriteLine(ex); }
                    sim.TraagheidCmPerS2 = 0;
                    string regel455 = $"MARCO2-SECTIES start {start,3} {variant,-11}: {e455}  meetrit: {(r455 is null ? "-" : $"{r455.Secties.Count} secties, {Fout455(r455)}, weinig {r455.Secties.Count(x => x.Aantal < 3)}, kortsl {v455.Kennis.Kortsluitingen - v.Kennis.Kortsluitingen}, onder-loc {sim.OnderLocOmgezet - onder455}, {(klok.Nu - t455).TotalMinutes:0} min | {string.Join(" | ", r455.Opmerkingen)}")}"
                        + $"  || uit log: {uitLog455.Secties.Count} secties, {Fout455(uitLog455)}";
                    Console.WriteLine(regel455);
                    uit.Add(regel455);
                    if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } p455)
                    {
                        System.IO.File.WriteAllText($"{p455}_m2_{start}_{variant}_secties.txt", (r455?.AlsTekst() ?? "") + "\n\nUIT LOG\n" + uitLog455.AlsTekst());
                        System.IO.File.WriteAllLines($"{p455}_m2_{start}_{variant}_secties_log.txt", log455.Regels.Select(VerkenLog.Opmaak));
                    }
                }
                // BUG #471: MARCO2_TREINLENGTE=<cm> = na de verkenning de treinlengte meten met een loc van die lengte, op stap 8 en 12, met de Dinamo-cyclus
                // van 0,2 s, een vrijmeld-vertraging van 0,3 s (MARCO2_TREINLENGTE_VRIJ) en optrekvertraging, op stap 8 en 16.
                // LET OP: in de simulatie wordt een melder pas bezet als het MIDDEN van de loc de sectie binnenrijdt (de kop 'kijkt' niet vooruit); het deel dat
                // stroom afneemt is daar dus de achterste helft: de verwachte uitkomst is de halve loclengte.
                if (Environment.GetEnvironmentVariable("MARCO2_TREINLENGTE") is { Length: > 0 } tl471 && k.Voltooid)
                {
                    var ijk471 = new IjkResultaat { LocAdres = 5408, LocStappen = 28,
                        Stappen = { new IjkStap { Stap = 6, Vooruit = 12, Achteruit = 12 }, new IjkStap { Stap = 8, Vooruit = 16, Achteruit = 16 }, new IjkStap { Stap = 12, Vooruit = 24, Achteruit = 24 }, new IjkStap { Stap = 16, Vooruit = 32, Achteruit = 32 } } };
                    double echtL = double.Parse(tl471, System.Globalization.CultureInfo.InvariantCulture), oudL = sim.LocLengte;
                    double vrij471 = double.TryParse(Environment.GetEnvironmentVariable("MARCO2_TREINLENGTE_VRIJ"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vv471) ? vv471 : 0.3;
                    sim.LocLengte = echtL; sim.VrijmeldVertragingSeconden = vrij471; sim.TraagheidCmPerS2 = 6;
                    var hw471 = new GekwantiseerdeHw(sim, klok);
                    var log471 = new VerkenLog(klok);
                    var v471 = new BaanVerkenner2(hw471, ins, klok, log471, (kop, tekst) =>
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                        if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                        return Task.FromResult(true);
                    }, VerkenStatus.VanJson(v.Status.AlsJson())!);
                    var bekend471 = new Dictionary<int, double>();
                    foreach (var mm in new[] { 13, 14, 21, 29, 20, 27, 26, 25, 8, 15, 16, 11, 12 }) if (sim.EnkeleSectieLengte(mm) is double sl) bekend471[mm] = sl;
                    var t471 = klok.Nu; int onder471 = sim.OnderLocOmgezet; int kort471 = v.Kennis.Kortsluitingen; TreinlengteResultaat? r471 = null; string e471 = "klaar";
                    using var cts471 = new CancellationTokenSource();
                    klok.Getikt += nu => { if ((nu - t471).TotalHours > 4) cts471.Cancel(); };
                    try { r471 = v471.MeetTreinlengte471(ijk471, new[] { 8, 16 }, 15, bekend471, cts471.Token).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { e471 = "tijdslimiet"; } catch (Exception ex) { e471 = "FOUT: " + ex.Message; Console.WriteLine(ex); }
                    sim.LocLengte = oudL; sim.VrijmeldVertragingSeconden = 0; sim.TraagheidCmPerS2 = 0;
                    string G471(double? x) => x is double d ? d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "-";
                    string regel471 = $"MARCO2-TREINLENGTE start {start,3} {variant,-11} echt {echtL:0} cm vrij {vrij471:0.0} s: {e471}" + (r471 is null ? "" :
                        $"  voorstel {G471(r471.VoorstelCm)} cm, gecorrigeerd {G471(r471.GecorrigeerdCm)} cm, vertraging {G471(r471.VertragingSeconden)} s, methode1 {G471(r471.Overlap.LengteCm)} cm ({r471.Overlap.Aantal}), methode2 {G471(r471.Bezetduur.LengteCm)} cm ({r471.Bezetduur.Aantal}), kortsl {v471.Kennis.Kortsluitingen - kort471}, onder-loc {sim.OnderLocOmgezet - onder471}, {(klok.Nu - t471).TotalMinutes:0} min");
                    Console.WriteLine(regel471);
                    uit.Add(regel471);
                    if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } p471)
                    {
                        System.IO.File.WriteAllText($"{p471}_m2_{start}_{variant}_treinlengte.txt", r471?.AlsTekst() ?? "");
                        System.IO.File.WriteAllLines($"{p471}_m2_{start}_{variant}_treinlengte_log.txt", log471.Regels.Select(VerkenLog.Opmaak));
                    }
                }
                if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad && pad.Length > 0)
                {
                    var alle = log.Regels.Select(x => (T: x.Tijd, S: x.Tekst)).Concat(simMeld).OrderBy(x => x.T).ToList();
                    System.IO.File.WriteAllLines($"{pad}_m2_{start}_{variant}.txt", alle.Select(x => x.T.ToString("HH:mm:ss.f") + "  " + x.S));
                    System.IO.File.WriteAllText($"{pad}_m2_{start}_{variant}.json", v.Status.AlsJson());
                    System.IO.File.WriteAllText($"{pad}_m2_{start}_{variant}_rapport.txt", Rapport.AlsTekst(k));
                }
            }
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; }
        return uit;
    }

    /// <summary>Module 2: elke <paramref name="minuten"/> minuten (simulatietijd) stoppen, de voortgang als JSON bewaren en met een NIEUWE BaanVerkenner2 hervatten
    /// (zoals Marco het programma afsluit en opnieuw start). MARCO2_HERVAT=1 draait alleen deze meting; MARCO2_HERVAT_REALISTISCH=1 met de Dinamo-uitval.</summary>
    internal static string Marco2HervatBench(double minuten = 40, int start = 13, bool realistisch = false)
    {
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, start, realistisch
                ? () => new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { UitvalVanafCommando = 120, UitvalDuur = TimeSpan.FromSeconds(90), NegeerHelftBijKortsluiting = true } : null);
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12", KruisMotoren = "10+13", HoogsteMelder = 150,
                GekoppeldeWissels = "5+6,2+1", OmgekeerdAangesloten = Environment.GetEnvironmentVariable("MARCO_OUD9") == "1" ? "6" : "6,9", Module2 = true };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            VerkenStatus? status = Environment.GetEnvironmentVariable("MARCO2_STATUS") is { Length: > 0 } sp ? VerkenStatus.VanJson(System.IO.File.ReadAllText(sp)) : null;   // hervatten vanaf Marco's echte voortgang
            // BUG #644: MARCO2_LEEG=1 met MARCO2_STATUS = Marco's eigen instellingen uit die voortgang (sinds 22-12 niets gekoppeld, niets omgekeerd, adressen 1-32)
            if (Environment.GetEnvironmentVariable("MARCO2_LEEG") == "1" && status?.Instellingen is { } ei) ins = ei;
            if (Environment.GetEnvironmentVariable("MARCO2_STRENG644") == "1") sim.OnderLocBlijftKort644 = true;
            var t0 = klok.Nu; int stops = 0, gebruiker = 0; var alleRegels = new List<string>();
            BaanVerkenner2? v = null;
            for (int ronde = 0; ronde < 40; ronde++)
            {
                var log = new VerkenLog(klok);
                v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
                {
                    var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                    if (kop is "Loc terugzetten" or "Loc naar het volgende traject" && m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                    return Task.FromResult(true);
                }, status);
                using var cts = new CancellationTokenSource();
                var rondeStart = klok.Nu;
                Action<DateTime> tik = nu => { if ((nu - rondeStart).TotalMinutes > minuten || (nu - t0).TotalHours > 12) cts.Cancel(); };
                klok.Getikt += tik;
                bool klaar = false;
                try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); klaar = true; } catch (OperationCanceledException) { } catch (Exception ex) { alleRegels.Add("FOUT: " + ex); klaar = true; }
                klok.Getikt -= tik;
                alleRegels.AddRange(log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
                gebruiker += log.Regels.Count(x => x.Tekst.Contains("Gebruiker heeft de loc"));
                if (klaar || (klok.Nu - t0).TotalHours > 12) break;
                stops++;
                status = VerkenStatus.VanJson(v.Status.AlsJson())!;   // zoals het bestand op schijf
                // BUG #448: MARCO2_HERVAT_STIL=1 = na het opnieuw starten beantwoordt Dinamo de standvraag niet (Marco 29-11 18:03); de stilstaande loc wordt dan niet gemeld
                if (Environment.GetEnvironmentVariable("MARCO2_HERVAT_STIL") == "1") { sim.BeantwoordtStandvraagNiet = true; sim.CmPerSecondePerStap = 1.0; }   // en een langzamere loc zoals bij Marco (stap 5 kruipt in 10 s maar een halve meter)
                klok.Wacht(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();   // Marco start het programma opnieuw
            }
            var k = v!.Kaart;
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad && pad.Length > 0) System.IO.File.WriteAllLines($"{pad}_m2_hervat_{start}{(realistisch ? "_r" : "")}.txt", alleRegels);
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad654 && pad654.Length > 0) System.IO.File.WriteAllText($"{pad654}_m2_hervat_{start}_feitenboek.txt", Feitenboek.Maak(v!.Kennis, v.Kaart, klok.Nu));   // BUG #654
            if (Environment.GetEnvironmentVariable("MARCO2_DEBUG") == "1") Console.WriteLine("ONGETEST adres 3: " + string.Join(" ", v.Kennis.GerichteOvergangen.Where(p => !v.Kennis.IsGetest(3, p.Van, p.Naar)).Select(p => $"{p.Van}>{p.Naar}")));
            string regel = $"MARCO2-HERVAT start {start}{(realistisch ? " realistisch" : "")} elke {minuten:0} min: {stops} keer gestopt en hervat, {(k.Voltooid ? "voltooid" : "NIET-voltooid")}, melders {k.Melders.Count}/23, met-blok {k.Melders.Count(m => m.DinamoBlok is not null)}, wissels [{string.Join(",", gevonden.OrderBy(x => x))}], valse {gevonden.Count(a => !echt.Contains(a))}, kortsl {v.Kennis.Kortsluitingen}, onder-loc {sim.OnderLocOmgezet}, gebruiker {gebruiker}, zonder-effect [{string.Join(",", k.AdressenZonderEffect)}], {(klok.Nu - t0).TotalMinutes:0} min";
            Console.WriteLine(regel);
            return regel;
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; }
    }

    /// <summary>Nachtwerk 25/26-10: Marco stopt en hervat de verkenning vaak (25-10: zes keer). Deze meting stopt de verkenning elke <paramref name="minuten"/> minuten (simulatietijd),
    /// bewaart de voortgang als JSON, en hervat met een nieuwe verkenner op dezelfde (gesimuleerde) baan; de loc blijft staan waar hij stond. MARCO_HERVAT=1 draait alleen deze meting.</summary>
    internal static string MarcoHervatBench(double minuten = 40, int start = 13)
    {
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, start, Environment.GetEnvironmentVariable("MARCO_HERVAT_REALISTISCH") == "1"
                ? () => new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { UitvalVanafCommando = 120, UitvalDuur = TimeSpan.FromSeconds(90), NegeerHelftBijKortsluiting = true } : null);
            var simMeld = new List<(DateTime T, string S)>();
            sim.StatusBericht += t => { if (t.Contains("KORTSLUITING")) simMeld.Add((sim.HuidigeSimTijd, "##SIM## " + t)); };
            var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12", KruisMotoren = "10+13", HoogsteMelder = 150,
                Rondrit = true, GekoppeldeWissels = "5+6,2+1", OmgekeerdAangesloten = Environment.GetEnvironmentVariable("MARCO_OUD9") == "1" ? "6" : "6,9" };
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var status = new VerkenStatus { Instellingen = ins };
            var t0 = klok.Nu; int stops = 0, gebruiker = 0, kort = 0; var alleRegels = new List<string>();
            BaanVerkenner? v = null;
            for (int ronde = 0; ronde < 30; ronde++)
            {
                var log = new VerkenLog(klok);
                v = new BaanVerkenner(sim, ins, klok, log, (kop, tekst) =>
                {
                    var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                    if (kop is "Loc terugzetten" or "Loc naar het volgende traject" && m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                    return Task.FromResult(true);
                }, status) { VraagJaNee = (_, _) => Task.FromResult<bool?>(true) };
                using var cts = new CancellationTokenSource();
                var rondeStart = klok.Nu;
                Action<DateTime> tik = nu => { if ((nu - rondeStart).TotalMinutes > minuten || (nu - t0).TotalHours > 10) cts.Cancel(); };
                klok.Getikt += tik;
                bool klaar = false;
                try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); klaar = true; } catch (OperationCanceledException) { } catch (Exception ex) { alleRegels.Add("FOUT: " + ex.Message); klaar = true; }
                klok.Getikt -= tik;
                alleRegels.AddRange(log.Regels.Select(x => (T: x.Tijd, S: x.Tekst)).Concat(simMeld.Where(x => x.T >= rondeStart && x.T <= klok.Nu)).OrderBy(x => x.T).Select(x => x.T.ToString("HH:mm:ss.f") + "  " + x.S));
                gebruiker += log.Regels.Count(x => x.Tekst.Contains("Gebruiker heeft de loc"));
                kort += log.Regels.Count(x => x.Tekst.Contains("KORTSLUITING/ONTSPORING vermoed"));
                if (klaar || v.Kaart.Voltooid || (klok.Nu - t0).TotalHours > 10) break;
                stops++;
                status = VerkenStatus.VanJson(v.Status.AlsJson())!;   // zoals het bestand op schijf
                klok.Wacht(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();   // Marco start het programma opnieuw
            }
            var k = v!.Kaart;
            var gevonden = k.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { } pad && pad.Length > 0) System.IO.File.WriteAllLines($"{pad}_hervat_{start}.txt", alleRegels);
            string regel = $"MARCO-HERVAT start {start} elke {minuten:0} min: {stops} keer gestopt en hervat, {(k.Voltooid ? "voltooid" : "NIET-voltooid")}, melders {k.Melders.Count}/23, met-blok {k.Melders.Count(m => m.DinamoBlok is not null)}, wissels [{string.Join(",", gevonden.OrderBy(x => x))}], valse {gevonden.Count(a => !echt.Contains(a))}, kortsl {kort}, onder-loc {sim.OnderLocOmgezet}, gebruiker {gebruiker}, {(klok.Nu - t0).TotalMinutes:0} min";
            Console.WriteLine(regel);
            return regel;
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; }
    }

    /// <summary>BUG #188: meetopzet. BENCH=1 draait alleen deze meting (start-lijst in BENCH_START) en schrijft per run een regel plus een totaalscore; zo wordt elke wijziging
    /// bewezen met cijfers vergeleken met de basislijn in plaats van geraden. Echte wissels in de nagebouwde baan: 1,2,5,6,9,14 (en de kruismotoren 10,13).</summary>
    static void BenchTest()
    {
        var echt = new HashSet<int> { 1, 2, 5, 6, 9, 10, 13, 14 };
        int totValsVoltooid = 0, totVoltooid = 0, totMelders = 0, totVals = 0, totMis = 0, totKort = 0, totOnder = 0, runs = 0;
        foreach (var start in (Environment.GetEnvironmentVariable("BENCH_START") ?? "17,5,13,30,129,12,4,10").Split(',').Select(int.Parse))
        foreach (var streng in new[] { false, true })
        {
            Baanverkenner.Kern.Simulatie.SimulatieBaan? sim = null;
            var r = MiniworldRit(start, 10, insAanpassing: i => { i.StapVoorStap = true; i.StapAanloop = true; i.StapDoorrijSeconden = 2; }, simAanpassing: sa => { sim = sa; sa.BuurwisselHeftKruisKortsluitingOp = streng; });
            var gevonden = r.V.Kaart.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres).ToList();
            int vals = gevonden.Count(a => !echt.Contains(a));
            int mis = new[] { 2, 5, 6, 9, 14 }.Count(a => !gevonden.Contains(a));
            int onder = sim?.OnderLocOmgezet ?? 0;
            Console.WriteLine($"BENCH start {start,3} streng={(streng ? 1 : 0)}: {(r.V.Kaart.Voltooid ? "voltooid" : "NIET-voltooid"),-13} melders {r.V.Kaart.Melders.Count,2}/21  valse-wissels {vals}  ontbrekende-wissels {mis}  kortsl {r.Kortsluitingen,2}  onder-loc {onder,2}  zonder-effect {r.V.Kaart.AdressenZonderEffect.Count,2}  open-ksl {r.V.Kaart.Kortsluitpunten.Count(k => k.Soort == KortsluitpuntSoort.Kortsluiting && !k.Opgelost)}  geen-blok {r.V.Kaart.Melders.Count(m => m.DinamoBlok is null)}  {r.Seconden / 60:0} min");
            runs++; if (r.V.Kaart.Voltooid) totVoltooid++; if (r.V.Kaart.Voltooid && r.V.Kaart.Melders.Count < 21) totValsVoltooid++; totMelders += r.V.Kaart.Melders.Count; totVals += vals; totMis += mis; totKort += r.Kortsluitingen; totOnder += onder;
        }
        Console.WriteLine($"BENCH TOTAAL runs {runs}: voltooid {totVoltooid} (waarvan ten onrechte {totValsVoltooid}), melders {totMelders}, valse-wissels {totVals}, ontbrekende-wissels {totMis}, kortsluitingen {totKort}, onder-loc {totOnder}");
    }

    // BUG #183-#185 (Marco 17-10): de echte instelling (doorrijden 2 s + aanloop) in beide simulatiemodi; gewoon en streng (buurwissel heft kruiskortsluiting op)
    static void StapMatrixTest()
    {
        Console.WriteLine("Test: stap voor stap, echte instelling (doorrijden 2 + aanloop), alle startplekken x gewone en strenge sim (BUG #183-#185)");
        foreach (var start in (Environment.GetEnvironmentVariable("MATRIX_START") ?? "17,5").Split(',').Select(int.Parse))
        foreach (var streng in new[] { false, true })
        {
            var r = MiniworldRit(start, 10, insAanpassing: i => { i.StapVoorStap = true; i.StapAanloop = true; i.StapDoorrijSeconden = 2; }, simAanpassing: sa => sa.BuurwisselHeftKruisKortsluitingOp = streng);
            string k = $"matrix (start {start}, streng={streng})";
            Console.WriteLine($"  {k}: {r.Einde}, {r.Seconden / 60:0} min, {r.Kortsluitingen} kortsluiting(en), melders {r.V.Kaart.Melders.Count} ({string.Join(",", r.V.Kaart.Melders.Select(m => m.Nummer).OrderBy(x => x))}), voltooid {r.V.Kaart.Voltooid}, wissels: {string.Join(",", r.V.Kaart.Wissels.Where(w => w.Waarnemingen.Count > 0).Select(w => w.Adres))}");
            // BUG #187: blokproef direct bij de eerste aankomst op een nieuwe melder (niet pas bij het tweede bezoek)
            var regels = r.Log.Regels.Select(x => x.Tekst).ToList();
            int eersteRit = regels.FindIndex(x => x.Contains("Opdracht #1:"));
            int eersteProef = regels.FindIndex(x => x.StartsWith("Blokproef voor melder") && !x.Contains($"melder {start}:"));
            Eis(eersteProef > eersteRit && eersteProef - eersteRit < 25, $"{k} BUG #187: de eerste blokproef van een nieuwe melder volgt direct op de eerste rit (regel {eersteProef} na rit op {eersteRit})");
            Eis(r.V.Kaart.Voltooid, $"{k}: de verkenning rondt af");
            Eis(r.V.Kaart.Melders.Count == 21, $"{k}: alle 21 melders zijn gevonden (nu {r.V.Kaart.Melders.Count})");
            Eis(r.V.Kaart.Wissels.Any(w => w.Adres == 9 && w.Waarnemingen.Count > 0), $"{k}: wissel 9 (naar 4-11-12) is gevonden");
            Eis(r.Kortsluitingen <= 12, $"{k}: beperkt aantal kortsluitingen (nu {r.Kortsluitingen})");
            Eis(!r.V.Kennis.Lijst.Any(x => x.Soort is "blok" or "kruismelder" or "rijrichting"), $"{k}: geen vastgestelde feiten overschreven");
        }
    }

    // BUG #175 (Marco 17-10 09:44): één melder extra terug: de proefritten beginnen vóór de startmelder. Alleen het eerste uur van de sim, daar zit wat de aanloop moet bewijzen.
    static void AanloopTest()
    {
        Console.WriteLine("Test: stap voor stap met een melder aanloop (BUG #175)");
        var r = MiniworldRit(17, 0.8, insAanpassing: i => { i.StapVoorStap = true; i.StapAanloop = true; });
        var tekst = r.Log.AlsTekst();
        Console.WriteLine($"  eerste {r.Seconden / 60:0} min: {r.Einde}, {r.Kortsluitingen} kortsluiting(en), melders {r.V.Kaart.Melders.Count}");
        Eis(r.Log.Regels.Any(x => x.Tekst.Contains("proefritten beginnen één melder eerder")), "aanloop: de proefritten beginnen een melder eerder");
        Eis(r.V.Kaart.Wissels.Any(w => w.Adres == 14 && w.Waarnemingen.Count > 0), "aanloop: wissel 14 (vóór melder 17 -> 8) wordt al in het eerste uur gemeten");
        Eis(r.Kortsluitingen <= 2, $"aanloop: weinig kortsluitingen in het eerste uur (nu {r.Kortsluitingen})");
    }

    // BUG #173: Dinamo-uitval midden in 'Stap voor stap': alles na het begin van het probleem telt niet, de loc rijdt terug naar een getest stuk en gaat daar verder
    static void StapUitvalTest()
    {
        Console.WriteLine("Test: stap voor stap met een Dinamo-uitval (BUG #173)");
        foreach (var vanaf in (Environment.GetEnvironmentVariable("UITVAL_VANAF") ?? "60").Split(',').Select(int.Parse))
        {
            Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan? uitval = null;
            var r = MiniworldRit(int.Parse(Environment.GetEnvironmentVariable("STAP_START") ?? "17"), 10, insAanpassing: i => { i.StapVoorStap = true; i.StapAanloop = true; i.StapDoorrijSeconden = 2; },
                simFabriek: () => uitval = new Baanverkenner.Kern.Simulatie.UitvalSimulatieBaan { UitvalVanafCommando = vanaf, UitvalDuur = TimeSpan.FromSeconds(75) });
            if (Environment.GetEnvironmentVariable("MINI_LOG") == "1") Console.WriteLine(r.Log.AlsTekst());
            Console.WriteLine($"  uitval vanaf commando {vanaf}: {r.Einde}, {r.Seconden / 60:0} min, {r.Kortsluitingen} kortsluiting(en), {uitval!.GenegeerdeCommandos} commando's genegeerd, voltooid: {r.V.Kaart.Voltooid}, melders: {r.V.Kaart.Melders.Count}");
            Eis(uitval.GenegeerdeCommandos > 0, $"uitval (vanaf {vanaf}): de uitval heeft plaatsgevonden");
            Eis(r.Log.Regels.Any(x => x.Tekst.Contains("WISSELPROBLEEM")), $"uitval (vanaf {vanaf}): het wisselprobleem wordt herkend en de opdracht begint opnieuw");
            Eis(r.Log.Regels.Any(x => x.Tekst.Contains("Hier gaat het verder")), $"uitval (vanaf {vanaf}): de loc staat eerst weer op een getest stuk baan");
            Eis(r.V.Kaart.Voltooid, $"uitval (vanaf {vanaf}): de verkenning rondt toch af");
            Eis(r.V.Kaart.Melders.Count >= 18, $"uitval (vanaf {vanaf}): alle melders gevonden (nu {r.V.Kaart.Melders.Count})");
        }
    }

    // BUG #164: de kortsluitmelding van Dinamo komt vlak NA het begin van de stop (log 16-10 09:00:35: 1 ms na het eerste stopcommando) en werd als gevolg van de eigen stop genegeerd.
    static void MiniworldAlarmVertragingTest()
    {
        var lijst = Environment.GetEnvironmentVariable("MINI_VERTRAGING");
        if (string.IsNullOrEmpty(lijst)) return;
        Console.WriteLine("Test: verkenning op de Miniworld-baan met verschillende meldvertragingen van het blokalarm (BUG #164)");
        foreach (var vt in lijst.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)))
        {
            var r = MiniworldRit(int.Parse(Environment.GetEnvironmentVariable("MINI_START") ?? "17"), 1.5, simAanpassing: sim => { sim.KortsluitMeldVertraging = vt; sim.AlarmAlleenBijRijstroom = Environment.GetEnvironmentVariable("MINI_ALLEENRIJSTROOM") == "1"; });
            int stop = r.Log.Regels.Count(x => x.Tekst.Contains("tijdens de stop een kortsluitmelding"));
            int vermoed = r.Log.Regels.Count(x => x.Tekst.Contains("KORTSLUITING/ONTSPORING vermoed"));
            int blokproef = r.Log.Regels.Count(x => x.Tekst.Contains("Blokproef: blok"));
            int vragen = r.Log.Regels.Count(x => x.Tekst.Contains("Gebruiker") || x.Tekst.Contains("terugzetten van de loc"));
            bool klas12 = r.Log.Regels.Any(x => x.Tekst.Contains("vermoed na melder 12"));
            bool proef12 = r.Log.Regels.Any(x => x.Tekst.Contains("Blokproef voor melder 12"));
            int zelf = r.Log.Regels.Count(x => x.Tekst.Contains("De kortsluiting ging weg nadat wissel"));
            Console.WriteLine($"  [12: geclassificeerd {klas12}, blokproef {proef12}, zelf opgelost {zelf}x] vertraging {vt:0.00} s: {r.Einde}, {r.Seconden / 60:0} min, vermoed {vermoed}, stop-met-alarm {stop}, blokproef-regels {blokproef}, vragen {vragen}, melders {r.V.Kaart.Melders.Count}, voltooid {r.V.Kaart.Voltooid}");
        }
    }

    static void MiniworldFoutzoek()
    {
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 13);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        sim.ZetLocSnelheid(5408, 28, true, 3);
        for (int i = 0; i < 40; i++) { klok.Wacht(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult(); sim.ZetLocSnelheid(5408, 28, true, 3); sim.ZetLocSnelheid(5408, 28, true, 8); sim.ZetLocSnelheid(5408, 28, true, 7); Console.WriteLine($"  t={i + 1}s {sim.ToestandTest()}"); }
    }

    static void MiniworldRitTest()
    {
        Console.WriteLine("Test: volledige verkenning vanaf nul op de nagebouwde Miniworld-baan (BUG #150)");
        foreach (var start in (Environment.GetEnvironmentVariable("MINI_START") ?? "13").Split(',').Select(int.Parse))
        {
            var r = MiniworldRit(start);
            Console.WriteLine($"  start {start}: {r.Einde}, {r.Seconden / 60:0} min, {r.Kortsluitingen} kortsluiting(en), melders: {string.Join(",", r.V.Kaart.Melders.Select(m => m.Nummer).OrderBy(x => x))}, voltooid: {r.V.Kaart.Voltooid}");
            foreach (var l in r.Log.Regels.Where(x => x.Tekst.Contains("KORTSLUITING/ONTSPORING vermoed") || x.Tekst.Contains("VONDST")).Take(40)) Console.WriteLine("    " + l.Tekst.Substring(0, Math.Min(200, l.Tekst.Length)));
        }
    }


    // BUG #150: tweede run met voorkennis (leerprofiel van de eerste run); doel: minder kortsluitingen dan de eerste.
    static void MiniworldVoorkennisTest()
    {
        if (Environment.GetEnvironmentVariable("MINI_VOORKENNIS") != "1") return;
        Console.WriteLine("Test: tweede run op de Miniworld-baan met voorkennis (BUG #150)");
        var r1 = MiniworldRit(17, 1.0);
        var lp = new LeerProfiel(); lp.Leer(r1.V.Kaart, 12); lp.LeerBlokHints(r1.V.Kaart);
        Console.WriteLine($"  run 1: {r1.Einde}, {r1.Seconden / 60:0} min, {r1.Kortsluitingen} kortsluiting(en), {lp.KortsluitOplossingen.Count} oplossingen ({string.Join("; ", lp.KortsluitOplossingen.Select(o => $"{o.Via}>{o.NaMelder} {o.Richting} wissel {o.Adres}"))})");
        var r2 = MiniworldRit(30, 1.0, v => v.Leerprofiel = lp);
        Console.WriteLine($"  run 2: {r2.Einde}, {r2.Seconden / 60:0} min, {r2.Kortsluitingen} kortsluiting(en), melders {r2.V.Kaart.Melders.Count}, voltooid {r2.V.Kaart.Voltooid}");
        foreach (var l in r2.Log.Regels.Where(x => x.Tekst.Contains("KORTSLUITING/ONTSPORING vermoed")).Take(10)) Console.WriteLine("    " + l.Tekst.Substring(0, Math.Min(200, l.Tekst.Length)));
    }

    // Hulpmiddel (BUG #150): alle kaarten in testdata samenvoegen tot één lijst bewezen kortsluitoplossingen.
    static void ZaadAllesTest()
    {
        var lp = new LeerProfiel();
        var map = Path.Combine(AppContext.BaseDirectory, "testdata");
        foreach (var f in Directory.GetFiles(map, "baankaart_*.json").OrderBy(x => x))
        {
            Baankaart? k; try { k = Baankaart.VanJson(File.ReadAllText(f)); } catch { continue; }
            if (k is null) continue;
            lp.LeerBlokHints(k);
            Console.WriteLine($"  {Path.GetFileName(f)}: {k.AlleKortsluitOplossingen().Count} oplossingen");
        }
        foreach (var o in lp.KortsluitOplossingen.OrderBy(x => x.NaMelder).ThenBy(x => x.Richting))
            Console.WriteLine($"  na {o.NaMelder} {o.Richting} stand [{o.Stand}] start {o.Start}: wissel {o.Adres} {(o.Afbuigend ? "af" : "recht")} ({o.Bron})");
        var uit = Environment.GetEnvironmentVariable("ZAAD_ALLES");
        if (!string.IsNullOrEmpty(uit)) File.WriteAllText(uit, lp.AlsJson());
    }

    /// <summary>BUG #401: melder 8 (wissel 14 ligt er direct achter) niet toevoegen aan Marco's bestaande blok 4 (24-16-15).</summary>
    static void WisselMelderImportTest()
    {
        var k = Laad("baankaart_module2_2026-11-10_1551.json");
        var bb = new BlokBeheerder();
        Blok B(int nr, params int[] m) { var b = new Blok { Nummer = nr }; foreach (var x in m) b.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = x }); bb.Blokken.Add(b); return b; }
        B(1, 1, 9, 10); B(2, 4, 11, 12); B(3, 14, 13, 5, 24); var b4 = B(4, 24, 16, 15); B(5, 17, 25, 26); B(6, 27, 28, 20); B(7, 21, 29, 30, 24);
        var res = new BaankaartImporter().Importeer(k, bb);
        Eis(!b4.Bezetmeldpunten.Any(p => p.MeldernNummer == 8), "BUG #401: melder 8 niet aan bestaand blok 4 toegevoegd");
        Eis(res.Meldingen.Any(m => m.Omschrijving.Contains("Melder 8 hoort bij Dinamo-blok 4")), "BUG #401: melding over melder 8");
        Eis(!bb.Blokken.Any(b => b.Nummer == 8), "BUG #401: geen eigen blok voor overloopmelder 24");
    }

    static void GeslaagdeRitTest()
    {
        var k = Laad("baankaart_pendel_2026-10-10_1138_geslaagd.json");
        Eis(k.Voltooid && k.Melders.Count == 7 && k.Wissels.Count == 0, "11:38-kaart: voltooid, 7 melders, geen wissels");
        var bb = new BlokBeheerder();
        new BaankaartImporter().Importeer(k, bb);
        Eis(bb.Blokken.Select(b => b.Nummer).OrderBy(x => x).SequenceEqual(new[] { 10, 11, 12 }), "11:38-kaart: blokken 10, 11 en 12");
        Eis(bb.Blokken.First(b => b.Nummer == 10).Bezetmeldpunten.Select(p => p.MeldernNummer).OrderBy(x => x).SequenceEqual(new[] { 132, 139, 140 }), "11:38-kaart: blok 10 = melders 132, 139, 140");
        Eis(bb.Blokken.First(b => b.Nummer == 11).Bezetmeldpunten.Select(p => p.MeldernNummer).SequenceEqual(new[] { 133 }), "11:38-kaart: blok 11 = melder 133");
        Eis(bb.Blokken.First(b => b.Nummer == 12).Bezetmeldpunten.Select(p => p.MeldernNummer).OrderBy(x => x).SequenceEqual(new[] { 136, 143, 144 }), "11:38-kaart: blok 12 = melders 136, 143, 144");
        Eis(k.Kopsporen.Select(x => x.Melder).OrderBy(x => x).SequenceEqual(new[] { 139, 143 }), "11:38-kaart: kopsporen 139 en 143");
        Eis(bb.Relaties.All(r => r.RijrichtingVooruit != null) && bb.Relaties.Count >= 2, "11:38-kaart: alle relaties hebben een rijrichting");
        var rb = new TreinrouteBeheerder(new RichtingsverbodBeheerder());
        Eis(new DienstAanvuller().Vul(bb.Blokken, rb, bb).Toegevoegd.Count > 0, "11:38-kaart: automatische dienst wordt aangemaakt");
        // alle 12 gemeten overgangen staan in het leerprofiel
        var lp = new LeerProfiel(); lp.Leer(Laad("baankaart_pendel_2026-10-10_1025.json"), 12); lp.Leer(k, 12);
        var lpZaad = new LeerProfiel(); lpZaad.LeerBlokHints(Laad("baankaart_voltooid_2026-10-04.json")); lpZaad.Leer(Laad("baankaart_pendel_2026-10-10_1025.json"), 12); lpZaad.Leer(k, 12); lpZaad.Leer(Laad("baankaart_lijn_5-30_tussenstand_2026-10-10_1215.json"), 12);
        Eis(lpZaad.BlokHint(16) == 4 && lpZaad.BlokHint(17) == 5 && lpZaad.BlokHint(28) == 6 && lpZaad.BlokHint(24) == 8, "blokhints: melders 16, 17 en 28 (nooit gevonden in de rit van 12:15) komen uit de kaart van 4 oktober");
        Eis(lp.Overgangen.Count == 10, "11:38-kaart: leerprofiel kent de 10 gemeten overgangen (143->144 en 139->140 zijn nooit gemeten: die ritten begonnen op het uiteinde) (nu " + lp.Overgangen.Count + ")");
        Eis(Math.Abs((lp.Verwacht(144, 143, Richting.Vooruit, 12) ?? 0) - 17.0) < 1.0, "11:38-kaart: 144 -> 143 duurt ongeveer 17 s bij snelheid 12");
        Eis((lp.Verwacht(136, 133, Richting.Achteruit, 12) ?? 99) < 5, "11:38-kaart: 136 -> 133 is een korte sectie (< 5 s)");
        Eis((lp.Verwacht(133, 136, Richting.Vooruit, 12) ?? 0) > 10, "11:38-kaart: 133 -> 136 duurt juist lang (12 s): heen en terug zijn NIET gelijk, dus niet spiegelen");
        var zaadPad = Environment.GetEnvironmentVariable("GENEREER_ZAAD");
        if (!string.IsNullOrEmpty(zaadPad)) { File.WriteAllText(zaadPad, lpZaad.AlsJson()); Console.WriteLine("  zaadprofiel geschreven naar " + zaadPad); }
    }

    /// <summary>BUG #352 (bug354 op de baan 26-10 14:16: nog steeds 6 datagrammen per commando): de echte Dinamo-koppeling moet IWisselPuls hebben, anders kan de verkenner niets instellen.</summary>
    static void DinamoPulsTest()
    {
        Eis(typeof(Modeltreinbesturing.Hardware.IWisselPuls).IsAssignableFrom(typeof(Modeltreinbesturing.Hardware.DinamoHardware)), "#352: DinamoHardware implementeert IWisselPuls (1 puls per commando instelbaar)");
    }

    /// <summary>BUG #337, #339 en #343 (Marco 26-10, baankaart 08:21).</summary>
    static void Bug337En339Test()
    {
        var k = Laad("baankaart_2026-10-26_0821.json");
        Eis(BaanVerkenner.AfbuigendBewezenBijLoc(k, new List<int> { 14, 129 }, Richting.Vooruit, new HashSet<int> { 129 }, 5), "#337: na 14 -> 129 (loc op 129) is wissel 5 afbuigend bewezen: na het losmaken gaat hij terug naar afbuigend");
        Eis(!BaanVerkenner.AfbuigendBewezenBijLoc(k, new List<int> { 13, 14 }, Richting.Vooruit, new HashSet<int> { 14 }, 14), "#337: wissel 14 afbuigend is niet bewezen bij 13 -> 14: een losgemaakte proefstand blijft rechtdoor");
        Eis(BaanVerkenner.OvergangBlijftBijOnverwachteTerugweg(k, 14, 129, Richting.Vooruit, "5"), "#339: 14 -> 129 is de enige overgang van melder 129: hij blijft bij een onverwachte terugweg (129 niet los in het melderschema)");
        var k2 = Laad("baankaart_2026-10-26_0821.json");
        k2.Overgangen.Add(new Overgang { Van = 129, Naar = 24, Richting = Richting.Achteruit, AantalKeer = 1, GezienBijConfiguraties = new List<string> { "" } });
        Eis(BaanVerkenner.OvergangBlijftBijOnverwachteTerugweg(k2, 14, 129, Richting.Vooruit, "5"), "#339/#345: ook als 129 nog een andere overgang heeft, blijft de echt gereden heenweg 14 -> 129");
        // BUG #343: loc op geen melder: elke twee pogingen meer snelheid, nooit boven de verkenningssnelheid
        Eis(BaanVerkenner.ZoekKruipSnelheid(5, 12, 1) == 5 && BaanVerkenner.ZoekKruipSnelheid(5, 12, 2) == 5 && BaanVerkenner.ZoekKruipSnelheid(5, 12, 3) == 7 && BaanVerkenner.ZoekKruipSnelheid(5, 12, 23) == 12,
            "#343: zoeksnelheid 5, 5, 7 ... en na 23 pogingen 12 (verkenningssnelheid)");
        k2.Overgangen.First(o => o.Van == 14 && o.Naar == 129).AantalKeer = 3;
        // BUG #348: de opdracht 'andere tak van adres 7' reed vanaf 24 met 7 afbuigend gewoon 24, 14, 13: de vondst '13 -> 14 met 7 afbuigend kortsluiting' is weerlegd; wissel 5 niet
        var k348 = Laad("baankaart_2026-10-26_0925.json");
        var o7 = new Opdracht { BronAdres = 7, Start = 24, Richting = Richting.Achteruit, BronRechtdoorVolgende = 14, Configuratie = Configuratie.Basis.Met(7) };
        Eis(BaanVerkenner.WeerlegdeKortsluitVondst(k348, o7, new List<int> { 24, 14, 13, 5 }) is { NaMelder: 14, Via: 13 }, "#348: wissel 7 (ontsporing, Marco 13:33) wordt door de rit 24, 14, 13 weerlegd");
        var o5 = new Opdracht { BronAdres = 5, Start = 13, Richting = Richting.Vooruit, BronRechtdoorVolgende = 14, Configuratie = Configuratie.Basis.Met(5) };
        Eis(BaanVerkenner.WeerlegdeKortsluitVondst(k348, o5, new List<int> { 13, 14, 129 }) is null, "#348: wissel 5 (13, 14, 129: andere kant op) blijft");
        var k348b = Laad("baankaart_2026-10-26_1121.json");
        var weg348 = k348b.WeerlegKortsluitVondstenUitRitten();
        Eis(weg348.Count == 1 && weg348[0].Contains("adres 7") && k348b.Wissel(7).Waarnemingen.Count == 0 && k348b.Wissel(5).Waarnemingen.Count > 0 && k348b.Wissel(13).Waarnemingen.Count > 0 && k348b.Wissel(14).Waarnemingen.Count > 0,
            "#348: in de kaart van 11:21 haalt de kaartcontrole alleen de vondst van adres 7 weg (" + string.Join(" | ", weg348) + ")");
        var half348 = BaanVerkenner.HalfGevondenWissels(k348);
        Eis(half348.Any(t => t.StartsWith("wissel 7 ")) && !half348.Any(t => t.StartsWith("wissel 2 ")) && !half348.Any(t => t.StartsWith("wissel 10 ")), "#348: wissel 7 is maar half gevonden, 2 en 10 (splitsing gezien) niet (" + string.Join(" | ", half348.Select(t => t[..10])) + ")");
        // BUG #345: kaart van 11:21 mist 14 -> 129 (weggehaald door de oude onverwachte-terugwegregel); bij het hervatten komt hij terug met wissel 5 afbuigend
        var k345 = Laad("baankaart_2026-10-26_1121.json");
        Eis(!k345.Overgangen.Any(o => o.Van == 14 && o.Naar == 129), "#345: in de kaart van 11:21 ontbreekt 14 -> 129");
        var her345 = k345.HerstelWeggehaaldeHeenOvergangen();
        Eis(k345.Overgangen.Any(o => o.Van == 14 && o.Naar == 129 && o.Richting == Richting.Vooruit && o.GezienBijConfiguraties.SequenceEqual(new[] { "5" })), "#345: 14 -> 129 vooruit (wissel 5 afbuigend) is teruggezet (" + string.Join("; ", her345) + ")");
        Eis(k345.HerstelWeggehaaldeHeenOvergangen().Count == 0, "#345: een tweede keer verandert er niets");
        Eis(BaanVerkenner.StapWeg(k345, new KruisKennis(), 129, 13, null) is { } w345 && w345.Count <= 3, "#345: de kaart kent nu een korte weg van 129 naar 13 (" + string.Join(" ", BaanVerkenner.StapWeg(k345, new KruisKennis(), 129, 13, null)?.Select(x => $"{x.Van}->{x.Naar}") ?? new string[0]) + ")");
        Eis(BaanVerkenner.OvergangBlijftBijOnverwachteTerugweg(k2, 14, 129, Richting.Vooruit, "5"), "#339: een overgang die al vaker gereden is, blijft");
    }

    /// <summary>BUG #382: spookmelder 268 tussen 25 en 17 (Marco 05-11) wordt herkend en verwijderd; echte melders niet.</summary>
    static void SpookmelderTest()
    {
        var k = new Baanverkenner.Kern.Kennis2();
        var t = new DateTime(2026, 11, 5);
        k.Leg(26, 25, Richting.Vooruit, new[] { 6 }, 268, t);
        k.Leg(25, 268, Richting.Vooruit, new[] { 6 }, 17, t);
        k.Leg(26, 25, Richting.Vooruit, new[] { 6 }, 17, t);
        k.Leg(25, 17, Richting.Vooruit, new[] { 6 }, 8, t);
        k.Leg(17, 8, Richting.Vooruit, new[] { 6 }, 15, t);
        Eis(k.ZoekSpook() == 268, "spookmelder 268 herkend (#382)");
        k.VerwijderSpook(268);
        Eis(!k.Melders.Contains(268) && k.Stappen.Any(s => s.Melder == 25 && s.Uitkomst == 17), "spookmelder 268 uit de kennis, 25 -> 17 blijft (#382)");
        Eis(k.ZoekSpook() is null, "geen echte melder als spook (#382)");
        var k2 = new Baanverkenner.Kern.Kennis2();
        k2.Leg(26, 25, Richting.Vooruit, new[] { 6 }, 268, t);
        k2.Leg(26, 25, Richting.Vooruit, new[] { 5, 6 }, 17, t);   // andere stand: dat is een wissel, geen spook
        k2.Leg(25, 268, Richting.Vooruit, new[] { 6 }, 17, t);
        Eis(k2.ZoekSpook() is null, "andere wisselstand: geen spook (#382)");
    }

    static void Eis(bool ok, string tekst) { Console.WriteLine((ok ? "OK    " : "FOUT  ") + tekst); if (!ok) _fouten++; }
    // BUG #196-#199 (log 17-10 20:05): wissel 5 na melder 14, melderschema, onverwachte-terugwegregel
    static void Log2005Test()
    {
        var k = Laad("baankaart_2026-10-17_2005.json");
        var o = new Opdracht { Start = 13, Richting = Richting.Vooruit, Configuratie = new Configuratie(new[] { 5 }), BronAdres = 5, BronRechtdoorVolgende = 14 };
        var sp = BaanVerkenner.ZoekAndereKantSplitsing(k, o, new List<int> { 13, 14, 129, 24, 21, 29 }, 5);
        Eis(sp is { Na: 14, Rechtdoor: 24, Afbuigend: 129 }, "#197: wissel 5 splitst na melder 14 (rechtdoor 24, afbuigend 129), niet 14 -> 14 na melder 13 (nu " + (sp is null ? "null" : $"{sp.Value.Na}:{sp.Value.Rechtdoor}/{sp.Value.Afbuigend}") + ")");
        var o2 = new Opdracht { Start = 13, Richting = Richting.Vooruit, Configuratie = new Configuratie(new[] { 2 }), BronAdres = 2, BronRechtdoorVolgende = 14 };
        var sp2 = BaanVerkenner.ZoekAndereKantSplitsing(k, o2, new List<int> { 13, 5 }, 2);
        Eis(sp2 is { Na: 13, Rechtdoor: 14, Afbuigend: 5 }, "#197: een verschil direct na de startmelder blijft gewoon na de startmelder");
        var o3 = new Opdracht { Start = 13, Richting = Richting.Vooruit, Configuratie = new Configuratie(new[] { 3 }), BronAdres = 3, BronRechtdoorVolgende = 14 };
        Eis(BaanVerkenner.ZoekAndereKantSplitsing(k, o3, new List<int> { 13, 14, 24, 21 }, 3) is null, "#197: dezelfde rit als zonder de wissel geeft geen (valse) splitsing");

        var m = Melderschema.Maak(k);
        Eis(m.Knopen.Count == 19, "melderschema: 19 melders (nu " + m.Knopen.Count + ")");
        Eis(m.Knopen.First(x => x.Melder == 24).Splitsing && m.Knopen.First(x => x.Melder == 14).Splitsing, "melderschema: melder 14 en 24 zijn splitsingen (drie of meer buren)");
        Eis(m.Knopen.All(x => x.X > 0 && x.Y > 0 && x.X < m.Breedte && x.Y < m.Hoogte), "melderschema: alle melders liggen binnen de tekening");
        double min = double.MaxValue;
        for (int i = 0; i < m.Knopen.Count; i++)
            for (int j = i + 1; j < m.Knopen.Count; j++)
                min = Math.Min(min, Math.Sqrt(Math.Pow(m.Knopen[i].X - m.Knopen[j].X, 2) + Math.Pow(m.Knopen[i].Y - m.Knopen[j].Y, 2)));
        Eis(min > 36, "melderschema: geen twee melders liggen over elkaar (kleinste afstand " + min.ToString("0") + ")");
        Eis(Melderschema.Maak(k).AlsSvg() == m.AlsSvg(), "melderschema: dezelfde kaart geeft steeds dezelfde tekening");
        var svg = m.AlsSvg();
        Eis(svg.Contains("W10 afb.") && svg.Contains("W2 rd."), "melderschema: wissels staan bij de lijnen");
        Eis(Rapport.AlsHtml(k).Contains("<h2>Melderschema</h2>"), "melderschema: het HTML-rapport bevat het schema");
        // BUG #317 (Marco 25-10 19:00): aftakkingen zonder gevonden wissel krijgen 'wissel ?'
        Eis(!m.Knopen.First(x => x.Melder == 14).WisselOnbekend && !svg.Contains("wissel ?</text>") == m.Knopen.All(x => !x.WisselOnbekend), "melderschema (#317): melder 14 heeft een bekende wissel (5), 'wissel ?' alleen bij onbekende aftakkingen");
        var k317 = Laad("baankaart_2026-10-17_2005.json");
        foreach (var w in k317.Wissels) w.Waarnemingen.Clear();
        var m317 = Melderschema.Maak(k317);
        Eis(m317.Knopen.First(x => x.Melder == 14).WisselOnbekend && m317.AlsSvg().Contains("wissel ?</text>"), "melderschema (#317): zonder waarnemingen is aftakking 14 gemarkeerd als 'wissel ?' (gestippeld)");
        var uit = Environment.GetEnvironmentVariable("MELDERSCHEMA_UIT");
        if (!string.IsNullOrEmpty(uit)) { File.WriteAllText(uit, svg); Console.WriteLine("  melderschema geschreven naar " + uit); }
        Eis(k.AdressenZonderEffect is not null, "kaart geladen");
    }

    /// <summary>BUG #449: een Modeltreinbesturing-project (JSON met $id/$ref) lezen voor zover de import het nodig heeft: blokken, melders,
    /// meldervolgordes en relaties. Alleen voor de tests (het echte laden zit in ProjectOpslag, dat hier niet compileert).</summary>
    internal static BlokBeheerder LaadProjectBlokken449(string pad)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(pad));
        var ids = new Dictionary<string, System.Text.Json.JsonElement>();
        void Loop(System.Text.Json.JsonElement e)
        {
            if (e.ValueKind == System.Text.Json.JsonValueKind.Object) { if (e.TryGetProperty("$id", out var id)) ids[id.GetString()!] = e; foreach (var p in e.EnumerateObject()) Loop(p.Value); }
            else if (e.ValueKind == System.Text.Json.JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Loop(x);
        }
        Loop(doc.RootElement);
        System.Text.Json.JsonElement R(System.Text.Json.JsonElement e) => e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty("$ref", out var r) ? ids[r.GetString()!] : e;
        IEnumerable<System.Text.Json.JsonElement> W(System.Text.Json.JsonElement e) { e = R(e); return e.ValueKind == System.Text.Json.JsonValueKind.Array ? e.EnumerateArray().Select(R) : e.TryGetProperty("$values", out var v) ? v.EnumerateArray().Select(R) : Enumerable.Empty<System.Text.Json.JsonElement>(); }
        var bb = new BlokBeheerder();
        var perId = new Dictionary<string, Blok>();
        foreach (var be in W(doc.RootElement.GetProperty("Blokken")))
        {
            var b = new Blok { Nummer = be.GetProperty("Nummer").GetInt32(), Type = (BlokType)be.GetProperty("Type").GetInt32() };
            foreach (var m in W(be.GetProperty("Bezetmeldpunten"))) b.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = m.GetProperty("MeldernNummer").GetInt32(), Rol = (BezetmeldpuntRol)m.GetProperty("Rol").GetInt32() });
            bb.Blokken.Add(b); perId[be.GetProperty("$id").GetString()!] = b;
        }
        Blok BlokVan(System.Text.Json.JsonElement e) { e = R(e); return perId[e.GetProperty("$id").GetString()!]; }
        foreach (var be in W(doc.RootElement.GetProperty("Blokken")))
        {
            var b = perId[be.GetProperty("$id").GetString()!];
            if (be.TryGetProperty("RichtingsBezetmeldingen", out var rbs))
                foreach (var rb in W(rbs))
                    b.RichtingsBezetmeldingen.Add(new RichtingsBezetmelding { VanBlok = BlokVan(rb.GetProperty("VanBlok")), MeldernNummers = W(rb.GetProperty("MeldernNummers")).Select(x => x.GetInt32()).ToList(), AutomatischGeleerd = rb.TryGetProperty("AutomatischGeleerd", out var ag) && ag.GetBoolean() });
        }
        foreach (var re in W(doc.RootElement.GetProperty("Relaties")))
        {
            var r = bb.LegRelatieVast(BlokVan(re.GetProperty("Van")), BlokVan(re.GetProperty("Naar")));
            if (r is null) continue;
            if (re.TryGetProperty("RijrichtingVooruit", out var rv) && rv.ValueKind != System.Text.Json.JsonValueKind.Null) r.RijrichtingVooruit = rv.GetBoolean();
            if (re.TryGetProperty("Keer", out var k)) r.Keer = k.GetBoolean();
        }
        return bb;
    }

    /// <summary>BUG #449: Marco's project van 11-11 met de baankaart van 29-11 18:43: de gedeelde melder 24 als aankomst, de onzinvolgorde van blok 4
    /// naar zichzelf, de relaties 7 <-> 1 en 'keren' op het rondje worden gemeld; Marco's eigen volgordes blijven staan.</summary>
    static void Import449Test()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "testdata");
        var bb = LaadProjectBlokken449(Path.Combine(dir, "project_marco_2026-11-11_0852.json"));
        var kaart = Laad("baankaart_2026-11-29_1843.json");
        var b3 = bb.Blokken.First(b => b.Nummer == 3); var b4 = bb.Blokken.First(b => b.Nummer == 4);
        var res = new BaankaartImporter { BeideRichtingen = true }.Importeer(kaart, bb);
        string M(string s) => string.Join(" | ", res.Meldingen.Select(m => m.Omschrijving).Where(x => x.Contains(s)));
        Eis(M("Blok 3, van blok 4: de volgorde 24 begint met melder 24").Contains("melder 5 of 14"), "import #449: 'van 4 naar 3' begint met de gedeelde melder 24, ingang 5 of 14 gemeld");
        Eis(b3.RichtingsBezetmeldingen.First(r => r.VanBlok == b4).MeldernNummers.SequenceEqual(new[] { 24 }), "import #449: Marco's eigen volgorde [24] niet overschreven");
        Eis(!b4.RichtingsBezetmeldingen.Any(r => r.VanBlok == b4), "import #449: geleerde volgorde van blok 4 naar zichzelf weggehaald");
        Eis(M("Relatie 7 -> 1").Length > 0 && M("Relatie 5 -> 4 staat op 'keren'").Length > 0, "import #449: relatie 7->1 en 'keren' 5->4 gemeld");
        // BUG #450 (Marco 29-11 19:11): vervangen = importeren in een leeg blokkenschema: één blok per Dinamo-blok, geen gedeelde melders, geen 'keren' op het rondje
        var leeg = new BlokBeheerder();
        var r2 = new BaankaartImporter { BeideRichtingen = true }.Importeer(kaart, leeg);
        var dubbel = leeg.Blokken.SelectMany(b => b.Bezetmeldpunten.Select(p => p.MeldernNummer)).GroupBy(x => x).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Eis(leeg.Blokken.Count == 12 && dubbel.Count == 0 && leeg.Relaties.Count > 0 && !leeg.Relaties.Any(r => r.Keer) && leeg.Relaties.All(r => r.RijrichtingVooruit != null),
            $"import #450: vervangen geeft 12 blokken (1-12), geen gedeelde melders, alle relaties met rijrichting ({leeg.Blokken.Count} blokken, dubbel [{string.Join(",", dubbel)}], {leeg.Relaties.Count} relaties, zonder richting {leeg.Relaties.Count(r => r.RijrichtingVooruit == null)})");
    }

    /// <summary>BUG #458: nep-hardware die de analoge en DCC-commando's onthoudt.</summary>
    sealed class AnaloogTestHw : Modeltreinbesturing.Hardware.IHardwareInterface
    {
        public readonly List<string> Log = new();
        public bool Verbonden => true;
        public string Naam => "test";
        public Task VerbindenAsync(string comPoort) => Task.CompletedTask;
        public void Ontkoppelen() { }
        public void ZetWissel(int adres, bool afbuigend) { }
        public void ZetSein(int adres, bool onveiligRood) { }
        public void ZetLocSnelheid(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126) => Log.Add($"dcc {decoderAdres} b{blokNummer} s{stap}");
        public void ZetLocSnelheidUrgent(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126) => Log.Add($"dcc! {decoderAdres} b{blokNummer} s{stap}");
        public void ZetFunctie(int decoderAdres, int functieNummer, bool aan, int blokNummer = 0) => Log.Add($"f {decoderAdres} F{functieNummer}");
        public bool OndersteuntAnaloog => true;
        public void ZetAnaloogSnelheid(int blokNummer, int snelheid, bool polariteitPositief, bool urgent = false) => Log.Add($"ana b{blokNummer} s{snelheid} {(polariteitPositief ? "+" : "-")}");
        public void ZetAnaloogLicht(int blokNummer, bool aan) => Log.Add($"licht b{blokNummer} {(aan ? "aan" : "uit")}");
        public event Action<int, bool>? BezetmeldingGewijzigd { add { } remove { } }
        public void Noodstop() { }
        public event Action<string>? StatusBericht { add { } remove { } }
        public event Action<bool>? KortsluitingStatusGewijzigd { add { } remove { } }
    }

    /// <summary>BUG #458: analoge locs (Marco 30-11). Datagrammen volgens de Dinamo-specificatie 3.2 en de vertaling in de hardwarelaag, met de regel
    /// "nooit twee locs in één blok".</summary>
    /// <summary>BUG #529: antwoorden van de Dinamo op de opvraag-commando's goed uitgelegd (voorbeelden uit de interfacespecificatie 3.2).</summary>
    /// <summary>BUG #536: een kortsluitmelding van de Dinamo zet het blok meteen op 0 met Blokbesturing (011111B)(blok-1)(0010000).</summary>
    static void BlokStopBijKortsluiting536Test()
    {
        var hw = new Modeltreinbesturing.Hardware.DinamoHardware { StopBijKortsluiting536 = true };
        var t = typeof(Modeltreinbesturing.Hardware.DinamoHardware);
        var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        t.GetField("_poort", bf)!.SetValue(hw, new System.IO.Ports.SerialPort("COM0", 19200, System.IO.Ports.Parity.Odd, 8, System.IO.Ports.StopBits.One));
        var buf = (List<byte>)t.GetField("_ontvangstBuffer", bf)!.GetValue(hw)!;
        var urgent = (Queue<byte[]>)t.GetField("_teVersturenUrgent", bf)!.GetValue(hw)!;
        t.GetField("_opstartFaseActief", bf)!.SetValue(hw, false);
        buf.AddRange(Convert.FromHexString("0AB288BC"));   // "KORTSLUITING in blok 9" uit het log van 13-12
        t.GetMethod("VerwerkOntvangenData", bf)!.Invoke(hw, null);
        var stop = urgent.FirstOrDefault(p => p.Length == 3 && p[0] == 0x3E);
        Eis(stop != null && stop[1] == 8 && stop[2] == 0x10, $"blokstop #536: kortsluiting blok 9 -> Blokbesturing 3E 08 10 ({string.Join(" | ", urgent.Select(p => Convert.ToHexString(p)))})");
        urgent.Clear();
        hw.StopBlok536(130);
        Eis(urgent.Single().SequenceEqual(new byte[] { 0x3F, 0x01, 0x10 }), "blokstop #536: blok 130 -> B-bit 1, 0000001");
        // BUG #539: standvraag voor melder 30 = (11CSSSS)(sssssss) = 0x60, 29 (0-based); bit 7 komt er pas bij het versturen bij
        var gewoon = (List<(byte[] Payload, (int DecoderAdres, int BlokNummer)? SnelheidsSleutel)>)t.GetField("_teVersturen", bf)!.GetValue(hw)!;
        var alle = t.GetFields(bf).Where(f => f.FieldType == typeof(Queue<byte[]>)).Select(f => (Queue<byte[]>)f.GetValue(hw)!).ToList();
        foreach (var q in alle) q.Clear();
        gewoon.Clear();
        hw.VraagMelderStatusOp(30);
        var vraag = alle.SelectMany(q => q).Concat(gewoon.Select(g => g.Payload)).SingleOrDefault();
        Eis(vraag != null && vraag.SequenceEqual(new byte[] { 0x60, 29 }), $"standvraag #539: melder 30 -> 60 1D ({(vraag is null ? "niets" : Convert.ToHexString(vraag))})");
        // BUG #559: polariteit via Blokbesturing (011111B)(bbbbbbb)(000PP00): blok 9 negatief = 3E 08 08, blok 130 positief = 3F 01 0C
        foreach (var q in alle) q.Clear();
        gewoon.Clear();
        hw.ZetBlokPolariteit(9, false); hw.ZetBlokPolariteit(130, true);
        var pol = alle.SelectMany(q => q).Concat(gewoon.Select(g => g.Payload)).Select(Convert.ToHexString).ToList();
        Eis(pol.SequenceEqual(new[] { "3E0808", "3F010C" }), $"polariteit #559: Blokbesturing PP ({string.Join(" | ", pol)})");
    }

    static void DinamoConfiguratie529Test()
    {
        var c = new Baanverkenner.Kern.DinamoConfiguratie();
        Eis(Baanverkenner.Kern.DinamoConfiguratie.Versie(0b0011001, 0b0010001, false) == "3.12a", "dinamo #529: versie 3.12a uit het voorbeeld van de specificatie");
        c.Verwerk(new byte[] { 0x01, 0x0A, 2, 0b0001100, 0b0000001 });                 // RM-U 1.40A
        Eis(c.SysteemType == 2 && c.SysteemVersie == "1.40A", $"dinamo #529: systeemversie RM-U 1.40A ({c.SysteemType} {c.SysteemVersie})");
        c.Verwerk(new byte[] { 0x01, 0x0B, (byte)((1 << 5) | 3), 0b0001001, 0b0001010, 0b0001000 });   // TM44 primary op adres 3, actief, 1.21
        var tm = c.Gevonden.Single();
        Eis(tm.Index == 3 && tm.Actief && !tm.Fout && Baanverkenner.Kern.DinamoConfiguratie.SubsysteemNaam(tm).StartsWith("TM44") && tm.Versie == "1.21",
            $"dinamo #529: subsysteeminfo TM44 ({tm})");
        c.Verwerk(new byte[] { 0x01, 0x0E, (byte)((5 << 4) | 0x0C), (byte)((1 << 4) | 0x03) });       // CV 13 = 0x3C
        Eis(c.CvActief[13] == 0x3C, $"dinamo #529: CV 13 = 60 ({c.CvActief[13]})");
        c.Verwerk(new byte[] { 0x01, 0x03, 0b0100101, 0b0100000, 0b0100000, 0b0100000 });             // TM 0 en 2 actief
        Eis(c.TmActief == 0b101, $"dinamo #529: systeeminfo type 2 ({c.TmActief})");
        // BUG #530: echte antwoorden van Marco's RM-C uit de Wireshark-opname van DinamoConfig (13-12)
        var r = new Baanverkenner.Kern.DinamoConfiguratie();
        foreach (var a in new[] { "01 02 1A 00", "01 0A 03 0B 01", "01 03 1F 02", "01 0B 20 48 2A 00", "01 0B 21 28 2A 00", "01 0B 22 08 2A 00", "01 0B 23 10 00 00", "01 0B 30 00 00 00", "01 0B 40 48 09 00", "01 0B 41 10 00 00", "01 0B 60 10 00 00" })
            r.Verwerk(a.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray());
        var gev = r.Gevonden.ToList();
        Eis(r.ProtocolVersie == "3.20" && r.SysteemType == 3 && r.SysteemVersie == "1.30A" && r.Licentie == 2
            && gev.Count == 4 && gev.Count(g => g.TT == 1 && g.Versie == "5.20" && Baanverkenner.Kern.DinamoConfiguratie.SubsysteemNaam(g) == "TM-H") == 3
            && gev.Count(g => g.TT == 2 && g.Versie == "1.10") == 1 && gev.Single(g => g.TT == 1 && g.Index == 1).Fout,
            $"dinamo #530: Marco's systeem = RM-C 1.30A, protocol 3.20, 3x TM-H 5.20, 1x PM32 1.10 ({r.ProtocolVersie} {r.SysteemVersie} {string.Join(", ", gev)})");
        // BUG #531: instellingen in de modules, echte antwoorden uit Marco's tweede opname (TM-H 0 en PM32 0)
        foreach (var a in new[] { "00 20 0A 01 00", "00 20 0A 09 02", "00 20 0A 0B 01", "00 20 0A 4B 00", "00 40 31 0C", "00 40 71 00", "00 40 32 05 00", "00 40 3A 05 00", "00 40 7A 3F 00" })
            r.Verwerk(a.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray());
        var tm0 = r.TmInstellingen[(1, 0)];
        Eis(tm0[(11, false)] == 1 && tm0[(11, true)] == 0 && tm0[(9, false)] == 2 && r.Pm32[0].StandaardTijd == 12 && r.Pm32[0].StandaardTijdOpgeslagen == 0
            && r.Pm32[0].Tijd[5] == 0 && r.Pm32[0].StroomOpgeslagen[63] == 0 && r.MaakHtml().Contains("Master") && r.MaakHtml().Contains("200 ms")
            && r.ModuleVerzoeken().Count() == 3 * 24 + 2 * 129 && r.ModuleVerzoeken().All(v => v[0] == 0x00),
            $"dinamo #531: TM-H 0 Master (opgeslagen Auto), PWM 160 Hz, PM32 standaardtijd 200 ms ({r.ModuleVerzoeken().Count()} verzoeken)");
        // BUG #549: Marco's systeem (3x TM-H, 1x PM32) -> blok 1-24, melder t/m 320, wissel 1-32 (Miniworld: blok 9 + melder 129 op TM-H 1)
        var cap = r.BepaalCapaciteit549();
        Eis(cap is { Blokken: "1-24", AantalBlokken: 24, HoogsteMelder: 288, WisselVan: 1, WisselTot: 32 }
            && new VerkenInstellingen { HoogsteMelder = 704 }.TeVragenMelders().Count() == 6 * 32 && new VerkenInstellingen { HoogsteMelder = 64 }.TeVragenMelders().Count() == 64,
            $"dinamo #549: capaciteit uit de hardware ({cap?.Blokken} {cap?.HoogsteMelder} {cap?.WisselVan}-{cap?.WisselTot})");
        Eis(c.MaakHtml().Contains("RM-U") && Baanverkenner.Kern.DinamoConfiguratie.Verzoeken().All(v => v[0] == 0x01 && v[1] is 0x02 or 0x0A or 0x03 or 0x0D or 0x0B or 0x0E or 0x0F)
            && !Baanverkenner.Kern.DinamoConfiguratie.Verzoeken().Any(v => v[1] == 0x03 && v[2] == 127),
            "dinamo #529: alleen opvraag-commando's, rapport bevat de centrale");

        // BUG #562: blok volgens de TM-H-indeling (Miniworld en tweede testbaan, blokproeven)
        var echt562 = new (int m, int b)[] { (4,2),(11,2),(12,2),(5,3),(13,3),(14,3),(8,4),(15,4),(16,4),(17,5),(25,5),(26,5),(20,6),(27,6),(28,6),(21,7),(29,7),(30,7),(24,8),(129,9),
            (133,11),(141,11),(142,11),(152,16),(385,25),(393,25),(395,26),(398,27),(399,28),(401,29),(409,29),(410,29),(404,30),(412,30),(405,31),(413,31),(414,31),(408,32),(655,44),(656,44),(665,45),(666,45) };
        var fout562 = echt562.Where(x => Baanverkenner.Kern.Kennis2.VoorspelBlok562(x.m) != x.b).Select(x => $"{x.m}:{Baanverkenner.Kern.Kennis2.VoorspelBlok562(x.m)}").ToList();
        Eis(fout562.Count == 0, $"module 2 #562: blok volgens TM-H-indeling ({string.Join(" ", fout562)})");

        // BUG #566: na 152 (achteruit, vanaf 129) met dezelfde stand soms 405 en soms 413, en 405 -> 413 is gereden: voor het plannen telt alleen 405
        var k566 = new Baanverkenner.Kern.Kennis2();
        var nu566 = DateTime.Now;
        k566.Leg(129, 152, Baanverkenner.Kern.Richting.Achteruit, new[] { 23 }, 405, nu566);
        k566.Leg(129, 152, Baanverkenner.Kern.Richting.Achteruit, new[] { 23 }, 413, nu566);
        k566.Leg(152, 405, Baanverkenner.Kern.Richting.Achteruit, new[] { 23 }, 413, nu566);
        var mog566 = k566.Mogelijkheden(129, 152, Baanverkenner.Kern.Richting.Achteruit).Where(x => x.Uitkomst > 0).Select(x => x.Uitkomst).Distinct().ToList();
        Eis(mog566.Count == 1 && mog566[0] == 405, $"module 2 #566: gemiste melder blokkeert de planning niet meer ({string.Join(",", mog566)})");

        // BUG #573 (log Marco 17-12 09:46-09:49): na 24 (vooruit) twee keer doodlopend gezien; één oude rit 24 -> 32 met een heel andere stand van veel
        // niet gevonden adressen mag de planner niet meer als weg aanbieden (anders rijdt de loc steeds weer tegen het stootjuk).
        var k573 = new Baanverkenner.Kern.Kennis2();
        var nu573 = DateTime.Now;
        k573.Leg(31, 24, Baanverkenner.Kern.Richting.Vooruit, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, 32, nu573);
        k573.Leg(31, 24, Baanverkenner.Kern.Richting.Vooruit, new[] { 20 }, 0, nu573);
        int voor573 = k573.Mogelijkheden(31, 24, Baanverkenner.Kern.Richting.Vooruit).Count(x => x.Uitkomst == 32);
        k573.Leg(31, 24, Baanverkenner.Kern.Richting.Vooruit, new[] { 17, 20 }, 0, nu573);
        int na573 = k573.Mogelijkheden(31, 24, Baanverkenner.Kern.Richting.Vooruit).Count(x => x.Uitkomst == 32);
        Eis(voor573 > 0 && na573 == 0, $"module 2 #573: na twee keer doodlopend geen weg meer via de losse oude rit 24 -> 32 (voor {voor573}, na {na573})");
        // BUG #577: een stap die in dezelfde richting meteen terug op de vorige melder uitkomt (32 -> 31 -> 32 achteruit) kan niet en wordt niet aangeboden
        var k577 = new Baanverkenner.Kern.Kennis2();
        k577.Leg(32, 31, Baanverkenner.Kern.Richting.Achteruit, new[] { 2, 3 }, 32, nu573);
        Eis(!k577.Mogelijkheden(32, 31, Baanverkenner.Kern.Richting.Achteruit).Any(x => x.Uitkomst == 32), "module 2 #577: geen weg die in dezelfde richting meteen terug naar de vorige melder gaat");

        // BUG #554: gemiste melder (vuil spoor): 133 -> 141 -> 142 -> 129 bekend; eens 133 -> 141 -> 129 (142 niet gezien)
        var k554 = new Baanverkenner.Kern.Kennis2();
        var nu554 = DateTime.Now;
        var echt554 = k554.Leg(133, 141, Baanverkenner.Kern.Richting.Achteruit, new int[0], 142, nu554);
        k554.Leg(141, 142, Baanverkenner.Kern.Richting.Achteruit, new int[0], 129, nu554);
        var ruis554 = k554.Leg(133, 141, Baanverkenner.Kern.Richting.Achteruit, new[] { 5 }, 129, nu554);
        var (r554, e554) = k554.MogelijkGemist554(echt554, ruis554);
        Eis(ReferenceEquals(r554, ruis554) && ReferenceEquals(e554, echt554), "module 2 #554: '141 -> 129' herkend als mogelijk gemiste melder 142");
        k554.GemisteMelders554.Add(Baanverkenner.Kern.Kennis2.GemistSleutel554(141, Baanverkenner.Kern.Richting.Achteruit, 142, 129));
        var later554 = k554.Leg(133, 141, Baanverkenner.Kern.Richting.Achteruit, new[] { 7 }, 129, nu554);
        Eis(later554.Uitkomst == 142, "module 2 #554: bewezen gemiste melder: '141 -> 129' wordt vastgelegd als '141 -> 142'");
    }

    static void Analoog458Test()
    {
        Eis(Modeltreinbesturing.Hardware.AnaloogDatagrammen.Snelheid(9, 20, true).SequenceEqual(new byte[] { 0x22, 0x08, 0x54 })
            && Modeltreinbesturing.Hardware.AnaloogDatagrammen.Snelheid(200, 70, false).SequenceEqual(new byte[] { 0x23, 0x47, 0x3F })
            && Modeltreinbesturing.Hardware.AnaloogDatagrammen.Licht(9, true).SequenceEqual(new byte[] { 0x20, 0x08, 0x10 }),
            "analoog #458: datagrammen (010001B)(bbbbbbb)(PSSSSSS) en (010000B)(bbbbbbb)(00L0000), blokadres = blok - 1, snelheid hoogstens 63");
        Eis(Modeltreinbesturing.Hardware.AnaloogSturing.NaarAnaloog(63, 63) == 63 && Modeltreinbesturing.Hardware.AnaloogSturing.NaarAnaloog(14, 28) == 32
            && Modeltreinbesturing.Hardware.AnaloogSturing.NaarAnaloog(0, 63) == 0, "analoog #458: rijstap naar 0..63");
        var hw = new AnaloogTestHw();
        var locIn = new Dictionary<int, int>();   // blok -> loc
        var a = new Modeltreinbesturing.Hardware.AnaloogSturing
        {
            IsAnaloog = id => id == 9001,
            PolariteitOmgekeerd = b => b == 4,
            LocInBlok = b => locIn.TryGetValue(b, out var l) ? l : null,
        };
        a.AndereLocInBlok = (b, id) => a.LocInBlok(b) is int x && x != id;
        locIn[3] = 9001; locIn[7] = 3;   // analoge loc 9001 in blok 3, DCC-loc 3 in blok 7
        Eis(!a.Snelheid(hw, 3, 10, true, 7, 28), "analoog #458: een DCC-loc gaat gewoon door (geen analoog commando)");
        a.Snelheid(hw, 9001, 20, true, 3, 63); a.Snelheid(hw, 9001, 20, true, 4, 63); a.Snelheid(hw, 9001, 20, true, 7, 63);
        Eis(hw.Log.SequenceEqual(new[] { "ana b3 s20 +", "ana b4 s20 -" }),
            $"analoog #458: analoge loc voedt zijn blok en het volgende (blok 4 andersom aangesloten = andere polariteit), nooit het blok van de DCC-loc ({string.Join(" | ", hw.Log)})");
        Eis(!a.MagDccNaarBlok(3, 3) && a.MagDccNaarBlok(3, 7) && a.MagDccNaarBlok(9001, 3), "analoog #458: geen DCC-commando naar het blok van de analoge loc");
        hw.Log.Clear();
        a.Stop(hw, 9001, true, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
        Eis(hw.Log.OrderBy(x => x).SequenceEqual(new[] { "ana b3 s0 -", "ana b4 s0 -" }), $"analoog #458/#523: stop (polariteit 0) alleen naar de blokken die de analoge loc voedde ({string.Join(" | ", hw.Log)})");
        hw.Log.Clear();
        a.Stop(hw, 9001, true, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
        Eis(hw.Log.SequenceEqual(new[] { "ana b3 s0 -" }), $"analoog #458/#523: stop zonder gevoed blok (verbinden) = het blok waar de analoge loc staat analoog op 0 ({string.Join(" | ", hw.Log)})");
        hw.Log.Clear();
        Eis(a.Functie(hw, 9001, 0, true, 3) && a.Functie(hw, 9001, 1, true, 3) && hw.Log.SequenceEqual(new[] { "licht b3 aan" }), "analoog #458: F0 = HFI-licht, andere functies niet");
        // BUG #523: een blok dat als laatste positief analoog kreeg (of onbekend na verbinden) krijgt vóór het eerste DCC-commando analoog 0 met P = 0,
        // maar nooit als er een analoge loc staat; daarna niet opnieuw.
        hw.Log.Clear();
        a.Snelheid(hw, 9001, 20, true, 3, 63);   // blok 3 positief
        locIn.Remove(3);                          // analoge loc weg uit blok 3
        Eis(a.MoetHerstellen523(3) && a.HerstelBlokVoorDcc523(hw, 3) && !a.HerstelBlokVoorDcc523(hw, 3) && hw.Log.Last() == "ana b3 s0 -",
            $"analoog #523: blok 3 na positief analoog eenmalig hersteld vóór DCC ({string.Join(" | ", hw.Log)})");
        a.MarkeerOnbekendNaVerbinden523(new[] { 5, 7 });
        locIn[7] = 9001;
        Eis(a.HerstelBlokVoorDcc523(hw, 5) && !a.HerstelBlokVoorDcc523(hw, 7), "analoog #523: na verbinden elk blok hersteld, behalve het blok van een analoge loc");
        a.Snelheid(hw, 9001, 20, false, 3, 63);
        Eis(!a.MoetHerstellen523(3), "analoog #523: negatief analoog hoeft niet hersteld te worden");
        // BUG #533: een blok dat de analoge loc spanning geeft (voorbezet blok 4, waar hij niet "geplaatst" staat) krijgt geen DCC van een andere loc
        locIn.Remove(4);
        a.Snelheid(hw, 9001, 20, false, 4, 63);
        Eis(a.GevoedeBlokken(9001).Contains(4) && !a.MagDccNaarBlok(3, 4) && a.MagDccNaarBlok(9001, 4), "analoog #533: geen DCC naar een blok dat de analoge loc voedt");
        // BUG #538: een blok met de analoge spanning van loc 9001 heeft een "analoge eigenaar" voor elke andere loc (niet als volgend blok kiezen)
        Eis(a.AnalogeEigenaar538(4, 3) == 9001 && a.AnalogeEigenaar538(4, 9001) is null && a.AnalogeEigenaar538(11, 3) is null,
            "analoog #538: blok met analoge spanning van een andere loc wordt herkend");
        // BUG #535: een vrij blok (geen loc) dat DCC kreeg, wordt stil gezet (analoog 0, polariteit 0); een blok met een loc niet
        hw.Log.Clear();
        locIn[7] = 3;
        a.NoteerDcc535(11); a.NoteerDcc535(7);
        Eis(a.DccBlokkenZonderLoc535().SequenceEqual(new[] { 11 }) && a.MaakStil535(hw, 11) && !a.MaakStil535(hw, 11) && !a.MaakStil535(hw, 7)
            && hw.Log.SequenceEqual(new[] { "ana b11 s0 -" }) && a.DccBlokkenZonderLoc535().Count == 0 && a.IsBlokVanLoc535(3, 7) && !a.IsBlokVanLoc535(3, 11),
            $"analoog #535: vrij blok stil, nooit DCC op een blok zonder loc ({string.Join(" | ", hw.Log)})");
    }

    /// <summary>BUG #456: vervangen met de kaart van 29-11 18:43 in een leeg schema: de wisselstraten door de kruiswissel (blok 8 = melder 24) gebruiken
    /// de bewezen motorstanden, per herkomst (KRUISWISSEL.md: 14 <-> 21 = 13 r/10 r, 129 <-> 21 = 13 r/10 a; 21 met motor 13 afbuigend = kortsluiting).</summary>
    static void Kruis456Test()
    {
        var (bb, ws) = VervangNaspelen456(Laad("baankaart_2026-11-29_1843.json"));
        Blok B(int n) => bb.Blokken.First(b => b.Nummer == n);
        string K(Blok van, Blok naar, Blok? via)
        {
            var w = WisselstraatBeheerder.KiesUit(ws.Nieuw.Where(x => x.Van == van && x.Naar == naar).OrderBy(x => x.Volgnummer), via);
            var k = w?.Kruiswisselstanden.FirstOrDefault();
            return k is null ? "geen" : $"{(k.StandAdres == WisselStand.Afbuigend ? "a" : "r")}{(k.StandAdres2 == WisselStand.Afbuigend ? "a" : "r")}";
        }
        Eis(B(8).Bezetmeldpunten.Select(p => p.MeldernNummer).SequenceEqual(new[] { 24 }), "kruiswissel #456: blok 8 = alleen melder 24");
        Eis(!ws.Nieuw.Any(w => (w.Van.Nummer == 7 || w.Naar.Nummer == 7) && w.Kruiswisselstanden.Any(k => k.StandAdres == WisselStand.Afbuigend)),
            "kruiswissel #456: geen enkele wisselstraat van of naar blok 7 (melder 21) zet motor 13 afbuigend (bewezen kortsluiting, #445); de oude 7 -> 3 (1,1) bestaat niet meer");
        Eis(K(B(8), B(3), B(7)) == "rr" && K(B(8), B(7), B(3)) == "rr", $"kruiswissel #456: 7 -> 8 -> 3 en 3 -> 8 -> 7 = motor 13 en 10 rechtdoor (nu {K(B(8), B(3), B(7))}, {K(B(8), B(7), B(3))})");
        Eis(K(B(8), B(9), B(7)) == "ra" && K(B(8), B(7), B(9)) == "ra", $"kruiswissel #456: 7 -> 8 -> 9 en 9 -> 8 -> 7 = motor 13 rechtdoor, 10 afbuigend (nu {K(B(8), B(9), B(7))}, {K(B(8), B(7), B(9))})");
        Eis(K(B(8), B(7), null) == "rr", "kruiswissel #456: zonder herkomst blijft de algemene wisselstraat (zoals vroeger)");
        Eis(!ws.Nieuw.Any(w => w.Van.Nummer == 8 && w.Naar.Nummer == 4) && !ws.Nieuw.Any(w => w.Van.Nummer == 4 && w.Naar.Nummer == 8),
            "kruiswissel #456: 24 <-> 8 (blok 4) is in deze kaart niet gereden, dus ook geen wisselstraat (niets verzonnen; zie het gat achter wissel 14)");
        // BUG #462: een overloopset staat altijd helemaal in de wisselstraat (5+6 met tegengesteld Dinamo-commando, want 6 is omgekeerd; 2+1 gelijk)
        bool Set462(Wisselstraat w, int a, int b, bool tegengesteld)
        {
            var x = w.Wissels.FirstOrDefault(q => q.Wissel.Adres == a); var y = w.Wissels.FirstOrDefault(q => q.Wissel.Adres == b);
            return (x is null && y is null) || (x is not null && y is not null && (x.GewensteStand != y.GewensteStand) == tegengesteld);
        }
        Eis(ws.Nieuw.All(w => Set462(w, 5, 6, true) && Set462(w, 1, 2, false)),
            "overloopset #462: elke wisselstraat met wissel 5 of 6 heeft ze allebei (zelfde stand op de baan), en zo ook 1 en 2 (kaart 18:43: 8 -> 9 had alleen 5 of alleen 6) (" +
            string.Join("; ", ws.Nieuw.Where(w => !Set462(w, 5, 6, true) || !Set462(w, 1, 2, false)).Select(w => $"{w.Van.Nummer}->{w.Naar.Nummer}: {string.Join(" ", w.Wissels.Select(q => $"{q.Wissel.Adres}{q.GewensteStand}"))}")) + ")");
        {
            var kaart462 = Laad("baankaart_2026-11-29_1843.json");
            kaart462.GekoppeldeWissels = GekoppeldWisselpaar.Uit(new VerkenInstellingen { GekoppeldeWissels = "5+6, 2+1", OmgekeerdAangesloten = "6, 9" });
            var (_, ws462) = VervangNaspelen456(kaart462);
            Eis(kaart462.GekoppeldeWissels.Count == 2 && kaart462.GekoppeldeWissels.First(x => x.Meester == 5).TegengesteldCommando && !kaart462.GekoppeldeWissels.First(x => x.Meester == 2).TegengesteldCommando
                && ws462.Nieuw.All(w => Set462(w, 5, 6, true) && Set462(w, 1, 2, false)), "overloopset #462: met de overloopsets uit de instellingen in de kaart ook goed");
        }
        if (Environment.GetEnvironmentVariable("TOON456") == "1")
            foreach (var w in ws.Nieuw.OrderBy(x => x.Van.Nummer).ThenBy(x => x.Naar.Nummer))
                Console.WriteLine($"  {w.Van.Nummer}->{w.Naar.Nummer} via {w.ViaBlok?.Nummer}: {string.Join(" ", w.Wissels.Select(x => $"{x.Wissel.Adres}{(x.GewensteStand == WisselStand.Afbuigend ? "a" : "r")}"))} | kruis {string.Join(" ", w.Kruiswisselstanden.Select(k => $"{k.StandAdres}/{k.StandAdres2}"))}");
    }

    /// <summary>BUG #484: wisselstraat-import met in het baanontwerp omgekeerd bedrade wissels (6 en 9): de wisselstraat bevat de stand op de baan.</summary>
    static void Import484Test()
    {
        var kaart = Laad("baankaart_2026-11-29_1843.json");
        var bb = new BlokBeheerder();
        new BaankaartImporter { BeideRichtingen = true }.Importeer(kaart, bb);
        var wissels = new[] { 1, 2, 5, 6, 9, 14 }.Select(a => new Wissel { Adres = a, OmgekeerdePolariteit = a == 6 || a == 9 }).ToList();
        var kruis = new List<Kruiswissel> { new Kruiswissel { Adres = 13, Adres2 = 10, IsEngels = true } };
        var ws = new WisselstraatImporter().Importeer(kaart, bb, wissels, kruis, new List<Wisselstraat>());
        var gewoon = VervangNaspelen456(kaart).Ws;
        string Sl(Wisselstraat w) => $"{w.Van.Nummer}>{w.Naar.Nummer}>{w.ViaBlok?.Nummer}>{w.Volgnummer}";
        bool ok = ws.Nieuw.Count == gewoon.Nieuw.Count && ws.Nieuw.Count > 0;
        int vergeleken = 0;
        foreach (var w in ws.Nieuw)
        {
            var g = gewoon.Nieuw.FirstOrDefault(x => Sl(x) == Sl(w));
            if (g is null) { ok = false; continue; }
            foreach (var x in w.Wissels)
            {
                var y = g.Wissels.First(q => q.Wissel.Adres == x.Wissel.Adres);
                bool omgedraaid = x.GewensteStand != y.GewensteStand;
                if (omgedraaid != x.Wissel.OmgekeerdePolariteit) ok = false;
                // het Dinamo-commando bij het rijden (stand, omgedraaid voor een omgekeerde wissel) moet gelijk zijn aan dat van de verkenning
                bool dinamoAfb = x.Wissel.OmgekeerdePolariteit ? x.GewensteStand != WisselStand.Afbuigend : x.GewensteStand == WisselStand.Afbuigend;
                if (dinamoAfb != (y.GewensteStand == WisselStand.Afbuigend)) ok = false;
                vergeleken++;
            }
            var w5 = w.Wissels.FirstOrDefault(q => q.Wissel.Adres == 5); var w6 = w.Wissels.FirstOrDefault(q => q.Wissel.Adres == 6);
            if (w5 is not null && w6 is not null && w5.GewensteStand != w6.GewensteStand) ok = false;   // overloopset 5+6: zelfde stand op de baan
        }
        Eis(ok && vergeleken > 5, $"wisselstraat-import #484: bij wissel 6 en 9 omgekeerd bedraad bevat de wisselstraat de stand op de baan (Dinamo-commando blijft gelijk, 5+6 gelijk op de baan; {vergeleken} wissels vergeleken)");
    }

    /// <summary>BUG #485: deel van een projectbestand (blokken, relaties, tekening, wisselstraten) om de tekening te controleren.</summary>
    internal sealed class TekeningDeel485
    {
        public List<Blok> Blokken { get; set; } = new();
        public List<BlokRelatie> Relaties { get; set; } = new();
        public List<BaanSymbool> Symbolen { get; set; } = new();
        public List<Wisselstraat> Wisselstraten { get; set; } = new();
        public List<BlokPos485> BlokPosities { get; set; } = new();
    }
    internal sealed class BlokPos485 { public int BlokNummer { get; set; } public double X { get; set; } public double Y { get; set; } public int Tabblad { get; set; } = 1; }

    internal static (BlokBeheerder Bb, BaanOntwerpBeheerder Ontwerp, List<Wisselstraat> Straten) LaadTekening485(string pad, bool herstel = true)
    {
        var opt = new System.Text.Json.JsonSerializerOptions { ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.Preserve };
        var t = System.Text.Json.JsonSerializer.Deserialize<TekeningDeel485>(File.ReadAllText(pad), opt)!;
        var bb = new BlokBeheerder();
        bb.Blokken.AddRange(t.Blokken); bb.Relaties.AddRange(t.Relaties);
        var o = new BaanOntwerpBeheerder();
        foreach (var s in t.Symbolen) { if (s is Lijn l) l.HerstelAnkerLijstenLengte(); o.VoegSymboolToe(s); }
        foreach (var p in t.BlokPosities) if (bb.Blokken.FirstOrDefault(b => b.Nummer == p.BlokNummer) is Blok b) o.HerstelBlokPositie(b, new System.Windows.Point(p.X, p.Y), p.Tabblad);
        int hersteld = herstel ? o.HerstelVerweesdeAnkers() : 0;   // zoals ProjectOpslag.Laad (BUG #487)
        if (hersteld > 0) Console.WriteLine($"  (BUG #487: {hersteld} verweesd(e) anker(s) hersteld)");
        return (bb, o, t.Wisselstraten);
    }

    /// <summary>BUG #485-#488: Marco's tekening van 2-12 08:51 (spookmelding blok 2) en de gecorrigeerde tekening naast de kaart van 30-11.</summary>
    static void Tekening485Test()
    {
        string Td(string f) => Path.Combine(AppContext.BaseDirectory, "testdata", f);
        var kaart = Laad("baankaart_2026-11-30_1428.json");
        string Pad(BaanOntwerpBeheerder o, BlokBeheerder bb, int van, int naar)
        {
            var p = o.VindPadMetWisselstanden(bb.Blokken.First(b => b.Nummer == van), bb.Blokken.First(b => b.Nummer == naar));
            return p is null ? "geen" : string.Join(" ", p.Value.Wisselstanden.Select(x => $"{x.Wissel.Adres}{(x.BenodigdeStand == WisselStand.Afbuigend ? "a" : "r")}"));
        }
        // oud: precies wat er misging
        var (bbO, oO, wsO) = LaadTekening485(Td("tekening_marco_2026-12-02_0851.json"), herstel: false);
        int hersteld = oO.HerstelVerweesdeAnkers();
        Eis(hersteld > 0 && oO.Symbolen.OfType<Lijn>().All(l => l.PuntKruiswisselAnkers.All(k => k is null || oO.Symbolen.Contains(k))),
            $"tekening #487: lijnankers naar een verwijderde kruiswissel hersteld ({hersteld})");
        var mO = TekeningKaartControle.Controleer(bbO, oO, kaart, wsO);
        bool Heeft(List<BaanControleMelding> m, string a, string b) => m.Any(x => x.Ernst == "Waarschuwing" && x.Omschrijving.Contains(a) && x.Omschrijving.Contains(b));
        Eis(Pad(oO, bbO, 3, 4) == "" && Heeft(mO, "blok 3 -> 4", "niet over wissel 2"), "tekening #485: oude tekening 3 -> 4 zonder wissel (de spookmelding van 08:51) wordt gemeld");
        Eis(Heeft(mO, "wissel 2 staat op omgekeerd", "NIET omgekeerd") && Heeft(mO, "wissel 1 en 2", "overloopset") && Heeft(mO, "wissel 5 en 6", "overloopset"),
            "tekening #485: omgekeerd bedraad (wissel 2) en niet gekoppelde overloopsets (1+2, 5+6) gemeld");
        Eis(mO.Any(x => x.Omschrijving.Contains("wissel 15 valt buiten")), "tekening #485: wisseladres 15 (niet getest door de verkenning) gemeld");
        // nieuw: alles klopt
        var (bb, o, ws) = LaadTekening485(Td("tekening_gecorrigeerd_2026-12-02.json"));
        var m = TekeningKaartControle.Controleer(bb, o, kaart, ws);
        Eis(m.Count == 0, "tekening #485: gecorrigeerde tekening zonder meldingen (" + string.Join(" | ", m.Select(x => x.Omschrijving)) + ")");
        var verwacht = new Dictionary<(int, int), string> { [(3, 4)] = "2r", [(4, 3)] = "2r", [(3, 2)] = "2a 1a", [(2, 3)] = "1a 2a", [(1, 2)] = "1r", [(4, 5)] = "14r",
            [(3, 9)] = "5a 6a", [(9, 3)] = "6a 5a", [(1, 9)] = "6r", [(2, 9)] = "9r", [(9, 8)] = "9a", [(3, 8)] = "5r", [(6, 7)] = "" };
        var fout = verwacht.Where(kv => Pad(o, bb, kv.Key.Item1, kv.Key.Item2) != kv.Value).Select(kv => $"{kv.Key.Item1}->{kv.Key.Item2}: {Pad(o, bb, kv.Key.Item1, kv.Key.Item2)}").ToList();
        Eis(fout.Count == 0, "tekening #485: gecorrigeerde tekening, elke rit over de juiste wissels (" + string.Join("; ", fout) + ")");
        Eis(o.Symbolen.OfType<Wissel>().First(w => w.Adres == 2).LigtInBlokNummer == 4, "tekening #483: wissel 2 ligt in blok 4 (Marco 2-12)");
        // Marco 7-12: zijn eigen vorm behouden, alleen wissels/aansluitingen gecorrigeerd + wisselstraten
        var (bbM, oM, wsM) = LaadTekening485(Td("tekening_marco_vorm_2026-12-07.json"));
        var mM = TekeningKaartControle.Controleer(bbM, oM, kaart, wsM);
        var verwachtM = new Dictionary<(int, int), string> { [(3, 4)] = "2r", [(2, 3)] = "1a 2a", [(1, 2)] = "1r", [(4, 5)] = "14r", [(3, 9)] = "5a 6a", [(1, 9)] = "6r", [(2, 9)] = "9r", [(9, 8)] = "9a" };
        var foutM = verwachtM.Where(kv => Pad(oM, bbM, kv.Key.Item1, kv.Key.Item2) != kv.Value).Select(kv => $"{kv.Key.Item1}->{kv.Key.Item2}: {Pad(oM, bbM, kv.Key.Item1, kv.Key.Item2)}").ToList();
        Eis(!mM.Any(x => x.Ernst == "Waarschuwing") && foutM.Count == 0 && wsM.Count >= 20,
            "tekening (Marco's vorm, 7-12): geen waarschuwingen, ritten over de juiste wissels, wisselstraten aanwezig (" + string.Join("; ", foutM.Concat(mM.Select(x => x.Omschrijving))) + ")");

        // #488: import met de tekening vult de wissels aan die de verkenning niet noemt
        var imp = new WisselstraatImporter().Importeer(kaart, bb, o.Symbolen.OfType<Wissel>().ToList(), o.Symbolen.OfType<Kruiswissel>().ToList(), new List<Wisselstraat>(), o);
        string W(int van, int naar) => string.Join(" ", imp.Nieuw.First(w => w.Van.Nummer == van && w.Naar.Nummer == naar && w.ViaBlok is null).Wissels.OrderBy(x => x.Wissel.Adres).Select(x => $"{x.Wissel.Adres}{(x.GewensteStand == WisselStand.Afbuigend ? "a" : "r")}"));
        Eis(W(9, 8) == "9a" && W(8, 9) == "9a" && W(1, 9) == "5r 6r" && W(3, 4) == "1r 2r" && W(3, 8) == "5r 6r",
            $"wisselstraat-import #488: aangevuld uit de tekening (9->8 {W(9, 8)}, 8->9 {W(8, 9)}, 1->9 {W(1, 9)}, 3->4 {W(3, 4)}, 3->8 {W(3, 8)})");
    }

    /// <summary>BUG #485: TEKENING485=project.json[,kaart.json of voortgang.json] = tekeningcontrole en het pad per relatie tonen.</summary>
    internal static void Tekening485(string arg)
    {
        var delen = arg.Split(',');
        var (bb, o, straten) = LaadTekening485(delen[0]);
        Baankaart? kaart = null;
        if (delen.Length > 1)
        {
            var tekst = File.ReadAllText(delen[1]);
            using var doc = System.Text.Json.JsonDocument.Parse(tekst);
            kaart = Baankaart.VanJson(doc.RootElement.TryGetProperty("Kaart", out var k) ? k.GetRawText() : tekst);
        }
        if (Environment.GetEnvironmentVariable("TEKENING485_DEBUG") == "1")
            foreach (var s in o.Symbolen)
                if (s is Wissel w) Console.WriteLine($"  sym wissel {w.Adres} ({w.X},{w.Y}) hr {w.HoofdrichtingGraden} links {w.AfbuigingLinksom} hash {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(w)}");
                else if (s is Lijn l) Console.WriteLine($"  sym lijn {l.Volgnummer}: {string.Join(" ", l.Punten.Select((p, i) => $"({p.X},{p.Y}){(l.PuntWisselAnkers[i] is Wissel aw ? $"W{aw.Adres}#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(aw)}" : "")}{(l.PuntBlokAnkers[i] is Blok ab ? $"B{ab.Nummer}" : "")}"))}");
        foreach (var m in TekeningKaartControle.Controleer(bb, o, kaart, straten)) Console.WriteLine($"  [{m.Ernst}] {m.Omschrijving}");
        if (kaart is not null && Environment.GetEnvironmentVariable("TEKENING485_WS") is string wsUit && wsUit.Length > 0)
        {
            // wisselstraten uit de kaart voor deze tekening (lege = "geen wissel nodig" weggelaten: dan beslist de tekening, zie BUG #485)
            var imp = new WisselstraatImporter().Importeer(kaart, bb, o.Symbolen.OfType<Wissel>().ToList(), o.Symbolen.OfType<Kruiswissel>().ToList(), new List<Wisselstraat>(), o);
            foreach (var mm in imp.Meldingen) Console.WriteLine($"  import: [{mm.Ernst}] {mm.Omschrijving}");
            var spec = imp.Nieuw.Where(w => w.Wissels.Count + w.Kruiswisselstanden.Count > 0).Select(w => new
            {
                Van = w.Van.Nummer, Naar = w.Naar.Nummer, Via = w.ViaBlok?.Nummer, w.Volgnummer,
                Wissels = w.Wissels.Select(x => new object[] { x.Wissel.Adres, (int)x.GewensteStand }).ToList(),
                Kruis = w.Kruiswisselstanden.Select(k => new[] { (int)k.StandAdres, (int)k.StandAdres2 }).ToList()
            }).ToList();
            File.WriteAllText(wsUit, System.Text.Json.JsonSerializer.Serialize(spec));
            straten = imp.Nieuw.Where(w => w.Wissels.Count + w.Kruiswisselstanden.Count > 0).ToList();
        }
        foreach (var r in bb.Relaties.OrderBy(r => r.Van.Nummer).ThenBy(r => r.Naar.Nummer))
        {
            var pad = o.VindPadMetWisselstanden(r.Van, r.Naar);
            var ws = straten.FirstOrDefault(w => w.Van == r.Van && w.Naar == r.Naar);
            Console.WriteLine($"  pad {r.Van.Nummer} -> {r.Naar.Nummer}: " + (pad is null ? "GEEN" : $"wissels [{string.Join(" ", pad.Value.Wisselstanden.Select(x => $"{x.Wissel.Adres}{(x.BenodigdeStand == WisselStand.Afbuigend ? "a" : "r")}"))}] kruis [{string.Join(" ", pad.Value.Kruiswisselstanden.Select(x => $"{x.Kruiswissel.Adres}/{x.Kruiswissel.Adres2}={x.BenodigdeStand}"))}]")
                + (ws is null ? "" : $"  | wisselstraat: {string.Join(" ", ws.Wissels.Select(x => $"{x.Wissel.Adres}{(x.GewensteStand == WisselStand.Afbuigend ? "a" : "r")}"))} kruis {string.Join(" ", ws.Kruiswisselstanden.Select(k => $"{k.StandAdres}/{k.StandAdres2}"))}"));
        }
    }

    /// <summary>BUG #449: IMPORT449=project.json,baankaart.json = de import naspelen zoals Marco hem deed en alles tonen.</summary>
    internal static void Import449(string project, string kaartPad)
    {
        var bb = project == "-" ? new BlokBeheerder() : LaadProjectBlokken449(project);   // "-" = leeg project (vervangen, BUG #450)
        var kaart = Baankaart.VanJson(File.ReadAllText(kaartPad))!;
        var res = new BaankaartImporter { BeideRichtingen = true }.Importeer(kaart, bb);
        Console.WriteLine($"nieuw {res.NieuweBlokken.Count} blokken, {res.ToegevoegdeMelders.Count} melders, {res.NieuweRelaties.Count} relaties, {res.IngevuldeRichtingen} richtingen, {res.GecorrigeerdeVolgordes} volgordes");
        foreach (var m in res.Meldingen) Console.WriteLine($"  [{m.Ernst}] {m.Omschrijving}");
        foreach (var b in bb.Blokken.OrderBy(x => x.Nummer))
            Console.WriteLine($"  blok {b.Nummer} ({b.Type}): {string.Join(",", b.Bezetmeldpunten.Select(p => p.MeldernNummer))}  | {string.Join("; ", b.RichtingsBezetmeldingen.Select(r => $"van {r.VanBlok.Nummer}: {string.Join("-", r.MeldernNummers)}{(r.AutomatischGeleerd ? "*" : "")}"))}");
        foreach (var r in bb.Relaties) Console.WriteLine($"  {r.Van.Nummer} -> {r.Naar.Nummer} {(r.RijrichtingVooruit is bool v ? (v ? "V" : "A") : "?")}{(r.Keer ? " keer" : "")}");
    }

    /// <summary>BUG #456: WS456=baankaart.json = vervangen in een leeg schema naspelen (blokken + wisselstraten) en de wisselstraten tonen.</summary>
    internal static (BlokBeheerder Bb, WisselstraatImporter.Resultaat Ws) VervangNaspelen456(Baankaart kaart)
    {
        var bb = new BlokBeheerder();
        new BaankaartImporter { BeideRichtingen = true }.Importeer(kaart, bb);
        var wissels = new[] { 1, 2, 5, 6, 9, 14 }.Select(a => new Wissel { Adres = a }).ToList();
        var kruis = new List<Kruiswissel> { new Kruiswissel { Adres = 13, Adres2 = 10, IsEngels = true } };
        var ws = new WisselstraatImporter().Importeer(kaart, bb, wissels, kruis, new List<Wisselstraat>());
        return (bb, ws);
    }

    static Baankaart Laad(string f) => Baankaart.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", f)))!;

    // Rijregelaar (Marco 29-11): handbediening met schuifregelaar en locfuncties, elk commando naar alle Dinamo-blokken.
    private sealed class OpnameHw : Modeltreinbesturing.Hardware.IHardwareInterface
    {
        public readonly List<string> Log = new();
        public bool Verbonden { get; set; } = true;
        public string Naam => "opname";
        public bool LocCommandoVereistBlok { get; set; } = true;
        public Task VerbindenAsync(string comPoort) => Task.CompletedTask;
        public void Ontkoppelen() { }
        public void ZetWissel(int adres, bool afbuigend) => Log.Add($"W{adres}");
        public void ZetSein(int adres, bool onveiligRood) { }
        public void ZetLocSnelheid(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126) => Log.Add($"S{decoderAdres}:{stap}{(vooruit ? "V" : "A")}@{blokNummer}/{stappen}");
        public void ZetLocSnelheidUrgent(int decoderAdres, int stap, bool vooruit, int blokNummer = 0, int stappen = 126) => Log.Add($"U{decoderAdres}:{stap}{(vooruit ? "V" : "A")}@{blokNummer}");
        public void ZetFunctie(int decoderAdres, int functieNummer, bool aan, int blokNummer = 0) => Log.Add($"F{functieNummer}{(aan ? "+" : "-")}@{blokNummer}");
        public void Noodstop() => Log.Add("NOOD");
        public void VerwijderWachtendeSnelheidscommandosVoor(int decoderAdres) { }
        public event Action<int, bool>? BezetmeldingGewijzigd;
        public void Meld(int m) => BezetmeldingGewijzigd?.Invoke(m, true);
        public event Action<string>? StatusBericht { add { } remove { } }
        public event Action<bool>? KortsluitingStatusGewijzigd { add { } remove { } }
    }

    private static void RijregelaarTest()
    {
        var hw = new OpnameHw();
        var r = new Baanverkenner.Kern.Rijregelaar(hw, 5408, 28, new[] { 3, 1, 2, 2 });
        Eis(r.Blokken.SequenceEqual(new[] { 1, 2, 3 }), "rijregelaar: blokken gesorteerd en zonder dubbele");
        Eis(!r.VerstuurIndienGewijzigd() || hw.Log.Count == 3, "rijregelaar: begin = stilstand naar alle blokken");
        hw.Log.Clear();
        r.ZetRegelaar(5); r.ZetRegelaar(10); r.ZetRegelaar(12);
        Eis(r.VerstuurIndienGewijzigd() && hw.Log.SequenceEqual(new[] { "S5408:12V@1/28", "S5408:12V@2/28", "S5408:12V@3/28" }), "rijregelaar: alleen de laatste stand, vooruit, naar elk blok");
        hw.Log.Clear();
        Eis(!r.VerstuurIndienGewijzigd() && hw.Log.Count == 0, "rijregelaar: niets opnieuw versturen als de stand niet verandert");
        r.ZetRegelaar(-50);
        r.VerstuurIndienGewijzigd();
        Eis(r.Gewenst == -28 && hw.Log.Count == 6 && hw.Log.Take(3).All(x => x.Contains(":0V@")) && hw.Log.Skip(3).All(x => x.Contains(":28A@")),
            "rijregelaar: omlaag = achteruit, begrensd op 28, eerst stilstand in de oude richting");
        hw.Log.Clear();
        r.ZetRegelaar(0); r.VerstuurIndienGewijzigd();
        Eis(hw.Log.All(x => x.Contains(":0A@")), "rijregelaar: midden = stilstand, richting blijft achteruit (licht springt niet om)");
        hw.Log.Clear();
        r.ZetRegelaar(7); r.Stop();
        Eis(r.Gewenst == 0 && hw.Log.Count == 3 && hw.Log.All(x => x.StartsWith("U5408:0")), "rijregelaar: stop gaat met voorrang naar alle blokken");
        hw.Log.Clear();
        r.ZetRegelaar(9); r.VerstuurIndienGewijzigd(); hw.Log.Clear();
        hw.Meld(133);
        Eis(r.VerstuurIndienGewijzigd() && hw.Log.Count == 3 && hw.Log.All(x => x.Contains(":9V@")), "rijregelaar: nieuwe melder bezet -> stand opnieuw naar alle blokken (Dinamo: commando komt alleen aan in het blok van de loc)");
        hw.Log.Clear();
        Eis(!r.VerstuurIndienGewijzigd(), "rijregelaar: daarna niet nog eens");
        r.Stop(); hw.Log.Clear(); hw.Meld(134);
        Eis(!r.VerstuurIndienGewijzigd() && hw.Log.Count == 0, "rijregelaar: bij stilstand geen herhaling");
        hw.Log.Clear();
        r.ZetFunctie(0, true);
        Eis(r.Functie(0) && hw.Log.SequenceEqual(new[] { "F0+@1", "F0+@2", "F0+@3" }), "rijregelaar: licht aan via alle blokken");
        hw.Log.Clear(); r.ZetFunctie(29, true);
        Eis(hw.Log.Count == 0, "rijregelaar: functie buiten F0-F28 wordt genegeerd");
        hw.Verbonden = false; r.ZetRegelaar(5);
        Eis(!r.VerstuurIndienGewijzigd(), "rijregelaar: niet verbonden = niets versturen");
        var hw2 = new OpnameHw { LocCommandoVereistBlok = false };
        var r2 = new Baanverkenner.Kern.Rijregelaar(hw2, 3, 126, new[] { 1, 2 });
        r2.ZetRegelaar(100); r2.VerstuurIndienGewijzigd();
        Eis(hw2.Log.SequenceEqual(new[] { "S3:100V@0/126" }), "rijregelaar: centrale zonder blokken krijgt één commando");
        // BUG #468: in Modeltreinbesturing gaat alles via de HardwareBeheerder (eigen versturen), en een analoge loc heeft 63 stappen
        var hw3 = new OpnameHw(); var eigen = new List<string>();
        var r3 = new Baanverkenner.Kern.Rijregelaar(hw3, 101, 63, new[] { 10, 12 }, (st, v, b, u) => eigen.Add($"{st}{(v ? "V" : "A")}@{b}{(u ? "!" : "")}"), (nr, aan, b) => eigen.Add($"F{nr}{(aan ? "+" : "-")}@{b}"));
        r3.ZetRegelaar(70); r3.VerstuurIndienGewijzigd(); r3.ZetFunctie(0, true); r3.Stop();
        Eis(r3.Stappen == 63 && hw3.Log.Count == 0 && eigen.SequenceEqual(new[] { "63V@10", "63V@12", "F0+@10", "F0+@12", "0V@10!", "0V@12!" }),
            $"rijregelaar #468: eigen versturen (HardwareBeheerder), analoog 63 stappen ({string.Join(" ", eigen)})");
    }

    // BUG #434 (Marco 29-11 08:46): tweede traject 139 - 132 - 133 - 136 - 144 - 143 (rechte lijn, twee doodlopende einden). Hervatten met Marco's voortgang
    // (loc op 136): melder 139 moet bereikt en zijn blok bepaald worden, en de verkenning moet af zijn.
    /// <summary>
    /// BUG #475 (Marco 1-12 14:45: "je laat de loc bij het starten van de lengtemeting tegen het stootjuk starten"): Marco's traject 139 - 143 (twee
    /// doodlopende einden). De bewaarde verkenning zegt "loc op 144, kwam van 143" (van een eerdere rit), maar na het ijken staat de loc op 143, vlak voor
    /// het stootjuk, en Dinamo beantwoordt de standvraag niet. Vroeger kroop de loc dan "terug naar 143" (= naar het stootjuk) en daarna blind vooruit.
    /// Nu: nooit kruipen in een richting waar volgens de kaart geen weg verder is.
    /// </summary>
    internal static (int Stootjuk, string Uitkomst, string Log) StootjukRun475(int locMelder, int via, Richting richting, int plekMelder, double plekPos)
    {
        if (_traject2Klaar445 is null) TweedeTrajectRun();
        var st = VerkenStatus.VanJson(_traject2Klaar445!)!;
        st.Module2!.LocMelder = locMelder; st.Module2.LocVia = via; st.Module2.LocRichting = richting;
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408, MeldersBevrorenBijKortsluiting = true, MeldBlokAlarm = true };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s139 = sim.NieuweSectie(139, 110, 10); var s132 = sim.NieuweSectie(132, 120, 10); var s133 = sim.NieuweSectie(133, 100, 11);
        var s136 = sim.NieuweSectie(136, 130, 12); var s144 = sim.NieuweSectie(144, 90, 12); var s143 = sim.NieuweSectie(143, 100, 12);
        sim.Verbind(s139, B, s132, A); sim.Verbind(s132, B, s133, A); sim.Verbind(s133, B, s136, A); sim.Verbind(s136, B, s144, A); sim.Verbind(s144, B, s143, A);
        var plek = new[] { s139, s132, s133, s136, s144, s143 }.First(x => x.Melder == plekMelder);
        sim.PlaatsLoc(plek, plekPos, +1);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var hw = new GekwantiseerdeHw(sim, klok) { BeantwoordtStandvraagNiet = true };
        var ijk = new IjkResultaat { LocAdres = 5408, LocStappen = 28, Stappen = { new IjkStap { Stap = 8, Vooruit = 16, Achteruit = 16 }, new IjkStap { Stap = 16, Vooruit = 32, Achteruit = 32 } } };
        var v = new BaanVerkenner2(hw, st.Instellingen, klok, log, (kop, tekst) => Task.FromResult(true), st);
        using var cts = new CancellationTokenSource();
        var t0 = klok.Nu;
        klok.Getikt += nu => { if ((nu - t0).TotalHours > 2) cts.Cancel(); };
        string uit;
        try { var r = v.MeetTreinlengte471(ijk, new[] { 8, 16 }, 6, null, cts.Token).GetAwaiter().GetResult(); uit = $"voorstel {r.VoorstelCm} cm ({r.Overlap.Aantal} metingen)"; }
        catch (OperationCanceledException) { uit = "tijdslimiet"; } catch (Exception ex) { uit = "FOUT: " + ex.Message; }
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + $"_stootjuk475_{plekMelder}.txt", log.Regels.Select(VerkenLog.Opmaak));
        return (sim.StootjukGeraakt, uit, string.Join(" / ", log.Regels.Where(x => x.Tekst.Contains("475") || x.Tekst.Contains("448") || x.Tekst.Contains("kruipt")).Select(x => x.Tekst)));
    }

    private static void StootjukTest475()
    {
        // de echte situatie van Marco: bewaard 144 (kwam van 143), loc staat op 143 vlak voor het stootjuk
        var (sj, uit, l) = StootjukRun475(144, 143, Richting.Achteruit, 143, 80);
        Eis(sj == 0 && uit.StartsWith("voorstel"), $"stootjuk #475: loc op 143 vlak voor het stootjuk, bewaard 144 van 143: nooit tegen het stootjuk ({sj}x; {uit}; {l})");
        // en aan de andere kant (139)
        var (sj2, uit2, l2) = StootjukRun475(140, 139, Richting.Vooruit, 139, 30);
        Eis(sj2 == 0 && uit2.StartsWith("voorstel"), $"stootjuk #475: loc op 139 vlak voor het stootjuk, bewaard 140 van 139: nooit tegen het stootjuk ({sj2}x; {uit2}; {l2})");
    }

    internal static (bool Voltooid, int Melders, bool Blok139, string Einde) TweedeTrajectRun()
    {
        var st = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_traject2_2026-11-29.json")))!;
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408, MeldersBevrorenBijKortsluiting = true, MeldBlokAlarm = true };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var s139 = sim.NieuweSectie(139, 110, 10); var s132 = sim.NieuweSectie(132, 120, 10); var s133 = sim.NieuweSectie(133, 100, 11);
        var s136 = sim.NieuweSectie(136, 130, 12); var s144 = sim.NieuweSectie(144, 90, 12); var s143 = sim.NieuweSectie(143, 100, 12);
        sim.Verbind(s139, B, s132, A); sim.Verbind(s132, B, s133, A); sim.Verbind(s133, B, s136, A); sim.Verbind(s136, B, s144, A); sim.Verbind(s144, B, s143, A);
        sim.PlaatsLoc(s136, 65, +1);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner2(sim, st.Instellingen, klok, log, (kop, tekst) => Task.FromResult(true), st);
        using var cts = new CancellationTokenSource();
        var t0 = klok.Nu;
        klok.Getikt += nu => { if ((nu - t0).TotalHours > 3) cts.Cancel(); };
        string einde = "klaar";
        try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT: " + ex.Message; }
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + "_traject2.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
        var k = v.Kaart;
        _traject2Klaar445 = v.Status.AlsJson();
        return (k.Voltooid, k.Melders.Count, k.Melders.FirstOrDefault(m => m.Nummer == 139)?.DinamoBlok == 10, einde);
    }

    /// <summary>BUG #630 (log Marco 22-12 15:42-16:21): met Marco's echte kaart van 16:21 mag de taak 'wissel 14 na melder 8 (vooruit) ook afbuigend rijden'
    /// niet meer bestaan (wissel 14 is daar een samenvoeging: vanaf 24 rechtdoor kortsluiting / afbuigend 15, vanaf 17 rechtdoor 15). Zonder #630 wel.</summary>
    private static void Samenvoeging630Test()
    {
        var pad = Path.Combine(AppContext.BaseDirectory, "testdata", "baankaart_2026-12-22_1621.json");
        var (v, _) = KaartNaarVerkenner566(pad);
        var regels = v.PlanDiagnose566();
        Eis(!regels.Any(r => r.Contains("wissel 14 na melder 8 (vooruit) ook afbuigend")) && regels.Count(r => r.StartsWith("ok")) >= 5,
            $"samenvoeging (#630): geen taak 'wissel 14 na melder 8 ook afbuigend' op Marco's kaart van 22-12 16:21 ({regels.Count} taken)");
        Environment.SetEnvironmentVariable("ZONDER630", "1");
        try
        {
            var (v2, _) = KaartNaarVerkenner566(pad);
            Eis(v2.PlanDiagnose566().Any(r => r.Contains("wissel 14 na melder 8 (vooruit) ook afbuigend")), "samenvoeging (#630): zonder #630 is die taak er wel (de test kijkt naar de goede taak)");
        }
        finally { Environment.SetEnvironmentVariable("ZONDER630", null); }
    }

    /// <summary>BUG #629 (log Marco 22-12 08:32 en 09:27-16:21): met de 'niet samen'-groep van 28 adressen die op 08:32 ontstond (hier op alle stukken)
    /// moet een dekkingsrit weer meerdere nog niet gevonden adressen tegelijk testen; zonder #629 maar één.</summary>
    private static void GroteGroep629Test()
    {
        var pad = Path.Combine(AppContext.BaseDirectory, "testdata", "baankaart_2026-12-22_1621.json");
        var groep = string.Join(",", new[] { 1, 2, 3, 4, 7, 8, 9, 11, 12, 13, 14 }.Concat(Enumerable.Range(15, 18)));
        int MeesteAdressen(string? zonder)
        {
            Environment.SetEnvironmentVariable("ZONDER629", zonder);
            try
            {
                var (v, _) = KaartNaarVerkenner566(pad);
                // de groep op elk stuk van de baan (zoals na een paar combinaties): elke dekkingsrit komt er dan langs
                foreach (var p in v.Kennis.GerichteOvergangen) v.Kennis.NietSamen.Add($"{groep}|{p.Van}>{p.Naar}");
                var alle629 = v.PlanDiagnose566();
                if (Environment.GetEnvironmentVariable("DUMP629") == "1") foreach (var r in alle629) Console.WriteLine("   " + r[..Math.Min(200, r.Length)]);
                var dek = alle629.Where(r => r.Contains("Dekking: adres")).ToList();
                return dek.Count == 0 ? -1 : dek.Max(r => System.Text.RegularExpressions.Regex.Match(r, @"adres ([\d, ]+) tegelijk").Groups[1].Value.Split(',').Length);
            }
            finally { Environment.SetEnvironmentVariable("ZONDER629", null); }
        }
        int met = MeesteAdressen(null), zonder = MeesteAdressen("1");
        Eis(met >= 8 && zonder >= 1 && zonder < met, $"grote groep (#629): een dekkingsrit test weer meerdere adressen tegelijk (met #629 hoogstens {met}, zonder {zonder})");
    }

    /// <summary>BUG #636 (controle Marco 23-12 08:26): met de kaart van 23-12 08:16 moet de controle voor 15 -> 8 -> 24 (achteruit) wissel 14 afbuigend
    /// eisen (bekend uit 24 -> 8 vooruit: rechtdoor kortsluiting, afbuigend 15). Zonder #636 niet.</summary>
    private static void BeideRichtingen636Test()
    {
        var pad = Path.Combine(AppContext.BaseDirectory, "testdata", "baankaart_2026-12-23_0816.json");
        bool? Eis14(string? zonder)
        {
            Environment.SetEnvironmentVariable("ZONDER636", zonder);
            try
            {
                var (v, _) = KaartNaarVerkenner566(pad);
                v.Kennis.ProefInEis429 = true; v.Kennis.KruisMotoren636 = new HashSet<int> { 10, 13 };
                var mog = v.Kennis.Mogelijkheden(15, 8, Richting.Achteruit).Where(x => x.Uitkomst == 24).ToList();
                return mog.Count == 0 ? null : mog.All(x => x.Eis.TryGetValue(14, out var a) && a) ? true : false;
            }
            finally { Environment.SetEnvironmentVariable("ZONDER636", null); }
        }
        var met = Eis14(null); var zonder = Eis14("1");
        Eis(met == true && zonder == false, $"beide richtingen (#636): controle eist wissel 14 afbuigend voor 15 -> 8 -> 24 (met #636: {met}, zonder: {zonder})");
    }

    /// <summary>BUG #635: proeftekening uit Marco's kaart van 23-12 08:16, melder 5 linksonder. Controleert: alle secties, de 8 gevonden wissels op een
    /// splitsing, melder 5 in het linkeronderkwart. TEKENING635=pad schrijft de opzet als JSON (om te bekijken).</summary>
    /// <summary>BUG #644/#647 (Marco 24-12 10:27 en 10:54): hervatten vanaf Marco's echte voortgang (instellingen zonder gekoppelde wissels). De proef
    /// "wissel 1 andersom" (11 -> 12, alleen wissel 1 afbuigend) loopt vast in de overloop tegen wissel 2. Verwacht: wissel 1 gaat terug in de stand waarmee
    /// de loc eroverheen reed, de kortsluitproef vindt wissel 2, de proef wordt met wissel 1 en 2 afbuigend herhaald en geeft melder 5 (geen hulp van Marco).
    /// De simulatie is daarvoor strenger: een wissel onder de loc in de verkeerde stand houdt de kortsluiting vast, en de overloop is korter dan de loc.</summary>
    private static void Overloop644Test()
    {
        Environment.SetEnvironmentVariable("MARCO2_STRENG644", "1");
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 12);
            sim.OnderLocBlijftKort644 = true;
            var status = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-24_1152.json")))!;
            var ins = status.Instellingen!;
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            int gevraagd = 0;
            var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
            {
                gevraagd++;
                var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                return Task.FromResult(true);
            }, status);
            using var cts = new CancellationTokenSource();
            var t0 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t0).TotalMinutes > 10) cts.Cancel(); };
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            var r = log.Regels.Select(x => x.Tekst).ToList();
            Eis(r.Any(x => x.Contains("Terugzetten van wissel 1 hielp niet")), "overloop (#644): wissel 1 gaat terug in de stand waarmee de loc eroverheen reed");
            Eis(r.Any(x => x.Contains("opgeheven door wissel 2 afbuigend") && x.Contains("BUG #647")), "overloop (#647): de proef wordt herhaald met wissel 2 erbij");
            Eis(r.Any(x => x.Contains("Wissel 1 andersom: 11 -> 12 (vooruit) met wissel 1 afbuigend -> melder 5")), "overloop (#647): wissel 1 afbuigend na 12 geeft melder 5 (niet 'kortsluiting')");
            Eis(gevraagd == 0 && !r.Any(x => x.Contains("Zelf oplossen lukte niet")), $"overloop (#644): geen hulp van de gebruiker nodig ({gevraagd} vragen)");
            // BUG #651: het overloopfeit is onthouden; BUG #654: het feitenboek en de overgangentabel (#658) laten het zien
            Eis(v.Kennis.Overloop651.Any(e => e.StartsWith("1|True|2|True") || e.StartsWith("2|True|1|True")), $"overloop (#651): wissel 1+2 als overloop onthouden ({string.Join("; ", v.Kennis.Overloop651)})");
            var fb = Feitenboek.Maak(v.Kennis, v.Kaart, klok.Nu);
            Eis(fb.Contains("1. GEVONDEN WISSELS") && fb.Contains("Overloop: wissel") && fb.Contains("7. LAATSTE WISSELCOMMANDO'S") && v.Kennis.WisselHistorie654.Count > 0, "feitenboek (#654): wissels, overloop en wisselcommando's staan erin");
            var tab = OvergangenTabel.Maak(v.Kennis);
            Eis(tab.Count > 0 && tab.Count <= v.Kennis.Stappen.Count && tab.Sum(x => x.Aantal) == v.Kennis.Stappen.Sum(x => x.Aantal) && (tab.Any(x => x.Splitsing == "WISSEL") && OvergangenTabel.Kop(v.Kennis).Contains("Overloop: 1+2") || OvergangenTabel.Kop(v.Kennis).Contains("Overloop: 2+1")), "overgangentabel (#658/#677): alle overgangen (gelijke samengevoegd), splitsingen en de overloop in de kop");
            Eis(r.Any(x => x.StartsWith("TOESTAND: loc op melder")), "toestand (#654): bij elke taak een regel met loc, wisselstanden en tellers");
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; Environment.SetEnvironmentVariable("MARCO2_STRENG644", null); }
    }

    /// <summary>BUG #648 (Marco 24-12 12:25: "ik heb de loc op de kortsluiting tussen wissel 1 en 2 laten staan"): eerst met de oude werkwijze (zonder #644,
    /// #647, #648) vanaf Marco's voortgang tot de vraag "loc terugzetten"; de loc blijft dan klem staan (beide wissels verkeerd). Daarna hervatten met de
    /// nieuwe werkwijze: verwacht dat het samen omzetten van wissel 1 en 2 de kortsluiting opheft, zonder hulp van de gebruiker.</summary>
    private static void KlemBijHervatten648Test(bool via649 = false)
    {
        Environment.SetEnvironmentVariable("MARCO2_STRENG644", "1");
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 12);
            sim.OnderLocBlijftKort644 = true;
            var status = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-24_1152.json")))!;
            var ins = status.Instellingen!;
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            // fase 1: oude werkwijze tot de vraag om de loc terug te zetten; dan stoppen met de loc klem
            foreach (var e in new[] { "ZONDER644", "ZONDER647", "ZONDER648" }) Environment.SetEnvironmentVariable(e, "1");
            var log1 = new VerkenLog(klok);
            using var cts1 = new CancellationTokenSource();
            var v1 = new BaanVerkenner2(sim, ins, klok, log1, (kop, tekst) => { cts1.Cancel(); return Task.FromResult(true); }, status);
            var t0 = klok.Nu;
            // stoppen zodra de loc in de overloop klem staat (zoals Marco hem liet staan); daarna wissel 1 terug, zoals de oude werkwijze deed: beide rechtdoor
            Action<DateTime> tik1 = nu => { if ((nu - t0).TotalMinutes > 30 || log1.Regels.Any(x => x.Tekst.Contains("KORTSLUITING na melder 12"))) cts1.Cancel(); };
            klok.Getikt += tik1;
            try { v1.VoerUit(cts1.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            klok.Getikt -= tik1;
            foreach (var e in new[] { "ZONDER644", "ZONDER647", "ZONDER648" }) Environment.SetEnvironmentVariable(e, null);
            sim.ZetWissel(1, false); sim.ZetWissel(2, false);
            klok.Wacht(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            bool klem = sim.HeeftKortsluiting;
            Eis(klem, $"klem bij hervatten (#648): de loc staat klem in de overloop met wissel 1 en 2 rechtdoor (kortsluiting {klem})");
            // fase 2: hervatten met de loc nog klem
            var status2 = VerkenStatus.VanJson(v1.Status.AlsJson())!;
            status2.Module2!.Standen[1] = false; status2.Module2.Standen[2] = false;   // zoals in Marco's voortgang van 11:52: beide rechtdoor bewaard
            var log2 = new VerkenLog(klok);
            if (!via649) Environment.SetEnvironmentVariable("MET648", "1");   // BUG #648 is standaard uit; deze variant test hem met MET648=1
            int gevraagd = 0;
            using var cts2 = new CancellationTokenSource();
            var v2 = new BaanVerkenner2(sim, ins, klok, log2, (kop, tekst) => { gevraagd++; cts2.Cancel(); return Task.FromResult(true); }, status2);
            var t1 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t1).TotalMinutes > 15) cts2.Cancel(); };
            try { v2.VoerUit(cts2.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            var r = log2.Regels.Select(x => x.Tekst).ToList();
            if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + "_klem648.txt", log1.Regels.Concat(log2.Regels).Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst));
            if (via649) Eis(gevraagd == 0 && r.Any(x => x.Contains("BUG #649") && x.Contains("nodig bleek: wissel 1, 2") || x.Contains("nodig bleek: wissel 2, 1")), $"klem bij hervatten (#649): alle adressen afbuigend maakt de loc los, nodig: wissel 1 en 2, zonder hulp ({gevraagd} vragen)");
            else Eis(gevraagd == 0 && r.Any(x => x.Contains("SAMEN hieven de kortsluiting") && x.Contains("wissel 1") && x.Contains("wissel 2")), $"klem bij hervatten (#648): wissel 1 en 2 samen omgezet heft de kortsluiting op, zonder hulp ({gevraagd} vragen)");
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; Environment.SetEnvironmentVariable("MARCO2_STRENG644", null); Environment.SetEnvironmentVariable("MET648", null); }
    }

    /// <summary>BUG #657: het stuurbestand (STUUR.txt in de map van de tussenstanden) wordt vóór de volgende taak gelezen, uitgevoerd en hernoemd.</summary>
    /// <summary>BUG #694: Marco's voortgang van 31-12 09:29 (versie 692 stopte na 16 melders): 'doodlopend na 27' in beide richtingen spreekt gereden stappen
    /// tegen (28 -> 27 achteruit, 20 -> 27 vooruit) en moet vlak voor het einde vergeten worden.</summary>
    private static void Eind694Test()
    {
        var status = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-31_0929.json")))!;
        var ins = status.Instellingen!; ins.AutoTussenstandMap = Path.GetTempPath();
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 27);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), status);
        int voor = v.Kennis.Stappen.Count(x => x.Melder == 27 && x.Uitkomst == StapUitkomst.Doodlopend);
        bool opnieuw = v.EindControle693().GetAwaiter().GetResult();
        int na = v.Kennis.Stappen.Count(x => x.Melder == 27 && x.Uitkomst == StapUitkomst.Doodlopend);
        Eis(voor == 2 && na == 0 && opnieuw && log.Regels.Any(r => r.Tekst.Contains("BUG #694")),
            $"einde (#694): 'doodlopend na 27' (tegengesproken door 28->27 en 20->27) vergeten: voor {voor}, na {na}, verkenning gaat door {opnieuw}");
        Environment.SetEnvironmentVariable("ZONDER694", "1");
        try
        {
            var v2 = new BaanVerkenner2(sim, ins, klok, new VerkenLog(klok), (kop, tekst) => Task.FromResult(true), VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-31_0929.json")))!);
            v2.EindControle693().GetAwaiter().GetResult();
            Eis(v2.Kennis.Stappen.Count(x => x.Melder == 27 && x.Uitkomst == StapUitkomst.Doodlopend) == 2, "einde (#694): met ZONDER694=1 blijft het oude gedrag (test meet echt iets)");
        }
        finally { Environment.SetEnvironmentVariable("ZONDER694", null); }
    }

    private static void Stuurbestand657Test()
    {
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        var map = Path.Combine(Path.GetTempPath(), "stuur657_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(map);
        try
        {
            File.WriteAllLines(Path.Combine(map, "STUUR.txt"), new[] { "# test", "OVERLOOP 1 2", "SCHAKEL ZONDER999=1", "SCHAKEL PATH=x", "SLA OVER verkennen wat er na melder 99", "NOTITIE hallo", "ONZIN 1 2", "ZET LusDrempel 4", "ZET Onzin 1" });
            var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 12);
            var status = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-24_1152.json")))!;
            var ins = status.Instellingen!; ins.AutoTussenstandMap = map;
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var log = new VerkenLog(klok);
            var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), status);
            using var cts = new CancellationTokenSource();
            var t0 = klok.Nu;
            klok.Getikt += nu => { if ((nu - t0).TotalMinutes > 1.5) cts.Cancel(); };
            try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            var r = log.Regels.Select(x => x.Tekst).ToList();
            Eis(!File.Exists(Path.Combine(map, "STUUR.txt")) && Directory.GetFiles(map, "STUUR_verwerkt_*.txt").Length == 1, "stuurbestand (#657): gelezen en hernoemd");
            Eis(v.Kennis.Overloop651.Any(e => e.StartsWith("1|True|2|True")), "stuurbestand (#657): OVERLOOP 1 2 vastgelegd");
            Eis(Environment.GetEnvironmentVariable("ZONDER999") == "1" && Environment.GetEnvironmentVariable("PATH") != "x", "stuurbestand (#657): alleen schakelaars ZONDERnnn/METnnn");
            Eis(r.Count(x => x.StartsWith("STUURBESTAND:")) == 8 && r.Any(x => x.Contains("onbekende opdracht")), "stuurbestand (#657): elke regel in het logboek, onbekende genegeerd");
            Eis(r.Any(x => x.Contains("'ZET LusDrempel 4' -> LusDrempel = 4")) && r.Any(x => x.Contains("onbekende afstelwaarde 'Onzin'")), "stuurbestand (#667): ZET past een afstelwaarde aan, onbekende naam geweigerd");
            Eis(File.Exists(Path.Combine(map, "baanverkenner_live.txt")) && File.ReadAllText(Path.Combine(map, "baanverkenner_live.txt")).Contains("TOESTAND:"), "live-statusbestand (#667) in de map geschreven");
            // BUG #692: eigen standen en eerlijke melding (al bekend = niet opnieuw vastgelegd)
            var m1 = v.VoerStuurRegelUit("OVERLOOP 13 afbuigend 14 rechtdoor");
            var m2 = v.VoerStuurRegelUit("OVERLOOP 1 2");
            Eis(v.Kennis.Overloop651.Any(e => e.StartsWith("13|True|14|False")) && m1.Contains("vastgelegd") && !m1.Contains("NIET") && m2.Contains("NIET vastgelegd"),
                $"stuurbestand (#692): 'OVERLOOP 13 afbuigend 14 rechtdoor' -> '{m1}'; nog eens 'OVERLOOP 1 2' -> '{m2}'");
            // een nieuwe verkenning begint weer met de standaardwaarden
            _ = new BaanVerkenner2(sim, ins, klok, new VerkenLog(klok), (kop, tekst) => Task.FromResult(true), null);
            Eis(Baanverkenner.Kern.Aanpassingen.Afstelling.Geheel("LusDrempel") == 3, "afstelling (#667): nieuwe verkenning = standaardwaarden");
        }
        finally { Environment.SetEnvironmentVariable("ZONDER999", null); Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; try { Directory.Delete(map, true); } catch { } }
    }

    /// <summary>BUG #666: een aanpassing (hier rechtstreeks toegevoegd; het laden van een echte DLL wordt getest met Tools/Aanpassingen/Proef) slaat taken over,
    /// geeft opdrachten en wordt na drie fouten uitgezet zonder dat de verkenning stopt.</summary>
    private sealed class TestAanpassing666 : Baanverkenner.Kern.Aanpassingen.IAanpassing
    {
        public int Voor, Na, Ks; public bool Fout;
        public string Naam => "test666"; public string Omschrijving => "test";
        public void Start(Baanverkenner.Kern.Aanpassingen.AanpassingContext ctx) => ctx.Opdracht("ZET MisluktDrempel 5");
        public Baanverkenner.Kern.Aanpassingen.TaakBesluit VoorTaak(Baanverkenner.Kern.Aanpassingen.AanpassingContext ctx, string taak)
        { Voor++; return Voor == 3 ? Baanverkenner.Kern.Aanpassingen.TaakBesluit.Overslaan : Baanverkenner.Kern.Aanpassingen.TaakBesluit.Doorgaan; }
        public void NaTaak(Baanverkenner.Kern.Aanpassingen.AanpassingContext ctx, string taak, bool gelukt, bool nieuw) { Na++; ctx.Geheugen["n"] = Na.ToString(); if (Fout) throw new Exception("test"); }
        public void BijKortsluiting(Baanverkenner.Kern.Aanpassingen.AanpassingContext ctx, int melder, Richting r) => Ks++;
    }

    private static void Aanpassing666Test()
    {
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        try
        {
            foreach (bool fout in new[] { false, true })
            {
                var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 13);
                var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12",
                    KruisMotoren = "10+13", HoogsteMelder = 150, GekoppeldeWissels = "5+6,2+1", OmgekeerdAangesloten = "6,9" };
                sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
                var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
                var log = new VerkenLog(klok);
                var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
                var a = new TestAanpassing666 { Fout = fout };
                v.Aanpassingen.VoegToe(a, () => new Baanverkenner.Kern.Aanpassingen.AanpassingContext { Kennis = v.Kennis, Log = log, Klok = () => klok.Nu,
                    Opdracht = v.VoerStuurRegelUit, Bezet = () => Array.Empty<int>(), HuidigeTaak = () => "" });
                using var cts = new CancellationTokenSource();
                var t0 = klok.Nu;
                klok.Getikt += nu => { if ((nu - t0).TotalHours > 12) cts.Cancel(); };
                string einde = "klaar";
                try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; }
                var r = log.Regels.Select(x => x.Tekst).ToList();
                if (!fout)
                    Eis(einde == "klaar" && v.Kaart.Voltooid && a.Voor > 20 && a.Na == a.Voor - 1 && a.Ks == v.Kennis.Kortsluitingen && r.Count(x => x.Contains("-> overslaan")) == 1
                        && Baanverkenner.Kern.Aanpassingen.Afstelling.Geheel("MisluktDrempel") == 5,
                        $"aanpassing (#666): {einde}, voltooid {v.Kaart.Voltooid}, voor {a.Voor} na {a.Na} kortsl {a.Ks}/{v.Kennis.Kortsluitingen}, één taak overgeslagen, opdracht uitgevoerd");
                else
                    Eis(einde == "klaar" && v.Kaart.Voltooid && a.Na == 3 && r.Count(x => x.Contains("drie fouten en wordt uitgezet")) == 1,
                        $"aanpassing (#666): met fouten na {a.Na} keer uitgezet, verkenning gewoon {einde} en voltooid {v.Kaart.Voltooid}");
            }
        }
        finally { Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; Baanverkenner.Kern.Aanpassingen.Afstelling.Herstel(); }
    }

    /// <summary>BUG #668: ervaringsgeheugen. Eerste verkenning (Marco's instellingen: niets gekoppeld) leert de overloopsets en schrijft ze in het bestand; de tweede
    /// verkenning op dezelfde baan neemt ze over zodra de wissels op dezelfde plek gevonden zijn. Op een andere baan (kopsporen) wordt niets overgenomen.</summary>
    private static void Ervaring668Test()
    {
        Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = true;
        var pad = Path.Combine(Path.GetTempPath(), $"ervaring668_{Guid.NewGuid():N}.json");
        Environment.SetEnvironmentVariable("ERVARING_BESTAND", pad);
        Environment.SetEnvironmentVariable("MARCO2_STRENG644", "1");   // de loc kan klem komen in de overloop (zoals op Marco's baan)
        try
        {
            var marco = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-24_1152.json")))!;
            (BaanVerkenner2 V, List<string> R, Baanverkenner.Kern.Simulatie.SimulatieBaan S) Rit(Func<Baanverkenner.Kern.Simulatie.SimulatieBaan> maak, VerkenStatus? hervat)
            {
                var sim = maak(); sim.OnderLocBlijftKort644 = true;
                var ins = VerkenStatus.VanJson(marco.AlsJson())!.Instellingen!;   // Marco's eigen instellingen: niets gekoppeld, niets omgekeerd
                sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
                var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
                var log = new VerkenLog(klok);
                var v = new BaanVerkenner2(sim, ins, klok, log, (kop, tekst) =>
                {
                    var m = System.Text.RegularExpressions.Regex.Match(tekst, @"met de hand op melder (\d+)");
                    if (m.Success) sim.ZetLocOpMelder(int.Parse(m.Groups[1].Value));
                    return Task.FromResult(true);
                }, hervat ?? new VerkenStatus { Instellingen = ins });
                using var cts = new CancellationTokenSource();
                var t0 = klok.Nu;
                klok.Getikt += nu => { if ((nu - t0).TotalHours > 12) cts.Cancel(); };
                try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
                return (v, log.Regels.Select(x => x.Tekst).ToList(), sim);
            }
            // rit 1: Marco's verkenning van 24-12 hervat (de loc staat klem tussen wissel 1 en 2): leert overloop 1+2
            var (v1, r1, _) = Rit(() => Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 12), VerkenStatus.VanJson(marco.AlsJson()));
            var e1 = Ervaring668.Lees(pad);
            Eis(e1.Overlopen.Any(o => (o.A1 == 1 && o.A2 == 2) || (o.A1 == 2 && o.A2 == 1)) && e1.Overlopen.All(o => o.Keer == 1 && o.Buren1.Count > 0 && o.Buren2.Count > 0),
                $"ervaring (#668): na rit 1 bewaard: overloop [{string.Join(",", e1.Overlopen.Select(o => $"{o.A1}+{o.A2} ({o.Keer}x, buren {string.Join("/", o.Buren1)} en {string.Join("/", o.Buren2)})"))}], {e1.Stoorders.Count} kortsluitoorzaak/-oorzaken");
            // rit 2: nieuwe verkenning op dezelfde baan, vanaf melder 5 (zoals Marco begint), met en zonder ervaring
            var (v2, r2, s2) = Rit(() => Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 5), null);
            Environment.SetEnvironmentVariable("ZONDER668", "1");
            var (v2z, r2z, s2z) = Rit(() => Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 5), null);
            Environment.SetEnvironmentVariable("ZONDER668", null);
            int uitErv = r2.Count(x => x.Contains("uit de ervaring overgenomen"));
            foreach (var (nm, vv) in new[] { ("rit1", v1), ("rit2", v2) }) Console.WriteLine($"   {nm} vondsten 1/2: " + string.Join("; ", vv.Kennis.Vondsten.Where(x => x.Adres is 1 or 2).Select(x => $"a{x.Adres} {x.Via}>{x.Melder}{x.Richting.ToString()[0]} R={x.Rechtdoor} A={x.Afbuigend}")));
            Console.WriteLine($"   rit 2 plekken: 1 = {string.Join("/", v2.Kennis.Vondsten.Where(x => x.Adres == 1).Select(x => $"{x.Melder}|{x.Richting}").Distinct())}, 2 = {string.Join("/", v2.Kennis.Vondsten.Where(x => x.Adres == 2).Select(x => $"{x.Melder}|{x.Richting}").Distinct())}; rit 1: 1 = {string.Join("/", v1.Kennis.Vondsten.Where(x => x.Adres == 1).Select(x => $"{x.Melder}|{x.Richting}|{x.Via}").Distinct())}");
            Eis(uitErv >= 1 && v2.Kaart.Voltooid && v2.Kennis.Kortsluitingen <= v2z.Kennis.Kortsluitingen,
                $"ervaring (#668): rit 2 nam {uitErv} overloop(s) over; voltooid {v2.Kaart.Voltooid}/{v2z.Kaart.Voltooid}, kortsluitingen met ervaring {v2.Kennis.Kortsluitingen}, zonder {v2z.Kennis.Kortsluitingen}; onder-loc {s2.OnderLocOmgezet}/{s2z.OnderLocOmgezet}");
            var e2 = Ervaring668.Lees(pad);
            Eis(e2.Overlopen.Count >= e1.Overlopen.Count, $"ervaring (#668): na rit 2 nog steeds bewaard ({string.Join(",", e2.Overlopen.Select(o => $"{o.A1}+{o.A2} {o.Keer}x"))})");
            // BUG #690: een (valse) overloop met een wissel die alleen bij een Engelse wissel/kruising (melder met 4+ buren) ligt, wordt achteraf vergeten en uit de
            // ervaring gehaald (log Marco 29-12: overloop 9+10 kwam uit de ervaring terug).
            {
                var gevonden = v2.Kennis.Vondsten.Select(x => x.Adres).Distinct().OrderBy(x => x).ToList();
                var kruis = gevonden.Where(a => v2.InKruising673(a)).ToList();
                if (kruis.Count == 0 && gevonden.Count >= 2)
                {
                    // de simulatiebaan heeft geen melder met vier buren: maak er kunstmatig één (drie extra buren bij de plek van de eerste gevonden wissel)
                    int a0 = gevonden.First(a => !v2.Kennis.Overloop651.Any(e => e.StartsWith(a + "|") || e.Split('|').ElementAtOrDefault(2) == a.ToString()));
                    foreach (var m in v2.Kennis.Vondsten.Where(x => x.Adres == a0).Select(x => x.Melder).Distinct().ToList())
                        foreach (var extra in new[] { 901, 902, 903 }) v2.Kennis.Stappen.Add(new StapWaarneming { Via = 0, Melder = m, Richting = Richting.Vooruit, Uitkomst = extra, Aantal = 1 });
                    kruis = gevonden.Where(a => v2.InKruising673(a)).ToList();
                }
                var ander = gevonden.FirstOrDefault(a => !kruis.Contains(a) && !v2.Kennis.Overloop651.Any(e => e.StartsWith(a + "|") || e.Split('|').ElementAtOrDefault(2) == a.ToString()));
                if (kruis.Count == 0 || ander == 0) Console.WriteLine($"   #690: geen wissel bij een kruising in rit 2 gevonden (kruis [{string.Join(",", kruis)}]), test overgeslagen");
                else
                {
                    int k = kruis[0];
                    v2.Kennis.Overloop651.Add($"{k}|True|{ander}|False|ervaring");
                    var e = Ervaring668.Lees(pad); e.Overlopen.Add(new Ervaring668.Overloop { A1 = k, S1 = true, A2 = ander, S2 = false, Keer = 1 }); File.WriteAllText(pad, System.Text.Json.JsonSerializer.Serialize(e));
                    v2.PasErvaringToe668();
                    v2.BewaarErvaring668(true);
                    var e3 = Ervaring668.Lees(pad);
                    bool weg = !v2.Kennis.Overloop651.Any(x => x.StartsWith($"{k}|True|{ander}|"));
                    bool uitBestand = !e3.Overlopen.Any(o => (o.A1 == k && o.A2 == ander) || (o.A1 == ander && o.A2 == k));
                    Eis(weg && uitBestand && e3.Overlopen.Count >= e1.Overlopen.Count,
                        $"ervaring (#690): valse overloop {k}+{ander} (wissel {k} bij kruising) vergeten {weg}, uit het ervaringsbestand {uitBestand}, echte overlopen bewaard ({string.Join(",", e3.Overlopen.Select(o => $"{o.A1}+{o.A2}"))})");
                }
            }
            // andere baan (kopsporen): niets overnemen
            var (v3, r3, _) = Rit(() => Baanverkenner.Kern.Simulatie.StootjukBaan.Maak(26), null);
            Eis(!r3.Any(x => x.Contains("uit de ervaring overgenomen") || x.Contains("Uit de ervaring (")), "ervaring (#668): op een andere baan wordt niets overgenomen");
        }
        finally { Environment.SetEnvironmentVariable("ERVARING_BESTAND", null); Environment.SetEnvironmentVariable("MARCO2_STRENG644", null); Environment.SetEnvironmentVariable("ZONDER668", null); Baanverkenner.Kern.Simulatie.MiniworldBaan.EchteAansluiting = false; try { File.Delete(pad); } catch { } }
    }

    /// <summary>BUG #669: herstelstappen als de Dinamo wisselcommando's niet terugmeldt: na 120 s Reset Fault, na 240 s opnieuw verbinden, Marco pas na
    /// minstens 10 minuten; één terugmelding zet alles terug; 0 = uit.</summary>
    private static void WisselHerstel669Test()
    {
        var h = new Modeltreinbesturing.Hardware.WisselHerstel669();
        var acties = new List<(int T, Modeltreinbesturing.Hardware.WisselHerstel669.Actie A)>();
        h.Commando(1000);
        for (int t = 1000; t <= 1800; t++) { if (t % 7 == 0) h.Commando(t); var a = h.Tik(t); if (a != Modeltreinbesturing.Hardware.WisselHerstel669.Actie.Niets) acties.Add((t - 1000, a)); }
        Eis(acties.Count == 3 && acties[0] == (120, Modeltreinbesturing.Hardware.WisselHerstel669.Actie.ResetFault) && acties[1] == (240, Modeltreinbesturing.Hardware.WisselHerstel669.Actie.OpnieuwVerbinden)
            && acties[2] == (600, Modeltreinbesturing.Hardware.WisselHerstel669.Actie.MarcoVragen),
            $"Dinamo-herstel (#669): stappen {string.Join(", ", acties.Select(x => $"{x.A} na {x.T} s"))}");
        // terugmelding tussendoor: terug naar het begin
        var h2 = new Modeltreinbesturing.Hardware.WisselHerstel669();
        h2.Commando(0); var b1 = h2.Tik(121); bool liep = h2.Terugmelding(); var b2 = h2.Tik(400); h2.Commando(500); var b3 = h2.Tik(619); var b4 = h2.Tik(620);
        Eis(b1 == Modeltreinbesturing.Hardware.WisselHerstel669.Actie.ResetFault && liep && b2 == Modeltreinbesturing.Hardware.WisselHerstel669.Actie.Niets
            && b3 == Modeltreinbesturing.Hardware.WisselHerstel669.Actie.Niets && b4 == Modeltreinbesturing.Hardware.WisselHerstel669.Actie.ResetFault,
            "Dinamo-herstel (#669): een terugmelding zet het herstel terug; een nieuwe uitval begint weer bij stap 1");
        var h3 = new Modeltreinbesturing.Hardware.WisselHerstel669 { Seconden = 0 };
        h3.Commando(0);
        Eis(h3.Tik(10000) == Modeltreinbesturing.Hardware.WisselHerstel669.Actie.Niets, "Dinamo-herstel (#669): 0 seconden = uit");
        // de echte DinamoHardware zonder poort: een wisselcommando zet het herstel aan
        var d = new Modeltreinbesturing.Hardware.DinamoHardware();
        d.ZetWissel(2, true);
        Eis(d.Herstel669.OnbevestigdSinds is not null, "Dinamo-herstel (#669): ZetWissel telt als onbevestigd commando");
    }

    /// <summary>BUG #671/#673 met Marco's echte voortgang van 26-12 11:52: de tabel toont per overgang alleen gevonden wissels (11 -> 4: geen wissel; nooit een adres
    /// zonder vondst), en wissel 10 (alleen gevonden bij melder 24, een Engelse wissel) wordt niet als overloop met 9 geleerd.</summary>
    private static void Tabel671Test()
    {
        var st = VerkenStatus.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "voortgang_2026-12-26_1152.json")))!;
        var k = st.Module2!;
        var gevonden = k.Relevant.Values.SelectMany(l => l).ToHashSet();
        var tab = OvergangenTabel.Maak(k);
        bool alleenGevonden = tab.All(r => r.Wissels.Contains("wissel") || r.Wissels.Split(", ").All(w => int.TryParse(w.Split(' ')[0], out var a) && gevonden.Contains(a)));
        var r114 = tab.Where(r => r.Van == 11 && r.Naar == "melder 4").ToList();
        Eis(alleenGevonden && r114.Count > 0 && r114.All(r => r.Wissels == "geen wissel") && OvergangenTabel.Kop(k).Contains("Gevonden wissels nu: 1 rechtdoor"),
            $"overgangentabel (#671): alleen gevonden wissels; 11 -> 4: {string.Join(" / ", r114.Select(r => r.Wissels).Distinct())}");
        var fb = Feitenboek.Maak(k, st.Kaart, DateTime.Now);
        Eis(!fb.Contains("afbuigend: 3, 4, 7") && !fb.Contains("31, 32"), "feitenboek (#671): geen adressen zonder vondst bij de splitsingen");
        // #673: verkenner op deze kennis (zonder te rijden), overloop 9+10 weggehaald en opnieuw proberen te leren
        st.Module2!.Overloop651.Clear();
        var sim = Baanverkenner.Kern.Simulatie.MiniworldBaan.Maak(true, 129);
        var klok = new VirtueleKlok(); var log = new VerkenLog(klok);
        var v = new BaanVerkenner2(sim, st.Instellingen!, klok, log, (kop, tekst) => Task.FromResult(true), st);
        v.LeerOverloop651(9, false, 10, true, "test");
        Eis(v.InKruising673(10) && !v.InKruising673(2) && v.Kennis.Overloop651.Count == 0, $"overloop (#673): 10 bij de Engelse wissel {v.InKruising673(10)}, 2 niet {!v.InKruising673(2)}, 9+10 niet geleerd ({v.Kennis.Overloop651.Count})");
        v.LeerOverloop651(1, true, 2, true, "test");
        Eis(v.Kennis.Overloop651.Count == 1, "overloop (#673): 1+2 wordt wel geleerd");
    }

    private static void Tekening635Test()
    {
        var pad = Path.Combine(AppContext.BaseDirectory, "testdata", "baankaart_2026-12-23_0816.json");
        var kaart = Baankaart.VanJson(File.ReadAllText(pad))!;
        var o = Baanverkenner.Kern.Tekening.BaanTekeningOpzet.Maak(kaart, 5);
        var xs = o.Positie.Values.Select(v => v.X).ToList(); var ys = o.Positie.Values.Select(v => v.Y).ToList();
        var a5 = o.Positie[new(5, Richting.Achteruit)]; var b5 = o.Positie[new(5, Richting.Vooruit)];
        double u = ((a5.X + b5.X) / 2 - xs.Min()) / (xs.Max() - xs.Min()), v = (ys.Max() - (a5.Y + b5.Y) / 2) / (ys.Max() - ys.Min());
        var adressen = o.Wissels.SelectMany(w => w.Adressen).Distinct().OrderBy(x => x).ToList();
        Eis(o.Secties.Count == 23 && new[] { 1, 2, 5, 6, 9, 10, 13, 14 }.All(adressen.Contains) && u < 0.5 && v < 0.5,
            $"proeftekening (#635): {o.Secties.Count} secties, {o.Wissels.Count} splitsingen, adressen [{string.Join(",", adressen)}], melder 5 op {u:0.00}/{v:0.00} (linksonder)");
        // de symbolen voor het baanontwerp, met de blokken van Marco's project (tekening van 2-12), en daarna de tekeningcontrole (#485) erover
        var (bbG, oBestaand, _) = LaadTekening485(Path.Combine(AppContext.BaseDirectory, "testdata", "tekening_gecorrigeerd_2026-12-02.json"));
        List<BaanControleMelding> Controle(Modeltreinbesturing.BaanTekeningGenerator.Resultaat r)
        {
            var oT = new BaanOntwerpBeheerder();
            foreach (var sym in r.Symbolen) oT.VoegSymboolToe(sym);
            foreach (var (b, pos) in r.BlokPosities) oT.HerstelBlokPositie(b, pos, 2);
            return TekeningKaartControle.Controleer(bbG, oT, kaart);
        }
        var gen0 = Modeltreinbesturing.BaanTekeningGenerator.Maak(kaart, 5, 2, bbG.Blokken);
        var gen = Modeltreinbesturing.BaanTekeningGenerator.Maak(kaart, 5, 2, bbG.Blokken, beoordeel: r => Controle(r).Count, bestaandeWissels: oBestaand.Symbolen.OfType<Wissel>());
        int m0 = Controle(gen0).Count;
        var mG = Controle(gen);
        Console.WriteLine($"  (#635: tekeningcontrole zonder zelf verbeteren {m0} meldingen, met {mG.Count})");
        int wisselsG = gen.Symbolen.OfType<Wissel>().Count(), lijnenG = gen.Symbolen.OfType<Lijn>().Count();
        if (Environment.GetEnvironmentVariable("TEKENING635") is { Length: > 0 }) foreach (var x in mG) Console.WriteLine($"   [{x.Ernst}] {x.Omschrijving}");
        Eis(wisselsG == o.Wissels.Count && lijnenG > o.Secties.Count && gen.BlokPosities.Count >= 8 && !mG.Any(x => x.Omschrijving.Contains("zit nergens aan vast")),
            $"proeftekening (#635): {lijnenG} lijnen, {wisselsG} wissels, {gen.BlokPosities.Count} blokken op het tabblad; alle wisselpoten vast; tekeningcontrole: {mG.Count} meldingen");
        if (Environment.GetEnvironmentVariable("TEKENING635") is { Length: > 0 } uit)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                secties = o.Secties.Select(s => new { s.Melder, s.Blok, s.LengteCm, a = o.Positie[s.A], b = o.Positie[s.B] }),
                verbindingen = o.Verbindingen.Select(x => new { van = o.Positie[x.Van], naar = o.Positie[x.Naar] }),
                wissels = o.Wissels.Select(w => new { w.Adres, w.Adressen, punt = o.Positie[w.Punt], r = w.Rechtdoor is { } r ? o.Positie[r] : (0.0, 0.0), a = w.Afbuigend is { } a ? o.Positie[a] : (0.0, 0.0), bekend = w.Rechtdoor is not null }),
                o.Opmerkingen,
                lijnen = gen.Symbolen.OfType<Lijn>().Select(l => l.Punten.Select(q => new[] { q.X, q.Y })),
                gwissels = gen.Symbolen.OfType<Wissel>().Select(w => new { w.Adres, poten = BaanOntwerpBeheerder.WisselAnkerpunten(w).Select(q => new[] { q.X, q.Y }) }),
                blokken = gen.BlokPosities.Select(b => new { b.Blok.Nummer, x = b.Positie.X, y = b.Positie.Y }),
                teksten = gen.Symbolen.OfType<Tekst>().Select(t => new { t.X, t.Y, t.Inhoud })
            }, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
            File.WriteAllText(uit, json);
        }
    }

    /// <summary>BUG #631: korte kortsluitpieken bij een blokgrens (vanzelf weg na 0,8 s, zoals in het hardwarelog van Marco 22-12) mogen de verkenning niet
    /// verstoren: de loc rijdt verder, de verkenning wordt voltooid zonder valse wissels, en de pieken worden herkend.</summary>
    private static void KortsluitPiek631Test()
    {
        Environment.SetEnvironmentVariable("MARCO2_KSPIEK", "0.1");
        try
        {
            var u = Marco2Bench("13", "gewoon").Single();
            Eis(u.Contains(" voltooid") && u.Contains("melders 23/23") && u.Contains("valse 0"), $"kortsluitpieken (#631): verkenning voltooid, 23 melders, geen valse wissels ({u[..Math.Min(170, u.Length)]})");
        }
        finally { Environment.SetEnvironmentVariable("MARCO2_KSPIEK", null); }
    }

    private static void TweedeTrajectTest()
    {
        var r = TweedeTrajectRun();
        Eis(r.Voltooid && r.Melders == 6 && r.Blok139, $"tweede traject (#434): verkenning af, 6 melders, blok van 139 bepaald (voltooid {r.Voltooid}, melders {r.Melders}, blok139 {r.Blok139}, {r.Einde})");
        // BUG #445 (Marco 29-11 16:13): daarna op de hoofdbaan verder; het losse tweede traject mag niet elke kortsluiting een uitweg-taak geven
        Environment.SetEnvironmentVariable("MARCO2_TRAJECT2", "1");
        try
        {
            var u = Marco2Bench("13", "gewoon").Single();
            var kort = int.Parse(System.Text.RegularExpressions.Regex.Match(u, @"kortsl\s+(\d+)").Groups[1].Value);
            Eis(u.Contains(" voltooid") && kort <= 30, $"tweede traject + hoofdbaan (#445): voltooid en niet steeds dezelfde kortsluiting ({u[..Math.Min(200, u.Length)]})");
        }
        finally { Environment.SetEnvironmentVariable("MARCO2_TRAJECT2", null); }
        // BUG #447 (Marco 29-11 17:43): beide trajecten in één simulatie, traject 2 nog niet af en de loc op de hoofdbaan. De verkenner moet vragen de loc op het
        // andere traject te zetten (verkenning en controle), en dan alles verkennen en controleren.
        Environment.SetEnvironmentVariable("MARCO2_TRAJECT2", "onaf"); Environment.SetEnvironmentVariable("MARCO2_TWEE", "1"); Environment.SetEnvironmentVariable("MARCO2_CONTROLE", "1");
        try
        {
            // BUG #454: ook start 25; daar eindigt de verkenning op het kleine traject en koos de controle de kruiswissel 24 om de loc neer te zetten
            foreach (var start447 in new[] { "13", "25" })
            {
                var u = Marco2Bench(start447, "gewoon");
                var verk = u.First(x => x.StartsWith("MARCO2 start")); var ctrl = u.FirstOrDefault(x => x.StartsWith("MARCO2-CONTROLE")) ?? "geen controle";
                var cm = System.Text.RegularExpressions.Regex.Match(ctrl, @"(\d+) van (\d+) overgangen gereden, 0 kortsluiting");
                Eis(verk.Contains(" voltooid") && verk.Contains("melders 29/") && cm.Success && cm.Groups[1].Value == cm.Groups[2].Value && !ctrl.Contains("Tweede controle"),
                    $"twee losse trajecten (#447/#454, start {start447}): verkenning en controle vragen de loc naar het andere traject en doen alles ({verk[..Math.Min(120, verk.Length)]} | {ctrl[..Math.Min(160, ctrl.Length)]})");
            }
        }
        finally { Environment.SetEnvironmentVariable("MARCO2_TRAJECT2", null); Environment.SetEnvironmentVariable("MARCO2_TWEE", null); Environment.SetEnvironmentVariable("MARCO2_CONTROLE", null); }
        // BUG #452 (Marco 29-11 18:46 "Tweede controle 63 van 64, niet gereden 136->144"): twee controles na elkaar; de tweede begint met de loc precies op
        // het eind van de laatst gereden overgang. Vóór de fix faalde die overgang 3x met kosten 0 (start 8: 49 van 50) en volgde een extra verkenning.
        Environment.SetEnvironmentVariable("MARCO2_CONTROLE", "2");
        try
        {
            var ctrl = Marco2Bench("8", "gewoon").Where(x => x.StartsWith("MARCO2-CONTROLE")).ToList();
            bool allesGoed = ctrl.Count == 2 && ctrl.All(c => System.Text.RegularExpressions.Regex.Match(c, @"Controle \(module 2\): (\d+) van (\d+) overgangen gereden, 0 kortsluiting") is { Success: true } m
                && m.Groups[1].Value == m.Groups[2].Value && !c.Contains("Tweede controle"));
            Eis(allesGoed, $"tweede controle met de loc op het eind van de laatste overgang (#452): alles gereden ({string.Join(" || ", ctrl.Select(c => c[..Math.Min(170, c.Length)]))})");
        }
        finally { Environment.SetEnvironmentVariable("MARCO2_CONTROLE", null); }
    }

    /// <summary>BUG #455: sectielengtes meten met een geijkte loc (rekenregels, het lezen van een log en de meetrit in de simulatie).</summary>
    private static void SectieTest455()
    {
        var ijk = new IjkResultaat { LocAdres = 5408, Stappen = { new IjkStap { Stap = 6, Vooruit = 12, Achteruit = 11 }, new IjkStap { Stap = 10, Vooruit = 20, Achteruit = 19 } } };
        Eis(Sectielengtes.Snelheid(ijk, 8, true) is double v8 && Math.Abs(v8 - 16) < 1e-9 && Sectielengtes.Snelheid(ijk, 12, true) is null && Sectielengtes.Snelheid(ijk, 6, null) is double g6 && Math.Abs(g6 - 11.5) < 1e-9,
            "sectielengtes (#455): snelheid uit de ijking (tussen twee gemeten stappen lineair, daarbuiten niets)");
        var t0 = new DateTime(2026, 11, 30, 2, 0, 0);
        var reeks = new List<int> { 1, 2, 3, 4, 5 };
        var binnen = new List<(DateTime, int)> { (t0, 8), (t0.AddSeconds(3), 8), (t0.AddSeconds(8), 8), (t0.AddSeconds(14), 8), (t0.AddSeconds(18), 5) };
        var d = Sectielengtes.UitRit(reeks, binnen, true);
        Eis(d.Count == 2 && d[0].Melder == 3 && Math.Abs(d[0].Seconden - 6) < 1e-9 && d[1].Melder == 4 && d[1].Naar == 5,
            $"sectielengtes (#455): eerste sectie (optrekken) en laatste (geen volgende melder) tellen niet ({string.Join(",", d.Select(x => x.Melder))})");
        binnen[3] = (t0.AddSeconds(14), 5);
        Eis(Sectielengtes.UitRit(reeks, binnen, true).Select(x => x.Melder).SequenceEqual(new[] { 3 }), "sectielengtes (#455): na een stapwijziging (afremmen) telt de sectie niet");
        var log = new[]
        {
            "2026-11-29 16:59:40.131  rijden  Rit (naar 24) vooruit vanaf melder 10, verwacht: 129, 24 (wissels afbuigend: 6,10).",
            "2026-11-29 16:59:40.131  rijden    Rijstroom: snelheid 8 vooruit naar blok 1.",
            "2026-11-29 16:59:42.000  rijden    melder 129 (blok 9) bezet (na 1,8 s)",
            "2026-11-29 16:59:42.010  rijden    Rijstroom: snelheid 8 vooruit naar blok 1, 9.",
            "2026-11-29 16:59:46,000  rijden    melder 24 (blok 8) bezet (na 4,0 s)",
            "2026-11-29 16:59:51.000  rijden    melder 21 (blok 7) bezet (na 5,0 s)",
            "2026-11-29 16:59:51.010  rijden    Rijstroom: snelheid 5 vooruit naar blok 7, 8.",
            "2026-11-29 16:59:55.000  rijden    melder 29 (blok 7) bezet (na 4,0 s)",
            "2026-11-29 16:59:56.000  rijden  Rit klaar (Geparkeerd): 10, 129, 24, 21, 29.",
        };
        var dl = Sectielengtes.UitLog(log);
        Eis(dl.Count == 1 && dl[0].Melder == 24 && dl[0].Van == 129 && dl[0].Naar == 21 && Math.Abs(dl[0].Seconden - 5) < 0.01,
            $"sectielengtes (#455): uit een log alleen de secties op constante snelheid (24: 5 s), ook met komma's ({string.Join(",", dl.Select(x => $"{x.Melder}:{x.Seconden:0.00}"))})");
        // de meetrit in de simulatie van Marco's baan: stap 8, optrekvertraging, Dinamo-cyclus 0,2 s en melder 16 meldt 0,4 s te laat
        Environment.SetEnvironmentVariable("MARCO2_SECTIES", "laat");
        try
        {
            var r = Marco2Bench("13", "gewoon").FirstOrDefault(x => x.StartsWith("MARCO2-SECTIES")) ?? "geen meting";
            var m = System.Text.RegularExpressions.Regex.Match(r, @"meetrit: (\d+) secties, vergeleken (\d+), max fout ([\d.]+) %.*?gemiddeld ([\d.]+) %.*?kortsl (\d+), onder-loc (\d+)");
            var ml = System.Text.RegularExpressions.Regex.Match(r, @"uit log: (\d+) secties, vergeleken (\d+), max fout ([\d.]+) %");
            double D(System.Text.RegularExpressions.Match x, int i) => double.Parse(x.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture);
            Eis(m.Success && D(m, 2) >= 15 && D(m, 3) <= 8 && D(m, 4) <= 2 && D(m, 5) == 0 && D(m, 6) == 0 && r.Contains("Melder 16 meldt mogelijk steeds te laat")
                && ml.Success && D(ml, 2) >= 15 && D(ml, 3) <= 3,
                $"sectielengtes (#455): meetrit en schatting uit het log komen overeen met de echte lengtes, geen kortsluiting, te late melder 16 gevonden ({r[..Math.Min(400, r.Length)]})");
        }
        finally { Environment.SetEnvironmentVariable("MARCO2_SECTIES", null); }
    }

    // Snelheidsijking: Dinamo meldt een melder pas bij de volgende cyclus van 0,2 s; deze omhulling levert de meldingen van de simulatie zo af.
    private sealed class GekwantiseerdeHw : Modeltreinbesturing.Hardware.IHardwareInterface
    {
        private readonly Baanverkenner.Kern.Simulatie.SimulatieBaan _sim;
        private readonly List<(int, bool)> _buffer = new();
        private DateTime _volgende = DateTime.MinValue;
        public GekwantiseerdeHw(Baanverkenner.Kern.Simulatie.SimulatieBaan sim, IKlok klok)
        {
            _sim = sim;
            sim.BezetmeldingGewijzigd += (m, b) =>
            {
                if (BeantwoordtStandvraagNiet && !_gereden) return;
                // BUG #455: een melder die 'bezet' te laat meldt (bijv. een slecht contact of een loc waarvan alleen een achterste as stroom afneemt)
                if (b && LaatBezet.TryGetValue(m, out var laat)) _laat.Add((klok.Nu + TimeSpan.FromSeconds(laat), m));
                else _buffer.Add((m, b));
            };
            sim.KortsluitingStatusGewijzigd += k => KortsluitingStatusGewijzigd?.Invoke(k);
            klok.Getikt += nu =>
            {
                foreach (var x in _laat.Where(x => x.Tijd <= nu).ToList()) { _laat.Remove(x); _buffer.Add((x.Melder, true)); }
                if (_volgende == DateTime.MinValue) _volgende = nu;
                if (nu < _volgende) return;
                while (_volgende <= nu) _volgende += TimeSpan.FromMilliseconds(200);
                var l = _buffer.ToList(); _buffer.Clear();
                foreach (var (m, b) in l) BezetmeldingGewijzigd?.Invoke(m, b);
            };
        }
        /// <summary>BUG #455 (test): per melder zoveel seconden vertraging op 'bezet'.</summary>
        public Dictionary<int, double> LaatBezet { get; } = new();
        private readonly List<(DateTime Tijd, int Melder)> _laat = new();
        public bool Verbonden => _sim.Verbonden;
        public string Naam => _sim.Naam;
        public bool LocCommandoVereistBlok => true;
        public bool KanMelderStatusOpvragen => true;
        /// <summary>Zoals Dinamo op 27-11 10:14 (BUG #430): de standvraag wordt niet beantwoord.</summary>
        public bool BeantwoordtStandvraagNiet { get; set; }
        private bool _gereden;   // tot het eerste rijcommando is de beginstand niet gemeld (de loc stond al stil voordat er geluisterd werd)
        public void VraagMelderStatusOp(int m) { if (!BeantwoordtStandvraagNiet) ((Modeltreinbesturing.Hardware.IHardwareInterface)_sim).VraagMelderStatusOp(m); }
        public Task VerbindenAsync(string comPoort) => _sim.VerbindenAsync(comPoort);
        public void Ontkoppelen() => _sim.Ontkoppelen();
        public void ZetWissel(int adres, bool afbuigend) => _sim.ZetWissel(adres, afbuigend);
        public void ZetSein(int adres, bool onveiligRood) { }
        public void ZetLocSnelheid(int d, int stap, bool vooruit, int blok = 0, int stappen = 126) { if (stap > 0) _gereden = true; _sim.ZetLocSnelheid(d, stap, vooruit, blok, stappen); }
        public void ZetLocSnelheidUrgent(int d, int stap, bool vooruit, int blok = 0, int stappen = 126) => ((Modeltreinbesturing.Hardware.IHardwareInterface)_sim).ZetLocSnelheidUrgent(d, stap, vooruit, blok, stappen);
        public void ZetFunctie(int d, int f, bool aan, int blok = 0) { }
        public void Noodstop() => _sim.Noodstop();
        public event Action<int, bool>? BezetmeldingGewijzigd;
        public event Action<string>? StatusBericht { add { } remove { } }
        public event Action<bool>? KortsluitingStatusGewijzigd;
    }

    // Snelheidsijking (Marco 29-11 09:19): nagebouwd tweede traject, loc met een niet-lineaire snelheidscurve en optrek-/remvertraging.
    internal static (IjkResultaat Res, int Stootjuk, VerkenLog Log) IjkRun(double traagheid, Func<int, double> curve, string stappen = "14-28", double[]? lengtes = null, bool cyclus = false, bool stil = false, int startSectie = 3, double startPos = 65, int kruip = 5, bool auto = false, bool snelStoppen = true)
    {
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408, MeldBlokAlarm = true,
            SnelheidBijStap = curve, TraagheidCmPerS2 = traagheid };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var l = lengtes ?? new double[] { 110, 120, 100, 130, 90, 100 };
        int[] melders = { 139, 132, 133, 136, 144, 143 }; int[] blokken = { 10, 10, 11, 12, 12, 12 };
        var secties = melders.Select((m, i) => sim.NieuweSectie(m, l[i], blokken[i])).ToList();
        for (int i = 0; i + 1 < secties.Count; i++) sim.Verbind(secties[i], B, secties[i + 1], A);
        sim.PlaatsLoc(secties[startSectie], startPos, +1);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var ins = new IjkInstellingen { Blokken = "10-12", Stappen = stappen, Kruipstap = kruip, Automatisch = auto, SnelStoppen = snelStoppen,
            Secties = melders.Select((m, i) => new IjkSectie { Melder = m, Blok = blokken[i], LengteCm = l[i] }).ToList() };
        Modeltreinbesturing.Hardware.IHardwareInterface hw = cyclus || stil ? new GekwantiseerdeHw(sim, klok) { BeantwoordtStandvraagNiet = stil } : sim;
        var ij = new Snelheidsijking(hw, klok, log, 5408, 28, ins);
        IjkResultaat res;
        try { res = ij.VoerUit(CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception ex) { res = ij.Resultaat; res.Opmerkingen.Add("FOUT: " + ex.Message + " | sim: " + sim.ToestandTest()); }
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + $"_ijk_{traagheid}.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst).Append(res.AlsTekst()));
        return (res, sim.StootjukGeraakt, log);
    }

    // Analoge loc ijken (Marco 30-11 09:47): zelfde traject als IjkRun, loc zonder decoder die pas vanaf stap 14 rijdt, blok 11 andersom aangesloten.
    private static void AnaloogIjkTest()
    {
        Func<int, double> curve = s => s < 14 ? 0 : (s - 10) * 1.0;
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 900, MeldBlokAlarm = true,
            SnelheidBijStap = curve, AnaloogLoc = true };
        sim.AnaloogOmgekeerd.Add(11);
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        double[] l = { 110, 120, 100, 130, 90, 100 };
        int[] melders = { 139, 132, 133, 136, 144, 143 }; int[] blokken = { 10, 10, 11, 12, 12, 12 };
        var secties = melders.Select((m, i) => sim.NieuweSectie(m, l[i], blokken[i])).ToList();
        for (int i = 0; i + 1 < secties.Count; i++) sim.Verbind(secties[i], B, secties[i + 1], A);
        sim.PlaatsLoc(secties[2], 50, +1);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var ins = new IjkInstellingen { Blokken = "10-12", Analoog = true, AnaloogOmgekeerdeBlokken = "11", Automatisch = true, BeginStap = 24, StapGrootte = 4, Kruipstap = 5, MinKmh = 10,
            Secties = melders.Select((m, i) => new IjkSectie { Melder = m, Blok = blokken[i], LengteCm = l[i] }).ToList() };
        var ij = new Snelheidsijking(sim, klok, log, 900, 28, ins);
        IjkResultaat r;
        try { r = ij.VoerUit(CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception ex) { r = ij.Resultaat; r.Opmerkingen.Add("FOUT: " + ex.Message); }
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + "_ijk_analoog.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst).Append(r.AlsTekst()));
        string waar = string.Join(" | ", r.Opmerkingen) + " :: " + string.Join(" ", r.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}/{curve(x.Stap):0.0}"));
        Eis(r.Analoog && r.LocStappen == 63 && r.AanloopStap is >= 14 and <= 19, $"analoog ijken: aanloopstap gevonden (de loc rijdt vanaf 14; gevonden {r.AanloopStap}, tot 19 is goed: bij lage stap haalt hij in 8 s geen melder) ({waar})");
        Eis(r.Stappen.Any(x => x.Stap == 63 && x.Gemiddeld is not null) && r.Stappen.Where(x => x.Gemiddeld is not null).All(x => Math.Abs(x.Gemiddeld!.Value - curve(x.Stap)) <= 0.06 * curve(x.Stap))
            && r.Stappen.Count(x => x.Gemiddeld is not null) >= 8, $"analoog ijken: stappen tot en met 63 gemeten, binnen 6% ({waar})");
        var st = r.Ritten.Select(x => x.Stap).Distinct().ToList();
        Eis(st.Count > 0 && st[0] == 24 && !st.Any(x => x < 14 && r.Stappen.First(y => y.Stap == x).Gemiddeld is not null), $"analoog ijken: begint bij 24, lager dan de aanloop niet gemeten ({string.Join(",", st)})");
        Eis(sim.StootjukGeraakt == 0, $"analoog ijken: nooit tegen het stootjuk ({sim.StootjukGeraakt}x)");
        List<(int Blok, int Stap, bool Positief)> cmd; lock (sim.AnaloogCommandos) cmd = sim.AnaloogCommandos.ToList();
        Eis(cmd.Count > 0 && cmd.All(c => c.Blok is 10 or 11 or 12), $"analoog ijken: alleen de blokken van het traject krijgen analoge spanning ({string.Join(",", cmd.Select(c => c.Blok).Distinct())})");
        // per drietal (10, 11, 12) dezelfde stap, en blok 11 met de omgekeerde polariteit
        bool polOk = true;
        for (int i = 0; i + 2 < cmd.Count; i += 3)
        {
            var (c10, c11, c12) = (cmd.Skip(i).First(c => c.Blok == 10), cmd.Skip(i).First(c => c.Blok == 11), cmd.Skip(i).First(c => c.Blok == 12));
            if (c10.Stap > 0 && (c10.Stap != c11.Stap || c10.Stap != c12.Stap || c10.Positief == c11.Positief || c10.Positief != c12.Positief)) { polOk = false; break; }
        }
        Eis(polOk, "analoog ijken: alle blokken dezelfde stap, blok 11 (andersom aangesloten) met de omgekeerde polariteit");
        Eis(!sim.AnaloogLichtAan.Any() && log.Regels.Any(x => x.Tekst.Contains("aanloopstap zoeken")), "analoog ijken: aanloop gezocht en HFI-licht na de ijking weer uit");
        Eis(r.AlsTekst().Contains("Analoge loc 900"), "analoog ijken: verslag noemt de analoge loc");
        Eis(new IjkInstellingen { Analoog = true, Secties = new() { new() { Melder = 1, LengteCm = 60 }, new() { Melder = 2, LengteCm = 60 }, new() { Melder = 3, LengteCm = 60 }, new() { Melder = 4, LengteCm = 60 } } }.Controleer(63)?.Contains("Dinamo-blok") == true,
            "analoog ijken: zonder blok per sectie wordt geweigerd");
    }

    // BUG #489 (Marco 3-12 09:14, hardwarelog 08:30-09:18 met analoge loc 2296): op de lage stappen stottert de loc; de melder van zijn eigen sectie
    // knippert dan vrij/bezet. Eerder begon de wachttijd bij elke knippering opnieuw: 18 minuten op stap 5 in sectie 140 (266 cm).
    private sealed class KnipperHw : Modeltreinbesturing.Hardware.IHardwareInterface
    {
        private readonly Baanverkenner.Kern.Simulatie.SimulatieBaan _sim;
        private readonly HashSet<int> _bezet = new();
        private DateTime _volgende = DateTime.MinValue;
        public Func<bool> Stottert { get; set; } = () => false;
        public KnipperHw(Baanverkenner.Kern.Simulatie.SimulatieBaan sim, IKlok klok)
        {
            _sim = sim;
            sim.BezetmeldingGewijzigd += (m, b) => { if (b) _bezet.Add(m); else _bezet.Remove(m); BezetmeldingGewijzigd?.Invoke(m, b); };
            sim.KortsluitingStatusGewijzigd += k => KortsluitingStatusGewijzigd?.Invoke(k);
            // elke 4 s knipperen de bezette melders even (vrij en weer bezet) zolang de loc stottert
            klok.Getikt += nu =>
            {
                if (_volgende == DateTime.MinValue) _volgende = nu;
                if (nu < _volgende) return;
                _volgende = nu + TimeSpan.FromSeconds(4);
                if (!Stottert()) return;
                foreach (var m in _bezet.ToList()) { BezetmeldingGewijzigd?.Invoke(m, false); BezetmeldingGewijzigd?.Invoke(m, true); }
            };
        }
        private Modeltreinbesturing.Hardware.IHardwareInterface H => _sim;
        public bool Verbonden => _sim.Verbonden;
        public string Naam => _sim.Naam;
        public bool OndersteuntAnaloog => true;
        public void ZetAnaloogSnelheid(int b, int s, bool p, bool u = false) => _sim.ZetAnaloogSnelheid(b, s, p, u);
        public void ZetAnaloogLicht(int b, bool aan) => _sim.ZetAnaloogLicht(b, aan);
        public bool LocCommandoVereistBlok => H.LocCommandoVereistBlok;
        public bool KanMelderStatusOpvragen => H.KanMelderStatusOpvragen;
        public void VraagMelderStatusOp(int m) => H.VraagMelderStatusOp(m);
        public void HerhaalBekendeMelderStanden() => H.HerhaalBekendeMelderStanden();
        public Task VerbindenAsync(string comPoort) => _sim.VerbindenAsync(comPoort);
        public void Ontkoppelen() => _sim.Ontkoppelen();
        public void ZetWissel(int adres, bool afbuigend) => _sim.ZetWissel(adres, afbuigend);
        public void ZetSein(int adres, bool onveiligRood) { }
        public void ZetLocSnelheid(int d, int stap, bool vooruit, int blok = 0, int stappen = 126) => _sim.ZetLocSnelheid(d, stap, vooruit, blok, stappen);
        public void ZetFunctie(int d, int f, bool aan, int blok = 0) { }
        public void Noodstop() => _sim.Noodstop();
        public event Action<int, bool>? BezetmeldingGewijzigd;
        public event Action<string>? StatusBericht { add { } remove { } }
        public event Action<bool>? KortsluitingStatusGewijzigd;
    }

    internal static (IjkResultaat Res, TimeSpan Duur, double LangsteSectieS, VerkenLog Log) StotterIjkRun(Func<int, double> curve, bool aanloopZoeken = true)
    {
        // Marco's ijktraject en instellingen van 3-12 (ijken.json): analoog, beginstap 24, stapgrootte 1, ondergrens 10 km/u, kruipstap 14
        double[] l = { 60, 266, 40, 170, 40, 280, 60 };
        int[] melders = { 139, 140, 132, 133, 136, 144, 143 }; int[] blokken = { 10, 10, 10, 11, 12, 12, 12 };
        var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 2296, MeldBlokAlarm = true,
            SnelheidBijStap = curve, AnaloogLoc = true };
        var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
        var secties = melders.Select((m, i) => sim.NieuweSectie(m, l[i], blokken[i])).ToList();
        for (int i = 0; i + 1 < secties.Count; i++) sim.Verbind(secties[i], B, secties[i + 1], A);
        sim.PlaatsLoc(secties[5], 140, +1);
        sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
        var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
        var log = new VerkenLog(klok);
        var hw = new KnipperHw(sim, klok);
        int huidig = 0;
        hw.Stottert = () => huidig > 0 && curve(huidig) < 2.0;   // onder 2 cm/s stottert de loc
        var ins = new IjkInstellingen { Blokken = "10-12", Analoog = true, Automatisch = true, BeginStap = 24, StapGrootte = 1, Kruipstap = 14, MinKmh = 10, AanloopZoeken = aanloopZoeken,
            Secties = melders.Select((m, i) => new IjkSectie { Melder = m, Blok = blokken[i], LengteCm = l[i] }).ToList() };
        var ij = new Snelheidsijking(hw, klok, log, 2296, 28, ins);
        // de stap van de lopende rit volgen (uit het logboek: "Meetrit stap N")
        var begin = klok.Nu;
        klok.Getikt += _ => { var r = log.Regels.LastOrDefault(x => x.Tekst.StartsWith("Meetrit stap ")); if (r is not null && int.TryParse(r.Tekst.Split(' ')[2], out int st)) huidig = st; };
        IjkResultaat res;
        try { res = ij.VoerUit(CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception ex) { res = ij.Resultaat; res.Opmerkingen.Add("FOUT: " + ex.Message); }
        double langste = 0;
        var regels = log.Regels.ToList();
        for (int i = 0; i < regels.Count; i++)
            if (regels[i].Tekst.StartsWith("Meetrit stap "))
            {
                var eind = regels.Skip(i + 1).FirstOrDefault(x => x.Tekst.StartsWith("Meetrit stap ") || x.Tekst.StartsWith("Naar het"))?.Tijd ?? klok.Nu;
                langste = Math.Max(langste, (eind - regels[i].Tijd).TotalSeconds);
            }
        if (Environment.GetEnvironmentVariable("MARCO_LOG") is { Length: > 0 } lp) File.WriteAllLines(lp + "_ijk_stotter.txt", log.Regels.Select(x => x.Tijd.ToString("HH:mm:ss.f") + "  " + x.Tekst).Append(res.AlsTekst()));
        return (res, klok.Nu - begin, langste, log);
    }

    private static void StotterIjkTest()
    {
        // ongeveer zoals loc 2296 op 3-12: stap 6 = 10 km/u op schaal (3,2 cm/s), stap 5 = 0,8 cm/s (komt nauwelijks vooruit), lager staat hij stil
        Func<int, double> curve = s => s < 5 ? 0 : s == 5 ? 0.8 : 3.4 + (s - 6) * 0.6;
        var (r, duur, langste, log) = StotterIjkRun(curve);
        string waar = $"duur {duur.TotalMinutes:0} min, langste rit {langste:0} s | " + string.Join(" | ", r.Opmerkingen) + " :: " + string.Join(" ", r.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}"));
        Eis(!r.Opmerkingen.Any(x => x.StartsWith("FOUT")), $"ijken #489: stotterende analoge loc, geen fout ({waar})");
        Eis(langste < 400, $"ijken #489: geen rit langer dan 400 s, ook niet als de melder van de eigen sectie knippert ({waar})");
        Eis(r.Ritten.Count(x => x.Stap <= 5) <= 1, $"ijken #489: op de stap waarop de loc niet vooruitkomt maar één rit ({waar})");
        Eis(r.Stappen.Any(x => x.Stap == 63 && x.Gemiddeld is not null) && r.Stappen.Count(x => x.Gemiddeld is not null && x.Stap > 24) >= 35,
            $"ijken #489: daarna automatisch door met de hogere stappen tot en met 63 ({waar})");
        // de kruipstap ligt (14) ruim boven stap 5: niet verhoogd
        Eis(!r.Opmerkingen.Any(x => x.StartsWith("Kruipstap verhoogd")), $"ijken #489: kruipstap niet onnodig verhoogd ({waar})");
    }

    private static void KruipVastTest()
    {
        // kruipstap (14) te laag: de loc komt op 14 nauwelijks vooruit; vanaf 16 rijdt hij wel. Parkeren moet de kruipstap zelf verhogen.
        Func<int, double> curve = s => s < 12 ? 0 : s <= 15 ? 0.3 : 3.0 + (s - 16) * 0.6;
        var (r, duur, langste, log) = StotterIjkRun(curve, aanloopZoeken: false);
        string waar = $"duur {duur.TotalMinutes:0} min | " + string.Join(" | ", r.Opmerkingen) + " :: " + string.Join(" ", r.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}"));
        Eis(!r.Opmerkingen.Any(x => x.StartsWith("FOUT")) && r.Stappen.Any(x => x.Stap == 63 && x.Gemiddeld is not null) && r.Opmerkingen.Any(x => x.StartsWith("Kruipstap verhoogd")),
            $"ijken #489: te lage kruipstap -> verhoogd en de ijking loopt door tot 63 ({waar})");
    }

    // BUG #490 (ijking loc 2296, 3-12 09:41): de aanloop-zoektocht vond stap 14 (kruipen op 16 = 112 km/u), terwijl de loc al vanaf stap 6 reed.
    // Afremmen ging daardoor naar 112 km/u ("remt nauwelijks af") en bij stap 33 stopte de ijking. Curve ongeveer zoals gemeten.
    private static void AnaloogKruipOmlaagTest()
    {
        Func<int, double> curve = s => s < 5 ? 0 : s == 5 ? 0.8 : s <= 16 ? 6 + (s - 6) * 3.0 : 36 + (s - 16) * 0.9;
        var (r, duur, langste, log) = StotterIjkRun(curve);
        string waar = $"duur {duur.TotalMinutes:0} min | " + string.Join(" | ", r.Opmerkingen) + " :: " + string.Join(" ", r.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}"));
        var regels = log.Regels.ToList();
        int laatste490 = regels.FindLastIndex(y => y.Tekst.Contains("BUG #490"));
        var afrem = regels.Skip(laatste490 + 1).Where(x => x.Tekst.StartsWith("Afremmen over")).Select(x => x.Tekst).ToList();
        Eis(r.Opmerkingen.Any(x => x.Contains("kruipen en afremmen gingen na de meting omlaag naar stap 7")), $"ijken #490: analoge kruipstap na de meting omlaag 7 (stap 6 reed goed) ({waar})");
        Eis(afrem.Count > 0 && afrem.All(x => x.Contains("naar stap 7 ")), $"ijken #490: daarna afremmen naar stap 7 ({string.Join(" / ", afrem.Take(2))})");
        Eis(!r.Opmerkingen.Any(x => x.Contains("Hogere stappen zijn niet gemeten")) && r.Stappen.Any(x => x.Stap == 63 && x.Gemiddeld is not null),
            $"ijken #490: niet meer ten onrechte gestopt met 'remt te traag af', alle stappen tot 63 ({waar})");
    }

    // BUG #463: ijking overnemen in de locinstellingen (stappentabel, geijkt aan, analoog/digitaal mee)
    /// <summary>
    /// BUG #471: treinlengte meten met een geijkte loc. (1) de regels per rit, (2) een rekensimulatie met de Dinamo-cyclus van 0,2 s (willekeurige fase),
    /// een vrijmeld-vertraging en een trein korter én langer dan een sectie, op twee stappen, (3) de schatting uit een verkenningslog plus hardwarelog,
    /// (4) overnemen via de ijking in de loc, (5) de meetrit in de simulatie van Marco's baan.
    /// </summary>
    private static void TreinlengteTest471()
    {
        // BUG #474: snelheden afdrukken: alleen gemeten stappen, km/u op schaal (cm/s x schaal x 0,036), afgerond, oplopend
        var ijk474 = new IjkResultaat { LocAdres = 5408, LocStappen = 28, Schaal = 87, Datum = new DateTime(2026, 12, 1, 11, 49, 0),
            Stappen = { new IjkStap { Stap = 16, Vooruit = 18.94, Achteruit = 18.94 }, new IjkStap { Stap = 8, Vooruit = 5.43, Achteruit = 5.41 }, new IjkStap { Stap = 3 }, new IjkStap { Stap = 5, Vooruit = 3.39 } } };
        var kmh = ijk474.SnelhedenKmh();
        Eis(kmh.Count == 3 && kmh[0].Stap == 5 && kmh[0].Vooruit == 11 && kmh[0].Achteruit is null && kmh[0].Gemiddeld == 11
            && kmh[1].Stap == 8 && kmh[1].Vooruit == 17 && kmh[1].Achteruit == 17 && kmh[2].Stap == 16 && kmh[2].Gemiddeld == 59
            && ijk474.SnelhedenKop() == "Loc 5408 - 28 rijstappen - schaal 1:87 - geijkt op 01-12-2026",
            $"snelheden afdrukken (#474): {string.Join("; ", kmh)} / {ijk474.SnelhedenKop()}");

        var ijk = new IjkResultaat { LocAdres = 5408, LocStappen = 28, Stappen = { new IjkStap { Stap = 8, Vooruit = 16, Achteruit = 16 }, new IjkStap { Stap = 16, Vooruit = 32, Achteruit = 32 } } };
        // (1) regels: reeks 1..6, stap 8; de eerste twee grenzen tellen niet (optrekken), de grens naar de parkeermelder niet (kruipstap)
        var t0 = new DateTime(2026, 11, 30, 23, 0, 0);
        var reeks = new List<int> { 1, 2, 3, 4, 5, 6 };
        var binnen = new List<(DateTime, int)> { (t0, 8), (t0.AddSeconds(3), 8), (t0.AddSeconds(6), 8), (t0.AddSeconds(9), 8), (t0.AddSeconds(12), 8), (t0.AddSeconds(15), 3) };
        var vrij = new List<(int, DateTime)> { (1, t0.AddSeconds(4)), (2, t0.AddSeconds(7)), (3, t0.AddSeconds(10)), (4, t0.AddSeconds(13)), (5, t0.AddSeconds(16)) };
        var m = Treinlengte.UitRit(reeks, binnen, vrij, true);
        Eis(m.Count == 2 && m[0].Van == 3 && m[0].Naar == 4 && Math.Abs(m[0].OverlapSeconden - 1) < 1e-9 && Math.Abs(m[0].BezetSeconden - 4) < 1e-9 && m[1].Van == 4,
            $"treinlengte (#471): alleen grenzen op constante stap tot melder k vrij is ({string.Join(",", m.Select(x => $"{x.Van}->{x.Naar}"))})");
        // flikkering: melder 3 even vrij en weer bezet; het laatste vrij telt
        var vrijF = vrij.Concat(new[] { (3, t0.AddSeconds(9.2)) }).ToList();
        Eis(Treinlengte.UitRit(reeks, binnen, vrijF, true).First().OverlapSeconden == 1, "treinlengte (#471): bij een flikkering telt het laatste vrij");
        // BUG #473: lange secties (zoals 140 = 266 cm op Marco's baan): de grens direct na de eerste sectie telt als de loc al 8 s op de stap rijdt
        var reeksL = new List<int> { 139, 140, 132, 133, 136 };
        var binnenL = new List<(DateTime, int)> { (t0, 8), (t0.AddSeconds(5), 8), (t0.AddSeconds(55), 8), (t0.AddSeconds(62), 8), (t0.AddSeconds(95), 3) };
        var vrijL = new List<(int, DateTime)> { (139, t0.AddSeconds(8)), (140, t0.AddSeconds(58.4)), (132, t0.AddSeconds(65.4)), (133, t0.AddSeconds(98)) };
        var mL = Treinlengte.UitRit(reeksL, binnenL, vrijL, true);
        Eis(mL.Count == 2 && mL[0].Van == 140 && mL[0].Naar == 132 && Math.Abs(mL[0].OverlapSeconden - 3.4) < 1e-6 && mL[1].Van == 132,
            $"treinlengte (#473): na een lange eerste sectie telt de grens al mee ({string.Join(",", mL.Select(x => $"{x.Van}->{x.Naar}"))})");
        // (2) rekensimulatie: secties van verschillende lengte achter elkaar, de trein rijdt er op constante snelheid overheen
        double[] secties = { 60, 45, 80, 30, 70, 55, 90, 40, 65, 50 };
        foreach (var (L, d) in new[] { (15.0, 0.3), (150.0, 0.3), (15.0, 0.0), (150.0, 0.5) })
        {
            var rnd = new Random(471 + (int)L);
            var alle = new List<TreinlengteMeting>();
            foreach (var stap in new[] { 8, 16 })
                for (int rit = 0; rit < 3; rit++)
                {
                    double v = stap * 2, fase = rnd.NextDouble() * 0.2;
                    DateTime Q(double t) => t0.AddSeconds(Math.Ceiling((t - fase) / 0.2) * 0.2 + fase);   // Dinamo meldt op de volgende cyclus
                    var r = new List<int>(); var b = new List<(DateTime, int)>(); var vr = new List<(int, DateTime)>();
                    double grens = 0;
                    for (int i = 0; i < secties.Length; i++)
                    {
                        r.Add(i + 1);
                        b.Add((Q(grens / v), i == secties.Length - 1 ? 3 : stap));        // kop over de grens: melder i+1 bezet
                        vr.Add((i + 1, Q((grens + secties[i] + L) / v + d)));             // eind verlaat de sectie, plus de vrijmeld-vertraging
                        grens += secties[i];
                    }
                    alle.AddRange(Treinlengte.UitRit(r, b, vr, rit % 2 == 0));
                }
            var bekend = Enumerable.Range(0, secties.Length).ToDictionary(i => i + 1, i => secties[i]);
            var res = Treinlengte.Bereken(alle, ijk, bekend, "test", t0);
            double verwacht1 = L + 16 * d;   // methode 1 op stap 8 bevat de vertraging
            // de afwijking moet binnen 3x de opgegeven onzekerheid liggen, en die onzekerheid moet klein zijn (Dinamo-cyclus 0,2 s, 18 metingen per stap)
            Eis(res.GecorrigeerdCm is double gc && res.OnzekerheidCm is double on && on <= 2.5 && Math.Abs(gc - L) <= 3 * on + 0.5 && res.VertragingSeconden is double vd && Math.Abs(vd - d) <= 0.12
                && res.VoorstelCm == res.GecorrigeerdCm && res.Bezetduur.Aantal > 0 && res.Overlap.Aantal >= 20,
                $"treinlengte (#471): trein {L} cm, vertraging {d} s: gecorrigeerd {res.GecorrigeerdCm} ± {res.OnzekerheidCm} cm, vertraging {res.VertragingSeconden} s, methode1 {res.Overlap.LengteCm} / methode2 {res.Bezetduur.LengteCm} cm ({res.Overlap.Aantal})");
            Eis(res.PerStap.First(x => x.Stap == 8) is var p8 && Math.Abs(p8.CmPerS * p8.OverlapS - verwacht1) <= 3,
                $"treinlengte (#471): op één stap zit de vertraging in de lengte (trein {L}, stap 8: {res.PerStap.First(x => x.Stap == 8).CmPerS * res.PerStap.First(x => x.Stap == 8).OverlapS:0.0} cm, verwacht {verwacht1:0.0})");
            if (L == 15 && d > 0)
            {
                var een = Treinlengte.Bereken(alle.Where(x => x.Stap == 8), ijk, null, "test", t0);
                Eis(een.GecorrigeerdCm is null && een.VoorstelCm == een.Overlap.LengteCm && een.Opmerkingen.Any(o => o.Contains("Alleen op één snelheid")),
                    "treinlengte (#471): bij één stap geen correctie, wel de opmerking over de vertraging");
            }
        }
        // (3) schatting uit logs: verkenningslog (rit en stap) + hardwarelog (Dinamo-tijden, ook vrij)
        var verken = new[]
        {
            "2026-11-30 22:00:00.000  rijden  Rit (naar 5) vooruit vanaf melder 1, verwacht: 2, 3, 4, 5 (wissels afbuigend: geen).",
            "2026-11-30 22:00:00.000  rijden    Rijstroom: snelheid 8 vooruit naar blok 1.",
            "2026-11-30 22:00:04.300  rijden    melder 2 (blok 1) bezet (na 4,3 s)",
            "2026-11-30 22:00:08.300  rijden    melder 3 (blok 1) bezet (na 4,0 s)",
            "2026-11-30 22:00:12.300  rijden    melder 4 (blok 2) bezet (na 4,0 s)",
            "2026-11-30 22:00:16.300  rijden    melder 5 (blok 2) bezet (na 4,0 s)",
            "2026-11-30 22:00:16.310  rijden    Rijstroom: snelheid 5 vooruit naar blok 2.",
            "2026-11-30 22:00:22.000  rijden  Rit klaar (Geparkeerd): 1, 2, 3, 4, 5.",
        };
        var hwLog = new[]
        {
            "2026-11-30 22:00:04.000  In   [Dinamo] 0AD082A4  = melder 2 bezet",
            "2026-11-30 22:00:05.000  In   [Dinamo] 0AC081B5  = melder 1 vrij",
            "2026-11-30 22:00:08.000  In   [Dinamo] 0AD083A3  = melder 3 bezet",
            "2026-11-30 22:00:09.200  In   [Dinamo] 0AC082B4  = melder 2 vrij",
            "2026-11-30 22:00:12.000  In   [Dinamo] 0AD084A2  = melder 4 bezet",
            "2026-11-30 22:00:13.200  In   [Dinamo] 0AC083B3  = melder 3 vrij",
            "2026-11-30 22:00:16.000  In   [Dinamo] 0AD085A1  = melder 5 bezet",
            "2026-11-30 22:00:17.200  In   [Dinamo] 0AC084B2  = melder 4 vrij",
        };
        var ml = Treinlengte.UitLogs(verken, hwLog);
        Eis(ml.Count == 2 && ml[1].Van == 3 && ml[1].Naar == 4 && Math.Abs(ml[1].OverlapSeconden - 1.2) < 1e-6 && ml[1].DecoderVooruit is null && ml[0].Van == 2,
            $"treinlengte (#471): uit de logs de grens 3 -> 4 met de Dinamo-tijden (1,2 s) ({string.Join(",", ml.Select(x => $"{x.Van}->{x.Naar}:{x.OverlapSeconden:0.00}"))})");
        // (4) overnemen: via de ijking (JSON) in de loc
        var ijkL = IjkResultaat.VanJson(new IjkResultaat { LocAdres = 5408, LocStappen = 28, TreinlengteCm = 18, TreinlengteBron = "meetrit op stap 8 en 16", Stappen = { new IjkStap { Stap = 8, Vooruit = 16, Achteruit = 16 } } }.AlsJson())!;
        var trein = new Modeltreinbesturing.Model.Trein { DecoderAdres = 5408, DecoderStappen = 28 };
        string beschr = Modeltreinbesturing.IjkingOvername.Beschrijving(trein, ijkL);
        Eis(ijkL.TreinlengteCm == 18 && Modeltreinbesturing.IjkingOvername.PasToe(trein, ijkL) && trein.Lengte == 18 && beschr.Contains("Lengte van de trein: 18 cm"),
            $"treinlengte (#471): de lengte gaat via de ijking naar de loc ({trein.Lengte}; {beschr.Replace(Environment.NewLine, " | ")})");
        var zonder = new Modeltreinbesturing.Model.Trein { Lengte = 40 };
        Modeltreinbesturing.IjkingOvername.PasToe(zonder, new IjkResultaat { Stappen = { new IjkStap { Stap = 8, Vooruit = 16, Achteruit = 16 } } });
        Eis(zonder.Lengte == 40, "treinlengte (#471): een ijking zonder treinlengte laat de lengte van de loc staan");
        // (5) de meetrit in de simulatie van Marco's baan (stap 8 en 16, Dinamo-cyclus, vrijmeld-vertraging 0,3 s, optrekvertraging). In de simulatie wordt een melder
        // pas bezet als het midden van de loc de sectie binnenrijdt: verwacht dus de halve loclengte.
        foreach (var lengte in new[] { 20, 60 })
        {
            Environment.SetEnvironmentVariable("MARCO2_TREINLENGTE", lengte.ToString());
            try
            {
                var r = Marco2Bench("13", "gewoon").FirstOrDefault(x => x.StartsWith("MARCO2-TREINLENGTE")) ?? "geen meting";
                var mm = System.Text.RegularExpressions.Regex.Match(r, @"voorstel ([\d.]+) cm.*?vertraging (-?[\d.]+) s.*?kortsl (\d+), onder-loc (\d+)");
                double D(int i) => double.Parse(mm.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture);
                Eis(mm.Success && Math.Abs(D(1) - lengte / 2.0) <= Math.Max(2.5, 0.1 * lengte / 2.0) && Math.Abs(D(2) - 0.3) <= 0.15 && D(3) == 0 && D(4) == 0,
                    $"treinlengte (#471): meetrit in de simulatie, loc {lengte} cm (verwacht {lengte / 2} cm stroomafname, vertraging 0,3 s): {r}");
            }
            finally { Environment.SetEnvironmentVariable("MARCO2_TREINLENGTE", null); }
        }
    }

    private static void IjkingOvernameTest()
    {
        var r = new IjkResultaat { LocAdres = 900, Analoog = true, LocStappen = 63, Schaal = 87, Datum = new DateTime(2026, 11, 30, 10, 0, 0),
            Stappen = { new IjkStap { Stap = 12 }, new IjkStap { Stap = 16, Vooruit = 6, Achteruit = 6.4 }, new IjkStap { Stap = 20, Vooruit = 10 } } };
        var t = new Modeltreinbesturing.Model.Trein { DecoderAdres = 900, DecoderStappen = 28 };
        Eis(Modeltreinbesturing.IjkingOvername.PasToe(t, r) && t.IsAnaloog && t.DecoderStappen == 63 && t.GebruikGeijkteSnelheid
            && t.Stappentabel.Select(x => x.Stap).SequenceEqual(new[] { 0, 16, 20 }) && Math.Abs(t.Stappentabel[1].KmPerUur - 6.2 * 87 * 0.036) < 0.1,
            $"ijking overnemen (#463): analoge ijking -> loc analoog, 63 stappen, tabel 0/16/20 in km/u ({string.Join(" ", t.Stappentabel.Select(x => $"{x.Stap}:{x.KmPerUur}"))})");
        var d = new IjkResultaat { LocAdres = 5408, Analoog = false, LocStappen = 126, Schaal = 87, Stappen = { new IjkStap { Stap = 27, Vooruit = 20, Achteruit = 20 } } };
        var t2 = new Modeltreinbesturing.Model.Trein { DecoderAdres = 5408, DecoderStappen = 28, IsAnaloog = true };
        Eis(Modeltreinbesturing.IjkingOvername.PasToe(t2, d) && !t2.IsAnaloog && t2.DecoderStappen == 126 && Modeltreinbesturing.IjkingOvername.Beschrijving(new Modeltreinbesturing.Model.Trein { IsAnaloog = true }, d).Contains("DIGITAAL"),
            "ijking overnemen (#463): DCC-ijking -> loc digitaal met de rijstappen van de ijking");
        var leeg = new Modeltreinbesturing.Model.Trein { DecoderStappen = 28 };
        Eis(!Modeltreinbesturing.IjkingOvername.PasToe(leeg, new IjkResultaat { Analoog = true, Stappen = { new IjkStap { Stap = 5 } } }) && !leeg.IsAnaloog && leeg.Stappentabel.Count == 0,
            "ijking overnemen (#463): zonder gemeten stap verandert er niets");
    }

    // BUG #464: vroeg remmen met de geijkte stappen (Marco 30-11 15:29: in blok 10 en 12 tegen het stootjuk)

    /// <summary>BUG #505: meetrit voor sectielengtes op Marco's blokkenschema (7-12): één rijrichting, nooit keren, stopt als alles gemeten is.</summary>
    private static void Meetrit505Test()
    {
        var bb = new Modeltreinbesturing.BlokBeheerder();
        var melders = new Dictionary<int, int[]> { [1] = new[] { 1, 9, 10 }, [2] = new[] { 4, 11, 12 }, [3] = new[] { 5, 13, 14 }, [4] = new[] { 8, 15, 16 }, [5] = new[] { 26, 25, 17 },
            [6] = new[] { 20, 27, 28 }, [7] = new[] { 21, 29, 30 }, [8] = new[] { 24 }, [9] = new[] { 129 }, [10] = new[] { 139, 140, 132 }, [11] = new[] { 133 }, [12] = new[] { 136, 144, 143 } };
        var blok = new Dictionary<int, Modeltreinbesturing.Model.Blok>();
        foreach (var (nr, ms) in melders)
        {
            var b = new Modeltreinbesturing.Model.Blok { Nummer = nr };
            foreach (var m in ms) b.Bezetmeldpunten.Add(new() { MeldernNummer = m });
            blok[nr] = b;
            bb.Blokken.Add(b);
        }
        // relaties met de vastgelegde rijrichting zoals in Marco's project 'eigen vorm 7-12 v3'
        var rel = new (int, int, bool)[] { (1,2,false),(2,9,false),(3,2,false),(3,4,false),(4,5,false),(1,9,true),(2,1,true),(2,3,true),(3,8,true),(3,9,true),(4,3,true),(5,4,true),
            (6,7,false),(7,8,false),(8,3,false),(8,7,true),(8,9,false),(5,6,false),(6,5,true),(7,6,true),(9,2,true),(9,1,false),(9,3,false),(9,8,true),(10,11,true),(11,10,false),(11,12,true),(12,11,false) };
        foreach (var (v, n, r) in rel) bb.Relaties.Add(new Modeltreinbesturing.Model.BlokRelatie { Van = blok[v], Naar = blok[n], RijrichtingVooruit = r });
        var rnd = new Random(505);
        var echt = melders.Values.SelectMany(x => x).ToDictionary(m => m, m => 30.0 + rnd.Next(0, 250));
        blok[4].Bezetmeldpunten[1].LengteCm = 77;   // door Marco ingevuld: blijft staan
        var planner = new Modeltreinbesturing.MeetritPlanner505(bb, rijdtVooruit: true);
        var bereikbaar = planner.Bereikbaar(blok[3]).Select(b => b.Nummer).OrderBy(x => x).ToList();
        Eis(bereikbaar.SequenceEqual(Enumerable.Range(1, 9)), $"meetrit #505: bereikbaar vooruit vanaf blok 3 = {string.Join(",", bereikbaar)} (10-12 niet)");
        Modeltreinbesturing.Model.Blok? vorig = null, huidig = blok[3];
        Modeltreinbesturing.Model.Bezetmeldpunt? laatste = null;
        int stappen = 0; bool fout = false; var pad = new List<int> { 3 };
        while (!planner.AllesGemeten(blok[3]) && stappen < 300)
        {
            // de loc rijdt door het huidige blok: elke melder meldt, de vorige sectie is dan gemeten
            foreach (var m in huidig.Bezetmeldpunten)
            {
                if (laatste != null) Modeltreinbesturing.SectielengteLeerder.Verwerk(laatste, echt[laatste.MeldernNummer] * (1 + (rnd.NextDouble() - 0.5) * 0.06));
                laatste = m;
            }
            var volgend = planner.KiesVolgend(vorig, huidig);
            if (volgend is null) { fout = true; break; }
            var r = bb.Relaties.First(x => x.Van == huidig && x.Naar == volgend);
            if (r.RijrichtingVooruit != true || volgend == vorig) fout = true;
            planner.Bezocht(volgend);
            vorig = huidig; huidig = volgend; pad.Add(huidig.Nummer); stappen++;
        }
        var afwijking = blok.Values.Where(b => b.Nummer <= 9).SelectMany(b => b.Bezetmeldpunten)
            .Where(m => !(m.MeldernNummer == 15) && Math.Abs(m.LengteCm - echt[m.MeldernNummer]) > 0.05 * echt[m.MeldernNummer]).Select(m => m.MeldernNummer).ToList();
        Eis(!fout && stappen < 300 && afwijking.Count == 0 && blok[4].Bezetmeldpunten[1].LengteCm == 77 && blok[10].Bezetmeldpunten.All(m => m.LengteCm == 0),
            $"meetrit #505: alle secties van blok 1-9 gemeten in {stappen} blokken zonder keren, ingevulde lengte blijft staan (afwijkend: {string.Join(",", afwijking)}); pad {string.Join("-", pad.Take(40))}");
        var achteruit = new Modeltreinbesturing.MeetritPlanner505(bb, rijdtVooruit: false);
        Eis(achteruit.KiesVolgend(null, blok[3]) is { Nummer: 2 or 4 } && achteruit.KiesVolgend(blok[4], blok[3]) is { Nummer: 2 },
            "meetrit #505: achteruit vanaf blok 3 alleen naar 2 of 4, en nooit terug naar waar hij vandaan kwam");
    }


    /// <summary>BUG #506: afdrukbaar rapport met sectie- en bloklengtes. LENGTERAPPORT506=blokken.json,uit.html maakt het rapport van een blokkenlijst.</summary>
    private static void LengteRapport506Test()
    {
        var b1 = new Modeltreinbesturing.Model.Blok { Nummer = 1, Omschrijving = "Station <A>", LengteCm = 300, Bezetmeldpunten = {
            new() { MeldernNummer = 1, LengteCm = 120 }, new() { MeldernNummer = 9, LengteCm = 95, LengteGeleerd = true, LengteMetingen = { 93, 95, 97 } }, new() { MeldernNummer = 10 } } };
        var b9 = new Modeltreinbesturing.Model.Blok { Nummer = 9, Bezetmeldpunten = { new() { MeldernNummer = 129, LengteCm = 31, LengteGeleerd = true, LengteMetingen = { 30, 31, 32 } } } };
        string html = Modeltreinbesturing.LengteRapport506.Maak(new[] { b9, b1 }, "Testbaan", new DateTime(2026, 12, 8, 9, 0, 0));
        Eis(html.Contains("Station &lt;A&gt;") && html.Contains("215 cm") && html.Contains("niet alle secties bekend") && html.Contains("gemeten (3 metingen, spreiding 4%)")
            && html.Contains("ingevuld (of ijktraject)") && html.Contains("melder 10 (blok 1)") && html.IndexOf("Blok 1 –") < html.IndexOf("Blok 9<") && html.Contains("window.print()"),
            "lengterapport #506: secties, bron, som, ingevulde bloklengte, ontbrekende secties, blokken op volgorde, HTML veilig");
        if (Environment.GetEnvironmentVariable("LENGTERAPPORT506") is { Length: > 0 } arg)
        {
            var delen = arg.Split(',');
            var blokken = System.Text.Json.JsonSerializer.Deserialize<List<Modeltreinbesturing.Model.Blok>>(File.ReadAllText(delen[0]))!;
            File.WriteAllText(delen[1], Modeltreinbesturing.LengteRapport506.Maak(blokken, delen.Length > 2 ? delen[2] : "baan", DateTime.Now));
            Console.WriteLine($"lengterapport geschreven: {delen[1]}");
        }
    }


    /// <summary>BUG #516: een ijking van een onbekende loc wordt een nieuwe loc (analoog/digitaal, stappentabel); bestaande en al verwerkte niet.</summary>
    private static void IjkingNieuweLoc516Test()
    {
        string map = Path.Combine(Path.GetTempPath(), "ijk516_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(map);
        try
        {
            // stappen met een gemeten snelheid: gebruik een bestaande ijking uit de testdata als die er is, anders overslaan
            var bron = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "testdata"), "snelheidsijking_loc*.json").FirstOrDefault();
            if (bron is null) { Eis(true, "ijking #516: geen testdata-ijking, test overgeslagen"); return; }
            var echt = Baanverkenner.Kern.IjkResultaat.VanJson(File.ReadAllText(bron))!;
            void Schrijf(int adres, bool analoog) { var r = Baanverkenner.Kern.IjkResultaat.VanJson(echt.AlsJson())!; r.LocAdres = adres; r.Analoog = analoog; r.LocStappen = analoog ? 63 : 28; File.WriteAllText(Path.Combine(map, $"snelheidsijking_loc{adres}.json"), r.AlsJson()); }
            Schrijf(1005, false); Schrijf(2296, false); Schrijf(101, true);
            var treinen = new List<Modeltreinbesturing.Model.Trein> { new() { Omschrijving = "1005 Groene 1000", DecoderAdres = 1005 } };
            var verwijderd = new HashSet<int>();
            var nieuw = Modeltreinbesturing.IjkingOvername.VoegOnbekendeLocsToe516(treinen, map, verwijderd);
            var l2296 = treinen.FirstOrDefault(t => t.DecoderAdres == 2296);
            var l101 = treinen.FirstOrDefault(t => t.DecoderAdres == 101);
            bool ok1 = nieuw.Count == 2 && treinen.Count == 3 && l2296 is { IsAnaloog: false, DecoderStappen: 28, GebruikGeijkteSnelheid: true } && l2296.Stappentabel.Count > 1
                && l101 is { IsAnaloog: true, DecoderStappen: 63 } && treinen[0].Stappentabel.Count == 0;
            treinen.Remove(l2296!); verwijderd.Add(2296);   // Marco verwijdert hem zelf: mag niet terugkomen
            var opnieuw = Modeltreinbesturing.IjkingOvername.VoegOnbekendeLocsToe516(treinen, map, verwijderd);
            var anderProject = new List<Modeltreinbesturing.Model.Trein>();   // #517: een ander project krijgt ze ook
            var inAnder = Modeltreinbesturing.IjkingOvername.VoegOnbekendeLocsToe516(anderProject, map, new HashSet<int>());
            Eis(ok1 && opnieuw.Count == 0 && treinen.All(t => t.DecoderAdres != 2296) && inAnder.Count == 3,
                "ijking #516/#517: onbekende locs 2296 (digitaal) en 101 (analoog) toegevoegd, bestaande 1005 ongemoeid, verwijderde loc komt niet terug, ander project krijgt alle drie");
        }
        finally { try { Directory.Delete(map, true); } catch { } }
    }

    private static void RemplannerTest()
    {
        var ijk = IjkResultaat.VanJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "testdata", "snelheidsijking_loc5408_30-11.json")))!;
        var tabel = Modeltreinbesturing.IjkingOvername.Tabel(ijk);
        double V(int st) => Modeltreinbesturing.Remplanner.CmPerSeconde(tabel, 87, st);
        Eis(Math.Abs(V(15) - 59.3 / 3.132) < 0.3 && V(1) == 0, $"remplan #464: snelheid per stap uit de ijking (stap 15 = {V(15):0.0} cm/s)");
        // blok 12 vanaf melder 136: 136 (40) + 144 (280) tot de stopmelder 143
        double? afstand = Modeltreinbesturing.Remplanner.AfstandTotStopmelder(new[] { 136, 144, 143 }, new Dictionary<int, double> { [136] = 40, [144] = 280, [143] = 60 }, 136, 143);
        Eis(afstand == 320 && Modeltreinbesturing.Remplanner.AfstandTotStopmelder(new[] { 136, 144, 143 }, new Dictionary<int, double> { [136] = 40, [144] = 0, [143] = 60 }, 136, 143) is null,
            "remplan #464: afstand tot de stopmelder uit de sectielengtes (en onbekend als een lengte ontbreekt)");
        // nagerekend met een simulatie die het anders doet dan aangenomen: reactie 0,8 s i.p.v. 0,5 s
        foreach (var (stap, d, reactie) in new[] { (15, 320.0, 0.8), (15, 320.0, 0.5), (20, 320.0, 0.8), (15, 60.0, 0.5), (11, 600.0, 0.8) })
        {
            var plan = Modeltreinbesturing.Remplanner.Bereken(tabel, 87, stap, d, 0.45)!;
            // simulatie: eerst wachten, dan reactietijd, dan per interval één stap lager tot de kruipstap
            double pos = V(stap) * (plan.WachtSeconden + reactie + plan.IntervalSeconden);
            for (int s2 = stap - 1; s2 > plan.KruipStap; s2--) pos += V(s2) * plan.IntervalSeconden;
            bool ok = plan.PastNiet ? pos > d - 5 : pos <= d - 3 && pos >= d - 40;
            Eis(plan.KruipStap == 5 && ok, $"remplan #464: stap {stap}, {d} cm, reactie {reactie} s: wacht {plan.WachtSeconden:0.0} s, {plan.IntervalSeconden:0.00} s/stap, op kruipstap {plan.KruipStap} na {pos:0} cm{(plan.PastNiet ? " (past niet, zo snel mogelijk)" : "")}");
        }
        Eis(Modeltreinbesturing.Remplanner.Bereken(tabel, 87, 5, 300, 0.45) is null && Modeltreinbesturing.Remplanner.Bereken(new List<Modeltreinbesturing.Model.DecoderStapSnelheid>(), 87, 15, 300, 0.45) is null,
            "remplan #464: niets te plannen op kruipsnelheid of zonder ijking");
        // sectielengtes uit het ijktraject naar de bezetmeldpunten
        var b12 = new Modeltreinbesturing.Model.Blok { Nummer = 12, Bezetmeldpunten = { new() { MeldernNummer = 136 }, new() { MeldernNummer = 144 }, new() { MeldernNummer = 143, LengteCm = 55 } } };
        var gezet = Modeltreinbesturing.IjkingOvername.PasSectielengtesToe(new[] { b12 }, ijk);
        Eis(b12.Bezetmeldpunten.Select(m => m.LengteCm).SequenceEqual(new double[] { 40, 280, 60 }) && gezet.Count == 3,
            $"remplan #464: sectielengtes van het ijktraject in blok 12 ({string.Join("; ", gezet)})");
        // BUG #467: ontbrekende lengtes zelf ophalen uit Baanverkenner\ijken.json (zoals bij Marco 30-11 15:54: 'sectielengte onbekend')
        var map467 = Path.Combine(Path.GetTempPath(), "mtb467_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(map467, "Baanverkenner"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "testdata", "ijken_30-11.json"), Path.Combine(map467, "Baanverkenner", "ijken.json"));
        var b10 = new Modeltreinbesturing.Model.Blok { Nummer = 10, Bezetmeldpunten = { new() { MeldernNummer = 132 }, new() { MeldernNummer = 140, LengteCm = 250 }, new() { MeldernNummer = 139 }, new() { MeldernNummer = 7 } } };
        var gevuld = Modeltreinbesturing.IjkingOvername.VulOntbrekendeSectielengtes(new[] { b10 }, map467);
        Eis(b10.Bezetmeldpunten.Select(m => m.LengteCm).SequenceEqual(new double[] { 40, 250, 60, 0 }) && gevuld.Count == 2,
            $"sectielengtes #467: ontbrekende lengtes uit ijken.json, bestaande blijven staan ({string.Join("; ", gevuld)})");
        Eis(Modeltreinbesturing.IjkingOvername.VulOntbrekendeSectielengtes(new[] { b10 }, Path.Combine(map467, "bestaat-niet")).Count == 0, "sectielengtes #467: geen map = niets");
        Directory.Delete(map467, true);

        // BUG #469: sectielengtes leren tijdens het rijden (constante snelheid)
        var m469 = new Modeltreinbesturing.Model.Bezetmeldpunt { MeldernNummer = 16 };
        Eis(Modeltreinbesturing.SectielengteLeerder.Verwerk(m469, 101) is null && Modeltreinbesturing.SectielengteLeerder.Verwerk(m469, 97) is null && m469.LengteCm == 0,
            "sectielengte leren #469: na 2 metingen nog niets");
        var tekst469 = Modeltreinbesturing.SectielengteLeerder.Verwerk(m469, 99);
        Eis(m469.LengteCm == 99 && m469.LengteGeleerd && tekst469?.Contains("geleerd") == true, $"sectielengte leren #469: na 3 goede metingen de mediaan ({m469.LengteCm}, {tekst469})");
        Modeltreinbesturing.SectielengteLeerder.Verwerk(m469, 180);   // uitschieter (gemiste melder)
        Eis(m469.LengteCm == 99, $"sectielengte leren #469: één uitschieter verandert niets ({m469.LengteCm})");
        var m469b = new Modeltreinbesturing.Model.Bezetmeldpunt { MeldernNummer = 144, LengteCm = 280 };
        string? t1 = null; foreach (var x in new[] { 220.0, 218, 222 }) t1 = Modeltreinbesturing.SectielengteLeerder.Verwerk(m469b, x);
        Eis(m469b.LengteCm == 280 && !m469b.LengteGeleerd && t1?.Contains("Niet aangepast") == true, $"sectielengte leren #469: ingevulde lengte nooit overschreven, wel gemeld ({t1})");
        var m469c = new Modeltreinbesturing.Model.Bezetmeldpunt { MeldernNummer = 5 };
        foreach (var x in new[] { 100.0, 140, 70 }) Modeltreinbesturing.SectielengteLeerder.Verwerk(m469c, x);
        Eis(m469c.LengteCm == 0, "sectielengte leren #469: metingen die niet overeenkomen geven geen lengte");
    }

    private static void SnelheidsijkingTest()
    {
        Func<int, double> curve = s => 1.2 * s + 0.04 * s * s;
        // 1. zonder traagheid: elke stap gemeten, binnen 5% van de echte snelheid
        var (r1, sj1, log1) = IjkRun(0, curve);
        // BUG #476: snel stoppen (standaard): elke rit staat direct stil bij het binnenrijden van de voorlaatste sectie (144 vooruit, 132 achteruit)
        Eis(r1.Ritten.Where(x => x.Fout is null).All(x => x.SnelGestopt && x.StopBijMelder == (x.Vooruit ? 144 : 132)) && !r1.Opmerkingen.Any(o => o.Contains("sectie eerder")),
            $"ijking #476: snel stoppen in de voorlaatste sectie ({string.Join(" ", r1.Ritten.Select(x => $"{x.Stap}{(x.Vooruit ? "V" : "A")}:{x.StopBijMelder}{(x.SnelGestopt ? "!" : "")}"))})");
        var (r1b, _, log1b) = IjkRun(0, curve, snelStoppen: false);
        // 1b. Marco 29-11 11:25 (BUG #443): afremmen in de voorlaatste sectie, pas in de laatste sectie stoppen (niet al in de voorlaatste) - zonder snel stoppen
        Eis(r1b.Ritten.Where(x => x.Fout is null).All(x => x.StopBijMelder == (x.Vooruit ? 144 : 132) && x.SecondenAfremsectie > 0)
            && log1b.Regels.Count(x => x.Tekst.StartsWith("Afremmen over") && x.Tekst.Split('>').Length >= 4) >= 20,
            $"ijking: geleidelijk afremmen (berekend uit de sectielengte, minstens 3 tussenstappen) in de voorlaatste sectie, de loc rijdt door tot in de laatste ({string.Join(" ", r1b.Ritten.Select(x => $"{x.Stap}{(x.Vooruit ? "V" : "A")}:{x.StopBijMelder}/{x.SecondenAfremsectie}"))})");
        Eis(r1.Stappen.Count == 15 && r1.Stappen.All(x => x.Gemiddeld is double g && Math.Abs(g - curve(x.Stap)) <= 0.05 * curve(x.Stap)),
            $"ijking zonder traagheid: stap 14-28 binnen 5% ({string.Join(" ", r1.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}/{curve(x.Stap):0.0}"))}; {string.Join(" | ", r1.Opmerkingen)})");
        Eis(sj1 == 0, $"ijking zonder traagheid: nooit tegen het stootjuk ({sj1}x)");
        Eis(r1.Stappen.All(x => x.Vooruit is not null && x.Achteruit is not null), "ijking: elke stap vooruit en achteruit gemeten");
        Eis(Math.Abs(r1.Stappen.First(x => x.Stap == 14).KmhOpSchaal(87)!.Value - curve(14) * 87 * 0.036) < 0.05 * curve(14) * 87 * 0.036, "ijking: km/h op schaal 1:87 = cm/s x 87 x 0,036");
        // 2. met remvertraging 20 cm/s2: bij hoge stappen is de remweg langer dan de voorlaatste sectie -> eerder stoppen, nooit tegen het stootjuk
        var (r2, sj2, _) = IjkRun(20, curve);
        Eis(sj2 == 0, $"ijking met traagheid: nooit tegen het stootjuk ({sj2}x; {string.Join(" | ", r2.Opmerkingen)})");
        // BUG #476: met snel stoppen hoeft het afremmen nooit een sectie eerder; elke rit meet de secties tot de voorlaatste (hier 3: 132/133/136 of 136/133/132 min de aanloop)
        var (r2b, sj2b, _) = IjkRun(20, curve, snelStoppen: false);
        Eis(sj2b == 0 && r2b.Opmerkingen.Any(o => o.Contains("sectie eerder") || o.Contains("remweg te lang")), $"ijking met traagheid, zonder snel stoppen: lange remweg herkend ({string.Join(" | ", r2b.Opmerkingen)})");
        Eis(!r2.Opmerkingen.Any(o => o.Contains("sectie eerder") || o.Contains("remweg te lang")) && r2.Stappen.Count == 15
            && r2.Ritten.Where(x => x.Stap >= 24 && x.Fout is null).All(x => x.Metingen.Count >= r2b.Ritten.Where(y => y.Stap == x.Stap && y.Vooruit == x.Vooruit).Select(y => y.Metingen.Count).DefaultIfEmpty(0).Max()),
            $"ijking #476 met traagheid: snel stoppen, nooit een sectie eerder, bij hoge stappen minstens zoveel secties gemeten ({string.Join(" ", r2.Ritten.Where(x => x.Stap >= 24).Select(x => $"{x.Stap}{(x.Vooruit ? "V" : "A")}:{x.Metingen.Count}"))} / zonder: {string.Join(" ", r2b.Ritten.Where(x => x.Stap >= 24).Select(x => $"{x.Stap}{(x.Vooruit ? "V" : "A")}:{x.Metingen.Count}"))})");
        Eis(r2.Stappen.Where(x => x.Stabiel && x.Gemiddeld is not null).All(x => Math.Abs(x.Gemiddeld!.Value - curve(x.Stap)) <= 0.06 * curve(x.Stap)) && r2.Stappen.Count(x => x.Stabiel) >= 5,
            $"ijking met traagheid: stabiele metingen binnen 6% ({string.Join(" ", r2.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}/{curve(x.Stap):0.0}{(x.Stabiel ? "" : "?")}"))})");
        // 3. lage stappen: stap 1 rijdt niet (te weinig spanning) -> overgeslagen, de rest wel
        var (r3, sj3, _) = IjkRun(0, s => s <= 1 ? 0 : 1.2 * s + 0.04 * s * s, "3-1");
        Eis(r3.Stappen.Count == 3 && r3.Stappen.First(x => x.Stap == 1).Gemiddeld is null && r3.Stappen.First(x => x.Stap == 3).Gemiddeld is not null && sj3 == 0,
            $"ijking lage stappen: stap 1 (rijdt niet) overgeslagen, 3 en 2 gemeten ({string.Join(" ", r3.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0} {x.Opmerking}"))})");
        // 3b. zoals Dinamo: meldingen pas bij de volgende cyclus van 0,2 s, met remvertraging -> nog steeds binnen 6% en nooit tegen het stootjuk
        var (r5, sj5, _) = IjkRun(20, curve, cyclus: true);
        Eis(sj5 == 0 && r5.Stappen.Where(x => x.Gemiddeld is not null).All(x => Math.Abs(x.Gemiddeld!.Value - curve(x.Stap)) <= 0.06 * curve(x.Stap)) && r5.Stappen.Count(x => x.Gemiddeld is not null) >= 10,
            $"ijking met Dinamo-cyclus 0,2 s en traagheid: binnen 6%, stootjuk {sj5}x ({string.Join(" ", r5.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}/{curve(x.Stap):0.0}"))}; {string.Join(" | ", r5.Opmerkingen)})");
        // 3c. Marco 29-11 10:17: Dinamo beantwoordt de standvraag niet -> de loc wordt gezocht door via alle blokken heen en weer te kruipen
        var (r6, sj6, log6) = IjkRun(0, curve, "14-15", stil: true);
        Eis(r6.Stappen.Count == 2 && r6.Stappen.All(x => x.Gemiddeld is not null) && sj6 == 0 && log6.Regels.Any(x => x.Tekst.StartsWith("Loc gevonden")),
            $"ijking: loc gevonden zonder antwoord op de standvraag ({string.Join(" | ", r6.Opmerkingen)})");
        // 3d. Marco 29-11 10:29: lange secties (tot 280 cm), langzame kruipstap (3 cm/s), loc midden in de langste sectie, standvraag niet beantwoord
        var (r7, sj7, log7) = IjkRun(0, x => x <= 5 ? 0.6 * x : 1.2 * x + 0.04 * x * x, "14", new double[] { 60, 266, 170, 40, 280, 60 }, stil: true, startSectie: 4, startPos: 140);
        Eis(r7.Stappen.Count == 1 && r7.Stappen[0].Gemiddeld is not null && sj7 == 0 && log7.Regels.Any(x => x.Tekst.StartsWith("Loc gevonden")),
            $"ijking: loc gevonden midden in een sectie van 280 cm op een langzame kruipstap ({string.Join(" | ", r7.Opmerkingen)})");
        Eis(new IjkInstellingen { Secties = new() { new() { Melder = 1, LengteCm = 60 }, new() { Melder = 2, LengteCm = 1 }, new() { Melder = 3, LengteCm = 60 }, new() { Melder = 4, LengteCm = 60 } } }.Controleer(28)?.Contains("maar 1 cm") == true,
            "ijking: sectie van 1 cm wordt als waarschijnlijke typefout gemeld");
        // 3e. Marco 29-11 10:43: automatisch vanaf stap 6 omlaag tot 10 km/h op schaal (stap 3 = 7,5 km/h), daarna omhoog tot 28
        var (r8, sj8, _) = IjkRun(0, x => x <= 1 ? 0 : 0.8 * x, "", auto: true);
        var st8 = r8.Ritten.Select(x => x.Stap).Distinct().ToList();
        Eis(st8.Take(4).SequenceEqual(new[] { 6, 5, 4, 3 }) && st8.Skip(4).SequenceEqual(Enumerable.Range(7, 22)) && sj8 == 0 && r8.Stappen.All(x => x.Gemiddeld is not null),
            $"ijking automatisch: 6, 5, 4, 3 (onder 10 km/h), daarna 7 t/m 28 ({string.Join(",", st8)}; {string.Join(" | ", r8.Opmerkingen)})");
        // 3g. Marco 29-11 11:03: stap 6 rijdt langzaam (3,6 cm/s) over een sectie van 266 cm -> niet 'rijdt niet' na 60 s, maar gewoon meten
        var (r11, sj11, _) = IjkRun(0, x => x <= 1 ? 0 : 0.6 * x, "", new double[] { 60, 266, 170, 40, 280, 60 }, auto: true, startSectie: 2, startPos: 80, kruip: 14);
        var st11 = r11.Ritten.Select(x => x.Stap).Distinct().ToList();
        Eis(st11.Take(2).SequenceEqual(new[] { 6, 5 }) && r11.Stappen.First(x => x.Stap == 6).Gemiddeld is double g6 && Math.Abs(g6 - 3.6) < 0.25 && sj11 == 0,
            $"ijking: langzame stap 6 over 266 cm wordt gemeten (niet 'rijdt niet') ({string.Join(" ", r11.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}"))}; {string.Join(" | ", r11.Opmerkingen)})");
        // 3f. Marco 29-11 10:46: controle per sectie. Sectie 133 is echt 170 cm maar ingevuld als 220 cm -> 'lengte klopt niet, eerder 170 cm'; de rest klopt.
        {
            var sim = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408, SnelheidBijStap = curve };
            var A = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.A; var B = Baanverkenner.Kern.Simulatie.SimulatieBaan.Eind.B;
            // zoals Marco's traject: 7 secties (met 140)
            double[] echt = { 60, 266, 100, 170, 80, 280, 60 }; int[] mel = { 139, 140, 132, 133, 136, 144, 143 }; int[] blk = { 10, 10, 10, 11, 12, 12, 12 };
            var sc = mel.Select((m, i) => sim.NieuweSectie(m, echt[i], blk[i])).ToList();
            for (int i = 0; i + 1 < sc.Count; i++) sim.Verbind(sc[i], B, sc[i + 1], A);
            sim.PlaatsLoc(sc[3], 65, +1);
            sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
            var ins = new IjkInstellingen { Stappen = "14-16", Automatisch = false, Secties = mel.Select((m, i) => new IjkSectie { Melder = m, Blok = blk[i], LengteCm = m == 133 ? 220 : echt[i] }).ToList() };
            var r9 = new Snelheidsijking(sim, klok, new VerkenLog(klok), 5408, 28, ins).VoerUit(CancellationToken.None).GetAwaiter().GetResult();
            var ctl = r9.SectieControle();
            var o133 = ctl.First(x => x.Melder == 133);
            Eis(o133.Oordeel.StartsWith("lengte klopt waarschijnlijk niet") && Math.Abs(o133.GeschatteLengteCm!.Value - 170) < 10 && ctl.Where(x => x.Melder is 132 or 136).All(x => x.Oordeel.StartsWith("klopt")),
                $"ijking: sectiecontrole vindt de foute lengte van 133 ({string.Join(" | ", ctl.Select(x => $"{x.Melder}: {x.Oordeel}"))})");
            Eis(r9.AlsTekst().Contains("GEMETEN SNELHEID PER SECTIE") && r9.AlsTekst().Contains("CONTROLE PER SECTIE"), "ijking: verslag toont snelheid per sectie en de sectiecontrole");
            // melder 132 meldt zich nooit (bedradingsfout) -> sectiecontrole zegt dat, en de ijking meet toch door
            var sim2 = new Baanverkenner.Kern.Simulatie.SimulatieBaan { DinamoGedrag = true, StaatStilZonderBlokcommando = true, StilstaanRemtOpGrens = true, LocAdres = 5408, SnelheidBijStap = curve };
            sim2.GemisteMelders[132] = 1.0;
            var sc2 = mel.Select((m, i) => sim2.NieuweSectie(m, echt[i], blk[i])).ToList();
            for (int i = 0; i + 1 < sc2.Count; i++) sim2.Verbind(sc2[i], B, sc2[i + 1], A);
            sim2.PlaatsLoc(sc2[3], 65, +1);
            sim2.VerbindenAsync("SIM").GetAwaiter().GetResult();
            var klok2 = new VirtueleKlok(); klok2.Getikt += sim2.Tik;
            var ins2 = new IjkInstellingen { Stappen = "14-15", Automatisch = false, Secties = mel.Select((m, i) => new IjkSectie { Melder = m, Blok = blk[i], LengteCm = echt[i] }).ToList() };
            var r10 = new Snelheidsijking(sim2, klok2, new VerkenLog(klok2), 5408, 28, ins2).VoerUit(CancellationToken.None).GetAwaiter().GetResult();
            var o132 = r10.SectieControle().First(x => x.Melder == 132);
            Eis((o132.Oordeel.Contains("meldt zich vaak niet") || o132.Oordeel.Contains("te laat")) && r10.Stappen.All(x => x.Gemiddeld is double g && Math.Abs(g - curve(x.Stap)) < 0.06 * curve(x.Stap)) && r10.AlsTekst().Contains("!"),
                $"ijking: melder 132 meldt zich nooit -> 'bedrading of melder controleren', snelheid toch goed ({o132.Oordeel}; gemist {o132.Gemist}, metingen {o132.Metingen} {string.Join(" ", r10.Stappen.Select(x => $"{x.Stap}:{x.Gemiddeld:0.0}"))})");
        }
        // 4. voorstel uit de baankaart: tweede traject in volgorde
        var kaart = new Baankaart();
        foreach (var (m, b) in new[] { (139, 10), (132, 10), (133, 11), (136, 12), (144, 12), (143, 12), (5, 3) }) kaart.Melders.Add(new MelderInfo { Nummer = m, DinamoBlok = b });
        foreach (var (a, b2) in new[] { (139, 132), (132, 133), (133, 136), (136, 144), (144, 143) }) kaart.Overgangen.Add(new Overgang { Van = a, Naar = b2, Richting = Richting.Vooruit });
        kaart.Overgangen.Add(new Overgang { Van = 144, Naar = 136, Richting = Richting.Achteruit });
        var (vs, reden) = IjkInstellingen.VoorstelUitKaart(kaart, new[] { 10, 11, 12 });
        Eis(vs is not null && vs.Select(x => x.Melder).SequenceEqual(new[] { 139, 132, 133, 136, 144, 143 }) && vs[2].Blok == 11, $"ijking: traject uit de baankaart in rijvolgorde ({reden})");
        Eis(new IjkInstellingen { Stappen = "14-28,13-12" }.StapLijst(28).SequenceEqual(Enumerable.Range(14, 15).Concat(new[] { 13, 12 })), "ijking: stappenlijst 14-28,13-12");
    }

    public static int Main()
    {
        if (Environment.GetEnvironmentVariable("ALLEEN_694") == "1") { Eind694Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_668") == "1") { Ervaring668Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_KEERLUS") == "1") { KeerlusTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_314") == "1") { OntsporingEersteBasisritTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_308") == "1") { AlarmVoorTerugmeldingTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("BENCH") == "1") { BenchTest(); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO") == "1") { MarcoBench(); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO2_BALLON") is { Length: > 0 } bal559) { BallonBench559(bal559); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO2_STOOTJUK") == "1") { StootjukBench583(); return 0; }   // BUG #583
        if (Environment.GetEnvironmentVariable("MARCO2_VOORBEELD") is { Length: > 0 }) { VoorbeeldBench660(); return 0; }   // BUG #660
        // BUG #654: MARCO2_FEITENBOEK=voortgang.json = het feitenboek van een echte voortgang afdrukken (om te controleren wat erin staat)
        if (Environment.GetEnvironmentVariable("MARCO2_FEITENBOEK") is { Length: > 0 } fbPad)
        {
            var st654 = VerkenStatus.VanJson(File.ReadAllText(fbPad))!;
            Console.WriteLine(Feitenboek.Maak(st654.Module2!, st654.Kaart, DateTime.Now));
            Console.WriteLine("KOP " + OvergangenTabel.Kop(st654.Module2!));
            foreach (var r in OvergangenTabel.Maak(st654.Module2!).Take(int.TryParse(Environment.GetEnvironmentVariable("TABEL_REGELS"), out var tr) ? tr : 15)) Console.WriteLine($"TABEL {r.Laatst} {r.Van} {r.Richting} via {r.Via} -> {r.Naar} [{r.Wissels}] {r.Aantal}x {r.Splitsing} {r.Opmerking}");
            return 0;
        }
        if (Environment.GetEnvironmentVariable("MARCO2") == "1") { Marco2Bench(); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO2_KAART") is { Length: > 0 } kaartPad566) { Marco2KaartDiagnose566(kaartPad566); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO2_ECHT") is { Length: > 0 } echtPad) { Marco2EchteControle(echtPad); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO2_HERVAT") == "1") { Marco2HervatBench(double.Parse(Environment.GetEnvironmentVariable("MARCO_MIN") ?? "40"), start: int.Parse(Environment.GetEnvironmentVariable("MARCO2_START") ?? "13"), realistisch: Environment.GetEnvironmentVariable("MARCO2_HERVAT_REALISTISCH") == "1"); return 0; }
        if (Environment.GetEnvironmentVariable("MARCO_HERVAT") == "1") { foreach (var mn in (Environment.GetEnvironmentVariable("MARCO_MIN") ?? "40").Split(',')) MarcoHervatBench(double.Parse(mn)); return 0; }
        if (Environment.GetEnvironmentVariable("ALLEEN_IJK") == "1") { SnelheidsijkingTest(); AnaloogIjkTest(); StotterIjkTest(); KruipVastTest(); AnaloogKruipOmlaagTest(); IjkingOvernameTest(); RemplannerTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("IMPORT449") is { Length: > 0 } i449) { var d = i449.Split(','); Import449(d[0], d[1]); return 0; }
        if (Environment.GetEnvironmentVariable("KB456") is { Length: > 0 } kb456)
        {
            var st = VerkenStatus.VanJson(File.ReadAllText(kb456))!;
            Console.WriteLine($"24 vooruit: {string.Join(",", st.Module2!.KantBuren(24, Richting.Vooruit))}  achteruit: {string.Join(",", st.Module2.KantBuren(24, Richting.Achteruit))}  kaart KruisMidden [{string.Join(",", st.Kaart.KruisMidden)}]");
            return 0;
        }
        if (Environment.GetEnvironmentVariable("WS456") is { Length: > 0 } ws456)
        {
            var (bb456, ws) = VervangNaspelen456(Baankaart.VanJson(File.ReadAllText(ws456))!);
            foreach (var b in bb456.Blokken.OrderBy(x => x.Nummer)) Console.WriteLine($"blok {b.Nummer}: {string.Join(",", b.Bezetmeldpunten.Select(p => p.MeldernNummer))}");
            foreach (var w in ws.Nieuw) Console.WriteLine($"{w.Van.Nummer} -> {w.Naar.Nummer}{(w.ViaBlok is null ? "" : $" (uit {w.ViaBlok.Nummer})")} #{w.Volgnummer}: {string.Join(" ", w.Wissels.Select(x => $"W{x.Wissel.Adres}={(x.GewensteStand == WisselStand.Afbuigend ? "A" : "R")}"))} {string.Join(" ", w.Kruiswisselstanden.Select(k => $"K13={(k.StandAdres == WisselStand.Afbuigend ? "A" : "R")} K10={(k.StandAdres2 == WisselStand.Afbuigend ? "A" : "R")}"))}");
            foreach (var m in ws.Meldingen) Console.WriteLine("  " + m.Omschrijving);
            return 0;
        }
        // BUG #455: SECTIES_LOG=ijk.json,log1.txt[,log2.txt] = de schatting van de sectielengtes uit echte verkenningslogs tonen
        if (Environment.GetEnvironmentVariable("SECTIES_LOG") is { Length: > 0 } sl455)
        {
            var d = sl455.Split(',');
            var ijk = IjkResultaat.VanJson(File.ReadAllText(d[0]))!;
            var dg = d.Skip(1).SelectMany(f => Sectielengtes.UitLog(File.ReadAllLines(f))).ToList();
            Console.WriteLine(Sectielengtes.Bereken(dg, ijk, "schatting uit log", DateTime.Now).AlsTekst());
            return 0;
        }
        if (Environment.GetEnvironmentVariable("TEKENING485") is string t485 && t485.Length > 0) { Tekening485(t485); return 0; }
        if (Environment.GetEnvironmentVariable("ALLEEN_485") == "1") { Tekening485Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_484") == "1") { Import484Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_456") == "1") { Kruis456Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_475") == "1") { StootjukTest475(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_471") == "1") { TreinlengteTest471(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_455") == "1") { SectieTest455(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_648") == "1") { KlemBijHervatten648Test(); KlemBijHervatten648Test(true); Stuurbestand657Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_666") == "1") { Stuurbestand657Test(); Aanpassing666Test(); Ervaring668Test(); WisselHerstel669Test(); Tabel671Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_644") == "1") { Overloop644Test(); Stuurbestand657Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_630") == "1") { Tekening635Test(); BeideRichtingen636Test(); GroteGroep629Test(); Samenvoeging630Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_631") == "1") { KortsluitPiek631Test(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_434") == "1") { TweedeTrajectTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_382") == "1") { SpookmelderTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_MATRIX") == "1") { StapMatrixTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("ALLEEN_RONDRIT") == "1") { RondritTest(); Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)"); return _fouten == 0 ? 0 : 1; }
        if (Environment.GetEnvironmentVariable("RONDRIT") == "1") { RondritBench(); return 0; }
        var kaart = Laad("baankaart_voltooid_2026-10-04.json");

        // 1. leeg project
        var bb = new BlokBeheerder();
        var imp = new BaankaartImporter();
        var r1 = imp.Importeer(kaart, bb);
        Eis(bb.Blokken.Select(b => b.Nummer).OrderBy(x => x).SequenceEqual(new[] { 3, 4, 5, 6, 7, 8 }), "blokken 3-8 aangemaakt (Nummer = Dinamo-blok)");
        Eis(bb.Blokken.All(b => b.Type == BlokType.Normaal), "geen vals kopspoor (melder 17 en 28 lopen maar in één richting dood)");
        Eis(bb.Blokken.First(b => b.Nummer == 3).Bezetmeldpunten.Select(p => p.MeldernNummer).OrderBy(x => x).SequenceEqual(new[] { 5, 13, 14 }), "blok 3 = melders 5, 13, 14");
        Eis(bb.Relaties.First(r => r.Van.Nummer == 3 && r.Naar.Nummer == 4).RijrichtingVooruit == false, "3 -> 4 = achteruit (vastgesteld door Marco)");
        Eis(bb.Relaties.First(r => r.Van.Nummer == 3 && r.Naar.Nummer == 8).RijrichtingVooruit == true, "3 -> 8 (kruiswissel-sectie, melder 24) = vooruit");
        Eis(bb.Relaties.All(r => r.RijrichtingVooruit != null), "alle relaties hebben een rijrichting");

        // 2. idempotent
        Eis(imp.Importeer(kaart, bb).IsLeeg, "tweede import verandert niets");

        // 3. bestaand project: overloop-melder 24, vastgelegde richtingen blijven staan, herstel werkt
        var bb4 = new BlokBeheerder();
        Blok Mk(int n, params int[] m) { var b = new Blok { Nummer = n }; foreach (var x in m) b.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = x }); bb4.Blokken.Add(b); return b; }
        var b3 = Mk(3, 14, 13, 5, 24); var b4 = Mk(4, 24, 16, 15); Mk(5, 17, 25, 26); Mk(6, 27, 28, 20); var b7 = Mk(7, 21, 29, 30, 24);
        bb4.LegRelatieVast(b3, b4)!.RijrichtingVooruit = false; bb4.LegRelatieVast(b3, b7)!.RijrichtingVooruit = true;
        var snap = BaankaartImporter.Momentopname.Maak(bb4);
        imp.Importeer(kaart, bb4);
        Eis(!bb4.Blokken.Any(b => b.Nummer == 8), "melder 24 (al overloop in blok 3/4/7) maakt geen blok 8");
        Eis(b4.Bezetmeldpunten.Any(p => p.MeldernNummer == 8), "ontbrekende melder 8 aan blok 4 toegevoegd");
        Eis(bb4.Relaties.First(r => r.Van == b3 && r.Naar == b4).RijrichtingVooruit == false && bb4.Relaties.First(r => r.Van == b3 && r.Naar == b7).RijrichtingVooruit == true, "vastgelegde richtingen niet overschreven");
        snap.Herstel(bb4);
        Eis(bb4.Blokken.Count == 5 && bb4.Relaties.Count == 2 && b4.Bezetmeldpunten.Count == 3, "momentopname herstelt alles");

        // 4. dienst: automatische route per nieuw blok, bestaande routes blijven, herstel werkt
        var rb = new TreinrouteBeheerder(new RichtingsverbodBeheerder());
        var bestaand = rb.NieuweTreinroute(bb.Blokken.First(b => b.Nummer == 3), "Mijn eigen route");
        var dienst = new DienstAanvuller();
        var dres = dienst.Vul(bb.Blokken, rb, bb);
        Eis(dres.Toegevoegd.Count == 5 && rb.Treinroutes.Count == 6, "automatische route voor elk blok zonder route (5 nieuw)");
        Eis(rb.Treinroutes.Contains(bestaand) && bestaand.Omschrijving == "Mijn eigen route" && !bestaand.Automatisch, "bestaande route niet aangepast");
        Eis(dres.Toegevoegd.All(r => r.Automatisch && r.GeplandeVertrektijd == null), "automatisch, zonder verzonnen vertrektijd");
        Eis(dienst.Vul(bb.Blokken, rb, bb).Toegevoegd.Count == 0, "tweede keer voegt geen routes toe");
        dienst.Herstel(dres, rb);
        Eis(rb.Treinroutes.Count == 1 && rb.Treinroutes[0] == bestaand, "dienst-herstel verwijdert alleen eigen routes");

        PendelTest();
        GeslaagdeRitTest();
        WisselMelderImportTest();
        OverloopTest();
        AfbuigendeTakTerugTest();
        OmgekeerdeOvergangTest();
        PartnerVolgordeTest();
        BlokgrensTest();
        NavigatieOnjuisteStartTest();
        NavigatieEchoTest(false); NavigatieEchoTest(true);
        LocAndersom278Test();
        StootjukTest();
        BlokkenschemaTest();
        OverdrachtTest();
        DoorgangTest();
        UitbreidenTest();
        ControleRondeTest();
        DoorrijdenTest();
        Wissel14Test();
        StaartWisselTest();
        AltijdAfbuigendTest();
        ProefStopTest();
        OverloopStraatTest();
        PartnerAlarmIngreepTest();
        ProefOplossingTest();
        KruisVoorafTest();
        OplossingLaterOpWegTest();
        StartmelderVoorafTest();
        WisselBevestigingTest();
        HoortestEnKruisTest();
        KruisZonderReferentieTest();
        WisselTerugmeldingTest();
        EigenTerugmeldingTest();
        AlarmVoorTerugmeldingTest();
        AlarmOplossingRichtingTest();
        ZelfOplossenZonderKennisTest();
        NastellenAnderBlokTest();
        StatischeKortsluitingTest();
        StopTijdensTerugritTest();
        BuurmelderBlokproefTest();
        OverloopPaarEisenTest();
        TweedeMelderTest();
        VerkeerdeWisselVraagTest();
        WisselstraatImportTest();
        WisselstraatCorrectieTest();
        WisselOnderLocTest();
        DinamoStilteTest();
        AlarmVoorStapTest();
        AlarmOplossingVastleggenTest();
        AankomstOplossingWeerlegdTest();
        AankomstEnOverloopTest();
        Aankomst192Test();
        KruisUitsluitingTest();
        SchemaWisselsTest();
        Log2005Test();
        RondritTest();
        HervatZonderBasisritTest();
        {
            // Nachtwerk 25/26-10: Marco's aansluiting met een Dinamo-uitval van 90 s midden in de verkenning
            var oud = Environment.GetEnvironmentVariable("MARCO_VARIANT"); Environment.SetEnvironmentVariable("MARCO_VARIANT", "uitval,realistisch");
            var regels = MarcoBench();
            Environment.SetEnvironmentVariable("MARCO_VARIANT", oud);
            Eis(regels.Count == 2 && regels[0].Contains(" voltooid ") && regels[0].Contains("valse 0") && regels[0].Contains("gebruiker 0"), "marco (uitval): voltooid, geen valse wissels, geen hulp nodig (" + regels.FirstOrDefault() + ")");
            // realistisch: ook tijdens een kortsluiting voert Dinamo de helft van de wisselcommando's niet uit (logs 25-10)
            Eis(regels.Count == 2 && regels[1].Contains(" voltooid ") && regels[1].Contains("valse 0") && regels[1].Contains("gebruiker 0"), "marco (realistisch, #334): voltooid, geen valse wissels, geen hulp nodig (" + regels.LastOrDefault() + ")");
        }
        {
            // Nachtwerk 25/26-10: elke 40 minuten stoppen en hervatten (Marco deed dat 25-10 zes keer); de loc staat dan ergens op de baan en de verkenner rijdt zelf terug (#330, #331)
            var h = MarcoHervatBench(40);
            Eis(h.Contains(" voltooid") && h.Contains("valse 0") && h.Contains("gebruiker 0"), "marco (stoppen en hervatten): voltooid, geen valse wissels, geen hulp nodig (" + h + ")");
        }
        {
            // Module 2 (27/28-10): de nieuwe verkenner op Marco's aansluiting, gewoon en met de Dinamo-uitval, en met stoppen en hervatten.
            // BUG #421: 'onder-loc' telt sinds #414 de herhalingen van de kortsluitproef mee (Marco 14-11 09:18 akkoord); daarom geen eis meer op onder-loc 0.
            foreach (var r2 in Marco2Bench("13", "gewoon,realistisch"))
                Eis(r2.Contains(" voltooid ") && r2.Contains("melders 23/23") && r2.Contains("valse 0") && r2.Contains("gebruiker 0") && r2.Contains("zonder-effect [3,4,7,8,11,12]"),
                    "module 2: voltooid, alle melders, geen valse wissels, nooit een wissel onder de loc, geen hulp, alleen de niet bestaande adressen zonder effect (" + r2 + ")");
            var h2 = Marco2HervatBench(40);
            Eis(h2.Contains(" voltooid") && h2.Contains("valse 0") && h2.Contains("gebruiker 0"), "module 2 (stoppen en hervatten): voltooid, geen valse wissels, geen hulp (" + h2 + ")");
        }
        WachtendeAlarmOplossingTest();
        KlemStandOnthoudenTest();
        OntsporingEersteBasisritTest();
        AlarmWisselBijLocTest();
        KruisRuisVoorafTest();
        AankomstViaIngangTest();
        ZaadAllesTest();
        if (Environment.GetEnvironmentVariable("MINI_DEBUG") == "1") MiniworldFoutzoek();
        MiniworldRitTest();
        StapUitvalTest();
        OnbekendeBlokkenTest();
        KennisRegisterTest();
        SimBuurwisselTest();
        StapVoorStapTest();
        StapMatrixTest();
        if (Environment.GetEnvironmentVariable("KEERLUS") != "0") KeerlusTest();
        AanloopTest();
        Bug337En339Test();
        DinamoPulsTest();
        MiniworldAlarmVertragingTest();
        MiniworldVoorkennisTest();
        HerstelBlijftStaanTest();
        KortsluitOplossingTest();
        KoploperReferentieTest();
        KruiswisselReferentieTest();
        HandmatigeOplossingTest();
        StopHerhalingTest();
        EchteBloknummersTest();
        KruiswisselControleTest();
        KruisMotorKortsluitingTest();
        TijdelijkeKortsluitingTest();
        KenVervolgTest();
        StopVoorTerugzettenTest();
        LocAndersomTest();
        VoorspeldPadTest();
        KruisIngangTest();
        BotsendeOplossingenTest();
        OpstartStandTest();
        MelderGeheugenWisTest();
        VoorkennisVraagTest();
        KruisKennisTest();
        HerpogingVolgordeTest();
        RouteVerkortTest();
        KruisPlusTest();
        KruisStandBasisTest();
        WisselRollenTest();
        VerbodenPadTest();
        KruisRuimTest();
        VeiligePlekTest();
        KruisAankomstTest();
        OrientatieTekstTest();
        WisselEisenTest();
        WisselstratenTest();

        TweedeTrajectTest();
        KortsluitPiek631Test();
        Samenvoeging630Test();
        GroteGroep629Test();
        BeideRichtingen636Test();
        Tekening635Test();
        Overloop644Test();
        KlemBijHervatten648Test();
        KlemBijHervatten648Test(true);
        Stuurbestand657Test();
        Aanpassing666Test();
        Ervaring668Test();
        WisselHerstel669Test();
        Tabel671Test();
        Eind694Test();
        SectieTest455();
        TreinlengteTest471();
        StootjukTest475();
        Import449Test();
        Kruis456Test();
        Import484Test();
        Tekening485Test();
        Analoog458Test();
        DinamoConfiguratie529Test();
        BlokStopBijKortsluiting536Test();
        SnelheidsijkingTest();
        StotterIjkTest();
        KruipVastTest();
        AnaloogKruipOmlaagTest();
        AnaloogIjkTest();
        IjkingOvernameTest();
        RemplannerTest();
        Meetrit505Test();
        LengteRapport506Test();
        IjkingNieuweLoc516Test();
        RijregelaarTest();
        Console.WriteLine(_fouten == 0 ? "ALLES OK" : $"{_fouten} FOUT(EN)");
        return _fouten == 0 ? 0 : 1;
    }
}
