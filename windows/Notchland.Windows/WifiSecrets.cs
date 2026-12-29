using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;

namespace Notchland;

/// Kullanıcının elle girdiği Wi-Fi kimlik bilgileri. Özellikle eduroam gibi kurumsal ağlar için: Windows onların
/// şifresini vermediği için kullanıcı bir kez yazar. Dosyada DPAPI ile (yalnızca bu Windows hesabı açabilir)
/// şifrelenerek durur; düz metin ne diske ne de günlüğe yazılır, hiçbir yere gönderilmez.
sealed class WifiSecrets
{
    public sealed class Cred
    {
        public string? User { get; set; }
        public string Pass { get; set; } = "";
    }

    static readonly string FilePath = Path.Combine(Store.Dir, "wifi-sifreler.dat");
    Dictionary<string, Cred> map = new(StringComparer.Ordinal);

    public Cred? Get(string ssid) => map.TryGetValue(ssid, out var c) ? c : null;

    public async Task LoadAsync()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var raw = await File.ReadAllBytesAsync(FilePath);
            /// Çözerken tanımlayıcı dosyanın içinde saklı; parametresiz sağlayıcı onu kullanır.
            var output = await new DataProtectionProvider().UnprotectAsync(CryptographicBuffer.CreateFromByteArray(raw));
            CryptographicBuffer.CopyToByteArray(output, out var json);
            map = JsonSerializer.Deserialize<Dictionary<string, Cred>>(json) ?? new(StringComparer.Ordinal);
        }
        catch (Exception ex) { Program.Log(ex); }
    }

    public Task SetAsync(string ssid, string? user, string pass)
    {
        map[ssid] = new Cred { User = string.IsNullOrWhiteSpace(user) ? null : user.Trim(), Pass = pass };
        return SaveAsync();
    }

    public Task RemoveAsync(string ssid) => map.Remove(ssid) ? SaveAsync() : Task.CompletedTask;

    async Task SaveAsync()
    {
        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(map);
            /// "LOCAL=user": yalnızca bu makinedeki bu kullanıcı çözebilir.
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
