using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace JolieAuras;

// Flash de l'icône d'un sort au moment où il a fini de recharger.
public sealed class SpellReadyConfig
{
    public bool Enabled { get; set; }
    // Coin en haut à gauche de l'icône. Vide : au milieu de l'écran.
    public Vector2? Position { get; set; }
    public int IconSize { get; set; } = 90;
    public int Alpha { get; set; } = 60;
    public float Duration { get; set; } = 1f;
    // Éclat de lumière au milieu de l'icône, au début.
    public bool Flash { get; set; } = true;
    public Vector4 FlashColor { get; set; } = new(1, 1, 1, 0.9f);
    // Les sorts qui reviennent plus vite ne sont pas annoncés.
    public int MinRecast { get; set; } = 10;
    public bool CombatOnly { get; set; }

    public bool ShowText { get; set; } = true;
    public string Text { get; set; } = string.Empty; // vide : le nom du sort
    public Side TextSide { get; set; } = Side.Below;
    public CdText Style { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
}

public sealed partial class Overlay
{
    // Dernière lecture d'un groupe de recharge : son action, ce qui est prêt (0 ou 1, ou le nombre de charges) et le temps qui restait.
    private readonly record struct ReadySeen(uint Action, int Ready, float Left, float Recast);

    private readonly Dictionary<int, ReadySeen> readySeen = new();
    private readonly List<(uint Action, double At)> readyShown = new();
    private double readyRead = -10;
    private uint readyJob;
    private Vector2? readyDrag;
    private (uint Job, uint Action) readySample;

    private unsafe void DetectReady(IBattleChara player)
    {
        var manager = ActionManager.Instance();
        if (manager == null) return;
        var now = ImGui.GetTime();
        // Changement de job, chargement, cinématique : on note l'état sans rien annoncer.
        var fresh = now - readyRead > 1 || readyJob != player.ClassJob.RowId;
        (readyRead, readyJob) = (now, player.ClassJob.RowId);
        if (fresh) readySeen.Clear();

        List<uint>? done = null;
        var early = 0;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        for (var group = 0; group < 80; group++)
        {
            if (group is GlobalRecast - 1 or GlobalRecast) continue;
            var detail = manager->GetRecastGroupDetail(group);
            if (detail == null) continue;
            var active = Convert.ToBoolean(detail->IsActive);
            var known = readySeen.TryGetValue(group, out var before);
            if (!active && !known) continue;

            var action = active && detail->ActionId != 0 ? detail->ActionId : before.Action;
            // Les potions et les actions générales ont aussi leurs groupes : seuls les sorts comptent.
            if (action == 0 || action == GameData.Sprint || !sheet.TryGetRow(action, out var row) || !Mine(row, group)) { readySeen.Remove(group); continue; }

            var most = ActionManager.GetMaxCharges(action, player.Level);
            var (total, elapsed) = GameData.RealRecast(action, player.Level, detail->Total, detail->Elapsed);
            if (elapsed <= 0 && detail->Elapsed > 0) active = false; // déjà prêt à ce niveau, même si le jeu compte encore
            if (!active && !known) continue;
            var ready = most > 1 ? Math.Min((int)manager->GetCurrentCharges(action), most) : active ? 0 : 1;
            var recast = !active ? before.Recast : most > 1 ? ActionManager.GetAdjustedRecastTime(ActionType.Action, action) / 1000f : total;
            if (known && ready > before.Ready && recast >= Config.SpellReady.MinRecast)
            {
                (done ??= new List<uint>()).Add(action);
                if (before.Left > 1.5f) early++;
            }

            if (active) readySeen[group] = new ReadySeen(action, ready, recast > 0 ? recast - elapsed % recast : 0, recast);
            else readySeen.Remove(group);
        }

        // Le jeu a tout remis à zéro d'un coup (combat recommencé) : pas d'annonce.
        if (done == null || early >= 3) return;
        foreach (var action in done)
        {
            readyShown.RemoveAll(s => s.Action == action);
            readyShown.Add((action, now));
        }

        static bool Mine(Lumina.Excel.Sheets.Action row, int group) =>
            row.CooldownGroup == group + 1 || row.CooldownGroup == group || row.AdditionalCooldownGroup == group + 1 || row.AdditionalCooldownGroup == group;
    }

    private static Vector2 ReadySize(SpellReadyConfig c) => new(MathF.Round(Math.Clamp(c.IconSize, 16, 300) * ImGuiHelpers.GlobalScale));
    private static Vector2 ReadyPlace(SpellReadyConfig c) => c.Position ?? (ImGui.GetMainViewport().Size - ReadySize(c)) / 2;

    private const float ReadyFrom = 0.88f, ReadyTo = 1.1f;

    // Apparition rapide, puis fondu. L'icône et son texte grossissent pendant tout ce temps, sans départ ni arrêt brusque.
    internal static (float Alpha, float Zoom) ReadyLook(float part)
    {
        part = Math.Clamp(part, 0, 1);
        var alpha = part < 0.12f ? part / 0.12f : part < 0.45f ? 1 : 1 - (part - 0.45f) / 0.55f;
        return (alpha * alpha * (3 - 2 * alpha), ReadyFrom + (ReadyTo - ReadyFrom) * part * part * (3 - 2 * part));
    }

    // Éclat : monte très vite, retombe en douceur, et s'élargit.
    internal static (float Alpha, float Reach) ReadyFlash(float part)
    {
        const float rise = 0.08f, end = 0.6f;
        if (part <= 0 || part >= end) return (0, 0);
        var alpha = part < rise ? part / rise : 1 - (part - rise) / (end - rise);
        var way = 1 - part / end;
        return (alpha * alpha * (3 - 2 * alpha), 0.45f + 0.55f * (1 - way * way));
    }

    // Tache de lumière : pleine au milieu, transparente au bord.
    private static void SoftLight(ImDrawListPtr draw, Vector2 center, Vector2 reach, Vector4 color)
    {
        const int sides = 48;
        var full = ImGui.ColorConvertFloat4ToU32(color);
        var half = ImGui.ColorConvertFloat4ToU32(color with { W = color.W * 0.35f });
        var none = ImGui.ColorConvertFloat4ToU32(color with { W = 0 });
        var uv = ImGui.GetFontTexUvWhitePixel();
        draw.PrimReserve(sides * 9, sides * 2 + 1);
        var first = draw.VtxCurrentIdx;
        draw.PrimWriteVtx(center, uv, full);
        for (var i = 0; i < sides; i++)
        {
            var way = new Vector2(MathF.Cos(i * MathF.Tau / sides), MathF.Sin(i * MathF.Tau / sides)) * reach;
            draw.PrimWriteVtx(center + way * 0.45f, uv, half);
            draw.PrimWriteVtx(center + way, uv, none);
        }

        for (var i = 0; i < sides; i++)
        {
            uint near = (uint)(first + 1 + i * 2), nearNext = (uint)(first + 1 + (i + 1) % sides * 2);
            foreach (var index in new[] { first, near, nearNext, near, near + 1, nearNext + 1, near, nearNext + 1, nearNext }) draw.PrimWriteIdx((ushort)index);
        }
    }

    // Image dont les bords se fondent dans le décor : un quadrillage, de plus en plus transparent vers l'extérieur.
    private static void SoftPicture(ImDrawListPtr draw, ImTextureID texture, Vector2 at, Vector2 size)
    {
        const int cells = 16;
        const float fade = 0.2f; // part de l'icône qui se fond, de chaque côté
        draw.PushTextureID(texture);
        draw.PrimReserve(cells * cells * 6, (cells + 1) * (cells + 1));
        var first = draw.VtxCurrentIdx;
        for (var y = 0; y <= cells; y++)
        for (var x = 0; x <= cells; x++)
        {
            var part = new Vector2(x, y) / cells;
            // Coins arrondis : la distance au bord se mesure depuis le milieu plein de l'image.
            var beyond = Vector2.Max(Vector2.Abs(part - new Vector2(0.5f)) - new Vector2(0.5f - fade), Vector2.Zero) / fade;
            var full = 1 - Math.Clamp(beyond.Length(), 0, 1);
            draw.PrimWriteVtx(at + part * size, new Vector2(0.04f) + part * 0.92f, ImGui.GetColorU32(new Vector4(1, 1, 1, full * full * (3 - 2 * full))));
        }

        for (var y = 0; y < cells; y++)
        for (var x = 0; x < cells; x++)
        {
            var corner = (uint)(first + y * (cells + 1) + x);
            foreach (var index in new[] { corner, corner + 1, corner + cells + 2, corner, corner + cells + 2, corner + cells + 1 }) draw.PrimWriteIdx((ushort)index);
        }

        draw.PopTextureID();
    }

    private void DrawSpellReady(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.SpellReady;
        if (!config.Enabled) return;
        DetectReady(player);
        var now = ImGui.GetTime();
        var length = Math.Clamp(config.Duration, 0.3f, 5f);
        readyShown.RemoveAll(s => now - s.At >= length);

        var icons = new List<(uint Action, float Part)>();
        if (!Config.Locked)
        {
            // Déverrouillé : un sort du job en exemple, qui flashe en boucle.
            var job = player.ClassJob.RowId;
            if (readySample.Job != job)
                readySample = (job, plugin.Data.JobActions(job).Select(a => a.Id)
                    .FirstOrDefault(id => !IsGlobal(id) && id != GameData.Sprint && ActionManager.GetAdjustedRecastTime(ActionType.Action, id) >= 30000));
            icons.Add((readySample.Action, (float)(now % (length + 0.4f)) / length));
        }
        else
        {
            if (immersed || (config.CombatOnly && !Plugin.Condition[ConditionFlag.InCombat])) return;
            icons.AddRange(readyShown.Select(s => (s.Action, (float)(now - s.At) / length)));
        }

        if (icons.Count == 0) return;
        var viewport = ImGui.GetMainViewport();
        var size = ReadySize(config);
        var place = ReadyPlace(config);
        var at = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
        if (covers.Any(c => at.X < c.Max.X && at.X + size.X > c.Min.X && at.Y < c.Max.Y && at.Y + size.Y > c.Min.Y)) return;
        DrawReadyIcons(config, icons, at, size);
        if (!Config.Locked) DragModule("sortpret", at, size, place, ref readyDrag, p => config.Position = p);
    }

    // Plusieurs sorts prêts en même temps : côte à côte, centrés sur la même place.
    private void DrawReadyIcons(SpellReadyConfig config, List<(uint Action, float Part)> icons, Vector2 at, Vector2 size)
    {
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliesortpret", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
            string Words(uint action)
            {
                var name = sheet.TryGetRow(action, out var found) ? found.Name.ExtractText() : string.Empty;
                return config.Text.Length == 0 ? name : config.Text.Replace("[nom]", name, StringComparison.OrdinalIgnoreCase);
            }

            // Écart entre deux icônes : assez grand pour que les textes ne se touchent pas.
            var step = size.X * 1.25f;
            if (config.ShowText && icons.Count > 1)
            {
                using var font = fonts.Push(config.Style.Font, GameFontFamily.Axis, Math.Clamp(config.Style.Points, 8, 80), Config.ExpresswayPath);
                var widest = icons.Max(i => ImGui.CalcTextSize(Words(i.Action)).X) + 16 * ImGuiHelpers.GlobalScale;
                widest *= ReadyTo; // sa plus grande taille
                step = Math.Max(step, config.TextSide is Side.Left or Side.Right ? size.X + widest : widest);
            }

            for (var i = 0; i < icons.Count; i++)
            {
                if (icons[i].Part >= 1 || !sheet.TryGetRow(icons[i].Action, out var row)) continue;
                var (alpha, zoom) = ReadyLook(icons[i].Part);
                var center = at + size / 2 + new Vector2((i - (icons.Count - 1) / 2f) * step, 0);
                // Dessinée à sa plus grande taille, puis réduite : au pixel entier, elle grossirait par à-coups.
                var wide = new Vector2(MathF.Round(size.X * ReadyTo));
                var corner = center - wide / 2;
                corner = new Vector2(Snap(corner.X), Snap(corner.Y));
                var middle = corner + wide / 2;
                var draw = ImGui.GetWindowDrawList();
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Max(0.001f, alpha * Math.Clamp(config.Alpha, 5, 100) / 100f));
                var from = draw.VtxBuffer.Size;
                // L'image seule, sans bordure ni cadre.
                SoftPicture(draw, Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle, corner, wide);
                Shrink(from, zoom / ReadyTo);

                var (shine, reach) = ReadyFlash(icons[i].Part);
                if (config.Flash && shine > 0)
                {
                    var light = config.FlashColor with { W = config.FlashColor.W * shine };
                    var half = wide.X / 2 * reach;
                    SoftLight(draw, middle, new Vector2(half * 0.8f), light with { W = light.W * 0.8f });
                    SoftLight(draw, middle, new Vector2(half, half * 0.09f), light);
                    SoftLight(draw, middle, new Vector2(half * 0.09f, half), light);
                }

                // Le texte grossit avec l'icône, autour du même milieu : écrit lui aussi à sa plus grande taille, puis réduit, pour rester net.
                if (config.ShowText)
                {
                    var points = Math.Clamp(config.Style.Points, 8, 80);
                    var style = config.Style.Copy();
                    style.Points = Math.Min(80, (int)MathF.Ceiling(points * ReadyTo));
                    var ratio = (float)style.Points / points;
                    (style.X, style.Y) = ((int)MathF.Round(config.Style.X * ratio), (int)MathF.Round(config.Style.Y * ratio));
                    from = draw.VtxBuffer.Size;
                    WriteBeside(Words(icons[i].Action), style, config.TextSide, middle - size * ratio / 2, size * ratio);
                    Shrink(from, zoom / ratio);
                }

                ImGui.PopStyleVar();

                // Réduit ce qui vient d'être dessiné, autour du milieu de l'icône.
                void Shrink(int start, float scale)
                {
                    for (var p = start; p < draw.VtxBuffer.Size; p++)
                    {
                        ref var point = ref draw.VtxBuffer.Ref(p);
                        point.Pos = middle + (point.Pos - middle) * scale;
                    }
                }
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }
}

public sealed partial class SettingsWindow
{
    private void DrawSpellReadyPage()
    {
        var c = Config.SpellReady;
        Ui.Split();
        Ui.Card("Affichage", "Déverrouille pour voir un exemple et le déplacer à la souris.");
        Num("Taille", c.IconSize, 16, 300, v => c.IconSize = v);
        Num("Opacité", c.Alpha, 5, 100, v => c.Alpha = v, format: "%d %%");
        var length = c.Duration;
        if (Ui.Number("Durée", ref length, 0.3f, 5f, "Temps d'affichage de l'icône.", "%.1f s")) { c.Duration = length; touched = true; }
        TogTint("Éclat", c.Flash, v => c.Flash = v, c.FlashColor, v => c.FlashColor = v, "Un petit flash de lumière au milieu de l'icône.");
        if (c.Position != null || Ui.Collecting)
        {
            Ui.Row("Position");
            if (Ui.PlaceButton("Remettre au centre")) { c.Position = null; touched = true; }
            Ui.EndRow();
        }

        Ui.EndCard();
        Ui.Card("Quand l'afficher");
        Num("Recharge minimum", c.MinRecast, 3, 180, v => c.MinRecast = v, "Les sorts qui reviennent plus vite ne s'affichent pas.\nUn sort à charges s'affiche à chaque charge gagnée.", "%d s");
        Tog("En combat seulement", c.CombatOnly, v => c.CombatOnly = v);
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Textes");
        TextRow("Texte", c.ShowText, v => c.ShowText = v, c.Style, 300, 300);
        if (c.ShowText || Ui.Collecting)
        {
            var text = c.Text;
            if (Ui.Input("Texte libre", ref text, "[nom]", 60, "Vide : le nom du sort.\nExemple : [nom] prêt")) { c.Text = text; touched = true; }
            Pick("Côté du texte", CdSides, Math.Max(0, Array.IndexOf(CdSideValues, c.TextSide)), v => c.TextSide = CdSideValues[v]);
        }

        Ui.EndCard();
        LinkCard("sortpret");
        Ui.Join();
    }
}
