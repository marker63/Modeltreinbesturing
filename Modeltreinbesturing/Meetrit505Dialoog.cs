using System.Windows;
using System.Windows.Controls;
using Modeltreinbesturing.Model;

namespace Modeltreinbesturing;

/// <summary>
/// WAT (BUG #505): klein venster voor de meetrit "Sectielengtes meten": welke loc (alleen locs die op de baan staan), welke vaste stap en welke
/// rijrichting. Laat bij elke keuze de snelheid uit de ijking zien. Geen XAML nodig (alles in code), zodat het venster klein en los blijft.
/// WAAROM (Marco 7-12 16:37): de loc moet op één vaste snelheid in één richting rijden; die kiest Marco zelf.
/// </summary>
public static class Meetrit505Dialoog
{
    /// <summary>Toont het venster. Null = geannuleerd.</summary>
    public static (Trein Loc, int Stap, bool Vooruit)? Vraag(Window eigenaar, List<Trein> locs, Func<Trein, Blok> blokVan)
    {
        var venster = new Window
        {
            Title = "Sectielengtes meten",
            Owner = eigenaar,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
        };
        var paneel = new StackPanel { Margin = new Thickness(12), MinWidth = 380 };
        paneel.Children.Add(new TextBlock
        {
            Text = "De loc rijdt op één vaste stap, altijd in dezelfde richting, zonder te stoppen door de blokken tot alle secties die hij in die richting " +
                   "bereikt gemeten zijn. Lengtes die je zelf hebt ingevuld blijven staan. Er mag geen andere rit actief zijn.",
            TextWrapping = TextWrapping.Wrap, MaxWidth = 380, Margin = new Thickness(0, 0, 0, 10)
        });

        paneel.Children.Add(new TextBlock { Text = "Loc:" });
        var locKeuze = new ComboBox { Margin = new Thickness(0, 2, 0, 8) };
        foreach (var t in locs) locKeuze.Items.Add(new ComboBoxItem { Content = $"{t.Omschrijving} ({t.DecoderAdres}) in blok {blokVan(t).Nummer}{(t.GebruikGeijkteSnelheid ? "" : " - niet geijkt")}", Tag = t });
        paneel.Children.Add(locKeuze);

        paneel.Children.Add(new TextBlock { Text = "Vaste stap:" });
        var stapBox = new TextBox { Margin = new Thickness(0, 2, 0, 2), Width = 60, HorizontalAlignment = HorizontalAlignment.Left };
        paneel.Children.Add(stapBox);
        var snelheidTekst = new TextBlock { Foreground = System.Windows.Media.Brushes.DarkSlateGray, Margin = new Thickness(0, 0, 0, 8) };
        paneel.Children.Add(snelheidTekst);

        paneel.Children.Add(new TextBlock { Text = "Rijrichting (zoals in het programma; de loc keert onderweg nooit):" });
        var richtingKeuze = new ComboBox { Margin = new Thickness(0, 2, 0, 10) };
        richtingKeuze.Items.Add("vooruit");
        richtingKeuze.Items.Add("achteruit");
        paneel.Children.Add(richtingKeuze);

        var knoppen = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var start = new Button { Content = "Start meetrit", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), IsDefault = true };
        var annuleer = new Button { Content = "Annuleren", Padding = new Thickness(10, 3, 10, 3), IsCancel = true };
        knoppen.Children.Add(start);
        knoppen.Children.Add(annuleer);
        paneel.Children.Add(knoppen);
        venster.Content = paneel;

        Trein? Loc() => (locKeuze.SelectedItem as ComboBoxItem)?.Tag as Trein;
        void ToonSnelheid()
        {
            if (Loc() is not Trein t || !int.TryParse(stapBox.Text, out int stap)) { snelheidTekst.Text = ""; return; }
            double v = Remplanner.CmPerSeconde(t.Stappentabel, t.StappentabelSchaal, stap);
            snelheidTekst.Text = v > 0 ? $"Stap {stap} = {v:0.0} cm/s ({v * 0.036 * t.StappentabelSchaal:0} km/u schaal)" : "Voor deze stap is geen snelheid bekend: ijk de loc eerst.";
        }
        locKeuze.SelectionChanged += (_, _) =>
        {
            if (Loc() is not Trein t) return;
            // standaard: de stap die het dichtst bij 15 cm/s ligt (rustig, maar niet zo langzaam dat de loc hapert)
            int beste = 8;
            double besteVerschil = double.MaxValue;
            for (int st = 1; st <= Math.Max(14, t.DecoderStappen); st++)
            {
                double v = Remplanner.CmPerSeconde(t.Stappentabel, t.StappentabelSchaal, st);
                if (v > 0 && Math.Abs(v - 15) < besteVerschil) { besteVerschil = Math.Abs(v - 15); beste = st; }
            }
            stapBox.Text = beste.ToString();
            bool vooruit = t.LaatsteRichtingVooruit is bool r && t.LaatsteRichtingBlokNummer == blokVan(t).Nummer ? r : true;
            richtingKeuze.SelectedIndex = vooruit ? 0 : 1;
            ToonSnelheid();
        };
        stapBox.TextChanged += (_, _) => ToonSnelheid();
        locKeuze.SelectedIndex = Math.Max(0, locs.FindIndex(t => t.GebruikGeijkteSnelheid));

        (Trein, int, bool)? resultaat = null;
        start.Click += (_, _) =>
        {
            if (Loc() is not Trein t || !int.TryParse(stapBox.Text, out int stap) || stap <= 0 || stap > t.DecoderStappen)
            {
                MessageBox.Show(venster, "Kies een loc en een geldige stap.", "Sectielengtes meten", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            resultaat = (t, stap, richtingKeuze.SelectedIndex != 1);
            venster.DialogResult = true;
        };
        return venster.ShowDialog() == true ? resultaat : null;
    }
}
