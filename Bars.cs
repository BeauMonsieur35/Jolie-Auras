using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Ce que suit une barre : une action, un buff ou un débuff (voir Kind), ou une ressource du personnage.
public enum BarSource { Action, Mana, Health }

// Barre de suivi (Expérimental) : une barre qui se vide, comme les barres de WeakAuras.
public sealed class TrackerBar
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public uint JobId { get; set; }
    public BarSource Source { get; set; } = BarSource.Action;
    public Kind Kind { get; set; } = Kind.Buff;
    public uint Id { get; set; }

    public Vector2 Position { get; set; } = new(600, 300);
    public float Width { get; set; } = 220;
    public float Height { get; set; } = 22;
    public bool ShowIcon { get; set; } = true;
    public bool ShowName { get; set; } = true;
    public bool ShowTime { get; set; } = true;
    // Masquer quand il n'y a rien à suivre (effet absent, action prête). Sans effet pendant le placement des barres.
    public bool HideWhenIdle { get; set; } = true;
    public bool CombatOnly { get; set; }
    // La barre se remplit au lieu de se vider.
    public bool Reverse { get; set; }
    public Vector4 Color { get; set; } = new(0.25f, 0.65f, 1f, 1f);
    public Vector4 BackColor { get; set; } = new(0.05f, 0.05f, 0.08f, 0.85f);
    public Vector4 TextColor { get; set; } = Vector4.One;

    public static List<TrackerBar> CopyAll(IEnumerable<TrackerBar> source) => source.Select(b => new TrackerBar
    {
        Name = b.Name, Enabled = b.Enabled, JobId = b.JobId, Source = b.Source, Kind = b.Kind, Id = b.Id,
        Position = b.Position, Width = b.Width, Height = b.Height, ShowIcon = b.ShowIcon, ShowName = b.ShowName,
        ShowTime = b.ShowTime, HideWhenIdle = b.HideWhenIdle, CombatOnly = b.CombatOnly, Reverse = b.Reverse,
        Color = b.Color, BackColor = b.BackColor, TextColor = b.TextColor,
    }).ToList();
}

// Dessin des barres de suivi.
public sealed class BarsOverlay : IDisposable
{
    private readonly Plugin plugin;
    private readonly Fonts fonts = new();
    // Durée totale d'un effet : le jeu ne la donne pas, on retient la plus longue durée restante vue depuis son apparition.
    private readonly Dictionary<Guid, float> longest = new();

    public BarsOverlay(Plugin plugin) => this.plugin = plugin;

    public void Dispose() => fonts.Dispose();

    private Config Config => plugin.Config;

    public void Draw(IBattleChara player, IBattleChara? target)
    {
        foreach (var bar in plugin.Bars)
        {
            if (!bar.Enabled || (bar.JobId != 0 && bar.JobId != player.ClassJob.RowId)) continue;
            if (Config.Locked && bar.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat]) continue;
            DrawBar(bar, player, target);
        }
    }

    private void DrawBar(TrackerBar bar, IBattleChara player, IBattleChara? target)
    {
        // Ce que la barre montre : part restante (0 à 1), texte à droite, icône et nom.
        float fraction;
        string time = string.Empty;
        var idle = false;
        uint iconId = 0;
        string label = bar.Name;

        switch (bar.Source)
        {
            case BarSource.Mana:
            case BarSource.Health:
            {
                var mana = bar.Source == BarSource.Mana;
                var current = mana ? player.CurrentMp : player.CurrentHp;
                var max = mana ? player.MaxMp : player.MaxHp;
                fraction = max > 0 ? Math.Clamp((float)current / max, 0, 1) : 0;
                time = $"{fraction * 100:0}%";
                if (label.Length == 0) label = mana ? "Mana" : "Points de vie";
                break;
            }
            default:
            {
                if (bar.Id == 0)
                {
                    fraction = 0;
                    idle = true;
                    if (label.Length == 0) label = "Choisis une action ou un effet";
                    break;
                }

                var entry = new Entry { Kind = bar.Kind, Id = bar.Id };
                var state = plugin.Data.Read(entry, player, target);
                iconId = state.IconId != 0 ? state.IconId : plugin.Data.IconOf(entry);
                if (label.Length == 0) label = plugin.Data.EntryName(entry);

                // Action : le temps de recharge restant. Effet : le temps restant avant qu'il disparaisse.
                var running = bar.Kind == Kind.Cooldown ? state.Remaining > 0 : state.Active;
                var remaining = running ? state.Remaining : 0;
                float total;
                if (bar.Kind == Kind.Cooldown)
                {
                    total = state.Duration;
                }
                else
                {
                    longest[bar.Key] = running ? Math.Max(longest.GetValueOrDefault(bar.Key), remaining) : 0;
                    total = longest[bar.Key];
                }

                idle = !running;
                fraction = running && total > 0 ? Math.Clamp(remaining / total, 0, 1) : 0;
                if (running) time = remaining >= 10 ? ((int)MathF.Ceiling(remaining)).ToString() : remaining.ToString("0.0");
                break;
            }
        }

        // Joué (verrouillé) : rien à suivre, rien à montrer.
        if (Config.Locked && bar.HideWhenIdle && idle) return;

        if (bar.Reverse) fraction = 1 - fraction;

        var scale = ImGuiHelpers.GlobalScale;
        var height = bar.Height * scale;
        var size = new Vector2(bar.Width * scale + (bar.ShowIcon ? height : 0), height);
        var origin = ImGui.GetMainViewport().Pos + bar.Position;

        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
                    | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (Config.Locked) flags |= ImGuiWindowFlags.NoInputs;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(origin, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);

        if (ImGui.Begin($"##jolieauras-bar{bar.Key}", flags))
        {
            var draw = ImGui.GetWindowDrawList();
            var left = origin;

            if (bar.ShowIcon)
            {
                if (iconId != 0)
                {
                    var texture = Plugin.Textures.GetFromGameIcon(new GameIconLookup(iconId)).GetWrapOrEmpty();
                    draw.AddImage(texture.Handle, origin, origin + new Vector2(height), new Vector2(0.04f), new Vector2(0.96f));
                }
                else
                {
                    draw.AddRectFilled(origin, origin + new Vector2(height), ImGui.GetColorU32(bar.BackColor));
                }

                left.X += height;
            }

            var end = origin + size;
            draw.AddRectFilled(left, end, ImGui.GetColorU32(bar.BackColor));
            var filled = left.X + (end.X - left.X) * fraction;
            if (fraction > 0) draw.AddRectFilled(left, new Vector2(filled, end.Y), ImGui.GetColorU32(bar.Color));
            draw.AddRect(origin, end, ImGui.GetColorU32(new Vector4(0, 0, 0, 0.9f)));

            using (fonts.Push("Axis", GameFontFamily.Axis, height * 0.6f))
            {
                var text = ImGui.GetColorU32(bar.TextColor);
                var shadow = ImGui.GetColorU32(new Vector4(0, 0, 0, 1));
                var pad = 4 * scale;
                draw.PushClipRect(left, end, true);
                if (bar.ShowName && label.Length > 0)
                {
                    var at = new Vector2(left.X + pad, origin.Y + (height - ImGui.CalcTextSize(label).Y) / 2);
                    draw.AddText(at + Vector2.One, shadow, label);
                    draw.AddText(at, text, label);
                }

                if (bar.ShowTime && time.Length > 0)
                {
                    var measured = ImGui.CalcTextSize(time);
                    var at = new Vector2(end.X - pad - measured.X, origin.Y + (height - measured.Y) / 2);
                    draw.AddText(at + Vector2.One, shadow, time);
                    draw.AddText(at, text, time);
                }

                draw.PopClipRect();
            }

            // Déverrouillé : la barre se déplace à la souris.
            if (!Config.Locked)
            {
                ImGui.SetCursorScreenPos(origin);
                ImGui.InvisibleButton($"##drag{bar.Key}", size);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Glisser pour déplacer cette barre");
                if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) bar.Position += ImGui.GetIO().MouseDelta;
                if (ImGui.IsItemDeactivated()) plugin.Save();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
