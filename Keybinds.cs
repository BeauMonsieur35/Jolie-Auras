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
    // Case où chaque action a été trouvée : sa touche reste affichée même quand la case montre autre chose, tant que la case n'est pas changée.
    private static readonly Dictionary<uint, (uint Bar, uint Slot, RaptureHotbarModule.HotbarSlotType Type, uint Command)> places = new();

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
    public static string Of(uint actionId, GameData data)
    {
        Refresh();
        if (cache.TryGetValue(actionId, out var known)) return known;
        return cache[actionId] = Find(actionId, data);
    }

    // Objet (potion) : la case qui le contient, en qualité normale ou supérieure.
    public static string OfItem(Entry entry, uint job, GameData data)
    {
        Refresh();
        // Rangé à part des actions, qui peuvent avoir le même numéro.
        var id = 0x80000000 | (entry.Id != 0 ? entry.Id : 0x40000000 | job);
        if (cache.TryGetValue(id, out var known)) return known;
        // D'abord la potion montrée, sinon une autre du même type.
        var text = Find(id, data, item => data.IsSameItem(entry, item, job, true));
        return cache[id] = text.Length > 0 ? text : Find(id, data, item => data.IsSameItem(entry, item, job, false));
    }

    private static void Refresh()
    {
        if ((DateTime.UtcNow - refreshed).TotalSeconds < 1) return;
        cache.Clear();
        refreshed = DateTime.UtcNow;
    }

    // Texte du raccourci : « C » (Ctrl), « S » (Maj), « A » (Alt) puis la touche, par exemple « S5 » ou « C5 ».
    // Les modifications viennent du réglage de la touche (pas du texte du jeu, qui les écrit avec des symboles) ; la touche vient du texte du jeu, symboles retirés.
    private static string Compose(string hint, uint bar, uint slot)
    {
        var key = new string(hint.Where(c => !char.IsWhiteSpace(c) && c != '+' && c != '§' && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.PrivateUse
                                             && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray());
        foreach (var word in new[] { "Majuscule", "Maj", "Shift", "Contrôle", "Control", "Ctrl", "Ctl", "Alt" })
            key = key.Replace(word, "", StringComparison.OrdinalIgnoreCase);
        // Le jeu écrit Maj, Ctrl, Alt et le pavé numérique avec des caractères à lui : la touche réglée fait foi.
        // Seule exception : un chiffre que le jeu montre autrement (clavier AZERTY) garde le texte du jeu.
        var named = KeyName(bar, slot);
        if (named.Length > 0 && (key.Length == 0 || !char.IsAsciiDigit(named[0]) || key.EndsWith(named))) key = named;
        // Touche hors de cette liste : les symboles collés devant un caractère ordinaire sont retirés.
        else if (key.Any(char.IsAscii)) key = new string(key.Where(char.IsAscii).ToArray());
        var prefix = string.Empty;
        try
        {
            if (SettingOf(bar, slot) is { } setting)
            {
                if ((setting.KeyModifier & KeyModifierFlag.Ctrl) != 0) prefix += "C";
                if ((setting.KeyModifier & KeyModifierFlag.Shift) != 0) prefix += "S";
                if ((setting.KeyModifier & KeyModifierFlag.Alt) != 0) prefix += "A";
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Touche de modification illisible");
        }

        return key.Length > 0 ? prefix + key : string.Empty;
    }

    private static string Find(uint actionId, GameData data, Func<uint, bool>? item = null)
    {
        try
        {
            var module = RaptureHotbarModule.Instance();
            if (module == null) return string.Empty;
            // D'abord l'action exacte, puis une autre version de la même action (Suppuration / Nécrose), puis la case où elle apparaît sous condition.
            for (var pass = 0; pass < (item != null ? 1 : 3); pass++)
            for (uint bar = 0; bar < 10; bar++)
            for (uint slot = 0; slot < 16; slot++)
            {
                var entry = module->GetSlotById(bar, slot);
                if (entry == null || entry->CommandType == RaptureHotbarModule.HotbarSlotType.Empty) continue;
                // L'action de la case, celle qu'elle affiche (version améliorée), et pour une macro celle de son icône.
                if (!Same(entry->CommandType, entry->CommandId) && !Same(entry->ApparentSlotType, entry->ApparentActionId)
                    && !Same(entry->OriginalApparentSlotType, entry->OriginalApparentActionId)) continue;
                var text = TextOf(entry, bar, slot);
                if (text.Length == 0) continue;
                places[actionId] = (bar, slot, entry->CommandType, entry->CommandId);
                return text;

                bool Same(RaptureHotbarModule.HotbarSlotType type, uint id)
                {
                    if (item != null) return type == RaptureHotbarModule.HotbarSlotType.Item && item(id);
                    // Sprint est rangé dans les actions générales du jeu.
                    if (type == RaptureHotbarModule.HotbarSlotType.GeneralAction && id == 4) id = GameData.Sprint;
                    else if (type != RaptureHotbarModule.HotbarSlotType.Action) return false;
                    return pass switch { 0 => id == actionId, 1 => data.SameLineage(id, actionId), _ => data.AppearsOn(actionId, id) };
                }
            }

            if (places.TryGetValue(actionId, out var place))
            {
                var kept = module->GetSlotById(place.Bar, place.Slot);
                if (kept != null && kept->CommandType == place.Type && kept->CommandId == place.Command) return TextOf(kept, place.Bar, place.Slot);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Verbose(e, "Raccourci illisible");
        }

        return string.Empty;
    }

    private static string TextOf(RaptureHotbarModule.HotbarSlot* entry, uint bar, uint slot)
    {
        var hint = entry->KeybindHintString;
        return Compose(string.IsNullOrWhiteSpace(hint) ? KeyName(bar, slot) : hint.Trim(), bar, slot);
    }

    // La touche réglée pour une case (deux possibles : la première qui est réglée).
    private static KeySetting? SettingOf(uint bar, uint slot)
    {
        var input = UIInputData.Instance();
        if (input == null || slot >= 12) return null;
        var keybind = input->GetKeybind((InputId)(57 + bar * 12 + slot));
        if (keybind == null) return null;
        return keybind->KeySettings[0].Key != 0 ? keybind->KeySettings[0] : keybind->KeySettings[1];
    }

    // Barre masquée : le jeu n'écrit pas le texte du raccourci, on le tire du réglage de la touche (lettres, chiffres, F1 à F12, pavé numérique).
    private static string KeyName(uint bar, uint slot) => (int)(SettingOf(bar, slot)?.Key ?? 0) switch
    {
        var key and (>= 48 and <= 57 or >= 65 and <= 90) => ((char)key).ToString(),
        var key and >= 96 and <= 105 => $"N{key - 96}",
        var key and >= 112 and <= 123 => $"F{key - 111}",
        _ => string.Empty,
    };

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
