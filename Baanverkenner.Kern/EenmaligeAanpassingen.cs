namespace Baanverkenner.Kern;

/// <summary>BUG #239 (Marco 18-10 15:01: "waarom heb je er niet zelf even een omzetting voor 6 ingezet die 1 malig werd uitgevoerd, en bij een volgende versie er weer uithalen"):
/// instellingen die Claude op grond van de logs en Marco's waarnemingen één keer zelf aanpast, zodat Marco ze niet hoeft in te vullen. Elke aanpassing heeft een vaste sleutel en
/// wordt per instellingenbestand maar één keer uitgevoerd (de sleutel komt in <see cref="VerkenInstellingen.UitgevoerdeAanpassingen"/>). Draait Marco een aanpassing daarna zelf
/// terug in het scherm, dan blijft dat zo. Niet hard gecodeerd in de logica: het zijn gewone instellingen die in het scherm te zien en te wijzigen zijn. Een aanpassing die niet
/// meer nodig is (alle instellingenbestanden hebben hem gehad) mag in een volgende versie uit de lijst.</summary>
public static class EenmaligeAanpassingen
{
    private record Aanpassing(string Sleutel, string Uitleg, Func<VerkenInstellingen, bool> Voer);

    private static readonly List<Aanpassing> Lijst = new()
    {
        // Marco 18-10 14:06: op de baan stond wissel 6 rechtdoor terwijl Dinamo 'afbuigend' stuurde en terugmeldde (hardwarelog 13:45:23); #237: alle andere meldingen kloppen.
        new("239-wissel6-omgekeerd", "Wissel 6 staat nu bij 'Omgekeerd aangesloten' (op de baan gezien op 18-10: Dinamo 'afbuigend' = baan rechtdoor).", ins =>
        {
            var set = ins.OmgekeerdeWissels();
            if (set.Contains(6)) return false;
            set.Add(6);
            ins.OmgekeerdAangesloten = string.Join(", ", set.OrderBy(a => a));
            return true;
        }),
        // BUG #418 (Marco 14-11 11:52/12:08): "wissel 9 moet afbuigend staan als je via 5/6 afbuigend van 14 naar 24 rijdt via 129". De verkenner zag op 14-11
        // juist Dinamo 'afbuigend' = 129 <-> 4 (kortsluitproeven 10:39 en 11:14) en Dinamo 'rechtdoor' = 129 <-> kruiswissel. Dus net als wissel 6 omgekeerd aangesloten.
        new("418-wissel9-omgekeerd", "Wissel 9 staat nu bij 'Omgekeerd aangesloten' (Marco 14-11: op de baan afbuigend = naar de kruiswissel; de Dinamo noemt dat rechtdoor).", ins =>
        {
            var set = ins.OmgekeerdeWissels();
            if (set.Contains(9)) return false;
            set.Add(9);
            ins.OmgekeerdAangesloten = string.Join(", ", set.OrderBy(a => a));
            return true;
        }),
        // Marco 20-10 18:23/18:32: wissel 5 en 6 zijn een overloopset en staan op de baan altijd hetzelfde (beide rechtdoor of beide afbuigend).
        new("259-overloop-5-6", "Wissel 5 en 6 staan nu bij 'Gekoppelde wissels' (5+6, overloopset): wissel 6 schakelt automatisch mee met wissel 5, op de baan altijd dezelfde stand.", ins =>
        {
            if (ins.GekoppeldeParen().Any(p => p.Meester == 5 || p.Volger == 5 || p.Meester == 6 || p.Volger == 6)) return false;
            ins.GekoppeldeWissels = string.Join(", ", ins.GekoppeldeParen().Select(p => $"{p.Meester}+{p.Volger}").Append("5+6"));
            return true;
        }),
        // BUG #551 (Marco 15-12: "je zet steeds 1 wissel naar afbuigend en gaat dan heen en weer rijden; we hadden eerder bepaald dat alle wissels in 1 keer
        // naar de andere stand konden en als er dan geen verandering was dat je dan verder kon"): dat is module 2 (optie 7). Module 1 test bewust één
        // wisselmotor per rit. Module 2 wordt daarom de standaard; terug naar module 1 kan in het scherm (vinkje optie 7 uit).
        new("551-module2-standaard", "Werkwijze: Baanverkenner module 2 (optie 7) staat nu aan: alle nog niet gevonden wisseladressen worden in één keer omgezet; alleen als er dan iets verandert, wordt met halveren uitgezocht welk adres het was.", ins =>
        {
            if (ins.Module2) return false;
            ins.Module2 = true;
            ins.StapVoorStap = false;
            ins.Rondrit = false;
            return true;
        }),
        // BUG #622 (Marco 20-12: optie 6 "werkt zeer slecht ... dus weg ermee"): optie 6 bestaat niet meer; wie hem aan had staan, gaat terug naar module 2 (optie 7).
        new("622-optie6-weg", "Optie 6 (rondritten) is verwijderd. De verkenner gebruikt weer module 2 (optie 7).", ins =>
        {
            if (!ins.Rondrit) return false;
            ins.Rondrit = false;
            ins.Module2 = true;
            ins.StapVoorStap = false;
            return true;
        }),
    };

    /// <summary>Voert de nog niet uitgevoerde aanpassingen uit. Geeft de uitleg van wat er veranderd is (leeg = niets veranderd).</summary>
    public static List<string> PasToe(VerkenInstellingen ins)
    {
        var res = new List<string>();
        foreach (var a in Lijst)
        {
            if (ins.UitgevoerdeAanpassingen.Contains(a.Sleutel)) continue;
            if (a.Voer(ins)) res.Add(a.Uitleg);
            ins.UitgevoerdeAanpassingen.Add(a.Sleutel);
        }
        return res;
    }

    /// <summary>Zijn er aanpassingen die nog niet zijn uitgevoerd? (dan moet het instellingenbestand na <see cref="PasToe"/> bewaard worden)</summary>
    public static bool Open(VerkenInstellingen ins) => Lijst.Any(a => !ins.UitgevoerdeAanpassingen.Contains(a.Sleutel));
}
