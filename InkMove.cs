using System.Collections;
using System.Numerics;
using System.Reflection;

namespace JolieAuras;

// Une seule fois : les textes restés blancs passent au blanc cassé, dans tous les profils et tous les modules.
internal static class InkMove
{
    // Couleurs de texte rangées ailleurs que dans un style de texte (CdText).
    private static readonly HashSet<string> Texts = new()
    {
        "TrackerBar.TextColor", "TrackerBar.TimeColor", "Entry.CustomTextColor", "Entry.TrackColor", "CdText.Color", "PersonLook.Color", "Tier.Color", "CdConfig.TimeColor",
        "Config.CooldownColor", "Config.StackColor", "Config.KeybindColor", "Config.TipColor", "Config.MeterTextColor", "Config.MeterTitleColor", "Config.MeterTimeColor",
        "Config.FlyColor", "Config.FlyCritColor", "Config.FlyDirectColor", "Config.FlyCritDirectColor", "Config.FlyHealColor", "Config.FlyShieldColor", "Config.FlyNameColor",
    };

    // Blanc ou presque : une teinte pâle choisie exprès n'en est pas.
    public static bool White(Vector4 v)
    {
        var (low, high) = (MathF.Min(v.X, MathF.Min(v.Y, v.Z)), MathF.Max(v.X, MathF.Max(v.Y, v.Z)));
        return high >= 0.95f && low >= 0.8f && high - low <= 0.17f;
    }

    public static int Run(Config config)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var changed = 0;
        Visit(config);
        return changed;

        void Visit(object? thing)
        {
            if (thing is null or string) return;
            if (thing is IDictionary map) { foreach (var value in map.Values) Visit(value); return; }
            if (thing is IEnumerable list) { foreach (var item in list) Visit(item); return; }
            var type = thing.GetType();
            if (type.Namespace != nameof(JolieAuras) || !type.IsClass || !seen.Add(thing)) return;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
                if (property.PropertyType == typeof(Vector4) || property.PropertyType == typeof(Vector4?))
                {
                    if (!Texts.Contains($"{type.Name}.{property.Name}") || property.GetValue(thing) is not Vector4 color || !White(color)) continue;
                    property.SetValue(thing, Ui.Ink with { W = color.W });
                    changed++;
                }
                else if (!property.PropertyType.IsValueType) Visit(property.GetValue(thing));
            }
        }
    }
}
