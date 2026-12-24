namespace Baanverkenner.Kern;

// =====================================================================================================================
//  MODULE 2 - de baankaart opbouwen uit de kennis (zelfde formaat als module 1)
//
//  WAT: overgangen, doorgangen, wissels (met hun waarnemingen), doodlopende einden, kortsluitpunten, blokken en voorstellen worden
//  bij elk bewaarmoment opnieuw uit Kennis2 gemaakt.
//  WAAROM: zo kan de kaart nooit iets anders zeggen dan wat er werkelijk gereden is, en werken rapport, melderschema, blokkenschema en
//  wisselstraten precies zoals bij module 1.
// =====================================================================================================================

public partial class BaanVerkenner2
{
    /// <summary>WAT: de wisselstand van een stap, beperkt tot de wissels die in die knoop bewezen invloed hebben (plus hun volgers).
    /// WAAROM: de wisselstraten rekenen met 'de minimale stand waarmee de overgang gereden is'; de standen van wissels elders op de baan horen daar niet bij.</summary>
    private Configuratie Beperkt(StapWaarneming s)
    {
        var rel = _k.RelevantInKnoop(s.Melder, s.Richting);
        var afb = new List<int>();
        foreach (var a in rel)
        {
            bool st = s.Stand.Contains(a);
            if (st) afb.Add(a);
            foreach (var (v, dv) in Volgers(a, st)) if (dv) afb.Add(v);
        }
        return new Configuratie(afb.ToArray());
    }

    /// <summary>WAT: bouwt de baankaart opnieuw op uit de kennis van module 2.</summary>
    private void ProjecteerKaart()
    {
        var k = _status.Kaart;
        k.Programma = "Baanverkenner module 2";
        k.Overgangen.Clear(); k.Doorgangen.Clear(); k.Wissels.Clear(); k.Kopsporen.Clear(); k.Kortsluitpunten.Clear();
        // BUG #388 (log 09-11 09:19): melder 137 en 138 werden alleen even bezet tijdens een kortsluiting (0,2 s, geen echte sectie). Ze kwamen via het live bijwerken (#384) in
        // de kaart en hielden de verkenning "niet af". Alleen melders die in de vastgelegde stappen voorkomen, horen in de kaart.
        var echt388 = _k.Melders.ToHashSet();
        k.Melders.RemoveAll(m => !echt388.Contains(m.Nummer));
        foreach (var m in _k.Melders) k.Melder(m).DinamoBlok = _k.Blokken.TryGetValue(m, out var b) ? b : null;
        if (k.StartMelder == 0) k.StartMelder = _k.LocMelder;

        foreach (var s in _k.Stappen.Where(s => !s.Afgeleid && s.Uitkomst > 0))
        {
            var c = Beperkt(s);
            k.RegistreerOvergang(s.Melder, s.Uitkomst, s.Richting, c, s.Metingen > 0 ? s.Seconden : null);
            var o = k.Overgangen.First(x => x.Van == s.Melder && x.Naar == s.Uitkomst && x.Richting == s.Richting);
            o.AantalKeer += Math.Max(0, s.Aantal - 1);
            if (s.Via > 0 && !s.Terug) k.RegistreerDoorgang(s.Via, s.Melder, s.Uitkomst, s.Richting, c);
        }
        // BUG #427 (rapport 19-11: "doodlopend na melder 24 (achteruit)", terwijl de loc daar later naar 14 en 129 reed): een doodlopend einde telt alleen als er bij
        // dezelfde melder en richting nooit een melder bereikt is.
        foreach (var s in _k.Stappen.Where(s => !s.Afgeleid && s.Uitkomst == StapUitkomst.Doodlopend
                     && !_k.Stappen.Any(x => !x.Afgeleid && x.Melder == s.Melder && x.Richting == s.Richting && x.Uitkomst > 0)))
            k.RegistreerKopspoor(s.Melder, s.Richting, Beperkt(s));
        int id = 1;
        foreach (var g in _k.Stappen.Where(s => !s.Afgeleid && s.Uitkomst == StapUitkomst.Kortsluiting).GroupBy(s => (s.Via, s.Melder, s.Richting, Beperkt(s).Sleutel)))
        {
            var s0 = g.First();
            var vondst = _k.Vondsten.FirstOrDefault(v => v.Melder == s0.Melder && v.Richting == s0.Richting && (v.Afbuigend == StapUitkomst.Kortsluiting || v.Rechtdoor == StapUitkomst.Kortsluiting));
            bool opgelost = _k.Stappen.Any(x => x.Melder == s0.Melder && x.Richting == s0.Richting && x.Uitkomst > 0 && (s0.Via == 0 || x.Via == s0.Via));
            k.Kortsluitpunten.Add(new Kortsluitpunt
            {
                Id = id++, NaMelder = s0.Melder, Richting = s0.Richting, Configuratie = Beperkt(s0), AantalKortsluitingen = g.Sum(x => x.Aantal),
                Route = s0.Via > 0 ? new List<Etappe> { new() { Van = s0.Via, Naar = s0.Melder, Richting = s0.Richting, Pad = new List<int> { s0.Via, s0.Melder }, Configuratie = Beperkt(s0) } } : new List<Etappe>(),
                Opgelost = opgelost,
                OpgelostDoorAdres = opgelost ? vondst?.Adres : null,
                OpgelostMetAfbuigend = opgelost && vondst is not null ? vondst.Rechtdoor == StapUitkomst.Kortsluiting : null
            });
        }
        // WAT (BUG #605): wat de kortsluitproef vond ("wissel 13 afbuigend hief de kortsluiting na melder 8 op") ook in de kaart zetten, met de melder aan de
        // andere kant als die bekend is (grens bij de kortsluiting, of de enige melder die met die stand na deze melder gereden is). Het melderschema zet de
        // wissel dan bij die lijn, en het kortsluitpunt staat in het rapport als opgelost door die wissel.
        // WAAROM (Marco 20-12 09:18:41): de verkenner meldde welke wissel de kortsluiting ophief, maar in het melderschema stond hij niet.
        k.BekendeKortsluitOplossingen.RemoveAll(o => o.Bron == "kortsluitproef module 2");
        if (Environment.GetEnvironmentVariable("ZONDER605") != "1")
            foreach (var po in _k.ProefOplossingen.OrderBy(x => x))
            {
                var d = po.Split('|');
                if (d.Length != 4 || !int.TryParse(d[0], out var pm) || !Enum.TryParse<Richting>(d[1], out var pr) || !int.TryParse(d[2], out var pa) || !bool.TryParse(d[3], out var pv)) continue;
                int naar = _k.ProefNaar605.TryGetValue($"{pm}|{pr}|{pa}", out var n605) ? n605 : 0;
                if (naar == 0)
                {
                    var uit = _k.Stappen.Where(s => !s.Afgeleid && s.Melder == pm && s.Richting == pr && s.Uitkomst > 0 && s.Stand.Contains(pa) == pv).Select(s => s.Uitkomst).Distinct().ToList();
                    if (uit.Count == 1) naar = uit[0];
                }
                k.BekendeKortsluitOplossingen.Add(new KortsluitOplossing { NaMelder = pm, Richting = pr, Adres = pa, Afbuigend = pv, Naar = naar, Bron = "kortsluitproef module 2" });
                foreach (var kp in k.Kortsluitpunten.Where(x => x.NaMelder == pm && x.Richting == pr && x.OpgelostDoorAdres is null))
                { kp.OpgelostDoorAdres = pa; kp.OpgelostMetAfbuigend = pv; }
            }
        // gevonden wissels, met de volgers van de overloopsets (zelfde plek, eigen Dinamo-stand)
        foreach (var v0 in _k.Vondsten.OrderBy(v => v.Adres))
        {
            var v = AangevuldeVondst425(v0);
            VoegWaarnemingToe(k, v.Adres, v, false, "");
            foreach (var (vol, dvBijRd) in Volgers(v.Adres, false))
                VoegWaarnemingToe(k, vol, v, dvBijRd, $"Schakelt mee met wissel {v.Adres} (overloopset). ");
        }
        k.KruisMidden = _k.Melders.Where(m => _k.ViaAfhankelijk(m, Richting.Vooruit) || _k.ViaAfhankelijk(m, Richting.Achteruit)).OrderBy(m => m).ToList();
        // BUG #425 (rapport 18-11: "kruiswissel in melder 8, 14, 24", plusteken rond melder 8; Marco 14-11: melder 24 is de kruiswissel): de kruiswissel is de melder
        // waar de motoren van de Engelse wissel aan BEIDE kanten van invloed zijn. Alleen als dat er precies één is, anders de oude bepaling.
        var motoren425 = KruisMotoren();
        var midden425 = _k.Melders.Where(m => motoren425.Count > 0 && _k.RelevantInKnoop(m, Richting.Vooruit).Overlaps(motoren425) && _k.RelevantInKnoop(m, Richting.Achteruit).Overlaps(motoren425)).ToList();
        if (midden425.Count == 1) k.KruisMidden = midden425;
        var paren = _k.GerichteOvergangen.ToList();
        // BUG #446: een overgang telt als getest als hij in één van beide richtingen met het adres omgezet gereden is. WAAROM: volgens de regel van Marco (BUG #169)
        // geeft een wissel die vanaf de gesplitste kant in de verkeerde stand bereden wordt kortsluiting; een wissel op dat stuk valt dus in beide richtingen op.
        // Zonder deze regel bleef 'zonder effect' leeg zodra één richting (24 -> 8 door de kruiswissel) nooit in een dekkingsrit paste (simulatie start 5 met scheiding).
        k.OnbekendeWissels = _k.GeenTerugmelding553.OrderBy(a => a).ToList();   // BUG #553
        k.AdressenZonderEffect = _adressen.Where(a => !_k.IsGevonden(a) && paren.Count > 0 && paren.All(p => _k.IsGetest(a, p.Van, p.Naar) || _k.IsGetest(a, p.Naar, p.Van))).ToList();
        try
        {
            k.VoorgesteldeBlokken = BlokVoorstel.Bereken(k);
            k.Wisselstraatvoorstellen = WisselstraatVoorstel.Bereken(k);
            k.GekoppeldeWissels = GekoppeldWisselpaar.Uit(_ins);   // BUG #462: voor de import
            // BUG #651: ook de zelf geleerde overloopsets (zelfde stand op de baan; TegengesteldCommando als de twee geleerde standen verschillen)
            foreach (var (a1, s1, a2, s2) in Overloop651Lijst())
                if (!k.GekoppeldeWissels.Any(g => (g.Meester == a1 && g.Volger == a2) || (g.Meester == a2 && g.Volger == a1)))
                    k.GekoppeldeWissels.Add(new GekoppeldWisselpaar { Meester = a1, Volger = a2, TegengesteldCommando = s1 != s2 });
        }
        catch (Exception ex) { _log.Waarschuwing($"Blokvoorstel/wisselstraten konden niet berekend worden: {ex.Message}"); }
    }

    /// <summary>WAT: een kopie van de vondst waarin een nog niet gereden kant ("nog niet gereden") is aangevuld uit de gereden stappen bij dezelfde ingang met
    /// dit adres in die stand. WAAROM (BUG #425, rapport 18-11 10:58): bij wissel 13 na melder 24 (achteruit, vanaf 8) stond "afbuigend: geen melder bereikt",
    /// terwijl de loc daar met motor 13 afbuigend wel naar 14 en 129 gereden was (zie de vondst van motor 10 bij dezelfde ingang).</summary>
    private WisselVondst2 AangevuldeVondst425(WisselVondst2 v)
    {
        if (v.Rechtdoor is not null && v.Afbuigend is not null) return v;
        int? Zoek(bool afb) => _k.Stappen.Where(s => !s.Afgeleid && !s.Terug && s.Via == v.Via && s.Melder == v.Melder && s.Richting == v.Richting && s.Uitkomst > 0 && s.Stand.Contains(v.Adres) == afb)
            .GroupBy(s => s.Uitkomst).OrderByDescending(g => g.Sum(s => s.Aantal)).Select(g => (int?)g.Key).FirstOrDefault();
        return new WisselVondst2
        {
            Adres = v.Adres, Via = v.Via, Melder = v.Melder, Richting = v.Richting, Stand = v.Stand, Tijd = v.Tijd,
            Rechtdoor = v.Rechtdoor ?? Zoek(false), Afbuigend = v.Afbuigend ?? Zoek(true)
        };
    }

    /// <summary>Voegt de waarneming van vondst <paramref name="v"/> toe bij adres <paramref name="adres"/>. <paramref name="omgedraaid"/> = dit adres krijgt bij
    /// 'meester rechtdoor' het Dinamo-commando afbuigend (omgekeerd aangesloten volger), dus rechtdoor en afbuigend wisselen.</summary>
    private static void VoegWaarnemingToe(Baankaart k, int adres, WisselVondst2 v, bool omgedraaid, string voor)
    {
        var w = k.Wissels.FirstOrDefault(x => x.Adres == adres);
        if (w is null) { w = new WisselVondst { Adres = adres }; k.Wissels.Add(w); k.Wissels.Sort((a, b) => a.Adres.CompareTo(b.Adres)); }
        int? rd = omgedraaid ? v.Afbuigend : v.Rechtdoor;
        int? af = omgedraaid ? v.Rechtdoor : v.Afbuigend;
        string T(int? u) => u is int x ? StapUitkomst.Tekst(x) : "nog niet gereden";
        var ob = new WisselWaarneming
        {
            NaMelder = v.Melder, Via = v.Via > 0 ? v.Via : null, Richting = v.Richting,
            Configuratie = v.Stand.Count == 0 ? "alle rechtdoor" : "afbuigend: " + string.Join(", ", v.Stand),
            Toelichting = voor + $"Module 2: vanaf melder {v.Via} door melder {v.Melder} ({v.Richting.Tekst()}): rechtdoor -> {T(rd)}, afbuigend -> {T(af)}."
        };
        if (af == StapUitkomst.Kortsluiting && rd is int r1 && r1 > 0)
        { ob.Soort = WaarnemingSoort.KortsluitingBijOmzetten; ob.VolgendeBijRechtdoor = r1; }
        else if (rd == StapUitkomst.Kortsluiting && af is int a1 && a1 > 0)
        {
            // BUG #425 (rapport 18-11 10:58: "Adres 6 na melder 14 (achteruit), puntzijde, rechtdoor: doodlopend / onbekend"): rechtdoor gaf hier kortsluiting
            // (verkeerde poot); dat stond als 'puntzijde' en 'onbekend' in het rapport.
            ob.Soort = WaarnemingSoort.Splitsing; ob.VolgendeBijAfbuigend = a1; ob.KortsluitingBijRechtdoor = true;
        }
        else
        {
            ob.Soort = WaarnemingSoort.Splitsing;
            ob.VolgendeBijRechtdoor = rd is int r2 && r2 > 0 ? r2 : null;
            ob.VolgendeBijAfbuigend = af is int a2 && a2 > 0 ? a2 : null;
        }
        w.Waarnemingen.Add(ob);
    }
}
