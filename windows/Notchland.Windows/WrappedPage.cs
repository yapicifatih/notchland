using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Notchland;

/// Notchland Wrapped: seçilen dönemde ne kadar ve neyi dinlediğin. Mac'teki WrappedView'un karşılığı.
sealed class WrappedPage : PanelPage
{
    readonly Grid root = UI.Columns(UI.Px(168), UI.Px(18), UI.Star(), UI.Px(18), UI.Px(120));
    readonly StackPanel picker = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock total = UI.Text("", 28, Gradient, FontWeights.Black);
    readonly TextBlock caption = UI.Text("", 11, UI.Dim);
    readonly StackPanel facts = new() { VerticalAlignment = VerticalAlignment.Bottom };
    readonly StackPanel songs = new();
    readonly StackPanel artists = new();
    readonly FrameworkElement empty;

    static readonly LinearGradientBrush Gradient = MakeGradient();

    public override string Id => "wrapped";
    public override string Name => "Wrapped";
    public override string Glyph => "";
    public override FrameworkElement View => root;

    static ListeningPeriod Period
    {
        get => Enum.TryParse<ListeningPeriod>(Settings.Current.WrappedPeriod, out var p) ? p : ListeningPeriod.Week;
        set { Settings.Current.WrappedPeriod = value.ToString(); Settings.Current.Save(); }
    }

    public WrappedPage(IslandWindow w) : base(w)
    {
        // Sol: dönem seçici, toplam süre, küçük notlar.
        var pickerFrame = new Border
        {
            Background = UI.Brush(0x1AFFFFFF), CornerRadius = new CornerRadius(10), Padding = new Thickness(2),
            Child = picker, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6),
        };
        /// Uzun süreler sütuna sığmazsa küçülür (Mac'teki minimumScaleFactor).
        var totalBox = new Viewbox { Child = total, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        var overview = UI.Rows(UI.Auto, UI.Auto, UI.Auto, UI.Star());
        overview.Children.Add(pickerFrame.At(0));
        overview.Children.Add(totalBox.At(1));
        overview.Children.Add(caption.At(2));
        overview.Children.Add(facts.At(3));
        root.Children.Add(overview.At(0, 0));

        var songsBox = new StackPanel();
        songsBox.Children.Add(Header("En çok dinlenenler"));
        songsBox.Children.Add(songs);
        root.Children.Add(songsBox.At(0, 2));

        var artistsBox = new StackPanel();
        artistsBox.Children.Add(Header("Sanatçılar"));
        artistsBox.Children.Add(artists);
        root.Children.Add(artistsBox.At(0, 4));

        var emptyRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        emptyRow.Children.Add(UI.Glyph("", 12, UI.Dim));
        emptyRow.Children.Add(new Border { Width = 6 });
        emptyRow.Children.Add(UI.Text("Müzik çaldıkça özetin burada birikecek", 12, UI.Dim));
        empty = emptyRow;
        root.Children.Add(empty.At(0, 2, 3));

        W.Listening.Changed += () => { if (IsShown) Update(); };
    }

    protected override void OnShown() => Update();

    void Update()
    {
        var period = Period;
        var summary = W.Listening.Summarize(period);
        BuildPicker(period);

        total.Text = Duration(summary.Seconds);
        caption.Text = summary.SongCount > 0 ? $"müzik · {summary.SongCount} farklı şarkı" : "henüz dinleme yok";
        facts.Children.Clear();
        foreach (var fact in Facts(summary, period))
        {
            var t = UI.Text(fact, 10, UI.Brush(0x8CFFFFFF), FontWeights.Medium);
            t.Margin = new Thickness(0, 1, 0, 0);
            facts.Children.Add(t);
        }

        bool hasSongs = summary.TopSongs.Count > 0;
        empty.Visibility = hasSongs ? Visibility.Collapsed : Visibility.Visible;
        songs.Visibility = artists.Visibility = hasSongs ? Visibility.Visible : Visibility.Collapsed;
        ((FrameworkElement)songs.Parent).Visibility = ((FrameworkElement)artists.Parent).Visibility = songs.Visibility;

        songs.Children.Clear();
        for (int i = 0; i < summary.TopSongs.Count; i++) songs.Children.Add(SongRow(i, summary.TopSongs[i]));

        artists.Children.Clear();
        double top = Math.Max(1, summary.TopArtists.FirstOrDefault()?.Seconds ?? 1);
        foreach (var a in summary.TopArtists) artists.Children.Add(ArtistRow(a, top));
    }

    // MARK: - Parçalar

    void BuildPicker(ListeningPeriod selected)
    {
        picker.Children.Clear();
        foreach (var period in ListeningPeriods.All)
        {
            var p = period;
            bool on = p == selected;
            var label = UI.Text(p.Title(), 10, on ? UI.Black : UI.Brush(0x99FFFFFF), FontWeights.SemiBold);
            var b = UI.Clickable(label, () => { Period = p; Update(); }, on ? UI.Fg : Brushes.Transparent, 8, new Thickness(6, 2, 6, 2));
            if (on) b.Tag = UI.Fg;
            picker.Children.Add(b);
        }
    }

    FrameworkElement SongRow(int index, ListeningHistory.SongStat stat)
    {
        var g = UI.Columns(UI.Px(16), UI.Px(26), UI.Px(8), UI.Star(), UI.Auto);
        g.Margin = new Thickness(0, 0, 0, 6);
        var rank = UI.Text($"{index + 1}", 13, index == 0 ? Gradient : UI.Brush(0x73FFFFFF), FontWeights.Black);
        g.Children.Add(rank.At(0, 0));

        var art = W.Listening.Artwork(stat.Song);
        var cover = UI.RoundedImage(art, 26, 6);
        if (art == null) cover.Child = UI.Glyph(UI.G.Music, 11, UI.Dim);
        g.Children.Add(cover.At(0, 1));

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(UI.Text(stat.Song.Title, 12, UI.Fg, FontWeights.SemiBold));
        text.Children.Add(UI.Text(stat.Song.Artist, 10, UI.Dim));
        g.Children.Add(text.At(0, 3));

        var count = UI.Text(stat.Plays > 1 ? $"{stat.Plays}×" : Duration(stat.Seconds), 10, UI.Dim);
        count.Margin = new Thickness(4, 0, 0, 0);
        g.Children.Add(count.At(0, 4));
        return g;
    }

    static FrameworkElement ArtistRow(ListeningHistory.ArtistStat artist, double top)
    {
        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var line = UI.Columns(UI.Star(), UI.Auto);
        line.Children.Add(UI.Text(artist.Name, 11, UI.Fg, FontWeights.SemiBold).At(0, 0));
        var time = UI.Text(Duration(artist.Seconds), 9, UI.Dim);
        time.Margin = new Thickness(4, 0, 0, 0);
        line.Children.Add(time.At(0, 1));
        box.Children.Add(line);

        /// Çubuk, en çok dinlenen sanatçıya göre oranlanır.
        double fraction = Math.Clamp(artist.Seconds / top, 0.04, 1);
        var bar = UI.Columns(UI.Star(fraction), UI.Star(1 - fraction + 0.0001));
        bar.Height = 3;
        bar.Margin = new Thickness(0, 3, 0, 0);
        bar.Children.Add(new Border { Background = Gradient, CornerRadius = new CornerRadius(1.5) }.At(0, 0));
        box.Children.Add(bar);
        return box;
    }

    static TextBlock Header(string text)
    {
        var t = UI.Text(text.ToUpper(Tr), 9, UI.Brush(0x66FFFFFF), FontWeights.Bold);
        t.Margin = new Thickness(0, 0, 0, 6);
        return t;
    }

    // MARK: - Metinler

    public static string Duration(double seconds)
    {
        int minutes = (int)(seconds / 60);
        if (minutes < 60) return $"{minutes} dk";
        int hours = minutes / 60, rest = minutes % 60;
        return rest == 0 ? $"{hours} sa" : $"{hours} sa {rest} dk";
    }

    /// Özetin altındaki en fazla iki küçük not.
    static IEnumerable<string> Facts(ListeningHistory.Summary summary, ListeningPeriod period)
    {
        var facts = new List<string>();
        if (summary.Streak >= 2) facts.Add($"🔥 {summary.Streak} gündür her gün müzik");
        if (summary.PeakHour is int hour && period != ListeningPeriod.Today)
        {
            var label = $"{hour:00}:00";
            facts.Add(hour <= 5 ? $"🦉 Gece kuşu: en çok {label}" : $"⏰ En çok {label} civarı");
        }
        if (summary.TopSongs.FirstOrDefault() is { Plays: >= 3 } top && facts.Count < 2)
            facts.Add($"🔁 Favorin {top.Plays} kez çaldı");
        return facts.Take(2);
    }

    static LinearGradientBrush MakeGradient()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x73, 0xB3), 0));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xA6, 0x80, 0xFF), 0.5));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0x66, 0xBF, 0xFF), 1));
        b.Freeze();
        return b;
    }
}
