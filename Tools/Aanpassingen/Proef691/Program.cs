using Baanverkenner.Kern;
using Baanverkenner.Kern.Simulatie;
// BUG #691 proef: <dll of "geen"> ; Marco's instellingen (niets gekoppeld/omgekeerd), echte aansluiting.
var map = Path.Combine(Path.GetTempPath(), "aanp691_" + Environment.ProcessId); Directory.CreateDirectory(map);
if (args[0] != "geen") File.Copy(args[0], Path.Combine(map, Path.GetFileName(args[0])));
Environment.SetEnvironmentVariable("AANPASSINGEN_MAP", map);
Environment.SetEnvironmentVariable("ERVARING_BESTAND", Path.Combine(map, "erv.json"));
MiniworldBaan.EchteAansluiting = true;
var sim = MiniworldBaan.Maak(true, int.Parse(args[1]));
var ins = new VerkenInstellingen { LocAdres = 5408, LocStappen = 28, Verkensnelheid = 12, Kruipsnelheid = 5, WisselAdresVan = 1, WisselAdresTot = 32, DinamoBlokken = "1-12", HoogsteMelder = 150 };
sim.VerbindenAsync("SIM").GetAwaiter().GetResult();
var klok = new VirtueleKlok(); klok.Getikt += sim.Tik;
var log = new VerkenLog(klok);
var v = new BaanVerkenner2(sim, ins, klok, log, (k, t) => Task.FromResult(true), new VerkenStatus { Instellingen = ins });
var t0 = klok.Nu; using var cts = new CancellationTokenSource();
klok.Getikt += nu => { if ((nu - t0).TotalHours > 12) cts.Cancel(); };
string einde = "klaar";
try { v.VoerUit(cts.Token).GetAwaiter().GetResult(); } catch (OperationCanceledException) { einde = "tijdslimiet"; } catch (Exception ex) { einde = "FOUT " + ex.Message; }
var r = log.Regels.Select(x => x.Tekst).ToList();
Console.WriteLine($"PROEF691 {args[0]} start {args[1]}: {einde} {(v.Kaart.Voltooid ? "voltooid" : "NIET-voltooid")} melders {v.Kaart.Melders.Count} min {(klok.Nu - t0).TotalMinutes:0} kortsl {r.Count(x => x.Contains("Rit klaar (Kortsluiting"))} vraag {r.Count(x => x.Contains("AAN MARCO"))} overloop [{string.Join(";", v.Kennis.Overloop651)}]");
foreach (var x in log.Regels.Where(x => x.Tekst.Contains("AANPASSING") || x.Tekst.Contains("NIET als overloop"))) Console.WriteLine("   " + VerkenLog.Opmaak(x));
Directory.Delete(map, true);
