namespace Baanverkenner.Kern.Simulatie;

/// <summary>
/// BUG #583 (Marco 17-12: "je blijft tegen de stootjukken knallen"): nagebouwd stuk baan met VEEL kopsporen (stootjukken), zoals het gebied rond melder 17
/// op de baan die Marco op 15 t/m 17-12 verkende. WAT: een ring met drie kopsporen achter melder 17 (31-32-24, 30-29-21 en 27-28-20), een kopspoor achter
/// wissel 7 (416-408) en een achter wissel 1 (5-13-14). WAAROM: de Miniworld-simulatie heeft geen enkel stootjuk, daarom zagen de simulaties het
/// rammen tegen de stootjukken nooit. De opbouw is een benadering (niet exact Marco's baan); het gaat om het gedrag bij kopsporen.
///
///   ring (alles rechtdoor):  26 - [w7] - 8 - 16 - 15 - [w1] - 4 - 12 - [w21] - 25 - 26
///   w7 na 26:  rechtdoor 8, afbuigend 416 - 408 - stootjuk
///   w1 na 15:  rechtdoor 4, afbuigend 5 - 13 - 14 - stootjuk
///   w21 voor 25 (stam richting 25): rechtdoor vanaf 12, afbuigend vanaf 17
///   achter 17: w20 rechtdoor 31 - 32 - 24 - stootjuk;  w20 afbuigend naar w19: rechtdoor 30 - 29 - 21 - stootjuk, afbuigend 27 - 28 - 20 - stootjuk
/// </summary>
public static class StootjukBaan
{
    /// <summary>De wisseladressen die echt bestaan (voor het tellen van valse wissels).</summary>
    public static readonly int[] EchteWissels = { 1, 7, 19, 20, 21 };

    /// <summary>Alle melders in deze baan.</summary>
    public static readonly int[] Melders = { 26, 8, 16, 15, 4, 12, 25, 416, 408, 5, 13, 14, 17, 31, 32, 24, 30, 29, 21, 27, 28, 20 };

    public static SimulatieBaan Maak(int startMelder = 26, Func<SimulatieBaan>? fabriek = null)
    {
        var b = fabriek?.Invoke() ?? new SimulatieBaan();
        b.DinamoGedrag = true; b.StaatStilZonderBlokcommando = true; b.StilstaanRemtOpGrens = true; b.LocAdres = 5408;
        b.OmzettenOnderLocGeeftKortsluiting = true; b.MeldersBevrorenBijKortsluiting = true; b.MeldBlokAlarm = true;
        var A = SimulatieBaan.Eind.A; var B = SimulatieBaan.Eind.B;
        var P = SimulatieBaan.Poort.Stam; var R = SimulatieBaan.Poort.Recht; var Af = SimulatieBaan.Poort.Af;

        // ring
        var s26 = b.NieuweSectie(26, 90, 5); var s8 = b.NieuweSectie(8, 80, 4); var s16 = b.NieuweSectie(16, 90, 1); var s15 = b.NieuweSectie(15, 160, 4);
        var s4 = b.NieuweSectie(4, 40, 2); var s12 = b.NieuweSectie(12, 120, 2); var s25 = b.NieuweSectie(25, 80, 5);
        // kopsporen
        var s416 = b.NieuweSectie(416, 100, 32); var s408 = b.NieuweSectie(408, 120, 32);
        var s5 = b.NieuweSectie(5, 110, 3); var s13 = b.NieuweSectie(13, 120, 3); var s14 = b.NieuweSectie(14, 150, 3);
        var s17 = b.NieuweSectie(17, 200, 5);
        var s31 = b.NieuweSectie(31, 90, 8); var s32 = b.NieuweSectie(32, 90, 8); var s24 = b.NieuweSectie(24, 70, 8);
        var s30 = b.NieuweSectie(30, 120, 7); var s29 = b.NieuweSectie(29, 90, 7); var s21 = b.NieuweSectie(21, 80, 7);
        var s27 = b.NieuweSectie(27, 70, 6); var s28 = b.NieuweSectie(28, 150, 6); var s20 = b.NieuweSectie(20, 80, 6);

        var w7 = b.NieuweWissel(7, true, 5); var w1 = b.NieuweWissel(1, true, 4); var w21 = b.NieuweWissel(21, true, 5);
        var w20 = b.NieuweWissel(20, true, 5); var w19 = b.NieuweWissel(19, true, 5);
        foreach (var w in new[] { w7, w1, w21, w20, w19 }) w.Lengte = 8;
        w7.Melder = 26; w1.Melder = 15; w21.Melder = 25; w20.Melder = 17; w19.Melder = 17;

        b.Verbind(w7, P, s26, B); b.Verbind(w7, R, s8, A); b.Verbind(w7, Af, s416, A); b.Verbind(s416, B, s408, A);
        b.Verbind(s8, B, s16, A); b.Verbind(s16, B, s15, A);
        b.Verbind(w1, P, s15, B); b.Verbind(w1, R, s4, A); b.Verbind(w1, Af, s5, A); b.Verbind(s5, B, s13, A); b.Verbind(s13, B, s14, A);
        b.Verbind(s4, B, s12, A);
        b.Verbind(w21, R, s12, B); b.Verbind(w21, Af, s17, A); b.Verbind(w21, P, s25, A);
        b.Verbind(s25, B, s26, A);
        b.Verbind(w20, P, s17, B); b.Verbind(w20, R, s31, A); b.Verbind(s31, B, s32, A); b.Verbind(s32, B, s24, A);
        b.Verbind(w20, Af, w19, P);
        b.Verbind(w19, R, s30, A); b.Verbind(s30, B, s29, A); b.Verbind(s29, B, s21, A);
        b.Verbind(w19, Af, s27, A); b.Verbind(s27, B, s28, A); b.Verbind(s28, B, s20, A);

        var alle = new[] { s26, s8, s16, s15, s4, s12, s25, s416, s408, s5, s13, s14, s17, s31, s32, s24, s30, s29, s21, s27, s28, s20 };
        var start = alle.First(x => x.Melder == startMelder);
        b.PlaatsLoc(start, start.Lengte / 2, +1);
        return b;
    }
}
