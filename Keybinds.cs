using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace JolieAuras;

// Raccourci clavier d'une action, tel que le jeu l'affiche sur la barre d'action où elle se trouve.
// Emplacement, taille et couleur du texte : copiés sur le texte du raccourci d'une case de la barre d'action du jeu.
public static unsafe class Keybinds
{
    // Où le texte se place dans l'icône : point d'ancrage (en part de la taille de l'icône), alignement, taille de police (en part de l'icône) et couleurs.
    public readonly record struct KeyLayout(Vector2 Anchor, int Column, int Row, float FontSize, Vector4 Color, Vector4 Edge);

    // Repli (haut droite) tant que le texte du jeu n'a pas pu être lu.
    private static KeyLayout layout = new(new Vector2(0.96f, 0.04f), 2, 0, 12f / 44f, Vector4.One, new Vector4(0, 0, 0, 1));
    private static DateTime layoutRead = DateTime.MinValue;
    public static bool LayoutFromGame { get; private set; }

    private static readonly Dictionary<uint, string> cache = new();
    private static DateTime refreshed = DateTime.MinValue;

    public static KeyLayout Layout
    {
        get
        {
            if ((DateTime.UtcNow - layoutRead).TotalSeconds >= 3)
            {
                layoutRead = DateTime.UtcNow;
                ReadLayout();
            }

            return layout;
        }
    }

    // Relu une fois par seconde : l'action peut changer de barre ou de touche.
    public static string Of(uint actionId)
    {
        if ((DateTime.UtcNow - refreshed).TotalSeconds >= 1)
        {
            cache.Clear();
            refreshed = DateTime.UtcNow;
        }

        if (cache.TryGetValue(actionId, out var known)) return known;
        return cache[actionId] = Find(actionId);
    }

    // Texte du raccourci : « C » (Ctrl), « S » (Maj), « A » (Alt) puis la touche, par exemple « S5 » ou « C5 ».
    // Les modifications viennent du réglage de la touche (pas du texte du jeu, qui les écrit avec des symboles) ; la touche vient du texte du jeu, symboles retirés.
    private static string Compose(string hint, uint bar, uint slot)
    {
        var key = new string(hint.Where(c => !char.IsWhiteSpace(c) && c != '+' && c != '§' && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.PrivateUse
                                             && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray());
        foreach (var word in new[] { "Majuscule", "Maj", "Shift", "Contrôle", "Control", "Ctrl", "Ctl", "Alt" })
            key = key.Replace(word, "", StringComparison.OrdinalIgnoreCase);
        var prefix = string.Empty;
        try
        {
            var input = UIInputData.Instance();
            if (input != null && slot < 12)
            {
                var keybind = input->GetKeybind((InputId)(57 + bar * 12 + slot));
                if (keybind != null)
                {
                    // Deux touches possibles pour une même action : on prend la première qui est réglée.
                    var setting = keybind->KeySettings[0].Key != 0 ? keybind->KeySettings[0] : keybind->KeySettings[1];
                    var modifier = setting.KeyModifier;
                    if ((modifier & KeyModifierFlag.Ctrl) != 0) prefix += "C";
                    if ((modifier & KeyModifierFlag.Shift) != 0) prefix += "S";
                    if ((modifier & KeyModifierFlag.Alt) != 0) prefix += "A";
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Touche de modification illisible");
        }

        return prefix + key;
    }

    private static string Find(uint actionId)
    {
        try
        {
            var module = RaptureHotbarModule.Instance();
            if (module == null) return string.Empty;
            for (uint bar = 0; bar < 10; bar++)
            for (uint slot = 0; slot < 16; slot++)
            {
                var entry = module->GetSlotById(bar, slot);
                if (entry == null || entry->CommandType != RaptureHotbarModule.HotbarSlotType.Action) continue;
                // L'action peut s'afficher sous sa version améliorée : on compare aussi l'action apparente.
                if (entry->CommandId != actionId && entry->ApparentActionId != actionId) continue;
                var hint = entry->KeybindHintString;
                if (!string.IsNullOrWhiteSpace(hint)) return Compose(hint.Trim(), bar, slot);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Raccourci illisible");
        }

        return string.Empty;
    }

    // Cherche, dans la première barre d'action visible, un texte de raccourci : sa place dans la case et sa police.
    private static void ReadLayout()
    {
        try
        {
            for (var b = 0; b < 10; b++)
            {
                var addon = (AtkUnitBase*)Plugin.GameGui.GetAddonByName(b == 0 ? "_ActionBar" : $"_ActionBar{b:00}").Address;
                if (addon == null || !addon->IsVisible) continue;
                for (var i = 0; i < addon->UldManager.NodeListCount; i++)
                {
                    var node = addon->UldManager.NodeList[i];
                    if (node == null || node->Type != NodeType.Component) continue;
                    var component = ((AtkComponentNode*)node)->Component;
                    if (component == null || node->Width < 20) continue;
                    for (var j = 0; j < component->UldManager.NodeListCount; j++)
                    {
                        var child = component->UldManager.NodeList[j];
                        if (child == null || child->Type != NodeType.Text) continue;
                        var text = (AtkTextNode*)child;
                        var content = text->NodeText.ToString();
                        // Le texte du raccourci : court, non vide (les autres textes d'une case sont des chiffres de recharge).
                        if (string.IsNullOrWhiteSpace(content) || content.Length > 10 || !char.IsLetterOrDigit(content.Trim()[^1])) continue;
                        if (child->Y > node->Height * 0.5f) continue;
                        var align = (int)text->AlignmentType;
                        var column = align % 3;
                        var row = align / 3;
                        var ax = child->X + (column == 0 ? 0 : column == 1 ? child->Width / 2f : child->Width);
                        var ay = child->Y + (row == 0 ? 0 : row == 1 ? child->Height / 2f : child->Height);
                        layout = new KeyLayout(new Vector2(ax / node->Width, ay / node->Height), column, row, text->FontSize / node->Width,
                            new Vector4(text->TextColor.R, text->TextColor.G, text->TextColor.B, text->TextColor.A) / 255f,
                            new Vector4(text->EdgeColor.R, text->EdgeColor.G, text->EdgeColor.B, text->EdgeColor.A) / 255f);
                        LayoutFromGame = true;
                        return;
                    }
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Emplacement du raccourci illisible");
        }
    }
}
