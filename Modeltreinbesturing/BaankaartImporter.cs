using Baanverkenner.Kern;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// BUG #56: laadt een door de Baanverkenner geleerde baankaart in het project: blokken (met hun
/// melders), blokrelaties en de rijrichting per relatie. Bedoeld voor een NIEUWE baan, maar
/// veilig op een bestaand project:
///  - bestaande blokken, melders, relaties en reeds vastgelegde rijrichtingen worden NOOIT
///    gewijzigd of overschreven; er wordt alleen toegevoegd wat ontbreekt;
///  - een melder die al in een ander blok van het project zit (overloop-melder zoals 24 bij
///    blok 3/4/7) wordt niet nog eens toegevoegd en maakt geen eigen blok;
///  - melders zonder bekend Dinamo-blok worden niet geïmporteerd (wel gemeld);
///  - alles is te herstellen met <see cref="Momentopname"/> (de aanroeper vraagt eerst bevestiging).
/// Conventie (BLOKKENSCHEMA.md / BUG #38): Blok.Nummer = Dinamo-blok.
/// Niet gedaan (bewust): wissels tekenen, dienstregeling/routes aanmaken - die vragen keuzes van de gebruiker.
/// </summary>
public class BaankaartImporter
{
    public class Resultaat
    {
        public List<Blok> NieuweBlokken { get; } = new();
        public List<(Blok Blok, int Melder)> ToegevoegdeMelders { get; } = new();
        public List<BlokRelatie> NieuweRelaties { get; } = new();
        public int IngevuldeRichtingen { get; set; }
        public List<BaanControleMelding> Meldingen { get; } = new();
        /// <summary>BUG #449: automatisch geleerde meldervolgordes die door de import gecorrigeerd zijn.</summary>
        public int GecorrigeerdeVolgordes { get; set; }
        public bool IsLeeg => NieuweBlokken.Count == 0 && ToegevoegdeMelders.Count == 0 && NieuweRelaties.Count == 0 && IngevuldeRichtingen == 0 && GecorrigeerdeVolgordes == 0;
    }

    /// <summary>true (standaard): voor elke gereden overgang ook de relatie in de gereden richting,
    /// dus een lijn met kopsporen kan heen én terug. false: alleen overgangen die de testloc
    /// "vooruit" reed, plus de weg terug uit een kopspoor.</summary>
    public bool BeideRichtingen { get; set; } = true;

    /// <summary>Wat nodig is om een import ongedaan te maken.</summary>
    public class Momentopname
    {
        private List<Blok> _blokken = new();
        private List<BlokRelatie> _relaties = new();
        private Dictionary<Blok, List<Bezetmeldpunt>> _meldpunten = new();
        private Dictionary<Blok, List<RichtingsBezetmelding>> _richtingsmeldingen = new();
        private Dictionary<BlokRelatie, bool?> _richting = new();

        public static Momentopname Maak(BlokBeheerder bb)
        {
            var m = new Momentopname { _blokken = bb.Blokken.ToList(), _relaties = bb.Relaties.ToList() };
            foreach (var b in bb.Blokken)
            {
                m._meldpunten[b] = b.Bezetmeldpunten.ToList();
                m._richtingsmeldingen[b] = b.RichtingsBezetmeldingen.ToList();
            }
            foreach (var r in bb.Relaties) m._richting[r] = r.RijrichtingVooruit;
            return m;
        }

        public void Herstel(BlokBeheerder bb)
        {
            bb.Blokken.Clear(); bb.Blokken.AddRange(_blokken);
            bb.Relaties.Clear(); bb.Relaties.AddRange(_relaties);
            foreach (var b in _blokken)
            {
                b.Bezetmeldpunten = _meldpunten[b].ToList();
                b.RichtingsBezetmeldingen = _richtingsmeldingen[b].ToList();
            }
            foreach (var r in _relaties) r.RijrichtingVooruit = _richting[r];
        }
    }

    public Resultaat Importeer(Baankaart kaart, BlokBeheerder bb)
    {
        var res = new Resultaat();

        if (!kaart.Voltooid)
            res.Meldingen.Add(new BaanControleMelding("Waarschuwing", "Deze baankaart komt van een NIET voltooide verkenning: alleen wat al gevonden is wordt geïmporteerd. Importeer later opnieuw na een voltooide verkenning (al toegevoegde onderdelen worden dan niet dubbel aangemaakt)."));

        // ---- melder -> Dinamo-blok ----
        var dinamoVanMelder = new Dictionary<int, int>();
        foreach (var m in kaart.Melders.OrderBy(m => m.Nummer))
        {
            if (m.DinamoBlok is int d && d > 0) dinamoVanMelder[m.Nummer] = d;
            else res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Melder {m.Nummer} heeft geen bekend Dinamo-blok (de verkenner kon het blok niet vaststellen) - niet geïmporteerd."));
        }

        // ---- welke melders zitten al in het project ----
        Dictionary<int, List<Blok>> ProjectBlokkenPerMelder()
        {
            var d = new Dictionary<int, List<Blok>>();
            foreach (var b in bb.Blokken)
                foreach (var p in b.Bezetmeldpunten)
                {
                    if (p.MeldernNummer <= 0) continue;
                    if (!d.TryGetValue(p.MeldernNummer, out var l)) d[p.MeldernNummer] = l = new List<Blok>();
                    if (!l.Contains(b)) l.Add(b);
                }
            return d;
        }
        var bestaand = ProjectBlokkenPerMelder();

        // ---- groepen per Dinamo-blok ----
        var groepen = dinamoVanMelder.GroupBy(kv => kv.Value).OrderBy(g => g.Key);
        // Een echt kopspoor (stootjuk) is een melder die in één richting doodloopt EN maar één buurmelder
        // heeft (alleen waar je vandaan kwam). Een melder die in één richting doodloopt maar in de andere
        // richting wel naar meerdere melders gaat (bijv. 17 en 28 bij de wissels) is GEEN kopspoor.
        int Buren(int melder) => kaart.Overgangen
            .Where(o => o.Van == melder || o.Naar == melder)
            .Select(o => o.Van == melder ? o.Naar : o.Van).Where(x => x != melder).Distinct().Count();
        var kopsporenMelders = kaart.Kopsporen.Select(k => k.Melder).Where(m => Buren(m) <= 1).ToHashSet();
        foreach (var k in kaart.Kopsporen.Where(k => Buren(k.Melder) > 1).Select(k => k.Melder).Distinct())
            res.Meldingen.Add(new BaanControleMelding("Info", $"Melder {k} liep in één richting dood maar heeft meerdere buurmelders - dus geen kopspoor (blok blijft Normaal)."));
        foreach (var g in groepen)
        {
            int nummer = g.Key;
            var melders = Volgorde(g.Select(kv => kv.Key).ToList(), kaart);
            var nieuw = melders.Where(m => !bestaand.ContainsKey(m)).ToList();
            var bezet = melders.Where(m => bestaand.ContainsKey(m)).ToList();
            var bestaandBlok = bb.Blokken.FirstOrDefault(b => b.Nummer == nummer);

            if (nieuw.Count == 0)
            {
                res.Meldingen.Add(new BaanControleMelding("Info", $"Dinamo-blok {nummer}: alle melders ({string.Join(", ", melders)}) zitten al in het project (blok {string.Join("/", bezet.SelectMany(m => bestaand[m]).Distinct().Select(b => b.Nummer))}) - niets aangemaakt."));
                continue;
            }

            if (bestaandBlok is null)
            {
                bool kop = melders.Any(kopsporenMelders.Contains);
                var blok = new Blok { Nummer = nummer, Type = kop ? BlokType.Kopspoor : BlokType.Normaal };
                foreach (var m in nieuw)
                {
                    bool stop = kop && m == nieuw[^1] && kopsporenMelders.Contains(m);
                    blok.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = m, Rol = stop ? BezetmeldpuntRol.Stopsectie : BezetmeldpuntRol.Voorblok });
                    res.ToegevoegdeMelders.Add((blok, m));
                }
                bb.Blokken.Add(blok);
                res.NieuweBlokken.Add(blok);
                if (bezet.Count > 0)
                    res.Meldingen.Add(new BaanControleMelding("Info", $"Blok {nummer} aangemaakt met melders {string.Join(", ", nieuw)}. Melder(s) {string.Join(", ", bezet)} horen ook bij Dinamo-blok {nummer}, maar zitten al in een ander blok van het project (overloop) - daar gelaten."));
                else
                    res.Meldingen.Add(new BaanControleMelding("Info", $"Blok {nummer} aangemaakt ({(kop ? "kopspoor, " : "")}melders {string.Join(", ", nieuw)})."));
            }
            else
            {
                // BUG #401 (Marco 11-11 08:43, rit van 3 naar 4 bleef staan): melder 8 werd zo aan Marco's bestaande blok 4 (24-16-15) toegevoegd, als laatste
                // melder. De loc stopte daardoor óp melder 8, waar wissel 14 ligt (kaart: "kortsluiting na melder 8 bij wissel 14 afbuigend"), en de wisselstraat
                // 4 -> 3 zette wissel 14 om onder de loc. Een melder waar volgens de kaart een wissel direct achter ligt, wordt daarom niet aan een BESTAAND blok
                // toegevoegd (wel gemeld): Marco's eigen indeling blijft leidend.
                var wisselMelders = nieuw.Where(m => kaart.Wissels.Any(w => w.Waarnemingen.Any(x => x.Soort == WaarnemingSoort.KortsluitingBijOmzetten && x.NaMelder == m))).ToList();
                foreach (var m in wisselMelders)
                    res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Melder {m} hoort bij Dinamo-blok {nummer}, maar direct achter die melder ligt een wissel (adres {string.Join(", ", kaart.Wissels.Where(w => w.Waarnemingen.Any(x => x.Soort == WaarnemingSoort.KortsluitingBijOmzetten && x.NaMelder == m)).Select(w => w.Adres))}). Niet aan het bestaande blok {nummer} toegevoegd: een loc die daar stopt, staat op de wissel. Voeg hem zelf toe als dat toch de bedoeling is."));
                nieuw = nieuw.Except(wisselMelders).ToList();
                foreach (var m in nieuw)
                {
                    bestaandBlok.Bezetmeldpunten.Add(new Bezetmeldpunt { MeldernNummer = m, Rol = BezetmeldpuntRol.Voorblok });
                    res.ToegevoegdeMelders.Add((bestaandBlok, m));
                }
                if (nieuw.Count > 0) res.Meldingen.Add(new BaanControleMelding("Info", $"Bestaand blok {nummer}: melder(s) {string.Join(", ", nieuw)} toegevoegd (stond(en) er nog niet in)."));
            }
            bestaand = ProjectBlokkenPerMelder();
        }

        // ---- relaties uit de gereden overgangen ----
        Blok? EenduidigBlok(int melder)
            => bestaand.TryGetValue(melder, out var l) && l.Count == 1 ? l[0] : null;

        var gemeldOnduidelijk = new HashSet<(int, int)>();
        foreach (var o in kaart.Overgangen.OrderBy(o => o.Van).ThenBy(o => o.Naar))
        {
            if (!bestaand.ContainsKey(o.Van) || !bestaand.ContainsKey(o.Naar)) continue; // melder zonder blok: al gemeld
            var a = EenduidigBlok(o.Van);
            var b = EenduidigBlok(o.Naar);
            if (a is null || b is null)
            {
                if (bestaand[o.Van].Intersect(bestaand[o.Naar]).Any()) continue; // binnen hetzelfde blok
                if (gemeldOnduidelijk.Add((o.Van, o.Naar)))
                    res.Meldingen.Add(new BaanControleMelding("Info", $"Overgang melder {o.Van} -> {o.Naar} ({o.Richting.Tekst()}) hoort bij een melder die in meerdere blokken zit (overloop) - relatie niet automatisch aangemaakt; leg die zelf vast (Relaties beheren)."));
                continue;
            }
            if (a == b) continue;
            bool mag = BeideRichtingen || o.Richting == Richting.Vooruit || a.Type == BlokType.Kopspoor;
            if (!mag) continue;
            if (bb.Relaties.Any(r => r.Van == a && r.Naar == b)) continue;
            var rel = bb.LegRelatieVast(a, b);
            if (rel is null) continue;
            res.NieuweRelaties.Add(rel);
            if (o.AantalKeer < 2)
                res.Meldingen.Add(new BaanControleMelding("Info", $"Relatie {a.Nummer} -> {b.Nummer} is maar {o.AantalKeer}x gezien tijdens de verkenning - controleer of die klopt."));
        }

        // ---- meldervolgorde per binnenkomende relatie (RichtingsBezetmelding) ----
        foreach (var blok in res.NieuweBlokken)
        {
            if (blok.Bezetmeldpunten.Count < 2) continue;
            var meldersVanBlok = blok.Bezetmeldpunten.Select(p => p.MeldernNummer).ToList();
            foreach (var rel in bb.Relaties.Where(r => r.Naar == blok))
            {
                var vanMelders = rel.Van.Bezetmeldpunten.Select(p => p.MeldernNummer).ToHashSet();
                int? ingang = null;
                foreach (var o in kaart.Overgangen)
                {
                    if (vanMelders.Contains(o.Van) && meldersVanBlok.Contains(o.Naar)) { ingang = o.Naar; break; }
                    if (vanMelders.Contains(o.Naar) && meldersVanBlok.Contains(o.Van)) { ingang = o.Van; break; }
                }
                if (ingang is null) continue;
                var volgorde = VanafIngang(meldersVanBlok, ingang.Value, kaart);
                if (volgorde.Count != meldersVanBlok.Count) continue; // onvolledig: laat de standaardvolgorde gelden
                if (blok.RichtingsBezetmeldingen.Any(x => x.VanBlok == rel.Van)) continue;
                blok.RichtingsBezetmeldingen.Add(new RichtingsBezetmelding { VanBlok = rel.Van, MeldernNummers = volgorde });
            }
        }

        // ---- BUG #449: een automatisch geleerde volgorde "van een blok naar zichzelf" is onzin (in het project van Marco: blok 4 van blok 4: 15) ----
        foreach (var blok in bb.Blokken)
            foreach (var rb in blok.RichtingsBezetmeldingen.Where(r => r.VanBlok == blok && r.AutomatischGeleerd).ToList())
            {
                blok.RichtingsBezetmeldingen.Remove(rb);
                res.GecorrigeerdeVolgordes++;
                res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Blok {blok.Nummer}: de automatisch geleerde volgorde 'van blok {blok.Nummer} (zichzelf)': {string.Join("-", rb.MeldernNummers)} is weggehaald (BUG #449)."));
            }

        // ---- BUG #449: relaties in het project die de verkenning nooit gereden heeft, en 'keren' op een relatie waar de loc gewoon doorreed ----
        foreach (var rel in bb.Relaties)
        {
            var vanM = rel.Van.Bezetmeldpunten.Select(p => p.MeldernNummer).ToHashSet();
            var naarM = rel.Naar.Bezetmeldpunten.Select(p => p.MeldernNummer).ToHashSet();
            bool gezien = kaart.Overgangen.Any(o => (vanM.Contains(o.Van) && naarM.Contains(o.Naar) && !vanM.Contains(o.Naar)) || (vanM.Contains(o.Naar) && naarM.Contains(o.Van) && !vanM.Contains(o.Van)));
            bool kaartDekt = vanM.Concat(naarM).All(m => kaart.Melders.Any(k => k.Nummer == m));
            if (!gezien && kaartDekt && kaart.Voltooid)
                res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Relatie {rel.Van.Nummer} -> {rel.Naar.Nummer}: de (voltooide) verkenning heeft nooit een melder van blok {rel.Van.Nummer} direct gevolgd door een melder van blok {rel.Naar.Nummer} gezien. Bestaat deze verbinding wel? Een rit over deze relatie wacht anders op een aankomst die niet komt (BUG #449)."));
        }
        foreach (var rel in bb.Relaties.Where(r => r.Keer && r.Naar.Type != BlokType.Kopspoor))
        {
            var naar = rel.Naar.Bezetmeldpunten.Select(p => p.MeldernNummer).ToHashSet();
            var verder = bb.Relaties.Where(r => r.Van == rel.Naar && r.Naar != rel.Van).Select(r => r.Naar.Nummer).ToList();
            if (verder.Count > 0)
                res.Meldingen.Add(new BaanControleMelding("Info", $"Relatie {rel.Van.Nummer} -> {rel.Naar.Nummer} staat op 'keren', maar vanuit blok {rel.Naar.Nummer} kan de trein verder naar blok {string.Join("/", verder)} (geen kopspoor). Klopt 'keren' hier? (BUG #449)"));
        }

        // ---- BUG #449: bestaande meldervolgordes die met een gedeelde melder beginnen ----
        // WAT: een volgorde "van blok A naar blok B" waarvan de eerste melder (het aankomstsignaal) ook bij blok A hoort, kan de aankomst in B
        // niet laten zien: die melder is al bezet als de trein nog in A staat. Volgens de baankaart komt de trein dan via een andere melder binnen.
        // Een automatisch geleerde volgorde wordt vervangen door die van de kaart; een volgorde die de gebruiker zelf heeft ingevoerd blijft staan
        // en wordt alleen gemeld. WAAROM (Marco 29-11 18:58, rit 18:53 blok 4 -> 3): de volgorde [24] (24 hoort ook bij blok 4) gaf geen aankomst;
        // de loc reed via 16 -> 5 blok 3 binnen en heel blok 3 door tot 21 (noodstop).
        foreach (var blok in bb.Blokken)
        {
            var meldersVanBlok = blok.Bezetmeldpunten.Select(p => p.MeldernNummer).ToList();
            foreach (var rb in blok.RichtingsBezetmeldingen.ToList())
            {
                if (rb.VanBlok is null || rb.MeldernNummers.Count == 0) continue;
                var vanMelders = rb.VanBlok.Bezetmeldpunten.Select(p => p.MeldernNummer).ToHashSet();
                if (!vanMelders.Contains(rb.MeldernNummers[0])) continue;
                var ingangen = kaart.Overgangen
                    .SelectMany(o => new[] { (Van: o.Van, Naar: o.Naar), (Van: o.Naar, Naar: o.Van) })
                    .Where(o => vanMelders.Contains(o.Van) && meldersVanBlok.Contains(o.Naar) && !vanMelders.Contains(o.Naar))
                    .Select(o => o.Naar).Distinct().OrderBy(x => x).ToList();
                string waar = ingangen.Count > 0 ? $"volgens de baankaart komt de trein binnen via melder {string.Join(" of ", ingangen)}" : "de baankaart kent geen andere ingang";
                if (rb.AutomatischGeleerd && ingangen.Count == 1 && VanafIngang(meldersVanBlok, ingangen[0], kaart) is { } nieuw && nieuw.Count == meldersVanBlok.Count)
                {
                    res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Blok {blok.Nummer}, van blok {rb.VanBlok.Nummer}: de automatisch geleerde volgorde {string.Join("-", rb.MeldernNummers)} begint met melder {rb.MeldernNummers[0]}, die ook bij blok {rb.VanBlok.Nummer} hoort; {waar}. Vervangen door {string.Join("-", nieuw)} (BUG #449, nog niet getest op de baan)."));
                    // een nieuw object (niet het bestaande aanpassen), zodat 'terugdraaien' (Momentopname) de oude volgorde terugzet
                    int i449 = blok.RichtingsBezetmeldingen.IndexOf(rb);
                    blok.RichtingsBezetmeldingen[i449] = new RichtingsBezetmelding { VanBlok = rb.VanBlok, MeldernNummers = nieuw, AutomatischGeleerd = true, MagOmlopen = rb.MagOmlopen, AlternatieveStopplaats = rb.AlternatieveStopplaats };
                    res.GecorrigeerdeVolgordes++;
                }
                else
                    res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Blok {blok.Nummer}, van blok {rb.VanBlok.Nummer}: de volgorde {string.Join("-", rb.MeldernNummers)} begint met melder {rb.MeldernNummers[0]}, die ook bij blok {rb.VanBlok.Nummer} hoort, dus de aankomst is daaraan niet te zien; {waar}. Pas dit aan in Onderhouden blokken (BUG #449). Tijdens een rit telt een melder van blok {blok.Nummer} nu ook als aankomst."));
            }
        }

        // ---- rijrichting per relatie (zelfde regels als BUG #53: alleen leeg invullen) ----
        var richting = new RijrichtingImporter().Bepaal(kaart, bb);
        foreach (var v in richting.Invullen) v.Relatie.RijrichtingVooruit = v.Vooruit;
        res.IngevuldeRichtingen = richting.Invullen.Count;
        // De per-relatie "Info"-regels van de richting-importer zijn hier overbodig; waarschuwingen blijven.
        res.Meldingen.AddRange(richting.Meldingen.Where(m => m.Ernst != "Info" || m.Omschrijving.Contains("omgedraaid") || m.Omschrijving.Contains("ondubbelzinnig")));

        // ---- wissels: niet getekend, wel gemeld ----
        foreach (var w in kaart.Wissels.OrderBy(w => w.Adres))
            res.Meldingen.Add(new BaanControleMelding("Info", $"Wisseladres {w.Adres} heeft bij de verkenning een andere route gegeven. Als er nog geen wissel met dit adres op het baanontwerp staat, wordt er na bevestigen een losse wissel onderaan gezet (stand en wisselstraat leg jij zelf vast)."));

        res.Meldingen.Add(new BaanControleMelding("Info", "Na bevestigen krijgt elk nieuw blok een automatische route (zonder vertrektijd); bestaande routes en dienstregeling blijven ongewijzigd. Seinen en stootblokken van nieuwe blokken worden door het hoofdscherm erbij gezet."));
        return res;
    }

    /// <summary>Melders van één Dinamo-blok in rijvolgorde (voorwaartse overgangen binnen de groep).</summary>
    internal static List<int> Volgorde(List<int> melders, Baankaart kaart)
    {
        if (melders.Count <= 1) return melders.OrderBy(m => m).ToList();
        var set = melders.ToHashSet();
        var volgende = melders.ToDictionary(m => m, _ => new List<int>());
        var heeftVoorganger = new HashSet<int>();
        foreach (var o in kaart.Overgangen)
        {
            if (!set.Contains(o.Van) || !set.Contains(o.Naar)) continue;
            int van = o.Richting == Richting.Vooruit ? o.Van : o.Naar;
            int naar = o.Richting == Richting.Vooruit ? o.Naar : o.Van;
            if (!volgende[van].Contains(naar)) { volgende[van].Add(naar); heeftVoorganger.Add(naar); }
        }
        var res = new List<int>();
        var bezocht = new HashSet<int>();
        void Loop(int start)
        {
            var m = start;
            while (bezocht.Add(m))
            {
                res.Add(m);
                var n = volgende[m].Where(x => !bezocht.Contains(x)).OrderBy(x => x).Cast<int?>().FirstOrDefault();
                if (n is null) break;
                m = n.Value;
            }
        }
        foreach (var start in melders.Where(m => !heeftVoorganger.Contains(m)).OrderBy(m => m)) Loop(start);
        foreach (var rest in melders.OrderBy(m => m)) if (!bezocht.Contains(rest)) Loop(rest);
        return res;
    }

    /// <summary>Melders van een blok in de volgorde waarin je ze tegenkomt als je bij <paramref name="ingang"/> binnenkomt.</summary>
    internal static List<int> VanafIngang(List<int> melders, int ingang, Baankaart kaart)
    {
        var set = melders.ToHashSet();
        var buren = melders.ToDictionary(m => m, _ => new List<int>());
        foreach (var o in kaart.Overgangen)
        {
            if (!set.Contains(o.Van) || !set.Contains(o.Naar)) continue;
            if (!buren[o.Van].Contains(o.Naar)) buren[o.Van].Add(o.Naar);
            if (!buren[o.Naar].Contains(o.Van)) buren[o.Naar].Add(o.Van);
        }
        var res = new List<int> { ingang };
        var m2 = ingang;
        while (true)
        {
            var n = buren[m2].Where(x => !res.Contains(x)).OrderBy(x => x).Cast<int?>().FirstOrDefault();
            if (n is null) break;
            res.Add(n.Value);
            m2 = n.Value;
        }
        return res;
    }
}
