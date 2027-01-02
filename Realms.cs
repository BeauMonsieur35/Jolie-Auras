using System.Numerics;

namespace JolieAuras;

// Les thèmes « voyage » : une même construction, dont seuls changent les couleurs, la forme des angles et les images (conte, texture et monde, du même numéro).
// Back, Lift : le fond et son ton plus clair. Accent : filets et titres. Second : l'autre couleur. Band, Dark : le cadre et son contour. Pick, PickEnd : la ligne choisie, d'un bout à l'autre. Line : son filet. Fire : l'action à faire.
internal sealed record Realm(int Id, string Name, Vector4 Back, Vector4 Lift, Vector4 Accent, Vector4 Second, Vector4 Band, Vector4 Dark, Vector4 Pick, Vector4 PickEnd, Vector4 Line, Vector4 Fire)
{
    public const int Crystal = 1, Spires = 2, Banner = 3, Eclipse = 4, Stars = 5, Steps = 6, Oil = 7;

    public static readonly Realm[] All =
    {
        new(Crystal, "A Realm Reborn", Hex(0x0B1626), Hex(0x15283F), Hex(0xDCB76C), Hex(0x8ADCFF), Hex(0xE2D7BD), Hex(0x3B3A3C), Hex(0x2F7CC4, 0.8f), Hex(0x2B6BB0, 0.22f), Hex(0xA9E6FF), Hex(0x7CD0FB)),
        new(Spires, "Heavensward", Hex(0x0F1722), Hex(0x1B2838), Hex(0xB4C6D8), Hex(0x8FD0FF), Hex(0x333E4B), Hex(0x05070B), Hex(0x2F76B8, 0.85f), Hex(0x1F5A94, 0.25f), Hex(0xCFE2F4), Hex(0x6DB4E6)),
        new(Banner, "Stormblood", Hex(0x1D0F0E), Hex(0x2F1714), Hex(0xE8C070), Hex(0xFFC861), Hex(0xA51F22), Hex(0x150608), Hex(0xB92A2A, 0.9f), Hex(0x7D1A1C, 0.35f), Hex(0xE8C070), Hex(0xFFB13D)),
        new(Eclipse, "Shadowbringers", Hex(0x0D0714), Hex(0x1F122E), Hex(0xFBEBC0), Hex(0xB08CEB), Hex(0x150B20), Hex(0x08050D), Hex(0xF6E2B4, 0.5f), Hex(0x9A6FE0, 0.12f), Hex(0xFFF3CF), Hex(0xFFE7AD)),
        new(Stars, "Endwalker", Hex(0x0B1434), Hex(0x17244F), Hex(0xECE0B8), Hex(0xA8B9DF), Hex(0x0B1434), Hex(0x03060F), Hex(0x3C68BD, 0.85f), Hex(0x1C2F66, 0.4f), Hex(0xF3DC9C), Hex(0xF3DC9C)),
        new(Steps, "Dawntrail", Hex(0x0C1A17), Hex(0x1B332A), Hex(0xFFC04A), Hex(0x19B7A8), Hex(0xB5603D), Hex(0x1C0F0B), Hex(0xE2703A, 0.8f), Hex(0xC9872F, 0.22f), Hex(0xFFD58A), Hex(0xFFC04A)),
        new(Oil, "Huile de baleine", Hex(0x0C1316), Hex(0x1B282E), Hex(0xB3C4C2), Hex(0x86E6FF), Hex(0x4B5D61), Hex(0x05090B), Hex(0x57CDF0, 0.5f), Hex(0x57CDF0, 0.05f), Hex(0x86E6FF), Hex(0x86E6FF)),
    };

    private static Vector4 Hex(int c, float a = 1) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);

    public static Realm? At(int id) => id > 0 && id <= All.Length ? All[id - 1] : null;
}
