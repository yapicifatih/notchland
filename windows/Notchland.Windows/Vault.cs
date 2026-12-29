using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;

namespace Notchland;

/// Kullanıcının elle girdiği (ya da tarayıcıdan aktardığı) şifreler. Dosyada DPAPI ile, yalnızca bu Windows
/// hesabının açabileceği şekilde şifrelenerek durur; düz metin ne diske ne günlüğe yazılır, dışarı gönderilmez.
/// Wi-Fi şifrelerinden ayrı bir dosyada tutulur.
sealed class Vault
{
    public sealed class Entry
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Label { get; set; } = "";
        public string? User { get; set; }
        public string Pass { get; set; } = "";
        /// "manual": kullanıcının elle eklediği; "birlikte": tarayıcıdan/Claude ile aktarılan. Bölme ayrımı için.
        public string Source { get; set; } = "manual";
    }

    static readonly string FilePath = Path.Combine(Store.Dir, "kasa.dat");
    List<Entry> items = new();

    public IReadOnlyList<Entry> Items => items;

    public async Task LoadAsync()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var raw = await File.ReadAllBytesAsync(FilePath);
            var output = await new DataProtectionProvider().UnprotectAsync(CryptographicBuffer.CreateFromByteArray(raw));
            CryptographicBuffer.CopyToByteArray(output, out var json);
            items = JsonSerializer.Deserialize<List<Entry>>(json) ?? new();
        }
        catch (Exception ex) { Program.Log(ex); }
    }

    public Task AddAsync(string label, string? user, string pass, string source = "manual")
    {
        items.Add(new Entry { Label = label.Trim(), User = string.IsNullOrWhiteSpace(user) ? null : user.Trim(), Pass = pass, Source = source });
        return SaveAsync();
    }

    /// Topluca ekle (tarayıcı CSV'si): boş şifreyi ve zaten var olanı (aynı ad+kullanıcı+şifre) atla; tek sefer kaydet.
    public async Task<(int added, int skipped)> ImportAsync(IEnumerable<(string label, string? user, string pass)> rows, string source)
    {
        int added = 0, skipped = 0;
        foreach (var r in rows)
        {
            var user = string.IsNullOrWhiteSpace(r.user) ? null : r.user.Trim();
            if (string.IsNullOrEmpty(r.pass)) { skipped++; continue; }
            if (items.Any(x => x.Label == r.label.Trim() && (x.User ?? "") == (user ?? "") && x.Pass == r.pass)) { skipped++; continue; }
            items.Add(new Entry { Label = r.label.Trim(), User = user, Pass = r.pass, Source = source });
            added++;
        }
        if (added > 0) await SaveAsync();
        return (added, skipped);
    }

    public Task UpdateAsync(string id, string label, string? user, string pass)
    {
        var e = items.FirstOrDefault(x => x.Id == id);
        if (e == null) return Task.CompletedTask;
        e.Label = label.Trim();
        e.User = string.IsNullOrWhiteSpace(user) ? null : user.Trim();
        e.Pass = pass;
        return SaveAsync();
    }

    public Task RemoveAsync(string id) => items.RemoveAll(x => x.Id == id) > 0 ? SaveAsync() : Task.CompletedTask;

    async Task SaveAsync()
    {
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(items);
            var output = await new DataProtectionProvider("LOCAL=user").ProtectAsync(CryptographicBuffer.CreateFromByteArray(json));
            CryptographicBuffer.CopyToByteArray(output, out var raw);
            Directory.CreateDirectory(Store.Dir);
            var tmp = FilePath + ".tmp";
            await File.WriteAllBytesAsync(tmp, raw);
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Program.Log(ex); }
    }
}
