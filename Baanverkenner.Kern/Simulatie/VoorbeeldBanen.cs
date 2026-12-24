namespace Baanverkenner.Kern.Simulatie;

/// <summary>
/// WAT (BUG #660, Marco 24-12: "probeer allerlei modelspoorbanen waarvan je de spoorlayout op internet kunt vinden in je simulaties op te nemen"):
/// drie bekende soorten baanplannen als extra testbanen voor de verkenner, naast de Miniworld-baan, de kopsporenbaan en de ballonlus.
/// <list type="bullet">
/// <item>Ovaal: dubbelsporige ovaal met twee overlopen (elk twee wissels met de afbuigende benen aan elkaar), zoals op veel clubbanen. De verbinding van een
/// overloop is korter dan de loc: rijdt de loc erin met één wissel verkeerd, dan staat hij op beide puntstukken (de klem van Marco 24-12).</item>
/// <item>Timesaver: naar John Allen's rangeerpuzzel (Model Railroader, november 1972): een kort emplacement met vijf wissels, een omloopspoor in het midden
/// en kopsporen. De maten zijn een benadering; het gaat om de vorm (omloop + veel stootjukken + wissels dicht op elkaar).</item>
/// <item>Inglenook: naar Alan Wright's Inglenook Sidings: een kopspoor als trekspoor met twee wissels naar drie kopsporen; alleen stootjukken, geen lus.</item>
/// </list>
/// Alle wissels hebben een gepolariseerd (stroomvoerend) puntstuk: van de verkeerde tak ingereden geeft dat kortsluiting, en een loc die twee puntstukken
/// met tegengestelde polariteit raakt ook (zoals bij Peco Electrofrog). Geen enkele wissel is gekoppeld of omgekeerd aangesloten in de instellingen:
/// de verkenner moet alles zelf leren, zoals bij Marco sinds 22-12.
/// </summary>
public static class VoorbeeldBanen
{
    public sealed record Baan(string Naam, SimulatieBaan Sim, int[] EchteWissels, int[] Melders, int AdresTot, string Blokken);

    public static Baan Maak(string naam, int startMelder, Func<SimulatieBaan>? fabriek = null) => naam switch
    {
        "ovaal" => Ovaal(startMelder, fabriek),
        "timesaver" => Timesaver(startMelder, fabriek),
        "inglenook" => Inglenook(startMelder, fabriek),
        _ => throw new ArgumentException("onbekende voorbeeldbaan " + naam)
    };

    public static readonly Dictionary<string, int[]> Starts = new()
    {
        ["ovaal"] = new[] { 1, 14 },
        ["timesaver"] = new[] { 21, 26 },
        ["inglenook"] = new[] { 31, 33 },
    };

    private static SimulatieBaan Nieuw(Func<SimulatieBaan>? fabriek)
    {
        var b = fabriek?.Invoke() ?? new SimulatieBaan();
        b.DinamoGedrag = true; b.StaatStilZonderBlokcommando = true; b.StilstaanRemtOpGrens = true; b.LocAdres = 5408;
        b.OmzettenOnderLocGeeftKortsluiting = true; b.MeldersBevrorenBijKortsluiting = true; b.MeldBlokAlarm = true;
        b.OnderLocBlijftKort644 = true;   // een wissel onder de loc in de verkeerde stand houdt de kortsluiting vast
        return b;
    }

    /// <summary>
    /// Buitenring (melders 1-6, met de klok mee) en binnenring (11-16, ook met de klok mee). Overloop A: na melder 2 wissel 1 (buiten) afbuigend -> verbinding
    /// -> wissel 2 (binnen, van de afbuigende tak) -> melder 13. Overloop B: na melder 15 wissel 3 (binnen) afbuigend -> verbinding -> wissel 4 (buiten) -> melder 6.
    /// </summary>
    private static Baan Ovaal(int start, Func<SimulatieBaan>? fabriek)
    {
        var b = Nieuw(fabriek);
        var A = SimulatieBaan.Eind.A; var B = SimulatieBaan.Eind.B;
        var P = SimulatieBaan.Poort.Stam; var R = SimulatieBaan.Poort.Recht; var Af = SimulatieBaan.Poort.Af;
        var o = new SimulatieBaan.Sectie[7]; var i = new SimulatieBaan.Sectie[17];
        for (int m = 1; m <= 6; m++) o[m] = b.NieuweSectie(m, m % 3 == 0 ? 220 : 140, (m + 1) / 2);         // blok 1-3
        for (int m = 11; m <= 16; m++) i[m] = b.NieuweSectie(m, m % 3 == 0 ? 200 : 130, 3 + (m - 9) / 2);  // blok 4-6
        var vA = b.NieuweSectie(2, 10, 1); var vB = b.NieuweSectie(15, 10, 5);   // verbindingen: in het meldergebied van 2 en 15, korter dan de loc
        var w1 = b.NieuweWissel(1, true, 1); var w2 = b.NieuweWissel(2, true, 4); var w3 = b.NieuweWissel(3, true, 5); var w4 = b.NieuweWissel(4, true, 3);
        foreach (var w in new[] { w1, w2, w3, w4 }) w.Lengte = 8;
        w1.Melder = 2; w2.Melder = 13; w3.Melder = 15; w4.Melder = 6;
        // buitenring: 1 - 2 - [w1] - 3 - 4 - 5 - [w4] - 6 - 1
        b.Verbind(o[1], B, o[2], A);
        b.Verbind(w1, P, o[2], B); b.Verbind(w1, R, o[3], A); b.Verbind(w1, Af, vA, A);
        b.Verbind(o[3], B, o[4], A); b.Verbind(o[4], B, o[5], A);
        b.Verbind(w4, R, o[5], B); b.Verbind(w4, Af, vB, B); b.Verbind(w4, P, o[6], A);
        b.Verbind(o[6], B, o[1], A);
        // binnenring: 11 - 12 - [w2] - 13 - 14 - 15 - [w3] - 16 - 11
        b.Verbind(i[11], B, i[12], A);
        b.Verbind(w2, R, i[12], B); b.Verbind(w2, Af, vA, B); b.Verbind(w2, P, i[13], A);
        b.Verbind(i[13], B, i[14], A); b.Verbind(i[14], B, i[15], A);
        b.Verbind(w3, P, i[15], B); b.Verbind(w3, R, i[16], A); b.Verbind(w3, Af, vB, A);
        b.Verbind(i[16], B, i[11], A);
        var st = start >= 11 ? i[start] : o[start];
        b.PlaatsLoc(st, st.Lengte / 2, +1);
        return new Baan("ovaal", b, new[] { 1, 2, 3, 4 }, new[] { 1, 2, 3, 4, 5, 6, 11, 12, 13, 14, 15, 16 }, 8, "1-6");
    }

    /// <summary>
    /// Trekspoor 21 (stootjuk aan het eind) - [w1]: rechtdoor 22 - [w2]: rechtdoor 23 - [w5 rechtdoor] - 28 (kopspoor);  w2 afbuigend 24 (kopspoor).
    /// w1 afbuigend 25 - [w3]: rechtdoor 26 - [w5 afbuigend];  w3 afbuigend 27 (kopspoor). 22/23 en 25/26 vormen het omloopspoor tussen w1 en w5.
    /// </summary>
    private static Baan Timesaver(int start, Func<SimulatieBaan>? fabriek)
    {
        var b = Nieuw(fabriek);
        var A = SimulatieBaan.Eind.A; var B = SimulatieBaan.Eind.B;
        var P = SimulatieBaan.Poort.Stam; var R = SimulatieBaan.Poort.Recht; var Af = SimulatieBaan.Poort.Af;
        var s21 = b.NieuweSectie(21, 150, 1); var s22 = b.NieuweSectie(22, 90, 2); var s23 = b.NieuweSectie(23, 110, 2); var s24 = b.NieuweSectie(24, 100, 3);
        var s25 = b.NieuweSectie(25, 90, 4); var s26 = b.NieuweSectie(26, 110, 4); var s27 = b.NieuweSectie(27, 100, 5); var s28 = b.NieuweSectie(28, 140, 6);
        var w1 = b.NieuweWissel(1, true, 1); var w2 = b.NieuweWissel(2, true, 2); var w3 = b.NieuweWissel(3, true, 4); var w5 = b.NieuweWissel(5, true, 6);
        foreach (var w in new[] { w1, w2, w3, w5 }) w.Lengte = 8;
        w1.Melder = 21; w2.Melder = 22; w3.Melder = 25; w5.Melder = 28;
        b.Verbind(w1, P, s21, B); b.Verbind(w1, R, s22, A); b.Verbind(w1, Af, s25, A);
        b.Verbind(w2, P, s22, B); b.Verbind(w2, R, s23, A); b.Verbind(w2, Af, s24, A);
        b.Verbind(w3, P, s25, B); b.Verbind(w3, R, s26, A); b.Verbind(w3, Af, s27, A);
        b.Verbind(w5, R, s23, B); b.Verbind(w5, Af, s26, B); b.Verbind(w5, P, s28, A);
        var alle = new[] { s21, s22, s23, s24, s25, s26, s27, s28 };
        var st = alle.First(x => x.Melder == start);
        b.PlaatsLoc(st, st.Lengte / 2, +1);
        return new Baan("timesaver", b, new[] { 1, 2, 3, 5 }, new[] { 21, 22, 23, 24, 25, 26, 27, 28 }, 8, "1-6");
    }

    /// <summary>Trekspoor 31 (stootjuk) - 35 (wisselstraat) - [w1]: rechtdoor 32 (kopspoor), afbuigend [w2]: rechtdoor 33 (kopspoor), afbuigend 34 (kopspoor).</summary>
    private static Baan Inglenook(int start, Func<SimulatieBaan>? fabriek)
    {
        var b = Nieuw(fabriek);
        var A = SimulatieBaan.Eind.A; var B = SimulatieBaan.Eind.B;
        var P = SimulatieBaan.Poort.Stam; var R = SimulatieBaan.Poort.Recht; var Af = SimulatieBaan.Poort.Af;
        // de wissels liggen in een eigen meldersectie 35 (wisselstraat), zoals op veel banen; anders kan de loc nergens staan van waaruit de wissels veilig om kunnen
        var s31 = b.NieuweSectie(31, 160, 1); var s32 = b.NieuweSectie(32, 150, 2); var s33 = b.NieuweSectie(33, 120, 3); var s34 = b.NieuweSectie(34, 120, 4);
        var s35 = b.NieuweSectie(35, 30, 1);
        var w1 = b.NieuweWissel(1, true, 1); var w2 = b.NieuweWissel(2, true, 1);
        w1.Lengte = 8; w2.Lengte = 8; w1.Melder = 35; w2.Melder = 35;
        b.Verbind(s31, B, s35, A);
        b.Verbind(w1, P, s35, B); b.Verbind(w1, R, s32, A); b.Verbind(w1, Af, w2, P);
        b.Verbind(w2, R, s33, A); b.Verbind(w2, Af, s34, A);
        var alle = new[] { s31, s32, s33, s34 };
        var st = alle.First(x => x.Melder == start);
        b.PlaatsLoc(st, st.Lengte / 2, +1);
        return new Baan("inglenook", b, new[] { 1, 2 }, new[] { 31, 32, 33, 34, 35 }, 6, "1-4");
    }
}
