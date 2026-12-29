using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Notchland;

enum ListeningPeriod { Today, Week, Month, All }

static class ListeningPeriods
{
    public static readonly ListeningPeriod[] All = Enum.GetValues<ListeningPeriod>();

    public static string Title(this ListeningPeriod p) => p switch
    {
        ListeningPeriod.Today => "Bugün",
        ListeningPeriod.Week => "Hafta",
        ListeningPeriod.Month => "Ay",
        _ => "Tümü",
    };
}

/// Ne kadar, neyi dinlediğinin kaydı (Wrapped sekmesi için). Mac sürümüyle aynı mantık: yalnızca başlık,
/// sanatçı, süre ve küçük kapak saklanır; %APPDATA%\Notchland\Dinleme\ altında durur, hiçbir yere gönderilmez.
sealed class ListeningHistory
{
    public sealed class Song
    {
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
        /// `Kapaklar\` altındaki küçük kapak.
        public string? ArtworkFile { get; set; }
    }

    /// Bir günün dinlemeleri; anahtarlar şarkı anahtarıdır.
    public sealed class Day
    {
        public Dictionary<string, double> Seconds { get; set; } = new();
        public Dictionary<string, int> Plays { get; set; } = new();
        /// Saat başına dinleme süresi (0…23).
        public double[] Hours { get; set; } = new double[24];
    }

    public sealed class Data
    {
        public Dictionary<string, Song> Songs { get; set; } = new();
        /// "yyyy-MM-dd" → gün.
        public Dictionary<string, Day> Days { get; set; } = new();
    }

    public sealed record SongStat(string Key, Song Song, double Seconds, int Plays);
    public sealed record ArtistStat(string Name, double Seconds);

    public sealed class Summary
    {
        public double Seconds;
        public int SongCount;
        public List<SongStat> TopSongs = new();
        public List<ArtistStat> TopArtists = new();
        /// En çok dinlenen saat.
        public int? PeakHour;
        /// Bugünle biten, her gün müzik dinlenen gün sayısı.
        public int Streak;
    }

    /// Bir şarkı bu kadar dinlenince bir kez "çalındı" sayılır.
    const double PlayThreshold = 30;
    /// Uyku gibi kopukluklar sayılmasın diye iki ölçüm arasındaki en uzun süre.
    const double MaxGap = 20;

    public static readonly string Folder = Path.Combine(Store.Dir, "Dinleme");
    static readonly string StorePath = Path.Combine(Folder, "gecmis.json");
    static readonly string ArtworkFolder = Path.Combine(Folder, "Kapaklar");
    static readonly object WriteLock = new();

    Data data = new();
    string? currentKey, sessionKey;
    DateTime? lastMark;
    double sessionSeconds;
    bool sessionCounted, dirty;
    DateTime lastSave = DateTime.Now;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(15) };
    readonly Dictionary<string, ImageSource?> artworkCache = new();

    /// Görünümler özeti bu olayla yeniden hesaplar.
    public event Action? Changed;

    public ListeningHistory()
    {
        try
        {
            if (File.Exists(StorePath))
                data = JsonSerializer.Deserialize<Data>(File.ReadAllText(StorePath)) ?? new Data();
        }
        catch (Exception ex) { Program.Log(ex); }
        timer.Tick += (_, _) => Tick();
    }

    /// Çalan medya her değiştiğinde (oynat/duraklat, konum dahil) çağrılır.
    public void Update(bool hasMedia, bool isPlaying, string title, string artist, double elapsed, BitmapSource? artwork)
    {
        var now = DateTime.Now;
        Accumulate(now);
        if (!Settings.Current.ListeningHistory || !hasMedia || string.IsNullOrWhiteSpace(title))
        {
            Pause();
            return;
        }
        var key = Key(title, artist);
        /// Aynı şarkı baştan çalınıyorsa yeni bir dinleme sayılır.
        if (key != sessionKey || (elapsed < 2 && sessionSeconds > PlayThreshold))
        {
            sessionKey = key;
            sessionSeconds = 0;
            sessionCounted = false;
        }
        Register(title, artist, key, artwork);
        if (!isPlaying) { Pause(); return; }
        currentKey = key;
        lastMark = now;
        if (!timer.IsEnabled) timer.Start();
    }

    public Summary Summarize(ListeningPeriod period)
    {
        var songs = new Dictionary<string, (Song Song, double Seconds, int Plays)>();
        var artists = new Dictionary<string, (string Name, double Seconds)>();
        var hours = new double[24];
        var summary = new Summary();
        foreach (var dayKey in DayKeys(period))
        {
            if (!data.Days.TryGetValue(dayKey, out var day)) continue;
            foreach (var (key, seconds) in day.Seconds)
            {
                if (!data.Songs.TryGetValue(key, out var song)) continue;
                summary.Seconds += seconds;
                songs.TryGetValue(key, out var s);
                songs[key] = (song, s.Seconds + seconds, s.Plays + (day.Plays.TryGetValue(key, out var p) ? p : 0));
                var name = string.IsNullOrWhiteSpace(song.Artist) ? "Bilinmeyen" : song.Artist;
                var artistKey = name.ToLower(PanelPage.Tr);
                artists[artistKey] = (name, (artists.TryGetValue(artistKey, out var a) ? a.Seconds : 0) + seconds);
            }
            for (int h = 0; h < Math.Min(24, day.Hours.Length); h++) hours[h] += day.Hours[h];
        }
        summary.SongCount = songs.Count;
        summary.TopSongs = songs.OrderByDescending(kv => kv.Value.Seconds).Take(3)
            .Select(kv => new SongStat(kv.Key, kv.Value.Song, kv.Value.Seconds, kv.Value.Plays)).ToList();
        summary.TopArtists = artists.Values.OrderByDescending(a => a.Seconds).Take(3)
            .Select(a => new ArtistStat(a.Name, a.Seconds)).ToList();
        int peak = Array.IndexOf(hours, hours.Max());
        if (hours[peak] > 0) summary.PeakHour = peak;
        summary.Streak = Streak();
        return summary;
    }

    public ImageSource? Artwork(Song song)
    {
        if (song.ArtworkFile is not string file) return null;
        if (artworkCache.TryGetValue(file, out var cached) && cached != null) return cached;
        ImageSource? image = null;
        var path = Path.Combine(ArtworkFolder, file);
        if (File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
                bmp.Freeze();
                image = bmp;
            }
            catch { }
        }
        /// Dosya henüz yazılmadıysa önbelleğe boş girilir, sonra yeniden denenir.
        artworkCache[file] = image;
        return image;
    }

    /// Tüm geçmişi ve kapakları siler.
    public void Reset()
    {
        data = new Data();
        artworkCache.Clear();
        sessionKey = null;
        sessionSeconds = 0;
        dirty = false;
        lock (WriteLock)
        {
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
            catch (Exception ex) { Program.Log(ex); }
        }
        Changed?.Invoke();
    }

    /// Uygulama kapanırken: son dakikayı da yaz.
    public void Flush()
    {
        Accumulate(DateTime.Now);
        if (!dirty) return;
        dirty = false;
        Write(JsonSerializer.Serialize(data));
    }

    // MARK: - Sayma

    void Tick()
    {
        Accumulate(DateTime.Now);
        if (dirty && (DateTime.Now - lastSave).TotalSeconds > 60) Save();
    }

    void Pause()
    {
        currentKey = null;
        lastMark = null;
        timer.Stop();
        Save();
    }

    /// Son ölçümden bu yana geçen süreyi çalan şarkıya yazar.
    void Accumulate(DateTime now)
    {
        if (currentKey is not string key || lastMark is not DateTime mark) return;
        lastMark = now;
        double delta = Math.Min((now - mark).TotalSeconds, MaxGap);
        if (delta <= 0) return;
        var dayKey = DayKey(now);
        if (!data.Days.TryGetValue(dayKey, out var day)) data.Days[dayKey] = day = new Day();
        if (day.Hours.Length < 24) day.Hours = day.Hours.Concat(new double[24 - day.Hours.Length]).ToArray();
        day.Seconds[key] = (day.Seconds.TryGetValue(key, out var s) ? s : 0) + delta;
        day.Hours[now.Hour] += delta;
        sessionSeconds += delta;
        if (!sessionCounted && sessionSeconds >= PlayThreshold)
        {
            sessionCounted = true;
            day.Plays[key] = (day.Plays.TryGetValue(key, out var p) ? p : 0) + 1;
        }
        dirty = true;
        Changed?.Invoke();
    }

    /// Şarkıyı ilk görüşte kaydeder; kapak sonradan gelirse küçültüp ekler.
    void Register(string title, string artist, string key, BitmapSource? artwork)
    {
        if (!data.Songs.TryGetValue(key, out var song))
        {
            data.Songs[key] = song = new Song { Title = title, Artist = artist };
            dirty = true;
        }
        if (song.ArtworkFile != null || artwork == null) return;
        byte[]? jpeg;
        try { jpeg = Thumbnail(artwork, 96); }
        catch (Exception ex) { Program.Log(ex); return; }
        if (jpeg == null) return;
        var file = FileName(key);
        song.ArtworkFile = file;
        dirty = true;
        var path = Path.Combine(ArtworkFolder, file);
        Task.Run(() =>
        {
            lock (WriteLock)
            {
                try
                {
                    Directory.CreateDirectory(ArtworkFolder);
                    File.WriteAllBytes(path, jpeg);
                }
                catch (Exception ex) { Program.Log(ex); }
            }
        });
    }

    void Save()
    {
        if (!dirty) return;
        dirty = false;
        lastSave = DateTime.Now;
        var json = JsonSerializer.Serialize(data);
        Task.Run(() => Write(json));
    }

    static void Write(string json)
    {
        lock (WriteLock)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                /// Yarım yazılmış dosya kalmasın diye önce geçici dosyaya.
                var tmp = StorePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, StorePath, true);
            }
            catch (Exception ex) { Program.Log(ex); }
        }
    }

    // MARK: - Yardımcılar

    static string DayKey(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    IEnumerable<string> DayKeys(ListeningPeriod period)
    {
        int count = period switch
        {
            ListeningPeriod.Today => 1,
            ListeningPeriod.Week => 7,
            ListeningPeriod.Month => 30,
            _ => -1,
        };
        if (count < 0) return data.Days.Keys.ToList();
        var today = DateTime.Today;
        return Enumerable.Range(0, count).Select(i => DayKey(today.AddDays(-i)));
    }

    /// Bugün henüz dinlenmediyse dünden geriye sayar.
    int Streak()
    {
        var date = DateTime.Today;
        if (!data.Days.ContainsKey(DayKey(date))) date = date.AddDays(-1);
        int count = 0;
        while (data.Days.ContainsKey(DayKey(date)))
        {
            count++;
            date = date.AddDays(-1);
        }
        return count;
    }

    static string Key(string title, string artist) => $"{title}|{artist}".ToLowerInvariant();

    /// Anahtardan kararlı dosya adı (FNV-1a); Mac sürümüyle aynı.
    static string FileName(string key)
    {
        ulong hash = 0xcbf29ce484222325;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(key))
        {
            hash ^= b;
            unchecked { hash *= 0x100000001b3; }
        }
        return hash.ToString("x") + ".jpg";
    }

    /// Kare olmayan kapaklar ortadan kırpılır.
    static byte[]? Thumbnail(BitmapSource source, int side)
    {
        if (source.PixelWidth <= 0 || source.PixelHeight <= 0) return null;
        double scale = side / (double)Math.Min(source.PixelWidth, source.PixelHeight);
        var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        int w = Math.Min(side, scaled.PixelWidth), h = Math.Min(side, scaled.PixelHeight);
        var crop = new CroppedBitmap(scaled, new Int32Rect((scaled.PixelWidth - w) / 2, (scaled.PixelHeight - h) / 2, w, h));
        var encoder = new JpegBitmapEncoder { QualityLevel = 80 };
        encoder.Frames.Add(BitmapFrame.Create(crop));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
