using System.Windows;

namespace Modeltreinbesturing;

public partial class BaanControleDialog : Window
{
    public BaanControleDialog(BlokBeheerder blokBeheerder, BaanOntwerpBeheerder baanBeheerder, TreinrouteBeheerder routeBeheerder, WisselstraatBeheerder? wisselstraatBeheerder = null)
    {
        InitializeComponent();
        var meldingen = new BaanControleBeheerder().VoerControleUit(blokBeheerder, baanBeheerder, routeBeheerder, wisselstraatBeheerder);
        // BUG #485: de tekening naast de nieuwste baankaart van de Baanverkenner leggen (losse uiteinden, wissels die niet op de weg liggen, enz.)
        var kaart = Baanverkenner.Kern.BaankaartOverdracht.LaatsteKaart(out var bron);
        meldingen.AddRange(TekeningKaartControle.Controleer(blokBeheerder, baanBeheerder, kaart, wisselstraatBeheerder?.Wisselstraten));
        meldingen.Add(new BaanControleMelding("Info", kaart is null
            ? "Geen baankaart van de Baanverkenner gevonden: de tekening is niet met de echte baan vergeleken."
            : $"Tekening vergeleken met de baankaart uit {System.IO.Path.GetFileName(bron)} ({kaart.Bijgewerkt:dd-MM-yyyy HH:mm})."));

        SamenvattingTekst.Text = meldingen.Count == 0
            ? "Geen bijzonderheden gevonden."
            : $"{meldingen.Count} punt(en) gevonden om naar te kijken.";
        MeldingenLijst.ItemsSource = meldingen.Select(m => $"[{m.Ernst}] {m.Omschrijving}").ToList();
    }

    /// <summary>Toont een kant-en-klare lijst meldingen onder een eigen titel en uitleg
    /// (gebruikt door "Baankaart vergelijken").</summary>
    public BaanControleDialog(string titel, string uitleg, List<BaanControleMelding> meldingen)
    {
        InitializeComponent();
        Title = titel;
        UitlegTekst.Text = uitleg;
        SamenvattingTekst.Text = meldingen.Count == 0
            ? "Geen verschillen gevonden."
            : $"{meldingen.Count} punt(en) gevonden om naar te kijken.";
        MeldingenLijst.ItemsSource = meldingen.Select(m => $"[{m.Ernst}] {m.Omschrijving}").ToList();
    }

    private void Sluiten_Click(object sender, RoutedEventArgs e) => Close();
}
