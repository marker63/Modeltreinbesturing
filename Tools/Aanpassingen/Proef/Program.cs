using Baanverkenner.Kern;
using Baanverkenner.Kern.Simulatie;

// BUG #666 PROEF. Gebruik: dotnet run --project Tools/Aanpassingen/Proef -- <voorbeeld.dll> <fout.dll>
// Verloop (virtuele tijd): 5 min voorbeeld erin, 15 min fout erin, 25 min fout vervangen door een kopie van voorbeeld (andere naam binnenin -> 'vervangen'),
// 35 min voorbeeld weghalen. Daarna moet de verkenning gewoon voltooid zijn en moeten alle gebeurtenissen in het logboek staan.
var voorbeeld = args[0]; var fout = args[1];
var map = Path.Combine(Path.GetTempPath(), "aanpassingen_proef_" + Environment.ProcessId);
Directory.CreateDirectory(map);
Environment.SetEnvironmentVariable("AANPASSINGEN_MAP", map);
var erv = Path.Combine(map, "..", $"ervaring_proef_{Environment.ProcessId}.json");
Environment.SetEnvironmentVariable("ERVARING_BESTAND", erv);
MiniworldBaan.EchteAansluiting = true;
var sim = MiniworldBaan.Maak(true, 13);
var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 14, DinamoBlokken = "1-12",
    KruisMotoren = "10+13", HoogsteMelder = 150, GekoppeldeWissels = "5+6,2+1", OmgekeerdAangesloten = "6,9" };
sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
var log = new VerkenLog(klok);
var v = new BaanVerkenner2(sim, ins, klok, log, (k, t) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
var t0 = klok.Nu; int fase = 0;
using var cts = new CancellationTokenSource();
klok.Getikt += nu =>
{
    var min = (nu - t0).TotalMinutes;
    if (min > 12 * 60) cts.Cancel();
    try
    {
        if (fase == 0 && min >= 5) { File.Copy(voorbeeld, Path.Combine(map, "aanpassing_voorbeeld.dll")); fase++; Thread.Sleep(1100); }
        else if (fase == 1 && min >= 15) { File.Copy(fout, Path.Combine(map, "aanpassing_fout.dll")); fase++; Thread.Sleep(1100); }
        else if (fase == 2 && min >= 25) { File.Copy(voorbeeld, Path.Combine(map, "aanpassing_fout.dll"), true); fase++; Thread.Sleep(1100); }
        else if (fase == 3 && min >= 35) { File.Delete(Path.Combine(map, "aanpassing_voorbeeld.dll")); fase++; Thread.Sleep(1100); }
    }
    catch (Exception ex) { Console.WriteLine("proef: " + ex.Message); }
};
string einde = "klaar";
try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT " + ex; }
var r = log.Regels.Select(x => x.Tekst).ToList();
int Tel(string s) => r.Count(x => x.Contains(s));
Console.WriteLine($"PROEF666: {einde} {(v.Kaart.Voltooid ? "voltooid" : "NIET-voltooid")} melders {v.Kaart.Melders.Count} min {(klok.Nu - t0).TotalMinutes:0} fase {fase}");
Console.WriteLine($"  ingeladen {Tel("AANPASSING INGELADEN")}  vervangen {Tel("is vervangen")}  weggehaald {Tel("is weggehaald")}  fouten {Tel("gaf een fout in")}  uitgezet {Tel("drie fouten")}  overslaan {Tel("-> overslaan")}  zet {Tel("LusDrempel = 2")}/{Tel("LusDrempel = 3")}  stop-voorbeeld {Tel("voorbeeld stopt")}");
foreach (var x in log.Regels.Where(x => x.Tekst.Contains("AANPASSING"))) Console.WriteLine("   " + VerkenLog.Opmaak(x));
bool ok = Tel("AANPASSING INGELADEN") == 3 && Tel("is vervangen") == 1 && Tel("is weggehaald") == 1 && Tel("drie fouten") == 1 && Tel("-> overslaan") == 1 && Tel("voorbeeld stopt") == 2 && einde == "klaar";
Console.WriteLine(ok ? "PROEF666 OK" : "PROEF666 NIET OK");
Directory.Delete(map, true);
return ok ? 0 : 1;
