using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Notchland;

/// Kayıtlı Wi-Fi ağları ve şifreleri. Sıradan ağların şifresini Windows'tan okur; eduroam gibi kurumsal ağlarda
/// Windows şifreyi vermediği için kullanıcı bir kez elle girer (şifreli saklanır). Şifreler gizli gelir; göz
/// düğmesi gösterir, sekmeden çıkınca yeniden gizlenir.
sealed class WifiPage : PanelPage
{
    readonly WrapPanel list = new();
    readonly Grid root;
    readonly ScrollViewer scroll;
    readonly WifiSecrets secrets = new();
    List<WifiProfiles.Network> networks = new();
    string? editing;
    bool loaded;

    public override string Id => "wifi";
    public override string Name => "Wi-Fi şifreleri";
    public override string Glyph => "\uE701";
    public override FrameworkElement View => root;

    public WifiPage(IslandWindow w) : base(w)
    {
        var intro = UI.Text("Bu bölme, daha önce bu bilgisayarda bağlandığın Wi-Fi ağlarının şifrelerini görmen içindir — yeni ağ eklemene gerek yok, ağlar kendiliğinden listelenir (bağlı olan başta, yeşil). Şifreyi görmek için göz düğmesine, kopyalamak için yanındakine bas; şifre Windows'tan o an okunur, bir yere kaydedilmez. Yalnızca eduroam gibi kurumsal ağlarda Windows şifreyi vermez; onlarda \u201cKendim kaydet\u201d ile kullanıcı adı ve şifreni bir kez girersin.", 11, UI.Faint);
        intro.TextWrapping = TextWrapping.Wrap;
        intro.Margin = new Thickness(4, 0, 8, 8);

        scroll = UI.VScrollArrows(list);
        root = UI.Rows(UI.Auto, UI.Star());
        root.Children.Add(intro.At(0));
        root.Children.Add(scroll.At(1));
        /// -18: kaydırma çubuğu çıkınca daralan alana rağmen iki sütun kalsın.
        scroll.SizeChanged += (_, _) => list.ItemWidth = Math.Max(240, (scroll.ActualWidth - 18) / 2);
    }

    protected override async void OnShown()
    {
        if (!loaded) { await secrets.LoadAsync(); loaded = true; }
        try { networks = await Task.Run(WifiProfiles.All); }
        catch (Exception ex) { Program.Log(ex); networks = new(); }
        if (IsShown) Build();
    }

    /// Şifreler ekranda ve bellekteki görünümde kalmasın.
    protected override void OnHidden() { editing = null; list.Children.Clear(); }

    void Build()
    {
        list.Children.Clear();
        if (networks.Count == 0)
        {
            var hint = UI.Text("Bu bilgisayarda kayıtlı Wi-Fi ağı yok", 12, UI.Faint);
            hint.Margin = new Thickness(4, 4, 0, 0);
            list.Children.Add(hint);
            return;
        }
        foreach (var n in networks)
            list.Children.Add(editing == n.Name ? Editor(n) : Display(n));
    }

    FrameworkElement Display(WifiProfiles.Network network)
    {
        var saved = secrets.Get(network.Name);
        var name = UI.Text(network.Name, 13, UI.Fg, FontWeights.SemiBold);
        name.ToolTip = network.Name;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        if (saved?.User is string user) text.Children.Add(UI.Text("\uE77B  " + user, 11, UI.Dim));
        var detail = UI.Text("", 12, UI.Dim);
        text.Children.Add(detail);

        var g = UI.Columns(UI.Auto, UI.Px(10), UI.Star(), UI.Auto);
        g.Children.Add(UI.Glyph("\uE701", 15, network.Connected ? UI.Green : UI.Faint).At(0, 0));
        g.Children.Add(text.At(0, 2));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        if (saved != null)
            PasswordButtons(detail, () => saved.Pass, buttons, network.Name);
        else if (network.Security == WifiProfiles.Security.Password)
            PasswordButtons(detail, () => WifiProfiles.Password(network), buttons, null);
        else if (network.Security == WifiProfiles.Security.Enterprise)
        {
            detail.Text = "Kurumsal ağ · okul/kurum hesabınla girilir";
            buttons.Children.Add(UI.Pill("Kendim kaydet", () => { editing = network.Name; Build(); }, "\uE710"));
        }
        else detail.Text = "Şifresiz ağ";

        /// eduroam gibi ağlar her cihazda ayrı kuruluyor; tablet/telefonda takılmasın diye kısa bir hatırlatma.
        if (network.Security == WifiProfiles.Security.Enterprise)
        {
            var hint = UI.Text("Başka cihazda bağlanırken: CA sertifikası → “Doğrulama yapma” seç", 10, UI.Faint);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(hint);
        }
        g.Children.Add(buttons.At(0, 3));
        var card = UI.CardBox(g, new Thickness(12, 7, 6, 7));
        card.Margin = new Thickness(0, 0, 8, 8);
        card.MinHeight = 48;
        return card;
    }

    /// Göz (göster/gizle) ve kopyala; elle kaydedilmişse ayrıca düzenle ve sil.
    void PasswordButtons(TextBlock detail, Func<string?> read, StackPanel buttons, string? savedSsid)
    {
        const string Hidden = "••••••••";
        detail.Text = Hidden;
        bool shown = false;
        var eye = UI.Glyph("\uE7B3", 14, UI.Dim);
        var copyGlyph = UI.Glyph("\uE8C8", 14, UI.Dim);
        /// Windows şifreyi vermezse (kurumsal/kısıtlı) satırda yazsın; boş görünmesin.
        string? Read()
        {
            var password = read();
            if (password == null) { detail.Text = "Windows şifreyi vermedi"; detail.FontFamily = UI.Font; detail.Foreground = UI.Dim; shown = false; }
            return password;
        }
        void Toggle()
        {
            if (!shown && Read() is string password)
            {
                shown = true;
                detail.Text = password;
                detail.FontFamily = new FontFamily("Consolas");
                detail.Foreground = UI.Fg;
            }
            else if (shown)
            {
                shown = false;
                detail.Text = Hidden;
                detail.FontFamily = UI.Font;
                detail.Foreground = UI.Dim;
            }
            eye.Foreground = shown ? UI.Fg : UI.Dim;
        }
        void Copy()
        {
            if (Read() is not string password || !CopyPrivately(password)) return;
            copyGlyph.Text = "\uE73E";
            copyGlyph.Foreground = UI.Green;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            t.Tick += (_, _) => { t.Stop(); copyGlyph.Text = "\uE8C8"; copyGlyph.Foreground = UI.Dim; };
            t.Start();
        }
        buttons.Children.Add(UI.Clickable(eye, Toggle, padding: new Thickness(7), tip: "Şifreyi göster / gizle"));
        buttons.Children.Add(UI.Clickable(copyGlyph, Copy, padding: new Thickness(7), tip: "Şifreyi kopyala"));
        if (savedSsid != null)
        {
            buttons.Children.Add(UI.IconButton("\uE70F", () => { editing = savedSsid; Build(); }, 13, "Düzenle", UI.Dim));
            buttons.Children.Add(UI.IconButton("\uE74D", async () => { await secrets.RemoveAsync(savedSsid); Build(); }, 13, "Kaydı sil", UI.Dim));
        }
    }

    /// Kullanıcının kendi girdiği kimlik bilgisi (kurumsal ağlarda kullanıcı adı + şifre).
    FrameworkElement Editor(WifiProfiles.Network network)
    {
        var saved = secrets.Get(network.Name);
        bool showUser = network.Security == WifiProfiles.Security.Enterprise;
        var stack = new StackPanel();
        stack.Children.Add(UI.Text(network.Name, 13, UI.Fg, FontWeights.SemiBold));

        TextBox? userBox = null;
        if (showUser)
        {
            var (uc, ub) = UI.Input("Kullanıcı adı (ör. okul numarası)");
            ub.Text = saved?.User ?? "";
            uc.Margin = new Thickness(0, 8, 0, 0);
            ub.GotKeyboardFocus += (_, _) => W.Activate();
            userBox = ub;
            stack.Children.Add(uc);
        }
        var (pc, pb) = UI.Input("Şifre");
        pb.Text = saved?.Pass ?? "";
        pc.Margin = new Thickness(0, 8, 0, 0);
        pb.GotKeyboardFocus += (_, _) => W.Activate();
        stack.Children.Add(pc);

        async void Save()
        {
            var pass = pb.Text;
            if (string.IsNullOrEmpty(pass)) { editing = null; Build(); return; }
            await secrets.SetAsync(network.Name, userBox?.Text, pass);
            editing = null;
            Build();
        }
        pb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Save(); e.Handled = true; } };
        if (userBox != null) userBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { W.Activate(); pb.Focus(); e.Handled = true; } };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(UI.Pill("Kaydet", Save, "\uE74E"));
        row.Children.Add(new Border { Width = 6 });
        row.Children.Add(UI.Pill("Vazgeç", () => { editing = null; Build(); }, UI.G.Close));
        stack.Children.Add(row);

        var card = UI.CardBox(stack, new Thickness(12, 10, 12, 10));
        card.Margin = new Thickness(0, 0, 8, 8);
        (userBox ?? pb).Loaded += (_, _) => { W.Activate(); (userBox ?? pb).Focus(); };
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
