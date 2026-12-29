using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace Notchland;

/// Windows'ta kayıtlı Wi-Fi ağları ve şifreleri (wlanapi). `netsh` çıktısı Windows diline göre değiştiği için
/// doğrudan API kullanılır. Şifre yalnızca istendiği an okunur; dosyaya ya da günlüğe yazılmaz.
static class WifiProfiles
{
    public enum Security { Password, Open, Enterprise }

    public sealed record Network(string Name, Guid Adapter, Security Security, bool Connected);

    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int version, IntPtr reserved, out int negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(IntPtr handle, ref Guid adapter, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    static extern int WlanGetProfile(IntPtr handle, ref Guid adapter, string name, IntPtr reserved, out IntPtr xml, ref int flags, out int access);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);

    const int PlaintextKey = 4;
    /// WLAN_INTERFACE_INFO ve WLAN_PROFILE_INFO boyutları; listeler 8 baytlık başlıkla başlar.
    const int InterfaceSize = 16 + 512 + 4, ProfileSize = 512 + 4, ListHeader = 8;

    /// Bağlı olunan ağ başta, sonra Windows'un kendi tercih sırası. Wi-Fi yoksa boş döner.
    public static List<Network> All()
    {
        var result = new List<Network>();
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0) return result;
        try
        {
            var current = CurrentNetwork();
            foreach (var adapter in Adapters(handle))
            {
                var id = adapter;
                if (WlanGetProfileList(handle, ref id, IntPtr.Zero, out var list) != 0) continue;
                try
                {
                    int count = Marshal.ReadInt32(list);
                    for (int i = 0; i < count; i++)
                    {
                        var name = Marshal.PtrToStringUni(list + ListHeader + i * ProfileSize) ?? "";
                        if (name.Length == 0 || result.Any(n => n.Name == name)) continue;
                        var xml = Profile(handle, id, name, 0);
                        var security = Value(xml, "useOneX") == "true" ? Security.Enterprise
                            : Value(xml, "keyMaterial") != null ? Security.Password : Security.Open;
                        result.Add(new Network(name, id, security, name == current));
                    }
                }
                finally { WlanFreeMemory(list); }
            }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
        return result.OrderByDescending(n => n.Connected).ToList();
    }

    /// Ağın şifresi; Windows vermezse (ör. yönetici kısıtlaması) null.
    public static string? Password(Network network)
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0) return null;
        try
        {
            var xml = Profile(handle, network.Adapter, network.Name, PlaintextKey);
            return Value(xml, "protected") == "false" ? Value(xml, "keyMaterial") : null;
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
    }

    static List<Guid> Adapters(IntPtr handle)
    {
        var ids = new List<Guid>();
        if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0) return ids;
        int count = Marshal.ReadInt32(list);
        for (int i = 0; i < count; i++) ids.Add(Marshal.PtrToStructure<Guid>(list + ListHeader + i * InterfaceSize));
        WlanFreeMemory(list);
        return ids;
    }

    static XDocument? Profile(IntPtr handle, Guid adapter, string name, int flags)
    {
        if (WlanGetProfile(handle, ref adapter, name, IntPtr.Zero, out var text, ref flags, out _) != 0) return null;
        try { return XDocument.Parse(Marshal.PtrToStringUni(text) ?? ""); }
        catch { return null; }
        finally { WlanFreeMemory(text); }
    }

    static string? Value(XDocument? xml, string element) =>
        xml?.Descendants().FirstOrDefault(e => e.Name.LocalName == element)?.Value;

    /// Bağlantı profilinin adı konum izni istemez (SSID'yi soran API'ler istiyor).
    static string? CurrentNetwork()
    {
        try
        {
            return Windows.Networking.Connectivity.NetworkInformation.GetConnectionProfiles()
                .FirstOrDefault(p => p.IsWlanConnectionProfile &&
                    p.GetNetworkConnectivityLevel() != Windows.Networking.Connectivity.NetworkConnectivityLevel.None)?.ProfileName;
        }
        catch { return null; }
    }
}
