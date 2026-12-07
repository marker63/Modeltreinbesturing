using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

// =====================================================================================================================
//  MEETRIT VOOR SECTIELENGTES - ROUTEKEUZE (BUG #505, Marco 7-12 16:37: "om de sectielengtes te meten de loc op 1 vaste snelheid in 1 richting laten
//  doorrijden tot je alle secties van het (deel)traject hebt gemeten")
//
//  WAT: kiest bij een meetrit steeds het volgende blok. De loc keert nooit: alleen overgangen waarvan de vastgelegde rijrichting (BlokRelatie.
//  RijrichtingVooruit, #49) gelijk is aan de rijrichting van de meetrit, nooit terug naar het blok waar hij vandaan komt, geen Keer-relatie en geen
//  blok waar hij daarna niet verder kan (doodlopend). Voorkeur: de weg (3 blokken vooruit) met de meeste secties die nog niet gemeten zijn; bij
//  gelijkspel het blok dat het minst vaak bezocht is. Klaar = elke sectie van elk bereikbaar blok heeft een lengte (of al zoveel metingen dat er
//  niets meer bij komt).
//  WAAROM: bij gewoon automatisch rijden stopt de loc in elk blok en remt hij af, dus kan alleen een deel van de secties op constante snelheid
//  gemeten worden (#469). Een meetrit rijdt op één vaste stap door.
//  Apart van het rijvenster (geen WPF), zodat het in Tools/CompileCheck getest kan worden.
// =====================================================================================================================
public sealed class MeetritPlanner505
{
    private readonly BlokBeheerder _bb;
    private readonly Func<Blok?, Blok, Blok, bool> _mag;

    /// <summary>De rijrichting (software) van de meetrit; verandert nooit.</summary>
    public bool RijdtVooruit { get; }

    /// <summary>Hoe vaak elk blok tijdens deze meetrit is ingereden (voor een eerlijke verdeling bij gelijkspel).</summary>
    public Dictionary<Blok, int> Bezoeken { get; } = new();

    /// <param name="mag">Extra controle per stap (vorig, huidig, kandidaat): bijv. fysiek haalbaar, niet geblokkeerd, geen wissel die anders moet
    /// staan dan op de weg vorig -> huidig. Wordt alleen voor de echte keuze gebruikt, niet voor 'bereikbaar'.</param>
    public MeetritPlanner505(BlokBeheerder bb, bool rijdtVooruit, Func<Blok?, Blok, Blok, bool>? mag = null)
    {
        _bb = bb;
        RijdtVooruit = rijdtVooruit;
        _mag = mag ?? ((_, _, _) => true);
    }

    /// <summary>De blokken waar de loc vanuit 'huidig' heen kan zonder te keren (alleen het blokkenschema, zonder de extra controle).</summary>
    public List<Blok> Uitgangen(Blok? vorig, Blok huidig) =>
        _bb.Relaties
            .Where(r => r.Van == huidig && r.Naar != huidig && r.Naar != vorig && !r.Keer)
            .Where(r => r.RijrichtingVooruit is not bool v || v == RijdtVooruit)
            .Select(r => r.Naar).Distinct().ToList();

    /// <summary>Uitgangen die ook niet doodlopen: vanuit de kandidaat moet de loc in dezelfde richting weer verder kunnen.</summary>
    private List<Blok> DoorgaandeUitgangen(Blok? vorig, Blok huidig) =>
        Uitgangen(vorig, huidig).Where(b => Uitgangen(huidig, b).Count > 0).ToList();

    /// <summary>Alle blokken die de loc vanuit 'start' in deze rijrichting kan bereiken (het "(deel)traject" van de meetrit).</summary>
    public HashSet<Blok> Bereikbaar(Blok start)
    {
        var gezien = new HashSet<(Blok?, Blok)>();
        var blokken = new HashSet<Blok> { start };
        var rij = new Queue<(Blok?, Blok)>();
        rij.Enqueue((null, start));
        while (rij.Count > 0)
        {
            var (vorig, huidig) = rij.Dequeue();
            if (!gezien.Add((vorig, huidig))) continue;
            foreach (var b in DoorgaandeUitgangen(vorig, huidig))
            {
                blokken.Add(b);
                rij.Enqueue((huidig, b));
            }
        }
        return blokken;
    }

    /// <summary>Een sectie is klaar als hij een lengte heeft, of als er al het maximum aan metingen is (die liepen dan te ver uiteen; meer rijden helpt niet).</summary>
    public static bool SectieKlaar(Bezetmeldpunt m) => m.MeldernNummer <= 0 || m.LengteCm > 0 || m.LengteMetingen.Count >= SectielengteLeerder.MaxMetingen;

    /// <summary>Aantal secties van dit blok die nog gemeten moeten worden.</summary>
    public static int Tekort(Blok b) => b.Bezetmeldpunten.Count(m => !SectieKlaar(m));

    /// <summary>True als elke sectie van elk bereikbaar blok klaar is.</summary>
    public bool AllesGemeten(Blok start) => Bereikbaar(start).All(b => Tekort(b) == 0);

    /// <summary>Kiest het volgende blok vanuit 'huidig' (de loc kwam uit 'vorig'). Null = er is geen blok waar hij heen kan zonder te keren.</summary>
    public Blok? KiesVolgend(Blok? vorig, Blok huidig)
    {
        var kandidaten = DoorgaandeUitgangen(vorig, huidig).Where(b => _mag(vorig, huidig, b)).ToList();
        if (kandidaten.Count == 0) return null;
        return kandidaten
            .OrderByDescending(b => Waarde(huidig, b, 3, new HashSet<Blok>()))
            .ThenBy(b => Bezoeken.TryGetValue(b, out var n) ? n : 0)
            .ThenBy(b => b.Nummer)
            .First();
    }

    /// <summary>Hoeveel ongemeten secties er (hoogstens 'diepte' blokken vooruit) op de beste weg via 'naar' liggen. Elk blok telt één keer.</summary>
    private double Waarde(Blok van, Blok naar, int diepte, HashSet<Blok> al)
    {
        int eigen = al.Add(naar) ? Tekort(naar) : 0;
        double beste = 0;
        if (diepte > 1)
            foreach (var b in DoorgaandeUitgangen(van, naar))
                beste = Math.Max(beste, Waarde(naar, b, diepte - 1, new HashSet<Blok>(al)));
        return eigen + 0.5 * beste;   // dichtbij telt zwaarder dan ver weg
    }

    /// <summary>Onthoudt dat de loc dit blok is ingereden.</summary>
    public void Bezocht(Blok b) => Bezoeken[b] = (Bezoeken.TryGetValue(b, out var n) ? n : 0) + 1;
}
