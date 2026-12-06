using System.Numerics;

namespace JolieAuras;

public static class Preset
{
    private const uint Gunbreaker = 37;

    public static Group Create(GameData data)
    {
        var group = new Group { Name = "Pistosabreur", JobId = Gunbreaker, Position = new Vector2(700, 600), IconSize = 48 };
        foreach (var spell in new[] { "No Mercy", "Bloodfest", "Gnashing Fang", "Double Down", "Danger Zone", "Bow Shock" })
        {
            if (data.FindByEnglishName(Kind.Cooldown, spell) is { } id)
                group.Entries.Add(new Entry { Kind = Kind.Cooldown, Id = id });
        }

        return group;
    }
}
