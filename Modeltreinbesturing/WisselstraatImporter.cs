using Baanverkenner.Kern;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// BUG #78 (deel B): maakt uit de wisselstraat-voorstellen van de Baanverkenner (<see cref="Baankaart.Wisselstraatvoorstellen"/>) echte
/// wisselstraten in het project. Er wordt nooit iets overschreven: een blokpaar dat al een wisselstraat heeft, wordt overgeslagen, en er
/// komt alleen een wisselstraat waar al een BlokRelatie bestaat. Wissels die niet op het baanontwerp staan worden gemeld, niet verzonnen.
/// De nieuwe wisselstraten zijn NIET getest op de baan; "aangenomen" eisen zijn niet bewezen nodig.
/// </summary>
public class WisselstraatImporter
{
    public class Resultaat
    {
        public List<Wisselstraat> Nieuw { get; } = new();
        public List<BaanControleMelding> Meldingen { get; } = new();
        public bool IsLeeg => Nieuw.Count == 0;
    }

    public Resultaat Importeer(Baankaart kaart, BlokBeheerder bb, IReadOnlyList<Wissel> wissels, IReadOnlyList<Kruiswissel> kruiswissels,
        IReadOnlyList<Wisselstraat> bestaand, BaanOntwerpBeheerder? tekening = null)
    {
        var res = new Resultaat();
        if (kaart.Wisselstraatvoorstellen.Count == 0)
        {
            res.Meldingen.Add(new BaanControleMelding("Info", "Deze baankaart bevat geen wisselstraat-voorstellen (te oude verkenning of nog geen overgangen)."));
            return res;
        }

        var blokVanMelder = new Dictionary<int, List<Blok>>();
        foreach (var b in bb.Blokken)
            foreach (var p in b.Bezetmeldpunten)
            {
                if (p.MeldernNummer <= 0) continue;
                if (!blokVanMelder.TryGetValue(p.MeldernNummer, out var l)) blokVanMelder[p.MeldernNummer] = l = new List<Blok>();
                if (!l.Contains(b)) l.Add(b);
            }
        Blok? Uniek(int melder) => blokVanMelder.TryGetValue(melder, out var l) && l.Count == 1 ? l[0] : null;

        var wisselVanAdres = wissels.Where(w => w.Adres > 0).GroupBy(w => w.Adres).ToDictionary(g => g.Key, g => g.First());
        Kruiswissel? KruisVan(int adres) => kruiswissels.FirstOrDefault(k => k.Adres == adres || (k.Adres2 > 0 && k.Adres2 == adres));

        var paren462 = Overloopsets462(kaart, wisselVanAdres.ContainsKey, res);

        // per blokpaar de alternatieven, beste (meest gezien) eerst
        var perPaar = new Dictionary<(Blok, Blok), List<WisselstraatVoorstel>>();
        var overgeslagenOnbekend = new HashSet<string>();
        foreach (var v in kaart.Wisselstraatvoorstellen.OrderByDescending(v => v.AantalKeer).ThenBy(v => v.VanMelder).ThenBy(v => v.NaarMelder))
        {
            var van = Uniek(v.VanMelder); var naar = Uniek(v.NaarMelder);
            if (van is null || naar is null)
            {
                if (overgeslagenOnbekend.Add($"{v.VanMelder}>{v.NaarMelder}"))
                    res.Meldingen.Add(new BaanControleMelding("Info", $"Melder {v.VanMelder} -> {v.NaarMelder}: een van de melders zit niet (of in meerdere blokken) in het project - geen wisselstraat."));
                continue;
            }
            if (van == naar) continue;
            if (!perPaar.TryGetValue((van, naar), out var lijst)) perPaar[(van, naar)] = lijst = new List<WisselstraatVoorstel>();
            lijst.Add(v);
        }

        foreach (var ((van, naar), voorstellen) in perPaar.OrderBy(p => p.Key.Item1.Nummer).ThenBy(p => p.Key.Item2.Nummer))
        {
            if (!bb.Relaties.Any(r => r.Van == van && r.Naar == naar))
            {
                res.Meldingen.Add(new BaanControleMelding("Info", $"Blok {van.Nummer} -> {naar.Nummer}: nog geen relatie in het project - geen wisselstraat (leg eerst de relatie vast)."));
                continue;
            }
            if (bestaand.Any(w => w.Van == van && w.Naar == naar) || res.Nieuw.Any(w => w.Van == van && w.Naar == naar))
            {
                res.Meldingen.Add(new BaanControleMelding("Info", $"Blok {van.Nummer} -> {naar.Nummer}: heeft al een wisselstraat - ongemoeid gelaten."));
                continue;
            }

            var gezien = new HashSet<string>();
            int volg = 1;
            foreach (var v in voorstellen)
            {
                var straat = Bouw(v, van, naar, wisselVanAdres, KruisVan, res);
                if (straat is null) continue;
                VulOverloopAan462(straat, paren462, wisselVanAdres, res);
                NaarBaanstand484(straat);
                if (tekening is not null) AanvullenUitTekening488(straat, v, tekening, res);
                string inhoud = string.Join("|", straat.Wissels.OrderBy(w => w.Wissel.Adres).Select(w => $"{w.Wissel.Adres}{w.GewensteStand}"))
                    + "#" + string.Join("|", straat.Kruiswisselstanden.OrderBy(k => k.Kruiswissel.Adres).Select(k => $"{k.Kruiswissel.Adres}{k.StandAdres}{k.StandAdres2}"));
                if (!gezien.Add(inhoud)) continue;
                straat.Volgnummer = volg++;
                res.Nieuw.Add(straat);
                var onbewezen = v.Eisen.Where(e => e.Bron == EisBron.Aangenomen).ToList();
                res.Meldingen.Add(new BaanControleMelding(onbewezen.Count > 0 ? "Waarschuwing" : "Info",
                    $"Wisselstraat {van.Nummer} -> {naar.Nummer} (#{straat.Volgnummer}, {v.AantalKeer}x gezien): {v.EisenTekst}." +
                    (onbewezen.Count > 0 ? $" Let op: {string.Join(", ", onbewezen.Select(e => "wissel " + e.Adres))} is aangenomen, niet bewezen nodig." : "")));
            }
        }

        VoegKruisDoorgangenToe456(kaart, bb, blokVanMelder, KruisVan, bestaand, res);

        if (res.Nieuw.Count > 0)
            res.Meldingen.Add(new BaanControleMelding("Info", "Deze wisselstraten komen uit wat de verkenning gezien heeft en zijn NIET getest op de baan. Je eigen vastgestelde standen zijn niet aangeraakt."));
        return res;
    }

    /// <summary>
    /// WAT (BUG #456): voor een blok dat alleen uit de Engelse wissel bestaat (alle melders in Baankaart.KruisMidden, bij Marco blok 8 = melder 24)
    /// komt er per herkomst een eigen wisselstraat naar elk volgend blok (Wisselstraat.ViaBlok), met de motorstanden van de doorgangen die de
    /// verkenning echt gereden heeft (Baankaart.Doorgangen: vorige melder, 24, volgende melder). Een motor staat afbuigend als hij bij elke gereden
    /// keer van die doorgang afbuigend stond, anders rechtdoor. De gewone wissels komen uit de algemene wisselstraat van dat blokpaar.
    /// WAAROM: de motorstand voor het verlaten van de kruiswissel hangt af van de kant waar de trein binnenkwam (KRUISWISSEL.md: 14 <-> 21 = 13 r, 10 r;
    /// 129 <-> 21 = 13 r, 10 a). Met alleen een algemene wisselstraat 8 -> 7 zou bij 9 -> 8 -> 7 motor 10 onder de loc omgezet worden.
    /// Niets wordt verzonnen: een doorgang die niet gereden is krijgt geen wisselstraat, en een blokpaar met al een wisselstraat in het project blijft
    /// ongemoeid.
    /// </summary>
    private static void VoegKruisDoorgangenToe456(Baankaart kaart, BlokBeheerder bb, Dictionary<int, List<Blok>> blokVanMelder,
        Func<int, Kruiswissel?> kruisVan, IReadOnlyList<Wisselstraat> bestaand, Resultaat res)
    {
        if (kaart.KruisMidden.Count == 0) return;
        Blok? Uniek(int melder) => blokVanMelder.TryGetValue(melder, out var l) && l.Count == 1 ? l[0] : null;
        var kruisBlokken = bb.Blokken.Where(b => b.Bezetmeldpunten.Count > 0 && b.Bezetmeldpunten.All(p => kaart.KruisMidden.Contains(p.MeldernNummer))).ToList();
        foreach (var kb in kruisBlokken)
        {
            var groepen = kaart.Doorgangen
                .Where(d => kb.Bezetmeldpunten.Any(p => p.MeldernNummer == d.Melder) && d.Configuraties.Count > 0)
                // ruis eruit: de stap vorige -> kruiswissel en kruiswissel -> volgende moeten echte, bekende overgangen zijn
                .Where(d => kaart.Overgangen.Any(o => o.Van == d.Via && o.Naar == d.Melder) && kaart.Overgangen.Any(o => o.Van == d.Melder && o.Naar == d.Volgende))
                .Select(d => (D: d, Via: Uniek(d.Via), Naar: Uniek(d.Volgende)))
                .Where(x => x.Via is not null && x.Naar is not null && x.Via != kb && x.Naar != kb && x.Via != x.Naar)
                .GroupBy(x => (x.Via!, x.Naar!));
            foreach (var g in groepen)
            {
                var (via, naar) = g.Key;
                if (bestaand.Any(w => w.Van == kb && w.Naar == naar && w.ViaBlok == via) || res.Nieuw.Any(w => w.Van == kb && w.Naar == naar && w.ViaBlok == via)) continue;
                if (bestaand.Any(w => w.Van == kb && w.Naar == naar)) continue;   // al eigen wisselstraten voor dit blokpaar: niets aanraken
                var algemeen = res.Nieuw.FirstOrDefault(w => w.Van == kb && w.Naar == naar && w.ViaBlok is null);
                if (algemeen is null) continue;   // geen relatie of geen voorstel voor dit blokpaar
                // configuraties die maar één keer gezien zijn tellen niet als er ook vaker geziene zijn (ruis, BUG #165)
                var configs = g.SelectMany(x => x.D.Configuraties.Select(c => (C: c, N: x.D.Tellers.TryGetValue(c, out var n) ? n : 1))).ToList();
                if (configs.Any(c => c.N > 1)) configs = configs.Where(c => c.N > 1).ToList();
                var sets = configs.Select(c => Configuratie.VanSleutel(c.C).Afbuigend.ToHashSet()).ToList();
                bool AltijdAfbuigend(int adres) => adres > 0 && sets.Count > 0 && sets.All(x => x.Contains(adres));
                var straat = new Wisselstraat { Van = kb, Naar = naar, ViaBlok = via, Volgnummer = algemeen.Volgnummer };
                straat.Wissels.AddRange(algemeen.Wissels.Select(w => new WisselInWisselstraat { Wissel = w.Wissel, GewensteStand = w.GewensteStand }));
                foreach (var k in algemeen.Kruiswisselstanden.Select(x => x.Kruiswissel).Distinct())
                    straat.Kruiswisselstanden.Add(new KruiswisselInWisselstraat
                    {
                        Kruiswissel = k,
                        StandAdres = AltijdAfbuigend(k.Adres) ? WisselStand.Afbuigend : WisselStand.Rechtdoor,
                        StandAdres2 = AltijdAfbuigend(k.Adres2) ? WisselStand.Afbuigend : WisselStand.Rechtdoor
                    });
                res.Nieuw.Add(straat);
                int keer = g.Sum(x => x.D.AantalKeer);
                res.Meldingen.Add(new BaanControleMelding("Info",
                    $"Wisselstraat {kb.Nummer} -> {naar.Nummer} komend uit blok {via.Nummer} (kruiswissel, {keer}x gereden): {string.Join(", ", straat.Kruiswisselstanden.Select(k => $"motor {k.Kruiswissel.Adres} {(k.StandAdres == WisselStand.Afbuigend ? "afbuigend" : "rechtdoor")}, motor {k.Kruiswissel.Adres2} {(k.StandAdres2 == WisselStand.Afbuigend ? "afbuigend" : "rechtdoor")}"))} (BUG #456)."));
            }
        }
    }

    /// <summary>
    /// WAT (BUG #462): de overloopsets (twee wissels die op de baan altijd samen dezelfde stand hebben, bij Marco 5+6 en 2+1). Uit de kaart als die ze
    /// meegeeft (instellingen van de verkenning); anders afgeleid uit de voorstellen: twee gewone wissels (geen kruiswisselmotor) die minstens vier keer samen
    /// in een voorstel staan en dan altijd in dezelfde (of altijd in de tegengestelde) Dinamo-stand; per adres het paar dat het vaakst samen voorkwam.
    /// WAAROM (kaart 29-11 18:43): de wisselstraat 8 -> 9 had "wissel 5 afbuigend" zonder wissel 6, en een tweede met "wissel 6 afbuigend" zonder wissel 5.
    /// In de Baanverkenner schakelt de partner vanzelf mee; Modeltreinbesturing weet dat niet en zou de helft van de overloop laten staan (kortsluiting).
    /// </summary>
    /// <summary>BUG #485: de overloopsets volgens de kaart (of afgeleid uit de voorstellen), voor de tekeningcontrole. Kruiswisselmotoren tellen niet mee.</summary>
    public static List<GekoppeldWisselpaar> Overloopsets(Baankaart kaart)
    {
        var kruis = (kaart.KruisMotoren ?? "").Split('+', ',', ' ').Select(x => int.TryParse(x.Trim(), out var a) ? a : 0).Where(a => a > 0).ToHashSet();
        return Overloopsets462(kaart, a => !kruis.Contains(a), new Resultaat());
    }

    private static List<GekoppeldWisselpaar> Overloopsets462(Baankaart kaart, Func<int, bool> gewoneWissel, Resultaat res)
    {
        if (kaart.GekoppeldeWissels.Count > 0) return kaart.GekoppeldeWissels;
        var samen = new Dictionary<(int, int), (int Zelfde, int Anders)>();
        foreach (var v in kaart.Wisselstraatvoorstellen)
        {
            var e = v.Eisen.GroupBy(x => x.Adres).Select(g => g.First()).OrderBy(x => x.Adres).ToList();
            for (int i = 0; i < e.Count; i++)
                for (int j = i + 1; j < e.Count; j++)
                {
                    var k = (e[i].Adres, e[j].Adres);
                    var t = samen.TryGetValue(k, out var o) ? o : (0, 0);
                    samen[k] = e[i].Afbuigend == e[j].Afbuigend ? (t.Item1 + 1, t.Item2) : (t.Item1, t.Item2 + 1);
                }
        }
        var lijst = new List<GekoppeldWisselpaar>();
        var gebruikt = new HashSet<int>();
        foreach (var kv in samen.Where(kv => kv.Value.Zelfde + kv.Value.Anders >= 4 && (kv.Value.Zelfde == 0 || kv.Value.Anders == 0) && gewoneWissel(kv.Key.Item1) && gewoneWissel(kv.Key.Item2))
                     .OrderByDescending(kv => kv.Value.Zelfde + kv.Value.Anders))
        {
            // een adres zit in hoogstens één overloopset
            if (gebruikt.Contains(kv.Key.Item1) || gebruikt.Contains(kv.Key.Item2)) continue;
            gebruikt.Add(kv.Key.Item1); gebruikt.Add(kv.Key.Item2);
            lijst.Add(new GekoppeldWisselpaar { Meester = kv.Key.Item1, Volger = kv.Key.Item2, TegengesteldCommando = kv.Value.Anders > 0 });
        }
        if (lijst.Count > 0)
            res.Meldingen.Add(new BaanControleMelding("Info", $"Overloopsets afgeleid uit de verkenning (deze kaart noemt ze nog niet): {string.Join(", ", lijst.Select(p => $"{p.Meester}+{p.Volger}{(p.TegengesteldCommando ? " (tegengesteld commando)" : "")}"))}. " +
                "Een wisselstraat met maar één van de twee krijgt de ander erbij (BUG #462)."));
        return lijst;
    }

    /// <summary>WAT (BUG #462): staat maar één wissel van een overloopset in de wisselstraat, dan komt de ander erbij in dezelfde stand op de baan.</summary>
    private static void VulOverloopAan462(Wisselstraat straat, List<GekoppeldWisselpaar> paren, Dictionary<int, Wissel> wisselVanAdres, Resultaat res)
    {
        foreach (var p in paren)
        {
            var a = straat.Wissels.FirstOrDefault(x => x.Wissel.Adres == p.Meester);
            var b = straat.Wissels.FirstOrDefault(x => x.Wissel.Adres == p.Volger);
            if ((a is null) == (b is null)) continue;   // geen van beide of allebei: niets te doen
            var aanwezig = a ?? b!;
            int ander = a is null ? p.Meester : p.Volger;
            if (!wisselVanAdres.TryGetValue(ander, out var w))
            {
                res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Wisselstraat {straat.Van.Nummer} -> {straat.Naar.Nummer}: wissel {aanwezig.Wissel.Adres} hoort bij een overloopset met wissel {ander}, maar die staat niet op het baanontwerp."));
                continue;
            }
            var stand = p.TegengesteldCommando
                ? (aanwezig.GewensteStand == WisselStand.Afbuigend ? WisselStand.Rechtdoor : WisselStand.Afbuigend)
                : aanwezig.GewensteStand;
            straat.Wissels.Add(new WisselInWisselstraat { Wissel = w, GewensteStand = stand });
            res.Meldingen.Add(new BaanControleMelding("Info", $"Wisselstraat {straat.Van.Nummer} -> {straat.Naar.Nummer}: wissel {ander} erbij ({(stand == WisselStand.Afbuigend ? "afbuigend" : "rechtdoor")}), omdat hij met wissel {aanwezig.Wissel.Adres} een overloopset vormt (BUG #462)."));
        }
    }

    /// <summary>WAT (BUG #484): zet de standen van de wisselstraat om van Dinamo-commando naar stand op de baan voor wissels die in het baanontwerp
    /// "omgekeerd bedraad" hebben.
    /// WAAROM: de voorstellen van de verkenning zijn Dinamo-commando's ("wissel 6 afbuigend" = op de baan rechtdoor). Een wisselstraat bewaart de
    /// stand op de baan: bij het rijden draait Modeltreinbesturing het commando voor een omgekeerde wissel zelf om. Zonder deze omzetting werd
    /// het commando voor zo'n wissel twee keer omgedraaid, dus verkeerd (gezien 2-12 bij het nalopen van Marco's tekening, wissel 6 omgekeerd).</summary>
    private static void NaarBaanstand484(Wisselstraat straat)
    {
        foreach (var w in straat.Wissels.Where(x => x.Wissel.OmgekeerdePolariteit))
            w.GewensteStand = w.GewensteStand == WisselStand.Afbuigend ? WisselStand.Rechtdoor : WisselStand.Afbuigend;
    }

    /// <summary>WAT (BUG #488): vult de wisselstraat aan met de wissels die volgens de tekening op de weg liggen, en haalt "aangenomen" wissels
    /// weg die niet op die weg liggen. Alleen als de tekening voor dit blokpaar een weg vindt die niet tegenspreekt wat de verkenning bewezen heeft.
    /// WAAROM (tekening Marco 2-12): de verkenning noemt alleen wissels waarvan ze gezien heeft dat ze ertoe doen. Voor 9 -> 8 stond alleen
    /// "motor 10 afbuigend" in het voorstel, maar de loc rijdt vanaf blok 9 tegen de punt van wissel 9 in: die moet afbuigend liggen, anders gaat
    /// hij naar blok 2. Een wisselstraat gaat bij het rijden vóór de tekening, dus zo'n ontbrekende wissel werd nooit gezet. En voor 8 -> 9 stonden
    /// wissel 5 en 6 erin ("aangenomen"), terwijl die weg er niet overheen gaat.</summary>
    private static void AanvullenUitTekening488(Wisselstraat straat, WisselstraatVoorstel v, BaanOntwerpBeheerder tekening, Resultaat res)
    {
        var pad = tekening.VindPadMetWisselstanden(straat.Van, straat.Naar);
        if (pad is null) return;
        var opPad = pad.Value.Wisselstanden.ToList();
        foreach (var (w, st) in pad.Value.Wisselstanden.ToList())
            if (w.GekoppeldeOverloopwissel is Wissel partner && !opPad.Any(t => t.Wissel == partner)) opPad.Add((partner, st));
        // tegenspraak met een bewezen eis: dan de tekening niet vertrouwen (de tekeningcontrole meldt dat apart)
        foreach (var x in straat.Wissels)
        {
            var t = opPad.FirstOrDefault(q => q.Wissel == x.Wissel);
            bool bewezen = v.Eisen.Any(e => e.Adres == x.Wissel.Adres && e.Bron != EisBron.Aangenomen);
            if (t.Wissel is not null && t.BenodigdeStand != x.GewensteStand && bewezen) return;
        }
        foreach (var x in straat.Wissels.ToList())
        {
            bool aangenomen = !v.Eisen.Any(e => e.Adres == x.Wissel.Adres && e.Bron != EisBron.Aangenomen);
            if (aangenomen && !opPad.Any(q => q.Wissel == x.Wissel))
            {
                straat.Wissels.Remove(x);
                res.Meldingen.Add(new BaanControleMelding("Info", $"Wisselstraat {straat.Van.Nummer} -> {straat.Naar.Nummer}: wissel {x.Wissel.Adres} weggelaten (aangenomen, en volgens de tekening ligt hij niet op deze weg; BUG #488)."));
            }
        }
        foreach (var (w, st) in opPad)
        {
            if (straat.Wissels.Any(x => x.Wissel == w)) continue;
            straat.Wissels.Add(new WisselInWisselstraat { Wissel = w, GewensteStand = st });
            res.Meldingen.Add(new BaanControleMelding("Info", $"Wisselstraat {straat.Van.Nummer} -> {straat.Naar.Nummer}: wissel {w.Adres} {(st == WisselStand.Afbuigend ? "afbuigend" : "rechtdoor")} erbij uit de tekening (ligt op de weg; BUG #488)."));
        }
    }

    private static Wisselstraat? Bouw(WisselstraatVoorstel v, Blok van, Blok naar, Dictionary<int, Wissel> wisselVanAdres,
        Func<int, Kruiswissel?> kruisVan, Resultaat res)
    {
        var volledig = string.IsNullOrWhiteSpace(v.Standen) ? new HashSet<int>() : Configuratie.VanSleutel(v.Standen).Afbuigend.ToHashSet();
        var straat = new Wisselstraat { Van = van, Naar = naar };
        var kruisEisen = new Dictionary<Kruiswissel, Dictionary<int, bool>>();
        foreach (var e in v.Eisen)
        {
            var stand = e.Afbuigend ? WisselStand.Afbuigend : WisselStand.Rechtdoor;
            if (wisselVanAdres.TryGetValue(e.Adres, out var w))
            {
                if (!straat.Wissels.Any(x => x.Wissel == w)) straat.Wissels.Add(new WisselInWisselstraat { Wissel = w, GewensteStand = stand });
                continue;
            }
            var k = kruisVan(e.Adres);
            if (k is null)
            {
                res.Meldingen.Add(new BaanControleMelding("Waarschuwing", $"Wisselstraat {van.Nummer} -> {naar.Nummer}: wisseladres {e.Adres} staat niet op het baanontwerp - overgeslagen (zet de wissel en importeer opnieuw)."));
                return null;
            }
            if (!kruisEisen.TryGetValue(k, out var d)) kruisEisen[k] = d = new Dictionary<int, bool>();
            d[e.Adres] = e.Afbuigend;
        }
        foreach (var (k, d) in kruisEisen)
        {
            WisselStand Van(int adres) => adres <= 0 ? WisselStand.Rechtdoor
                : (d.TryGetValue(adres, out var afb) ? afb : volledig.Contains(adres)) ? WisselStand.Afbuigend : WisselStand.Rechtdoor;
            straat.Kruiswisselstanden.Add(new KruiswisselInWisselstraat { Kruiswissel = k, StandAdres = Van(k.Adres), StandAdres2 = Van(k.Adres2) });
        }
        return straat;
    }
}
