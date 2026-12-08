using System.Globalization;
using System.Net;
using System.Text;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  RAPPORT SECTIE- EN BLOKLENGTES (BUG #506, Marco 8-12 08:43: "een rapport dat ik kan printen met alle sectielengtes en bloklengtes zodat ik dat
//  kan bewaren")
//
//  WAT: maakt één HTML-pagina (A4, geschikt om af te drukken of als PDF te bewaren) met per blok: de secties (melders) met hun lengte en waar die
//  vandaan komt (zelf ingevuld / ijktraject, of gemeten tijdens het rijden of met de meetrit, met het aantal metingen en de spreiding), de som van de
//  secties en de ingevulde bloklengte. Onderaan een overzicht van de secties zonder lengte.
//  WAAROM: de lengtes staan verspreid over de blokeigenschappen; Marco wil ze op papier bewaren. HTML omdat elke browser dat goed afdrukt
//  (en "Opslaan als PDF" kan); geen extra onderdelen nodig. Geen WPF, zodat het in Tools/CompileCheck getest kan worden.
// =====================================================================================================================
public static class LengteRapport506
{
    private static readonly CultureInfo NL = CultureInfo.GetCultureInfo("nl-NL");

    /// <summary>Waar een sectielengte vandaan komt, in gewone woorden.</summary>
    public static string Bron(Bezetmeldpunt m)
    {
        if (m.LengteCm <= 0)
            return m.LengteMetingen.Count > 0 ? $"nog onbekend ({m.LengteMetingen.Count} meting(en), nog niet genoeg die overeenkomen)" : "onbekend";
        if (!m.LengteGeleerd) return "ingevuld (of ijktraject)";
        string spreiding = m.LengteMetingen.Count >= 2
            ? $", spreiding {(m.LengteMetingen.Max() - m.LengteMetingen.Min()) / m.LengteCm * 100:0}%"
            : "";
        return $"gemeten ({m.LengteMetingen.Count} metingen{spreiding})";
    }

    /// <summary>Som van de bekende sectielengtes van een blok, en of alle secties een lengte hebben.</summary>
    public static (double Som, bool Volledig) SomSecties(Blok b) =>
        (b.Bezetmeldpunten.Where(m => m.LengteCm > 0).Sum(m => m.LengteCm), b.Bezetmeldpunten.Count > 0 && b.Bezetmeldpunten.All(m => m.LengteCm > 0));

    /// <summary>Maakt de HTML van het rapport.</summary>
    public static string Maak(IEnumerable<Blok> blokken, string projectNaam, DateTime moment)
    {
        var lijst = blokken.OrderBy(b => b.Nummer).ToList();
        string E(string s) => WebUtility.HtmlEncode(s);
        string Cm(double cm) => cm > 0 ? cm.ToString("0", NL) + " cm" : "–";
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html><html lang=\"nl\"><head><meta charset=\"utf-8\">");
        sb.AppendLine($"<title>Sectie- en bloklengtes {E(projectNaam)} {moment.ToString("d-M-yyyy", NL)}</title>");
        sb.AppendLine("""
<style>
  @page { size: A4; margin: 15mm; }
  body { font-family: Segoe UI, Arial, sans-serif; font-size: 10.5pt; color: #111; background: #fff; margin: 0 auto; max-width: 190mm; padding: 10px; }
  h1 { font-size: 16pt; margin: 0 0 2px 0; }
  .sub { color: #555; margin-bottom: 12px; }
  table { border-collapse: collapse; width: 100%; margin-bottom: 10px; }
  th, td { border: 1px solid #999; padding: 3px 6px; text-align: left; vertical-align: top; }
  th { background: #e8e8e8; }
  td.getal, th.getal { text-align: right; white-space: nowrap; }
  .blok { break-inside: avoid; page-break-inside: avoid; margin-bottom: 12px; }
  .blok h2 { font-size: 12pt; margin: 0 0 4px 0; }
  .onbekend { color: #a33; }
  .klein { color: #555; font-size: 9pt; }
  .knop { margin: 0 0 12px 0; padding: 6px 14px; font-size: 11pt; }
  @media print { .knop, .alleenScherm { display: none; } }
</style></head><body>
""");
        sb.AppendLine($"<h1>Sectie- en bloklengtes</h1><div class=\"sub\">Baan: {E(projectNaam)} &nbsp;·&nbsp; Gemaakt op {moment.ToString("dddd d MMMM yyyy 'om' HH:mm", NL)} &nbsp;·&nbsp; Modeltreinbesturing</div>");
        sb.AppendLine("<button class=\"knop\" onclick=\"window.print()\">Afdrukken</button>");

        // overzicht: één regel per blok
        int secties = lijst.Sum(b => b.Bezetmeldpunten.Count), bekend = lijst.Sum(b => b.Bezetmeldpunten.Count(m => m.LengteCm > 0));
        sb.AppendLine($"<p>{lijst.Count} blokken, {secties} secties, waarvan {bekend} met een lengte. Totale bekende sectielengte: {Cm(lijst.Sum(b => SomSecties(b).Som))}.</p>");
        sb.AppendLine("<table><tr><th class=\"getal\">Blok</th><th>Omschrijving</th><th class=\"getal\">Secties</th><th class=\"getal\">Som van de secties</th><th class=\"getal\">Ingevulde bloklengte</th></tr>");
        foreach (var b in lijst)
        {
            var (som, volledig) = SomSecties(b);
            string somTekst = som <= 0 ? "–" : volledig ? Cm(som) : $"{Cm(som)} <span class=\"klein\">(niet alle secties bekend)</span>";
            sb.AppendLine($"<tr><td class=\"getal\">{b.Nummer}</td><td>{E(b.Omschrijving)}</td><td class=\"getal\">{b.Bezetmeldpunten.Count}</td><td class=\"getal\">{somTekst}</td><td class=\"getal\">{Cm(b.LengteCm)}</td></tr>");
        }
        sb.AppendLine("</table>");

        // per blok de secties
        sb.AppendLine("<h2 style=\"font-size:13pt\">Secties per blok</h2>");
        foreach (var b in lijst)
        {
            var (som, volledig) = SomSecties(b);
            sb.AppendLine($"<div class=\"blok\"><h2>Blok {b.Nummer}{(string.IsNullOrWhiteSpace(b.Omschrijving) ? "" : " – " + E(b.Omschrijving))}</h2>");
            if (b.Bezetmeldpunten.Count == 0) { sb.AppendLine("<p class=\"klein\">Geen melders.</p></div>"); continue; }
            sb.AppendLine("<table><tr><th class=\"getal\">Melder</th><th class=\"getal\">Lengte</th><th>Bron</th><th>Metingen (cm)</th></tr>");
            foreach (var m in b.Bezetmeldpunten)
            {
                string metingen = m.LengteMetingen.Count == 0 ? "" : string.Join(", ", m.LengteMetingen.Select(x => x.ToString("0", NL)));
                sb.AppendLine($"<tr><td class=\"getal\">{m.MeldernNummer}</td><td class=\"getal{(m.LengteCm > 0 ? "" : " onbekend")}\">{Cm(m.LengteCm)}</td><td>{E(Bron(m))}</td><td class=\"klein\">{metingen}</td></tr>");
            }
            sb.AppendLine($"<tr><th class=\"getal\">Som</th><th class=\"getal\">{Cm(som)}</th><th colspan=\"2\">{(volledig ? "alle secties bekend" : "niet alle secties bekend")}{(b.LengteCm > 0 ? $"; ingevulde bloklengte {Cm(b.LengteCm)}" : "")}</th></tr>");
            sb.AppendLine("</table></div>");
        }

        var onbekend = lijst.SelectMany(b => b.Bezetmeldpunten.Where(m => m.LengteCm <= 0).Select(m => (b.Nummer, m.MeldernNummer))).ToList();
        sb.AppendLine("<div class=\"blok\"><h2>Secties zonder lengte</h2>");
        sb.AppendLine(onbekend.Count == 0 ? "<p>Alle secties hebben een lengte.</p>"
            : $"<p>{string.Join(", ", onbekend.Select(x => $"melder {x.MeldernNummer} (blok {x.Nummer})"))}</p><p class=\"klein\">Deze kunnen gemeten worden met <i>Sectielengtes meten...</i> in het kijkscherm, of ingevuld in de blokeigenschappen.</p>");
        sb.AppendLine("</div>");
        sb.AppendLine("<p class=\"klein\">Gemeten = lengte uit snelheid × tijd met een geijkte loc op constante snelheid (na 3 metingen die minder dan 15% verschillen). " +
                      "Een sectie die bij twee blokken hoort, staat bij beide blokken.</p>");
        sb.AppendLine("</body></html>");
        return sb.ToString();
    }
}
