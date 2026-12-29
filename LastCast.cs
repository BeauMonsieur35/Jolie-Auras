using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Icône du dernier sort du GCD utilisé.
public sealed class LastCastConfig
{
    public bool Enabled { get; set; }
    public Vector2 Position { get; set; } = new(500, 500);
    public int IconSize { get; set; } = 60;
    public int Alpha { get; set; } = 100;
    public bool CombatOnly { get; set; }
    // Secondes avant de disparaître (0 : reste affichée).
    public int HideAfter { get; set; }

    public bool ShowName { get; set; } = true;
    public Side NameSide { get; set; } = Side.Below;
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
}

public sealed partial class Overlay
{
    private const byte GlobalRecast = 58; // groupe de recharge du GCD dans les données du jeu
    // Ninja : les signes (Ten, Chi, Jin) ne comptent pas, c'est le ninjutsu qui suit qui s'affiche.
    private static readonly HashSet<uint> Mudras = new() { 2259, 2261, 2263, 18805, 18806, 18807 };

    private (uint Action, uint Job, double At) lastCast;
    private Vector2? lastCastDrag;
    private (uint Job, uint Action) lastCastSample;

    private void OnLastCast(uint caster, uint action)
    {
        if (Plugin.Objects.LocalPlayer is not { } player || caster != player.EntityId) return;
        plugin.Data.NoteMonkHit(action);
        if ((!Config.LastCast.Enabled && !Config.GcdBar.Enabled) || Mudras.Contains(action)) return;
        if (IsGlobal(action)) lastCast = (action, player.ClassJob.RowId, ImGui.GetTime());
    }

    // Les attaques automatiques et les coups déclenchés tout seuls n'ont pas ce groupe de recharge.
    private static bool IsGlobal(uint action) =>
        Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(action, out var row)
        && (row.CooldownGroup == GlobalRecast || row.AdditionalCooldownGroup == GlobalRecast);

    private void DrawLastCast(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.LastCast;
        if (!config.Enabled || immersed) return;
        var job = player.ClassJob.RowId;
        var action = lastCast.Job == job ? lastCast.Action : 0;
        if (Config.Locked)
        {
            if (action == 0) return;
            if (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) return;
            if (config.HideAfter > 0 && ImGui.GetTime() - lastCast.At > config.HideAfter) return;
        }
        // Déverrouillé : toujours visible pour la placer, avec un sort du job en exemple.
        else if (action == 0)
        {
            if (lastCastSample.Job != job) lastCastSample = (job, plugin.Data.JobActions(job).Where(a => IsGlobal(a.Id)).Select(a => a.Id).FirstOrDefault());
            action = lastCastSample.Action;
        }

        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(action, out var row)) return;

        var viewport = ImGui.GetMainViewport();
        var size = new Vector2(MathF.Round(Math.Clamp(config.IconSize, 16, 200) * ImGuiHelpers.GlobalScale));
        var at = viewport.Pos + new Vector2(Snap(config.Position.X), Snap(config.Position.Y));
        if (covers.Any(c => at.X < c.Max.X && at.X + size.X > c.Min.X && at.Y < c.Max.Y && at.Y + size.Y > c.Min.Y)) return;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolielastcast", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Clamp(config.Alpha, 10, 100) / 100f);
            DressedIcon(row.Icon, at, size);
            if (config.ShowName) WriteBeside(row.Name.ExtractText(), config.Name, config.NameSide, at, size);
            ImGui.PopStyleVar();
        }

        ImGui.End();
        ImGui.PopStyleVar();
        if (!Config.Locked) DragModule("lastcast", at, size, config.Position, ref lastCastDrag, p => config.Position = p);
    }

    // Icône d'un sort seule, avec le même habillage que les autres icônes.
    private void DressedIcon(uint icon, Vector2 at, Vector2 size, float edge = 1)
    {
        var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrEmpty();
        var white = ImGui.GetColorU32(Vector4.One);
        if (Config.IconBorder) IconPicture(ImGui.GetWindowDrawList(), texture.Handle, at, size, true, white);
        else if (Config.Mask) ImGui.GetWindowDrawList().AddImage(texture.Handle, at, at + size, new Vector2(0.04f), new Vector2(0.96f), white);
        else ImGui.GetWindowDrawList().AddImage(texture.Handle, at, at + size, Vector2.Zero, Vector2.One, white);
        if (Config.IconBorder) IconEdge(at, size, edge);
        else if (Config.Mask) DrawPart(at, size, 0, 0, new Vector4(1, 1, 1, edge));
    }

    // Texte à côté d'une icône.
    private void WriteBeside(string text, CdText style, Side side, Vector2 at, Vector2 size)
    {
        using var font = fonts.Push(style.Font, GameFontFamily.Axis, Math.Clamp(style.Points, 8, 80), Config.ExpresswayPath);
        var wide = ImGui.CalcTextSize(text);
        var gap = 6 * ImGuiHelpers.GlobalScale;
        var place = at + side switch
        {
            Side.Above => new Vector2((size.X - wide.X) / 2, -wide.Y - gap),
            Side.Left => new Vector2(-wide.X - gap, (size.Y - wide.Y) / 2),
            Side.Right => new Vector2(size.X + gap, (size.Y - wide.Y) / 2),
            _ => new Vector2((size.X - wide.X) / 2, size.Y + gap),
        } + new Vector2(style.X, style.Y);
        Outlined(new Vector2(MathF.Round(place.X), MathF.Round(place.Y)), text, style.OutlineColor, style.Outline ? style.OutlineWidth : 0, style.Color);
    }

    // Déverrouillé, sur ce qui vient d'être dessiné : le clic droit ouvre ses réglages.
    internal static void RightClick(Action open)
    {
        if (!ImGui.IsItemHovered()) return;
        if (!ImGui.IsItemActive())
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 6) * ImGuiHelpers.GlobalScale);
            ImGui.SetTooltip("Clic droit : réglages");
            ImGui.PopStyleVar();
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) open();
    }

    // Déverrouillé : l'élément lui-même se déplace à la souris.
    private void DragModule(string id, Vector2 at, Vector2 size, Vector2 position, ref Vector2? drag, Action<Vector2> set)
    {
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if (ImGui.Begin($"##jolie{id}drag", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            ImGui.InvisibleButton("##move", size);
            if (ImGui.IsItemHovered() || ImGui.IsItemActive())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
                MarkBlock(id, at, size);
            }

            RightClick(() => plugin.Settings.Show(id));

            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                drag = drag == null ? position + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left) : drag + ImGui.GetIO().MouseDelta;
                var next = Config.SnapToGrid ? SnapToGrid(drag.Value, size) : drag.Value;
                // Milieu de l'écran : aimant plus fort que la grille, avec un trait doré quand c'est centré.
                var screen = ImGui.GetMainViewport();
                if (MathF.Abs(drag.Value.X + size.X / 2 - screen.Size.X / 2) <= 25 * ImGuiHelpers.GlobalScale)
                {
                    next.X = (screen.Size.X - size.X) / 2;
                    var middle = screen.Pos.X + screen.Size.X / 2;
                    ImGui.GetForegroundDrawList().AddLine(new Vector2(middle, screen.Pos.Y), new Vector2(middle, screen.Pos.Y + screen.Size.Y), ImGui.GetColorU32(Ui.Gold), 1);
                }

                set(next);
            }

            if (ImGui.IsItemDeactivated() && drag != null)
            {
                drag = null;
                plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}

public sealed partial class SettingsWindow
{
    private bool DrawLastCastOptions()
    {
        var c = Config.LastCast;
        var changed = false;
        Ui.Section("Dernier sort utilisé (GCD)");
        var enabled = c.Enabled;
        if (ImGui.Checkbox("Afficher l'icône du dernier sort utilisé##last", ref enabled)) { c.Enabled = enabled; changed = true; }
        if (!c.Enabled) return changed;

        SubBegin();
        ImGui.TextDisabled("Déverrouille pour la déplacer à la souris.");
        var size = c.IconSize;
        if (Slim("Taille de l'icône##last", ref size, 16, 200)) { c.IconSize = Math.Clamp(size, 16, 200); changed = true; }
        var alpha = c.Alpha;
        if (Slim("Opacité (%)##last", ref alpha, 10, 100)) { c.Alpha = Math.Clamp(alpha, 10, 100); changed = true; }
        var hide = c.HideAfter;
        if (Slim("Disparaît après (secondes, 0 = jamais)##last", ref hide, 0, 30)) { c.HideAfter = Math.Clamp(hide, 0, 30); changed = true; }
        var combat = c.CombatOnly;
        if (ImGui.Checkbox("En combat seulement##last", ref combat)) { c.CombatOnly = combat; changed = true; }
        SubEnd();

        var name = c.ShowName;
        if (ImGui.Checkbox("Nom du sort##last", ref name)) { c.ShowName = name; changed = true; }
        if (!c.ShowName) return changed;
        var side = Math.Max(0, Array.IndexOf(CdSideValues, c.NameSide));
        ImGui.SetNextItemWidth(260);
        if (ImGui.Combo("Place du nom##last", ref side, CdSides, CdSides.Length)) { c.NameSide = CdSideValues[side]; changed = true; }
        return CooldownText("last", c.Name) || changed;
    }
}
