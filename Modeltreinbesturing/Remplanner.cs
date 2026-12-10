using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  VROEG REMMEN MET DE GEIJKTE SNELHEDEN (BUG #464, Marco 30-11 15:29: "in de blokken 10 en 12 rij je tegen het stootjuk aan, doordat je pas in
//  de laatste sectie begint te remmen; het is de bedoeling dat je al afremt daar waar mogelijk zodat je net voor het stootjuk stilstaat (tijd
//  berekenen en afgelegde weg met de geijkte stappen)")
//
//  WAT: rekent uit wanneer de trein moet beginnen met afremmen om aan het begin van de laatste sectie (de stopmelder) op kruipsnelheid te zijn.
//  Daar wordt hij dan stilgezet; vanaf kruipsnelheid is de remweg maar een paar centimeter, dus hij staat net voor het stootjuk.
//  Hoe: de afremming gaat stap voor stap (zoals StuurSnelheidNaarHardware), één stap per interval. De afstand tijdens het afremmen is de som van
//  (snelheid van de stap x interval), plus de reactietijd (Dinamo-cyclus en melder) op de oude snelheid. De snelheid per stap komt uit de
//  stappentabel van de loc (geijkt, km/u op schaal) en wordt omgerekend naar cm/s. Past de remweg ruim, dan wacht de trein eerst nog
//  (afstand - remweg - marge) / snelheid seconden; past hij niet, dan remt hij meteen en sneller (korter interval, niet korter dan wat Dinamo aankan).
//  WAAROM apart: zo is de berekening te testen in Tools/CompileCheck (het rijvenster zelf is WPF).
// =====================================================================================================================
public static class Remplanner
{
    /// <summary>Het plan: eerst <see cref="WachtSeconden"/> doorrijden, dan in stappen van <see cref="IntervalSeconden"/> afremmen naar
    /// <see cref="KruipStap"/>. <see cref="RemwegCm"/> = de verwachte afstand van het afremmen.</summary>
    public sealed record Plan(double WachtSeconden, int KruipStap, double IntervalSeconden, double RemwegCm, double AfstandCm, bool PastNiet);

    /// <summary>De snelheid in cm/s bij deze stap, uit de stappentabel (lineair tussen twee gemeten stappen; onder de laagste gemeten stap 0).</summary>
    public static double CmPerSeconde(IReadOnlyList<DecoderStapSnelheid> tabel, int schaal, int stap)
    {
        var t = tabel.Where(x => x.KmPerUur > 0).OrderBy(x => x.Stap).ToList();
        if (t.Count == 0 || stap <= 0 || schaal <= 0) return 0;
        double kmh;
        if (stap <= t[0].Stap) kmh = stap == t[0].Stap ? t[0].KmPerUur : 0;
        else if (stap >= t[^1].Stap) kmh = t[^1].KmPerUur;
        else
        {
            var onder = t.Last(x => x.Stap <= stap); var boven = t.First(x => x.Stap >= stap);
            kmh = boven.Stap == onder.Stap ? onder.KmPerUur : onder.KmPerUur + (boven.KmPerUur - onder.KmPerUur) * (stap - onder.Stap) / (boven.Stap - onder.Stap);
        }
        return kmh / (schaal * 0.036);
    }

    /// <summary>De afstand (cm) van het afremmen van <paramref name="van"/> naar <paramref name="kruip"/> met één stap per <paramref name="interval"/>,
    /// inclusief de reactietijd op de oude snelheid.</summary>
    public static double Remweg(Func<int, double> v, int van, int kruip, double interval, double reactie)
    {
        // reactietijd en het eerste interval (de eerste tik komt pas na één interval) op de oude snelheid, daarna één interval per tussenstap;
        // na de tik naar de kruipstap rijdt hij op kruipsnelheid verder tot de melder (dat hoort niet meer bij de remweg)
        double d = v(van) * (reactie + interval);
        for (int s = van - 1; s > kruip; s--) d += v(s) * interval;
        return d;
    }

    /// <summary>
    /// WAT: het remplan voor een trein op <paramref name="huidigeStap"/> die nog <paramref name="afstandCm"/> heeft tot het begin van de stopsectie.
    /// Null als er niets te plannen valt (geen geijkte tabel, al op kruipsnelheid, afstand onbekend).
    /// </summary>
    public static Plan? Bereken(IReadOnlyList<DecoderStapSnelheid> tabel, int schaal, int huidigeStap, double afstandCm, double minInterval,
                                double standaardInterval = 0.5, double reactieSeconden = 0.5, double minKruipCmPerSeconde = 3.0)
    {
        if (afstandCm <= 0) return null;
        var gemeten = tabel.Where(x => x.KmPerUur > 0 && x.Stap > 0).OrderBy(x => x.Stap).ToList();
        if (gemeten.Count < 2) return null;
        double V(int s) => CmPerSeconde(tabel, schaal, s);
        // kruipstap: de laagste gemeten stap die nog minstens 3 cm/s rijdt (ongeveer 10 km/u op H0). WAAROM: op de allerlaagste stap kruipt een loc
        // soms zo langzaam dat hij de laatste centimeters tot de melder minutenlang zou rijden (of stil blijft staan op vuil spoor).
        // BUG #527: voor een analoge loc geeft de aanroeper 6 cm/s: zijn laagste stappen zijn onbetrouwbaar (spanning, warmte, vuil), loc 101 bleef op
        // stap 7 (~3,5 cm/s volgens de ijking) twee keer stilstaan voor de stopmelder (10-12 09:29 en 09:35).
        int kruip = gemeten.FirstOrDefault(x => V(x.Stap) >= minKruipCmPerSeconde)?.Stap ?? gemeten[0].Stap;
        if (huidigeStap <= kruip) return null;
        double v0 = V(huidigeStap);
        if (v0 <= 0) return null;
        // marge: een stukje voor de melder al op kruipsnelheid (lengtes en ijking zijn nooit precies): 10% van de afstand, tussen 10 en 25 cm
        double marge = Math.Clamp(0.10 * afstandCm, 10, 25);
        double interval = Math.Max(minInterval, standaardInterval);
        double rem = Remweg(V, huidigeStap, kruip, interval, reactieSeconden);
        if (rem + marge <= afstandCm)
            return new Plan((afstandCm - marge - rem) / v0, kruip, interval, rem, afstandCm, false);
        // past niet met het standaard interval: meteen remmen, en sneller (korter interval) zodat het wel past - niet korter dan minInterval
        double somV = v0;
        for (int s = huidigeStap - 1; s > kruip; s--) somV += V(s);
        double nodig = somV > 0 ? (afstandCm - marge - v0 * reactieSeconden) / somV : minInterval;
        double kort = Math.Clamp(nodig, minInterval, interval);
        double remKort = Remweg(V, huidigeStap, kruip, kort, reactieSeconden);
        return new Plan(0, kruip, kort, remKort, afstandCm, remKort + marge > afstandCm);
    }

    /// <summary>
    /// WAT: de afstand (cm) van het begin van melder <paramref name="vanMelder"/> tot het begin van melder <paramref name="stopMelder"/>, langs de
    /// <paramref name="volgorde"/> van de melders in het blok. Null als een lengte onbekend is of de melders niet in die volgorde liggen.
    /// </summary>
    public static double? AfstandTotStopmelder(IReadOnlyList<int> volgorde, IReadOnlyDictionary<int, double> lengtes, int vanMelder, int stopMelder)
    {
        int i = volgorde.ToList().IndexOf(vanMelder), j = volgorde.ToList().IndexOf(stopMelder);
        if (i < 0 || j < 0 || j <= i) return null;
        double d = 0;
        for (int k = i; k < j; k++)
        {
            if (!lengtes.TryGetValue(volgorde[k], out var l) || l <= 0) return null;
            d += l;
        }
        return d;
    }
}
