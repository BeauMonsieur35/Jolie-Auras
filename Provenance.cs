using System.IO.Compression;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Provenance des objets : sous l'info-bulle du jeu, où et comment obtenir l'objet survolé.
public sealed class ItemSourceConfig
{
    public bool Enabled { get; set; }
    public int Max { get; set; } = 4;
}

// Les provenances, déjà écrites en français (voir Provenance/Generateur). Données de FFXIV Teamcraft, licence MIT.
internal static class ItemSources
{
    public readonly record struct Way(string Title, string[] Lines);

    private static volatile Dictionary<uint, string>? table;
    private static bool asked;

    // Lu en arrière-plan, au premier objet survolé : rien d'ici là.
    private static void Load()
    {
        asked = true;
        Task.Run(() =>
        {
            try
            {
                var read = new Dictionary<uint, string>(42000);
                using var stream = typeof(ItemSources).Assembly.GetManifestResourceStream("JolieAuras.Provenance.objets.gz")!;
                using var lines = new StreamReader(new GZipStream(stream, CompressionMode.Decompress), Encoding.UTF8);
                while (lines.ReadLine() is { } line)
                    if (line.IndexOf('\t') is var cut and > 0 && uint.TryParse(line.AsSpan(0, cut), out var id)) read[id] = line[(cut + 1)..];
                table = read;
            }
            catch (Exception error) { Plugin.Log.Error(error, "Provenance des objets"); }
        });
    }

    public static List<Way> Of(uint item)
    {
        if (!asked) Load();
        if (table?.GetValueOrDefault(item) is not { } text) return new();
        return text.Split('\t').Select(block => block.Split('|')).Select(parts => new Way(parts[0], parts[1..])).ToList();
    }
}

public sealed partial class Overlay
{
    internal const string SourceName = "Provenance des objets";
    private uint sourceItem;
    private List<ItemSources.Way> sourceWays = new();

    // Après CutTips : ce cadre va avec l'info-bulle, il n'est pas découpé par elle.
    private unsafe void DrawItemSource()
    {
        if (!Config.ItemSource.Enabled || Plugin.Objects.LocalPlayer == null || Plugin.GameGui.GameUiHidden) return;
        // Haute qualité : 1 000 000 de plus ; collectionnable : 500 000 de plus. Au-delà de 2 000 000, objets de quête.
        var id = Plugin.GameGui.HoveredItem switch { 0 or >= 2_000_000 => 0u, >= 1_000_000 and var fine => (uint)(fine - 1_000_000), >= 500_000 and var kept => (uint)(kept - 500_000), var plain => (uint)plain };
        if (id == 0) return;
        var addon = Addons.Find("ItemDetail");
        if (addon == null || addon->RootNode == null || !addon->IsVisible || addon->Scale <= 0) return;
        if (id != sourceItem || sourceWays.Count == 0) (sourceItem, sourceWays) = (id, ItemSources.Of(id));
        if (sourceWays.Count == 0) return;

        var viewport = ImGui.GetMainViewport();
        // Même cadre que dans GameWindows : sans l'ombre.
        var min = viewport.Pos + new Vector2(addon->X, addon->Y) + new Vector2(5 * addon->Scale);
        var max = viewport.Pos + new Vector2(addon->X, addon->Y) + new Vector2(addon->RootNode->Width - 5, addon->RootNode->Height - 8) * addon->Scale;
        if (max.X - min.X < 50 || max.Y <= min.Y) return;

        var made = TipSet(false);
        var scale = ImGuiHelpers.GlobalScale;
        var pad = new Vector2(MathF.Round(made.Size * 2 / 3f), MathF.Round(made.Size * 0.5f)) * scale;
        var gap = MathF.Round(made.Size * 0.35f * scale);
        var width = max.X - min.X;
        var wrap = width - pad.X * 2;
        var most = Math.Clamp(Config.ItemSource.Max, 1, 10);
        var ways = sourceWays.Take(most).ToList();
        if (sourceWays.Count > most) ways.Add(new("Aussi", new[] { string.Join(", ", sourceWays.Skip(most).Select(w => w.Title)) }));

        var high = pad.Y * 2 + Write(false);
        // Dessous, sinon dessus, sinon à côté.
        var (top, bottom) = (viewport.Pos.Y, viewport.Pos.Y + viewport.Size.Y);
        var at = new Vector2(min.X, max.Y + 3 * scale);
        if (at.Y + high > bottom) at.Y = min.Y - 3 * scale - high;
        if (at.Y < top)
        {
            var right = max.X + 3 * scale;
            at = new Vector2(right + width <= viewport.Pos.X + viewport.Size.X ? right : min.X - 3 * scale - width, MathF.Max(top, MathF.Min(min.Y, bottom - high)));
        }

        Ui.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(new Vector2(Snap(at.X), Snap(at.Y)), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, high), ImGuiCond.Always);
        if (ImGui.Begin("##provenance", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            Ui.Strip();
            Write(true);
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        Ui.PopStyle();

        // Mesure (draw à faux) ou écrit : les deux passent par ici, pour que la hauteur soit toujours juste.
        float Write(bool draw)
        {
            var tall = 0f;
            for (var i = 0; i < ways.Count; i++)
            {
                if (i > 0) { tall += gap; if (draw) ImGui.Dummy(new Vector2(1, gap)); }
                using (TipFace(made.Head, made.Size)) tall += Line(ways[i].Title, Ui.TitleInk);
                foreach (var line in ways[i].Lines)
                    // L'étoile manque à plusieurs polices au choix : celle des réglages l'a toujours.
                    using (line.Contains('★') ? Fonts.Push(made.Text, made.Size * scale) : TipFace(made.Text, made.Size)) tall += Line(line, Config.TipColor);
            }

            return tall;

            float Line(string text, Vector4 color)
            {
                var size = ImGui.CalcTextSize(text, false, wrap);
                if (!draw) return size.Y;
                var place = ImGui.GetCursorScreenPos();
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
                ImGui.PushStyleColor(ImGuiCol.Text, color);
                ImGui.TextUnformatted(text);
                ImGui.PopStyleColor();
                ImGui.PopTextWrapPos();
                ImGui.SetCursorScreenPos(place with { Y = place.Y + size.Y });
                return size.Y;
            }
        }
    }
}

public sealed partial class SettingsWindow
{
    private const string SourcePage = Overlay.SourceName;

    private void DrawSourcePage()
    {
        var c = Config.ItemSource;
        Ui.Card("Apparence", "Au survol d'un objet : un cadre sous l'info-bulle du jeu dit où et comment l'obtenir.\nTaille, police et couleur des textes : celles des infobulles.");
        Num("Nombre maximum", c.Max, 1, 10, v => c.Max = v, "Un objet a parfois plusieurs provenances. Les suivantes sont seulement nommées, sur la dernière ligne.");
        Ui.EndCard();
        Ui.Note("Données de FFXIV Teamcraft (ffxivteamcraft.com), licence MIT.\nPas de cadre : la provenance de l'objet n'est pas connue.");
    }
}
