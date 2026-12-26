using Baanverkenner.Kern;
using Baanverkenner.Kern.Aanpassingen;

namespace Aanpassing666;

/// <summary>
/// VOORBEELD-AANPASSING (BUG #666). Laat zien wat een aanpassing kan:
///  - bij het inladen een afstelwaarde veranderen (hier: een taak al na 2 keer zonder nieuw feit overslaan in plaats van 3);
///  - elke taak tellen en na elke 25 taken een korte samenvatting in het logboek zetten;
///  - kortsluitingen per melder tellen; komt er 3 keer een kortsluiting na dezelfde melder, dan een notitie in het logboek.
/// In de simulatie gebruikt om het inladen, vervangen en weghalen tijdens het rijden te testen.
/// </summary>
public sealed class Voorbeeld : IAanpassing
{
    public string Naam => "voorbeeld";
    public string Omschrijving => "lusdrempel 2, samenvatting per 25 taken, kortsluitingen per melder tellen";

    public void Start(AanpassingContext ctx) => ctx.Info(ctx.Opdracht("ZET LusDrempel 2"));

    public void NaTaak(AanpassingContext ctx, string taak, bool gelukt, bool nieuwFeit)
    {
        int n = ctx.Geheugen.TryGetValue("taken", out var t) ? int.Parse(t) + 1 : 1;
        ctx.Geheugen["taken"] = n.ToString();
        if (n % 25 == 0) ctx.Info($"{n} taken gezien; {ctx.Kennis.Melders.Count()} melders, {ctx.Kennis.Kortsluitingen} kortsluitingen, loc op {ctx.Kennis.LocMelder}.");
    }

    public void BijKortsluiting(AanpassingContext ctx, int melder, Richting richting)
    {
        string k = $"ks{melder}{richting}";
        int n = ctx.Geheugen.TryGetValue(k, out var t) ? int.Parse(t) + 1 : 1;
        ctx.Geheugen[k] = n.ToString();
        if (n == 3) ctx.Waarschuwing($"al 3 kortsluitingen na melder {melder} ({richting.Tekst()}).");
    }

    public void Stop(AanpassingContext ctx) => ctx.Info($"voorbeeld stopt na {ctx.Geheugen.GetValueOrDefault("taken", "0")} taken; {ctx.Opdracht("ZET LusDrempel 3")}");
}
