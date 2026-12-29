using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Notchland;

/// Kodla kurulan arayüz için küçük yardımcılar (XAML yok; Mac'ten de derlensin).
static class UI
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static SolidColorBrush Brush(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    public static SolidColorBrush Brush(Color c, byte alpha)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    public static readonly SolidColorBrush Fg = Brush(0xFFFFFFFF);
    public static readonly SolidColorBrush Dim = Brush(0xA6FFFFFF);
    public static readonly SolidColorBrush Faint = Brush(0x66FFFFFF);
    public static readonly SolidColorBrush Card = Brush(0x17FFFFFF);
    public static readonly SolidColorBrush Hover = Brush(0x2BFFFFFF);
    public static readonly SolidColorBrush Selected = Brush(0x38FFFFFF);
    public static readonly SolidColorBrush Accent = Brush(0xFF5AC8FA);
    public static readonly SolidColorBrush Red = Brush(0xFFFF5F57);
    public static readonly SolidColorBrush Green = Brush(0xFF34C759);
    public static readonly SolidColorBrush Black = Brush(0xFF000000);

    /// Segoe MDL2 / Fluent simgeleri.
    public static class G
    {
        public const string Home = "", Calendar = "", Paste = "", Folder = "",
            Download = "", Stats = "", Note = "", Calculator = "",
            Play = "", Pause = "", Prev = "", Next = "", Close = "",
            Delete = "", Add = "", OpenFolder = "", Link = "", Photo = "",
            Document = "", Text = "", Music = "", Location = "", Edit = "", Settings = "\uE713";
    }

    public static TextBlock Text(string text, double size = 13, Brush? fg = null, FontWeight? weight = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = fg ?? Fg,
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static TextBlock Glyph(string glyph, double size = 14, Brush? fg = null) => new()
    {
        Text = glyph,
        FontFamily = Symbols,
        FontSize = size,
        Foreground = fg ?? Fg,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// Tıklanabilir, üzerine gelince açılan yüzey. Düğme şablonu yazmaktan sade.
    public static Border Clickable(UIElement child, Action onClick, Brush? normal = null, double radius = 8,
        Thickness? padding = null, string? tip = null)
    {
        var rest = normal ?? Brushes.Transparent;
        var b = new Border
        {
            Child = child,
            Background = rest,
            CornerRadius = new CornerRadius(radius),
            Padding = padding ?? new Thickness(6),
            Cursor = Cursors.Hand,
            ToolTip = tip,
        };
        b.MouseEnter += (_, _) => b.Background = Hover;
        b.MouseLeave += (_, _) => b.Background = (Brush?)b.Tag ?? rest;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
        return KeyNav.Stop(b, onClick);
    }

    public static Border IconButton(string glyph, Action onClick, double size = 14, string? tip = null, Brush? fg = null) =>
        Clickable(Glyph(glyph, size, fg), onClick, padding: new Thickness(7), tip: tip);

    public static Border Pill(string text, Action onClick, string? glyph = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph != null) row.Children.Add(new TextBlock { Text = glyph, FontFamily = Symbols, FontSize = 11, Foreground = Dim, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(Text(text, 12, Dim));
        return Clickable(row, onClick, Card, 10, new Thickness(10, 4, 10, 4));
    }

    public static Border CardBox(UIElement child, Thickness? padding = null) => new()
    {
        Background = Card,
        CornerRadius = new CornerRadius(12),
        Padding = padding ?? new Thickness(12),
        Child = child,
    };

    /// Kare kesilmiş, köşeleri yuvarlak görsel.
    public static Border RoundedImage(ImageSource? source, double size, double radius) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(radius),
        Background = source == null ? Card : new ImageBrush(source) { Stretch = Stretch.UniformToFill },
    };

    /// Kaydırma çubuğu görünmez ama tekerlek çalışır; panelin sade görünümü bozulmasın.
    public static ScrollViewer VScroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false,
    };

    /// Yatay liste: tekerlek yatay kaydırır.
    public static ScrollViewer HScroll(UIElement content)
    {
        var sv = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        sv.PreviewMouseWheel += (_, e) =>
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        return sv;
    }

    /// Dikey kaydırma, çubuğun uçlarında ▲ ▼ ok düğmeleriyle (tıklayınca satır satır kayar); uzun listeler için.
    public static ScrollViewer VScrollArrows(UIElement content)
    {
        var sv = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        sv.Resources.Add(typeof(ScrollBar), (Style)XamlReader.Parse(VBarXaml));
        return sv;
    }

    /// Yatay kaydırma, çubuğun uçlarında ◄ ► ok düğmeleriyle; tekerlek de yatay kaydırır.
    public static ScrollViewer HScrollArrows(UIElement content)
    {
        var sv = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        sv.Resources.Add(typeof(ScrollBar), (Style)XamlReader.Parse(HBarXaml));
        sv.PreviewMouseWheel += (_, e) =>
        {
            sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        return sv;
    }

    /// Dikey kaydırma çubuğu şablonu: üstte/altta ok düğmeleri, ortada tutamaç. Koyu tema.
    const string VBarXaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
  <Setter Property='Width' Value='15'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='{TemplateBinding Background}'>
          <Grid.RowDefinitions><RowDefinition Height='16'/><RowDefinition Height='*'/><RowDefinition Height='16'/></Grid.RowDefinitions>
          <RepeatButton Grid.Row='0' Command='ScrollBar.LineUpCommand' Focusable='False'>
            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><TextBlock Text='&#xE70E;' FontFamily='Segoe MDL2 Assets' FontSize='9' Foreground='#B0B0B0' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></RepeatButton.Template>
          </RepeatButton>
          <Track Grid.Row='1' Name='PART_Track' IsDirectionReversed='True'>
            <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#55FFFFFF' CornerRadius='3' Margin='4,0,4,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
          </Track>
          <RepeatButton Grid.Row='2' Command='ScrollBar.LineDownCommand' Focusable='False'>
            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><TextBlock Text='&#xE70D;' FontFamily='Segoe MDL2 Assets' FontSize='9' Foreground='#B0B0B0' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></RepeatButton.Template>
          </RepeatButton>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

    /// Yatay kaydırma çubuğu şablonu: solda/sağda ok düğmeleri, ortada tutamaç. Koyu tema.
    const string HBarXaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
  <Setter Property='Height' Value='15'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Grid Background='{TemplateBinding Background}'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='16'/><ColumnDefinition Width='*'/><ColumnDefinition Width='16'/></Grid.ColumnDefinitions>
          <RepeatButton Grid.Column='0' Command='ScrollBar.LineLeftCommand' Focusable='False'>
            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><TextBlock Text='&#xE76B;' FontFamily='Segoe MDL2 Assets' FontSize='9' Foreground='#B0B0B0' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></RepeatButton.Template>
          </RepeatButton>
          <Track Grid.Column='1' Name='PART_Track' Orientation='Horizontal'>
            <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#55FFFFFF' CornerRadius='3' Margin='0,4,0,4'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
            <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
          </Track>
          <RepeatButton Grid.Column='2' Command='ScrollBar.LineRightCommand' Focusable='False'>
            <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'><TextBlock Text='&#xE76C;' FontFamily='Segoe MDL2 Assets' FontSize='9' Foreground='#B0B0B0' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></RepeatButton.Template>
          </RepeatButton>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

    /// Yer tutucu yazılı metin kutusu.
    public static (Grid container, TextBox box) Input(string placeholder, double size = 13)
    {
        var box = new TextBox
        {
            FontSize = size,
            Foreground = Fg,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CaretBrush = Fg,
            SelectionBrush = Accent,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
        };
        var hint = Text(placeholder, size, Faint);
        hint.IsHitTestVisible = false;
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var grid = new Grid();
        grid.Children.Add(hint);
        grid.Children.Add(box);
        var frame = new Border { Background = Card, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 10, 6), Child = grid };
        var outer = new Grid();
        outer.Children.Add(frame);
        /// Klavyeyle gezinirken Enter kutuya yazmaya geçer, Esc geri çıkar.
        KeyNav.Stop(outer, () => { Window.GetWindow(box)?.Activate(); box.Focus(); });
        return (outer, box);
    }

    public static Grid Columns(params GridLength[] widths)
    {
        var g = new Grid();
        foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }

    public static Grid Rows(params GridLength[] heights)
    {
        var g = new Grid();
        foreach (var h in heights) g.RowDefinitions.Add(new RowDefinition { Height = h });
        return g;
    }

    public static T At<T>(this T e, int row = 0, int column = 0, int columnSpan = 1) where T : UIElement
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, column);
        if (columnSpan > 1) Grid.SetColumnSpan(e, columnSpan);
        return e;
    }

    public static GridLength Star(double v = 1) => new(v, GridUnitType.Star);
    public static GridLength Px(double v) => new(v);
    public static readonly GridLength Auto = GridLength.Auto;

    public static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Program.Log(ex); }
    }

    public static string Ago(DateTime date)
    {
        var d = DateTime.Now - date;
        if (d.TotalMinutes < 1) return "şimdi";
        if (d.TotalHours < 1) return $"{(int)d.TotalMinutes} dk";
        if (d.TotalDays < 1) return $"{(int)d.TotalHours} sa";
        return $"{(int)d.TotalDays} g";
    }

    /// Pil simgesi: dolulukla birlikte çizilir, yazı tipine bağlı kalmasın.
    public static FrameworkElement Battery(int percent, bool charging)
    {
        var color = charging ? Green : percent <= 20 ? Red : Fg;
        var fill = new Border
        {
            Background = color,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = Math.Max(2, 18 * Math.Clamp(percent, 0, 100) / 100.0),
        };
        var body = new Border
        {
            Width = 24,
            Height = 12,
            BorderBrush = Faint,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3.5),
            Padding = new Thickness(1.5),
            Child = fill,
        };
        var tip = new Border { Width = 2, Height = 5, Background = Faint, CornerRadius = new CornerRadius(0, 1, 1, 0), VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Text($"{percent}%", 12, Dim));
        row.Children.Add(new Border { Width = 6 });
        row.Children.Add(body);
        row.Children.Add(tip);
        if (charging) row.Children.Add(Text(" ⚡", 11, Green));
        return row;
    }
}

/// Dosya simgeleri ve görsel küçük resimleri; aynı dosya tekrar tekrar okunmasın.
static class FileIcons
{
    static readonly Dictionary<string, ImageSource?> Cache = new();
    static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".heic", ".ico" };

    public static ImageSource? Get(string path)
    {
        if (Cache.TryGetValue(path, out var cached)) return cached;
        ImageSource? result = null;
        if (ImageExtensions.Contains(Path.GetExtension(path)) && File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 128;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                result = bmp;
            }
            catch { }
        }
        result ??= ShellIcon(path);
        if (Cache.Count > 400) Cache.Clear();
        Cache[path] = result;
        return result;
    }

    static ImageSource? ShellIcon(string path)
    {
        const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0;
        var info = new Native.SHFILEINFO();
        try
        {
            Native.SHGetFileInfo(path, 0, ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
            if (info.hIcon == IntPtr.Zero) return null;
            var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { if (info.hIcon != IntPtr.Zero) Native.DestroyIcon(info.hIcon); }
    }
}

/// Kapaktan baskın, canlı bir renk çıkarır; arka plan ve ses dalgası bu renge bürünür.
static class Palette
{
    public static Color Dominant(BitmapSource source)
    {
        try
        {
            var scaled = new TransformedBitmap(
                new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0),
                new ScaleTransform(24.0 / source.PixelWidth, 24.0 / source.PixelHeight));
            int w = scaled.PixelWidth, h = scaled.PixelHeight;
            var px = new byte[w * h * 4];
            scaled.CopyPixels(px, w * 4, 0);
            double r = 0, g = 0, b = 0, total = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double pb = px[i], pg = px[i + 1], pr = px[i + 2];
                double max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
                /// Doygun ve orta parlaklıktaki pikseller ağır bassın; gri/siyah zemin rengi bastırmasın.
                double sat = max == 0 ? 0 : (max - min) / max;
                double weight = 0.05 + sat * sat * (max / 255.0);
                r += pr * weight; g += pg * weight; b += pb * weight; total += weight;
            }
            r /= total; g /= total; b /= total;
            /// Çok koyu çıkarsa siyah adada görünmez; aydınlat.
            double peak = Math.Max(r, Math.Max(g, b));
            if (peak < 150 && peak > 0) { double k = 150 / peak; r *= k; g *= k; b *= k; }
            return Color.FromRgb((byte)Math.Min(255, r), (byte)Math.Min(255, g), (byte)Math.Min(255, b));
        }
        catch { return Color.FromRgb(0x5A, 0xC8, 0xFA); }
    }
}
