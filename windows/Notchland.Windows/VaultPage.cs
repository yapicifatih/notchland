using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Notchland;

/// Şifre kasası: kullanıcının elle girdiği ya da tarayıcıdan aktardığı hesap şifreleri. İki bölme halinde
/// gösterilir: üstte birlikte (tarayıcıdan/Claude ile) aktarılanlar, altta kullanıcının kendi eklediği.
/// Şifreler gizli gelir; göz düğmesi gösterir, kopyala pano geçmişine düşürmez, sekmeden çıkınca yeniden
/// gizlenir. [[Vault]]'ta DPAPI ile şifreli saklanır.
sealed class VaultPage : PanelPage
{
    readonly StackPanel sections = new();
    readonly Grid root;
    readonly ScrollViewer scroll;
    readonly ContentControl topHost = new();
    readonly List<WrapPanel> grids = new();
    readonly Vault vault = new();
    string? editing; // kaydın Id'si, yeni için "new"
    string? notice;  // içe aktarma sonrası kısa bildirim
    List<ImportRow>? importRows; // CSV'den gelen adaylar; seçim ekranı açıkken dolu
    bool loaded;

    /// CSV'den okunan, kullanıcının seçebildiği aday kayıt (şifre ekranda gösterilmez).
    sealed class ImportRow { public string Label = ""; public string? User; public string Pass = ""; public bool Pick = true; }

    public override string Id => "vault";
    public override string Name => "Şifreler";
    public override string Glyph => "\uE72E";
    public override FrameworkElement View => root;

    public VaultPage(IslandWindow w) : base(w)
    {
        root = UI.Rows(UI.Auto, UI.Star());
        topHost.Margin = new Thickness(0, 0, 0, 8);
        root.Children.Add(topHost.At(0));
        /// Kaydırma çubuğu üstte ▲ altta ▼ ok düğmeleriyle (paylaşılan [[UI]] yardımcısı); çok kayıt olunca işe yarar.
        scroll = UI.VScrollArrows(sections);
        root.Children.Add(scroll.At(1));
        scroll.SizeChanged += (_, _) => ApplyItemWidth();
    }

    protected override async void OnShown()
    {
        if (!loaded) { await vault.LoadAsync(); loaded = true; }
        if (IsShown) Build();
    }

    protected override void OnHidden() { editing = null; importRows = null; topHost.Content = null; sections.Children.Clear(); grids.Clear(); }

    void ApplyItemWidth()
    {
        /// -18: kaydırma çubuğu çıkınca daralan alana rağmen kartlar yine iki sütun kalsın.
        var wide = Math.Max(240, (scroll.ActualWidth - 18) / 2);
        foreach (var g in grids) g.ItemWidth = wide;
    }

    void Build()
    {
        if (importRows != null) { BuildImport(); return; }
        topHost.Content = editing == "new" ? Editor(null) : AddBar();
        sections.Children.Clear();
        grids.Clear();
        var ours = vault.Items.Where(e => e.Source != "manual").ToList();
        var mine = vault.Items.Where(e => e.Source == "manual").ToList();
        sections.Children.Add(Section("Birlikte eklediklerimiz", ours, "Tarayıcıdan aktardıklarımız burada görünecek"));
        sections.Children.Add(Section("Kendi eklediklerim", mine, "“Yeni şifre ekle” ile eklediklerin burada görünecek"));
        ApplyItemWidth();
    }

    FrameworkElement Section(string title, List<Vault.Entry> entries, string emptyNote)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var head = UI.Text(title, 12, UI.Fg, FontWeights.SemiBold);
        head.Margin = new Thickness(4, 0, 0, 6);
        panel.Children.Add(head);
        if (entries.Count == 0)
        {
            var note = UI.Text(emptyNote, 11, UI.Faint);
            note.Margin = new Thickness(4, 0, 0, 2);
            panel.Children.Add(note);
            return panel;
        }
        /// Site bazlı öbekle: her sitenin (twitter, instagram…) kendi başlığı olsun. Öbekleri kategoriye, sonra
        /// site adına göre sırala ki benzer siteler yine yakın dursun. Başlıkta kategori simgesi + site adı (+ sayı).
        foreach (var grp in entries.GroupBy(e => Brand(e.Label))
                                    .OrderBy(g => Cat(g.First().Label).order).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var glyph = Cat(grp.First().Label).glyph;
            var count = grp.Count();
            var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 6, 0, 5) };
            sub.Children.Add(UI.Glyph(glyph, 12, UI.Dim));
            sub.Children.Add(new Border { Width = 7 });
            sub.Children.Add(UI.Text(count > 1 ? $"{grp.Key} · {count}" : grp.Key, 11, UI.Dim, FontWeights.SemiBold));
            panel.Children.Add(sub);

            var wrap = new WrapPanel();
            grids.Add(wrap);
            foreach (var e in grp.OrderBy(x => x.User, StringComparer.OrdinalIgnoreCase))
                wrap.Children.Add(editing == e.Id ? Editor(e) : Display(e, glyph));
            panel.Children.Add(wrap);
        }
        return panel;
    }

    /// Etiketten site adını çıkarır (alt alan ve uzantıları atar): "twitter.com" → "Twitter",
    /// "giris.turkiye.gov.tr" → "Turkiye", "twitter (uygulama)" → "Twitter". Böylece her site kendi öbeği olur.
    static readonly HashSet<string> BrandFront = new(StringComparer.Ordinal) { "www","m","mobile","giris","login","logon","secure","accounts","account","passport","online","app","api","auth","ccs","bireysel","sikayet","store","help","support","create","myaccount","get","posta","hesap","katalog","esks","bys","ues","usis","eders","sonuc","ais","basvuru","mobileservice","android","onlinekampus","onlinekampus1","onlinekampus2","onlinekampus3","onlinekampus4","onlinekampus5" };
    static readonly HashSet<string> BrandEnd = new(StringComparer.Ordinal) { "com","net","org","edu","gov","co","io","me","tv","ai","it","ru","tr","app","html","srf","aspx","php","jsp","do" };
    static string Brand(string label)
    {
        var s = label.ToLowerInvariant().Replace("(uygulama)", "").Trim();
        s = Regex.Replace(s, @"^[a-z]+://", "");
        s = s.Split('/')[0].Split(':')[0];
        if (!s.Contains('.')) return Cap(s);
        var t = s.Split('.').Where(x => x.Length > 0 && !BrandFront.Contains(x)).ToList();
        while (t.Count > 1 && BrandEnd.Contains(t[^1])) t.RemoveAt(t.Count - 1);
        return Cap(t.Count > 0 ? t[^1] : s);
    }
    static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

    /// Etiketten kategori (sıra, başlık, simge). Simgeler Segoe MDL2 glyph'leri; renkli emoji her yerde çizilmiyor.
    static (int order, string title, string glyph) Cat(string label)
    {
        var s = label.ToLowerInvariant();
        bool M(string p) => Regex.IsMatch(s, p);
        if (M(@"yildiz|marmara|marun|bahcesehir|anadolu|pearson|researchgate|chegg|udemy|kahoot|piazza|comeng|muhendis|notbook|eba|tonguc|a305|ytukampus|ytuforum|urkund|transcribe|wayin|notegpt|teachable|vetis|yordam|akademi|turcademy|\bedu\b")) return (1, "Okul / eğitim", "\uE7BE");
        if (M(@"turkiye|osym|saglik|enabiz|mhrs|iskur|efatura|btk|istanbulkart|umraniye|edevlet|\bgov\b|sikayet")) return (2, "Devlet / resmi", "\uE7C1");
        if (M(@"instagram|twitter|facebook|messenger|linkedin|pinterest|tellonym|ask\.fm|\bask\b|discord|trandr|hornet")) return (3, "Sosyal medya", "\uE8F2");
        if (M(@"google|gmail|\blive\b|microsoft|yandex|hotmail|outlook|proton")) return (4, "Mail / hesap", "\uE715");
        if (M(@"netflix|disney|beinconnect|twitch|steam|epicgames|gain|sega|xhamster")) return (5, "Eğlence / yayın", "\uE714");
        if (M(@"trendyol|hepsiburada|amazon|boyner|decathlon|sahibinden|gittigidiyor|markafoni|yemeksepeti|tiklagelsin|istanbulbilisim|biletway|pinarsu|milleni|starbucks")) return (6, "Alışveriş / yemek", "\uE7BF");
        if (M(@"kitap|getpocket|nadirkitap|\bdr\b")) return (7, "Kitap / okuma", "\uE736");
        if (M(@"premierleague|fantasy|draft|fmscout|fmdataba|fm-arena|buildlineup|sortitoutsi|nesine|fifa")) return (8, "Futbol / oyun", "\uE7FC");
        if (M(@"binance|wordpress|markfolder")) return (9, "Finans / diğer", "\uE8C7");
        return (10, "Diğer", "\uE72E");
    }

    FrameworkElement AddBar()
    {
        var stack = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(UI.Pill("Yeni şifre ekle", () => { editing = "new"; Build(); }, "\uE710"));
        row.Children.Add(new Border { Width = 8 });
        row.Children.Add(UI.Pill("CSV'den içe aktar", ImportCsv, "\uE896"));
        stack.Children.Add(row);

        var help = UI.Text("Şifreler bu bilgisayarda şifreli saklanır (DPAPI; dışarı gönderilmez). Tek tek \u201cYeni şifre ekle\u201d ile eklersin; ya da Chrome/Edge'in \u201cŞifreleri dışa aktar\u201d CSV'sini \u201cCSV'den içe aktar\u201d ile seçip hangilerini ekleyeceğini tikleyerek alırsın. Üst bölme aktarılanlar, alt bölme kendi eklediklerin.", 11, UI.Faint);
        help.TextWrapping = TextWrapping.Wrap;
        help.Margin = new Thickness(4, 8, 8, 0);
        stack.Children.Add(help);

        if (notice != null)
        {
            var n = UI.Text(notice, 11, UI.Green, FontWeights.SemiBold);
            n.Margin = new Thickness(4, 6, 0, 0);
            stack.Children.Add(n);
        }
        return stack;
    }

    /// Chrome/Edge'in "Şifreleri dışa aktar" CSV'sini seçtirip "Birlikte eklediklerimiz"e aktarır. Dosya diskten
    /// okunur; şifreler ekrana yazılmaz, yalnızca kasaya (şifreli) eklenir.
    async void ImportCsv()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Tarayıcı şifre CSV'si seç (Chrome/Edge)",
            Filter = "CSV dosyaları (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var rows = ParseCsv(await File.ReadAllTextAsync(dlg.FileName));
            if (rows.Count < 2) { ShowNotice("CSV boş görünüyor"); return; }
            var header = rows[0];
            int Ix(string n) { for (int i = 0; i < header.Length; i++) if (string.Equals(header[i].Trim(), n, StringComparison.OrdinalIgnoreCase)) return i; return -1; }
            int ni = Ix("name"), ui = Ix("url"), usi = Ix("username"), pi = Ix("password");
            if (pi < 0) { ShowNotice("Beklenen CSV değil (password sütunu yok)"); return; }
            var list = new List<(string, string?, string)>();
            for (int r = 1; r < rows.Count; r++)
            {
                var row = rows[r];
                if (row.Length <= pi) continue;
                string Get(int ix) => ix >= 0 && ix < row.Length ? row[ix] : "";
                list.Add((SiteFromCsv(Get(ni), Get(ui)), Get(usi), row[pi]));
            }

            /// Zaten kasada olanı ve dosya içindeki tekrarları/boş şifreyi ele; kalanı seçim ekranına taşı.
            var have = new HashSet<string>(vault.Items.Select(x => DedupKey(x.Label, x.User, x.Pass)));
            var seen = new HashSet<string>();
            var cand = new List<ImportRow>();
            foreach (var (label, user, pass) in list)
            {
                if (string.IsNullOrEmpty(pass)) continue;
                var u = string.IsNullOrWhiteSpace(user) ? null : user.Trim();
                var k = DedupKey(label, u, pass);
                if (have.Contains(k) || !seen.Add(k)) continue;
                cand.Add(new ImportRow { Label = label.Trim(), User = u, Pass = pass, Pick = true });
            }
            if (cand.Count == 0) { ShowNotice("Aktarılacak yeni kayıt yok (hepsi zaten var ya da boş)"); return; }
            importRows = cand;
            Build();
        }
        catch (Exception ex) { Program.Log(ex); ShowNotice("CSV okunamadı"); }
    }

    static string DedupKey(string label, string? user, string pass) => label.Trim() + "\n" + (user ?? "") + "\n" + pass;

    /// CSV seçim ekranı: adaylar tikli listelenir (şifre gösterilmez), istenmeyenin tiki kaldırılır, sonra eklenir.
    void BuildImport()
    {
        int picked = importRows!.Count(r => r.Pick);
        var bar = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(UI.Pill($"Seçilenleri ekle ({picked})", DoImport, "\uE73E"));
        row.Children.Add(new Border { Width = 8 });
        row.Children.Add(UI.Pill("Tümünü seç", () => { foreach (var r in importRows!) r.Pick = true; Build(); }, "\uE762"));
        row.Children.Add(new Border { Width = 8 });
        row.Children.Add(UI.Pill("Hiçbiri", () => { foreach (var r in importRows!) r.Pick = false; Build(); }, "\uE738"));
        row.Children.Add(new Border { Width = 8 });
        row.Children.Add(UI.Pill("Vazgeç", () => { importRows = null; Build(); }, "\uE711"));
        bar.Children.Add(row);
        var help = UI.Text($"{importRows!.Count} yeni kayıt bulundu. İstemediğin kayıtların tikini kaldır, sonra “Seçilenleri ekle”ye bas. Şifreler gösterilmez.", 11, UI.Faint);
        help.TextWrapping = TextWrapping.Wrap;
        help.Margin = new Thickness(4, 8, 8, 0);
        bar.Children.Add(help);
        topHost.Content = bar;

        sections.Children.Clear();
        grids.Clear();
        foreach (var grp in importRows!.GroupBy(r => Brand(r.Label))
                                       .OrderBy(g => Cat(g.First().Label).order).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 6, 0, 5) };
            sub.Children.Add(UI.Glyph(Cat(grp.First().Label).glyph, 12, UI.Dim));
            sub.Children.Add(new Border { Width = 7 });
            sub.Children.Add(UI.Text(grp.Key, 11, UI.Dim, FontWeights.SemiBold));
            sections.Children.Add(sub);

            var wrap = new WrapPanel();
            grids.Add(wrap);
            foreach (var r in grp.OrderBy(x => x.User, StringComparer.OrdinalIgnoreCase))
                wrap.Children.Add(ImportCard(r));
            sections.Children.Add(wrap);
        }
        ApplyItemWidth();
    }

    FrameworkElement ImportCard(ImportRow r)
    {
        var chk = UI.Glyph(r.Pick ? "\uE73A" : "\uE739", 16, r.Pick ? UI.Green : UI.Faint);
        chk.Margin = new Thickness(0, 0, 10, 0);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(UI.Text(r.Label, 13, UI.Fg, FontWeights.SemiBold));
        if (r.User != null) texts.Children.Add(UI.Text(r.User, 11, UI.Dim));
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(chk);
        line.Children.Add(texts);
        var card = UI.Clickable(line, () => { r.Pick = !r.Pick; Build(); }, UI.Card, 10, new Thickness(12, 8, 12, 8));
        card.Margin = new Thickness(0, 0, 8, 8);
        return card;
    }

    async void DoImport()
    {
        var picks = importRows!.Where(r => r.Pick).Select(r => (r.Label, r.User, r.Pass)).ToList();
        importRows = null;
        if (picks.Count == 0) { ShowNotice("Hiçbir kayıt seçilmedi"); return; }
        var (added, skipped) = await vault.ImportAsync(picks, "birlikte");
        ShowNotice($"{added} kayıt aktarıldı" + (skipped > 0 ? $", {skipped} atlandı" : ""));
    }

    void ShowNotice(string text)
    {
        notice = text;
        Build();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) => { timer.Stop(); notice = null; if (IsShown) Build(); };
        timer.Start();
    }

    /// CSV satırından okunabilir site adı: web ise alan adı (www/m atılır), uygulama (android://) ise "Marka (uygulama)".
    static string SiteFromCsv(string name, string url)
    {
        if (url.StartsWith("android://", StringComparison.OrdinalIgnoreCase) || !url.Contains("://"))
        {
            var pkg = name;
            var m = Regex.Match(url, @"@([^/]+)/");
            if (m.Success) pkg = m.Groups[1].Value;
            return Brand(pkg) + " (uygulama)";
        }
        var host = Regex.Replace(url, @"^[a-z]+://", "", RegexOptions.IgnoreCase).Split('/')[0].Split(':')[0];
        host = Regex.Replace(host, @"^(www|m|mobile)\.", "", RegexOptions.IgnoreCase);
        return host.Length > 0 ? host : name;
    }

    /// Basit CSV çözümleyici (tırnaklı alanlar ve "" kaçışı dahil).
    static List<string[]> ParseCsv(string text)
    {
        var rows = new List<string[]>();
        var cur = new List<string>();
        var sb = new StringBuilder();
        bool q = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (q)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; } else q = false; }
                else sb.Append(c);
            }
            else if (c == '"') q = true;
            else if (c == ',') { cur.Add(sb.ToString()); sb.Clear(); }
            else if (c == '\n') { cur.Add(sb.ToString()); sb.Clear(); rows.Add(cur.ToArray()); cur = new List<string>(); }
            else if (c != '\r') sb.Append(c);
        }
        if (sb.Length > 0 || cur.Count > 0) { cur.Add(sb.ToString()); rows.Add(cur.ToArray()); }
        return rows;
    }

    FrameworkElement Display(Vault.Entry entry, string glyph)
    {
        var label = UI.Text(entry.Label, 13, UI.Fg, FontWeights.SemiBold);
        label.ToolTip = entry.Label;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(label);
        if (entry.User is string user) text.Children.Add(UI.Text("\uE77B  " + user, 11, UI.Dim));
        var detail = UI.Text("", 12, UI.Dim);
        text.Children.Add(detail);

        var g = UI.Columns(UI.Auto, UI.Px(10), UI.Star(), UI.Auto);
        g.Children.Add(UI.Glyph(glyph, 14, UI.Faint).At(0, 0));
        g.Children.Add(text.At(0, 2));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        PasswordButtons(detail, () => entry.Pass, buttons, entry.Id);
        g.Children.Add(buttons.At(0, 3));

        var card = UI.CardBox(g, new Thickness(12, 7, 6, 7));
        card.Margin = new Thickness(0, 0, 8, 8);
        card.MinHeight = 48;
        return card;
    }

    void PasswordButtons(TextBlock detail, Func<string> read, StackPanel buttons, string id)
    {
        const string Hidden = "••••••••";
        detail.Text = Hidden;
        bool shown = false;
        var eye = UI.Glyph("\uE7B3", 14, UI.Dim);
        var copyGlyph = UI.Glyph("\uE8C8", 14, UI.Dim);
        void Toggle()
        {
            shown = !shown;
            if (shown) { detail.Text = read(); detail.FontFamily = new FontFamily("Consolas"); detail.Foreground = UI.Fg; }
            else { detail.Text = Hidden; detail.FontFamily = UI.Font; detail.Foreground = UI.Dim; }
            eye.Foreground = shown ? UI.Fg : UI.Dim;
        }
        void Copy()
        {
            if (!CopyPrivately(read())) return;
            copyGlyph.Text = "\uE73E";
            copyGlyph.Foreground = UI.Green;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            t.Tick += (_, _) => { t.Stop(); copyGlyph.Text = "\uE8C8"; copyGlyph.Foreground = UI.Dim; };
            t.Start();
        }
        buttons.Children.Add(UI.Clickable(eye, Toggle, padding: new Thickness(7), tip: "Şifreyi göster / gizle"));
        buttons.Children.Add(UI.Clickable(copyGlyph, Copy, padding: new Thickness(7), tip: "Şifreyi kopyala"));
        buttons.Children.Add(UI.IconButton("\uE70F", () => { editing = id; Build(); }, 13, "Düzenle", UI.Dim));
        buttons.Children.Add(UI.IconButton("\uE74D", async () => { await vault.RemoveAsync(id); Build(); }, 13, "Kaydı sil", UI.Dim));
    }

    FrameworkElement Editor(Vault.Entry? entry)
    {
        var stack = new StackPanel();
        stack.Children.Add(UI.Text(entry == null ? "Yeni şifre" : "Düzenle", 13, UI.Fg, FontWeights.SemiBold));
        var (lc, lb) = UI.Input("Ad (ör. Instagram, Okul maili)");
        lb.Text = entry?.Label ?? ""; lc.Margin = new Thickness(0, 8, 0, 0); lb.GotKeyboardFocus += (_, _) => W.Activate();
        stack.Children.Add(lc);
        var (uc, ub) = UI.Input("Kullanıcı adı / e-posta (isteğe bağlı)");
        ub.Text = entry?.User ?? ""; uc.Margin = new Thickness(0, 8, 0, 0); ub.GotKeyboardFocus += (_, _) => W.Activate();
        stack.Children.Add(uc);
        var (pc, pb) = UI.Input("Şifre");
        pb.Text = entry?.Pass ?? ""; pc.Margin = new Thickness(0, 8, 0, 0); pb.GotKeyboardFocus += (_, _) => W.Activate();
        stack.Children.Add(pc);

        async void Save()
        {
            var label = lb.Text; var pass = pb.Text;
            if (string.IsNullOrWhiteSpace(label) || string.IsNullOrEmpty(pass)) { editing = null; Build(); return; }
            if (entry == null) await vault.AddAsync(label, ub.Text, pass);
            else await vault.UpdateAsync(entry.Id, label, ub.Text, pass);
            editing = null; Build();
        }
        pb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Save(); e.Handled = true; } };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(UI.Pill("Kaydet", Save, "\uE74E"));
        row.Children.Add(new Border { Width = 6 });
        row.Children.Add(UI.Pill("Vazgeç", () => { editing = null; Build(); }, UI.G.Close));
        stack.Children.Add(row);

        var card = UI.CardBox(stack, new Thickness(12, 10, 12, 10));
        card.Margin = new Thickness(0, 0, 8, 8);
        lb.Loaded += (_, _) => { W.Activate(); lb.Focus(); };
        return card;
    }

    /// Şifre ne Notchland'in ne de Windows'un pano geçmişine (Win+V, bulut) düşer.
    static bool CopyPrivately(string text)
    {
        var d = new DataObject();
        d.SetText(text, TextDataFormat.UnicodeText);
        foreach (var flag in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
            d.SetData(flag, new MemoryStream(new byte[4]));
        try { Clipboard.SetDataObject(d, true); return true; }
        catch (Exception ex) { Program.Log(ex); return false; }
    }
}
