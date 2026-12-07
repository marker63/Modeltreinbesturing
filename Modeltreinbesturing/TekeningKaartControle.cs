using System.Windows;
using Baanverkenner.Kern;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// WAT (BUG #485): controleert de tekening van de baan (lijnen en wissels in het baanontwerp) op dingen die bij het rijden misgaan:
/// losse lijnuiteinden, wisselpoten die nergens aan vastzitten, dubbele wisseladressen, en - als er een baankaart van de Baanverkenner
/// is - of de weg tussen twee blokken in de tekening over dezelfde wissels loopt als op de echte baan.
/// WAAROM (Marco 2-12 08:51, spookmelding blok 2): in de tekening kwamen de lijn van blok 3 en die van blok 4 los samen, zonder wissel.
/// Het programma vond voor 3 -> 4 dus "wissels []" en zette wissel 2 niet om; die stond nog naar de overloop en de loc reed blok 2 in.
/// Puur signalerend: er wordt niets aangepast. De baankaart is geleerde kennis (zelflerend, niets vast ingesteld).
/// </summary>
public static class TekeningKaartControle
{
    /// <summary>Maximale afstand (px) waarop een los uiteinde "vlakbij" een ankerpunt heet. Een rastervak is 16 px.</summary>
    private const double Vlakbij = 24;

    public static List<BaanControleMelding> Controleer(BlokBeheerder bb, BaanOntwerpBeheerder ontwerp, Baankaart? kaart, IReadOnlyList<Wisselstraat>? wisselstraten = null)
    {
        var m = new List<BaanControleMelding>();
        var lijnen = ontwerp.Symbolen.OfType<Lijn>().ToList();
        var wissels = ontwerp.Symbolen.OfType<Wissel>().ToList();
        var kruizen = ontwerp.Symbolen.OfType<Kruiswissel>().ToList();
        string[] pootNaam = { "instroom", "rechtdoor", "afbuigend" };

        // 1. Twee wissels met hetzelfde adres: het programma weet dan niet welke getekende wissel de echte is.
        foreach (var g in wissels.Where(w => w.Adres > 0).GroupBy(w => w.Adres).Where(g => g.Count() > 1))
            m.Add(new BaanControleMelding("Waarschuwing", $"Tekening: wisseladres {g.Key} staat {g.Count()} keer getekend. Geef elke wissel zijn eigen adres (Shift+dubbelklik op de wissel)."));

        // 1b. BUG #498: seinen met een adres dat ook een wissel of kruiswisselmotor is (of 0): elke seinwissel zet dan die wissel om.
        foreach (var sein in ontwerp.Symbolen.OfType<Sein>())
        {
            var w = wissels.FirstOrDefault(x => sein.Adres > 0 && x.Adres == sein.Adres);   // adres 0 = geen sein op de baan, wordt niet gestuurd
            var k = ontwerp.Symbolen.OfType<Kruiswissel>().FirstOrDefault(x => sein.Adres > 0 && (x.Adres == sein.Adres || x.Adres2 == sein.Adres));
            if (w != null || k != null)
                m.Add(new BaanControleMelding("Waarschuwing", $"Sein bij blok {sein.GekoppeldBlok?.Nummer.ToString() ?? "?"} heeft adres {sein.Adres}: dat is op de Dinamo dezelfde uitgang als " +
                    (w != null ? $"wissel {w.Adres}" : $"kruiswissel {k!.Adres}/{k.Adres2}") + ". Elke keer dat het sein van kleur wisselt, gaat die wissel om. Het programma stuurt zo'n sein niet meer (BUG #498); geef het een eigen vrij adres."));
        }

        // 2. Wisselpoten zonder lijn: over die poot kan het programma nooit een weg vinden. Een lijnpunt dat precies op de poot ligt telt
        //    sinds BUG #486 ook als verbonden (ook als het niet vastgeklikt is).
        var opCoordinaat = BaanOntwerpBeheerder.WisselsOpCoordinaat(ontwerp.Symbolen);
        foreach (var w in wissels)
        {
            var poten = BaanOntwerpBeheerder.WisselAnkerpunten(w).ToList();
            for (int i = 0; i < poten.Count; i++)
            {
                bool vast = lijnen.Any(l => Enumerable.Range(0, Math.Min(l.Punten.Count, l.PuntWisselAnkers.Count))
                    .Any(j => (l.PuntWisselAnkers[j] == w || (opCoordinaat.TryGetValue((l, j), out var c) && c == w)) && (l.Punten[j] - poten[i]).Length < 1));
                if (vast) continue;
                var los = LosseUiteinden(ontwerp).Where(u => (u.Punt - poten[i]).Length < Vlakbij).OrderBy(u => (u.Punt - poten[i]).Length).FirstOrDefault();
                m.Add(new BaanControleMelding("Waarschuwing", $"Tekening: wissel {w.Adres}, de {pootNaam[i]}-poot zit nergens aan vast" +
                    (los.Lijn is not null ? $" (lijn {los.Lijn.Volgnummer} eindigt er {(los.Punt - poten[i]).Length:0} px naast: sleep dat uiteinde op de poot)." : ".") +
                    " Over deze poot vindt het programma geen weg, dus de wissel wordt daar niet voor omgezet."));
            }
        }

        // 3. Losse lijnuiteinden (niet bij een wisselpoot; die staan hierboven al).
        foreach (var u in LosseUiteinden(ontwerp))
        {
            bool bijPoot = wissels.Any(w => BaanOntwerpBeheerder.WisselAnkerpunten(w).Any(p => (p - u.Punt).Length < Vlakbij));
            if (bijPoot) continue;
            m.Add(new BaanControleMelding("Info", $"Tekening: lijn {u.Lijn.Volgnummer} heeft een los uiteinde bij ({u.Punt.X:0},{u.Punt.Y:0}). Hoort dat daar aan een blok, wissel of andere lijn vast?"));
        }

        if (kaart is null) return m;

        // 4. Omgekeerd bedraad: volgens de verkenning wel/niet omgekeerd aangesloten, in de tekening anders.
        var bekendeAdressen = kaart.Wissels.Select(w => w.Adres).ToHashSet();
        foreach (var w in wissels.Where(w => bekendeAdressen.Contains(w.Adres)))
        {
            bool kaartOmgekeerd = kaart.OmgekeerdeWissels.Contains(w.Adres);
            if (kaartOmgekeerd != w.OmgekeerdePolariteit)
                m.Add(new BaanControleMelding("Waarschuwing", $"Tekening: wissel {w.Adres} staat op omgekeerd bedraad = {(w.OmgekeerdePolariteit ? "ja" : "nee")}, maar volgens de verkenning is hij {(kaartOmgekeerd ? "WEL" : "NIET")} omgekeerd aangesloten. " +
                    "Dan gaat het Dinamo-commando de verkeerde kant op. Klopt het symbool niet, draai of spiegel de wissel dan (rechtsklik / Shift+rechtsklik) in plaats van 'omgekeerd' te veranderen."));
        }

        // 5. Overloopsets (twee wissels die op de baan altijd samen omgaan): in de tekening ook gekoppeld?
        var paren = WisselstraatImporter.Overloopsets(kaart);
        foreach (var p in paren)
        {
            var a = wissels.FirstOrDefault(w => w.Adres == p.Meester); var b = wissels.FirstOrDefault(w => w.Adres == p.Volger);
            if (a is null || b is null) continue;
            if (a.GekoppeldeOverloopwissel != b && b.GekoppeldeOverloopwissel != a)
                m.Add(new BaanControleMelding("Waarschuwing", $"Tekening: wissel {p.Meester} en {p.Volger} gaan op de baan altijd samen om (overloopset), maar zijn in de tekening niet gekoppeld. Gebruik 'Overloopwissel koppelen'."));
        }

        // 6. Adressen die de verkenning niet getest heeft.
        foreach (var w in wissels.Where(w => w.Adres > 0 && kaart.WisselAdresTot > 0 && (w.Adres < kaart.WisselAdresVan || w.Adres > kaart.WisselAdresTot)))
            m.Add(new BaanControleMelding("Info", $"Tekening: wissel {w.Adres} valt buiten de adressen die de verkenning getest heeft ({kaart.WisselAdresVan} t/m {kaart.WisselAdresTot}). Klopt het adres?"));

        // 7. De weg tussen twee blokken: loopt die in de tekening over de wissels die de verkenning daar gezien heeft?
        var blokVanMelder = new Dictionary<int, List<Blok>>();
        foreach (var b in bb.Blokken)
            foreach (var mp in b.Bezetmeldpunten.Where(x => x.MeldernNummer > 0))
            {
                if (!blokVanMelder.TryGetValue(mp.MeldernNummer, out var l)) blokVanMelder[mp.MeldernNummer] = l = new List<Blok>();
                if (!l.Contains(b)) l.Add(b);
            }
        Blok? Uniek(int melder) => blokVanMelder.TryGetValue(melder, out var l) && l.Count == 1 ? l[0] : null;
        var kruisAdressen = kruizen.SelectMany(k => new[] { k.Adres, k.Adres2 }).Where(a => a > 0).ToHashSet();
        foreach (var x in KruisMotoren(kaart)) kruisAdressen.Add(x);
        var wisselVanAdres = wissels.Where(w => w.Adres > 0).GroupBy(w => w.Adres).ToDictionary(g => g.Key, g => g.First());

        var perPaar = kaart.Wisselstraatvoorstellen
            .Select(v => (V: v, Van: Uniek(v.VanMelder), Naar: Uniek(v.NaarMelder)))
            .Where(x => x.Van is not null && x.Naar is not null && x.Van != x.Naar)
            .GroupBy(x => (x.Van!, x.Naar!));
        foreach (var groep in perPaar.OrderBy(g => g.Key.Item1.Nummer).ThenBy(g => g.Key.Item2.Nummer))
        {
            var (van, naar) = groep.Key;
            if (!bb.Relaties.Any(r => r.Van == van && r.Naar == naar)) continue;
            // alleen eisen die in ELK voorstel voor dit blokpaar staan (bij alternatieven is een wissel misschien niet nodig)
            var eisen = groep.Select(x => x.V.Eisen.Where(e => e.Bron != EisBron.Aangenomen && !kruisAdressen.Contains(e.Adres)).ToList()).ToList();
            var gedeeld = eisen.Count == 0 ? new List<WisselEis>() : eisen[0].Where(e => eisen.All(l => l.Any(f => f.Adres == e.Adres && f.Afbuigend == e.Afbuigend))).ToList();
            bool heeftWisselstraat = wisselstraten?.Any(w => w.Van == van && w.Naar == naar) == true;
            var pad = ontwerp.VindPadMetWisselstanden(van, naar);
            if (pad is null)
            {
                m.Add(new BaanControleMelding(heeftWisselstraat ? "Info" : "Waarschuwing", $"Tekening: blok {van.Nummer} -> {naar.Nummer} rijdt de verkenning wel, maar in de tekening is er geen verbinding tussen die blokken." +
                    (heeftWisselstraat ? " Er is wel een wisselstraat, dus het rijden werkt; alleen de kleuring in het scherm niet." : " Het programma kan de wissels voor deze rit niet zetten.")));
                continue;
            }
            var opPad = pad.Value.Wisselstanden.ToList();
            foreach (var (w, s) in pad.Value.Wisselstanden)
                if (w.GekoppeldeOverloopwissel is Wissel partner && !opPad.Any(t => t.Wissel == partner)) opPad.Add((partner, s));
            foreach (var e in gedeeld)
            {
                if (!wisselVanAdres.TryGetValue(e.Adres, out var w)) continue;   // niet getekend: BaankaartVergelijker meldt dat al
                var gevonden = opPad.FirstOrDefault(t => t.Wissel == w);
                string standKaart = e.Afbuigend ? "afbuigend" : "rechtdoor";
                if (gevonden.Wissel is null)
                {
                    m.Add(new BaanControleMelding(heeftWisselstraat ? "Info" : "Waarschuwing",
                        $"Tekening: blok {van.Nummer} -> {naar.Nummer}: op de baan gaat deze rit over wissel {e.Adres} ({kaart.StandLang(e.Adres, e.Afbuigend)}), maar in de tekening loopt de weg niet over wissel {e.Adres} " +
                        $"(gevonden: {(pad.Value.Wisselstanden.Count == 0 ? "geen enkele wissel" : "wissel " + string.Join(", ", pad.Value.Wisselstanden.Select(t => t.Wissel.Adres)))}). " +
                        (heeftWisselstraat ? "Er is een wisselstraat, die wordt bij het rijden gebruikt." : "Het programma zet die wissel dan niet om: kans op een spookmelding. Teken de wissel op de overgang tussen deze blokken.")));
                    continue;
                }
                // stand in de tekening (op de baan) -> Dinamo-commando, vergelijken met de verkenning (Dinamo)
                bool dinamoAfb = w.OmgekeerdePolariteit ? gevonden.BenodigdeStand != WisselStand.Afbuigend : gevonden.BenodigdeStand == WisselStand.Afbuigend;
                if (dinamoAfb != e.Afbuigend && !heeftWisselstraat)
                    m.Add(new BaanControleMelding("Waarschuwing", $"Tekening: blok {van.Nummer} -> {naar.Nummer}: de tekening zet wissel {e.Adres} zo dat de Dinamo '{(dinamoAfb ? "afbuigend" : "rechtdoor")}' krijgt, op de baan moet het '{standKaart}' zijn. " +
                        "Rechtdoor- en afbuigpoot zijn in de tekening waarschijnlijk verwisseld (spiegelen met Shift+rechtsklik), of 'omgekeerd bedraad' klopt niet."));
            }
        }
        return m;
    }

    /// <summary>De adressen van de kruiswisselmotoren volgens de kaart ("13+10").</summary>
    private static IEnumerable<int> KruisMotoren(Baankaart kaart) =>
        (kaart.KruisMotoren ?? "").Split('+', ',', ' ').Select(s => int.TryParse(s.Trim(), out var a) ? a : 0).Where(a => a > 0);

    /// <summary>Lijnuiteinden (eerste of laatste punt) die nergens aan vastzitten: geen blok, wissel, kruiswissel of andere lijn, en ook niet
    /// op dezelfde plek als een punt van een andere lijn, een kruiswisselhoek of een stootblok.</summary>
    public static List<(Lijn Lijn, int Index, Point Punt)> LosseUiteinden(BaanOntwerpBeheerder ontwerp)
    {
        var lijnen = ontwerp.Symbolen.OfType<Lijn>().ToList();
        var kruisHoeken = ontwerp.Symbolen.OfType<Kruiswissel>().SelectMany(BaanOntwerpBeheerder.KruiswisselHoekpunten).ToList();
        var stootblokken = ontwerp.Symbolen.OfType<Stootblok>().Select(s => new Point(s.X, s.Y)).ToList();
        var poten = ontwerp.Symbolen.OfType<Wissel>().SelectMany(BaanOntwerpBeheerder.WisselAnkerpunten).ToList();
        var res = new List<(Lijn, int, Point)>();
        foreach (var l in lijnen)
        {
            l.HerstelAnkerLijstenLengte();
            foreach (int i in new[] { 0, l.Punten.Count - 1 }.Distinct())
            {
                if (i < 0) continue;
                var p = l.Punten[i];
                if (l.PuntBlokAnkers[i] is not null || l.PuntWisselAnkers[i] is not null || l.PuntLijnAnkers[i] is not null || l.PuntKruiswisselAnkers[i] is not null) continue;
                if (lijnen.Any(o => o != l && o.Punten.Any(q => (q - p).Length < 0.5))) continue;
                if (kruisHoeken.Any(q => (q - p).Length < 0.5)) continue;
                if (poten.Any(q => (q - p).Length < 0.5)) continue;   // BUG #486: ligt precies op een wisselpoot
                if (stootblokken.Any(q => (q - p).Length < 3)) continue;
                res.Add((l, i, p));
            }
        }
        return res;
    }
}
