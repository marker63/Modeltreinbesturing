using Baanverkenner.Kern.Aanpassingen;
namespace Aanpassing666Fout;
/// <summary>Testaanpassing: slaat de eerstvolgende taak over (om VoorTaak te testen) en geeft daarna bij elke taak een fout.</summary>
public sealed class Fout : IAanpassing
{
    public string Naam => "fout-proef";
    public string Omschrijving => "slaat één taak over en geeft daarna met opzet fouten";
    public TaakBesluit VoorTaak(AanpassingContext ctx, string taak)
    {
        if (!ctx.Geheugen.ContainsKey("overgeslagen")) { ctx.Geheugen["overgeslagen"] = taak; return TaakBesluit.Overslaan; }
        return TaakBesluit.Doorgaan;
    }
    public void NaTaak(AanpassingContext ctx, string taak, bool gelukt, bool nieuwFeit) => throw new InvalidOperationException("met opzet");
}
