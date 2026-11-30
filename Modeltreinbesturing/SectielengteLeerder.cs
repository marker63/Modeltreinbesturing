using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  SECTIELENGTES LEREN TIJDENS HET RIJDEN (BUG #469, Marco 30-11 16:18: "we hadden ook iets staan over het automatisch invullen van sectielengtes ...
//  secties waar hij zonder snelheidsveranderingen door rijdt, dat we dan automatisch de lengte berekenen")
//
//  WAT: rijdt een geijkte loc met constante snelheid van melder A naar melder B, dan is de lengte van sectie A = snelheid x de tijd tussen
//  "A bezet" en "B bezet" (de voorkant van de loc gaat van het begin van A naar het begin van B). Elke meting wordt bij melder A bewaard.
//  Zijn er minstens 3 metingen die goed overeenkomen (spreiding hoogstens 15%), dan wordt de mediaan de lengte van de sectie - maar alleen als die
//  lengte nog onbekend was of eerder zo geleerd is. Een lengte die Marco of het ijktraject invulde wordt nooit overschreven; wijken de metingen
//  daar duidelijk van af, dan komt dat in het log.
//  WAAROM: met sectielengtes rekent het rijden uit waar het moet afremmen (Remplanner, #464); zo komen ze er ook voor de rest van de baan, zonder meetlint.
//  Apart van het rijvenster, zodat het getest kan worden (Tools/CompileCheck).
// =====================================================================================================================
public static class SectielengteLeerder
{
    public const int MinMetingen = 3;
    public const int MaxMetingen = 7;
    public const double MaxSpreiding = 0.15;

    /// <summary>WAT: een nieuwe meting voor deze melder verwerken. Geeft een tekst voor het log als er iets veranderd is (of een afwijking), anders null.</summary>
    public static string? Verwerk(Bezetmeldpunt m, double lengteCm)
    {
        if (lengteCm < 5 || lengteCm > 2000) return null;   // onzin (gemiste melder, stilstand)
        m.LengteMetingen.Add(Math.Round(lengteCm, 1));
        while (m.LengteMetingen.Count > MaxMetingen) m.LengteMetingen.RemoveAt(0);
        if (m.LengteMetingen.Count < MinMetingen) return null;
        // de laatste metingen moeten goed overeenkomen; één uitschieter (bijv. een melder die een keer te laat meldde) mag eruit
        var l = m.LengteMetingen.OrderBy(x => x).ToList();
        double med = Mediaan(l);
        var goed = l.Where(x => Math.Abs(x - med) <= MaxSpreiding * med).ToList();
        if (goed.Count < MinMetingen || (goed.Max() - goed.Min()) > MaxSpreiding * med) return null;
        double lengte = Math.Round(Mediaan(goed));
        if (m.LengteCm <= 0 || m.LengteGeleerd)
        {
            if (Math.Abs(m.LengteCm - lengte) < 1) return null;
            string oud = m.LengteCm > 0 ? $"{m.LengteCm:0} -> " : "";
            m.LengteCm = lengte;
            m.LengteGeleerd = true;
            return $"Sectielengte melder {m.MeldernNummer} geleerd: {oud}{lengte:0} cm ({goed.Count} metingen op constante snelheid).";
        }
        if (Math.Abs(lengte - m.LengteCm) > MaxSpreiding * m.LengteCm && m.LengteMetingen.Count % MinMetingen == 0)
            return $"Let op: melder {m.MeldernNummer} is ingevuld als {m.LengteCm:0} cm, maar gemeten tijdens het rijden ongeveer {lengte:0} cm ({goed.Count} metingen). Niet aangepast (ingevuld door jou of het ijktraject).";
        return null;
    }

    private static double Mediaan(List<double> gesorteerd) =>
        gesorteerd.Count % 2 == 1 ? gesorteerd[gesorteerd.Count / 2] : (gesorteerd[gesorteerd.Count / 2 - 1] + gesorteerd[gesorteerd.Count / 2]) / 2;
}
