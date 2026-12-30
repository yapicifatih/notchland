using System;
using System.Runtime.InteropServices;

namespace Notchland;

/// İşlemcinin turbo (performance boost) modu: Windows'un etkin güç planındaki gizli ayar.
/// Pil ve fiş için ayrı tutulur; fiş takılıp çekilince Windows doğru olana kendisi geçer. Yönetici izni istemez.
static class TurboMode
{
    /// Listede gösterilen modlar; değerler Windows'un kendi numaraları.
    public static readonly (uint Value, string Name)[] Common = { (0, "Kapalı"), (1, "Etkin"), (3, "Verimli"), (2, "Agresif") };

    static Guid processor = new("54533251-82be-4824-96c1-47b60b740d00");
    static Guid boost = new("be337238-0d82-4146-a960-4f3749d470c7");

    public static string NameOf(uint value) => value switch
    {
        0 => "Kapalı",
        1 => "Etkin",
        2 => "Agresif",
        3 => "Verimli",
        4 => "Verimli agresif",
        5 => "Garantiye göre agresif",
        6 => "Garantiye göre verimli",
        _ => $"Mod {value}",
    };

    /// Etkin plandaki mod; ayar okunamazsa null.
    public static uint? Read(bool onBattery) => WithScheme(scheme =>
    {
        uint value;
        var error = onBattery
            ? PowerReadDCValueIndex(IntPtr.Zero, scheme, ref processor, ref boost, out value)
            : PowerReadACValueIndex(IntPtr.Zero, scheme, ref processor, ref boost, out value);
        return error == 0 ? value : (uint?)null;
    });

    /// Yazdıktan sonra plan yeniden etkinleştirilir; yoksa Windows yeni değeri hemen uygulamaz.
    public static bool Write(bool onBattery, uint value) => WithScheme(scheme =>
    {
        var error = onBattery
            ? PowerWriteDCValueIndex(IntPtr.Zero, scheme, ref processor, ref boost, value)
            : PowerWriteACValueIndex(IntPtr.Zero, scheme, ref processor, ref boost, value);
        return error == 0 && PowerSetActiveScheme(IntPtr.Zero, scheme) == 0;
    });

    static T? WithScheme<T>(Func<IntPtr, T> action)
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var scheme) != 0) return default;
        try { return action(scheme); }
        finally { LocalFree(scheme); }
    }

    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid subgroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, IntPtr scheme, ref Guid subgroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, IntPtr scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, IntPtr scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
}
