using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Quand une aura s'affiche : un buff (ou un proc) est présent sur moi, ou un sort est prêt.
public enum AuraWhen { Effect, Ready }
public enum AuraSpot { Both, Left, Right, Above }

// Une aura autour du personnage.
public sealed class ProcAura
{
    public Guid Key { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;
    public uint Job { get; set; } // 0 : tous les jobs
    public AuraWhen When { get; set; }
    public uint Id { get; set; } // l'effet, ou l'action
    public bool CombatOnly { get; set; }
    public bool CalmOnly { get; set; } // seulement hors combat

    public string Art { get; set; } = "or";
    public bool Tint { get; set; }
    public Vector4 Color { get; set; } = new(0.45f, 0.75f, 1f, 1f);
    public int Size { get; set; } = 100; // la hauteur du croissant
    public int? Thick { get; set; } // son épaisseur. Vide : comme la hauteur
    [Newtonsoft.Json.JsonIgnore] public int Thickness => Thick ?? Size;
    public int Alpha { get; set; } = 85;
    public bool Pulse { get; set; } = true;
    // Clignote quand il reste moins de tant de secondes. 0 : jamais.
    public int EndingUnder { get; set; } = 3;

    public AuraSpot Spot { get; set; }
    // Du milieu du personnage à l'aura.
    public int Gap { get; set; } = 116;
    public int Lift { get; set; }
    public bool Swap { get; set; } // le dessin de gauche va à droite, et l'inverse
    public bool Flip { get; set; } // le creux vers l'extérieur

    public bool ShowTime { get; set; }
    public CdText Time { get; set; } = new() { Font = Fonts.Expressway, Points = 22 };
}

public sealed class ProcAuraConfig
{
    public bool Enabled { get; set; }
    // Milieu des auras. Vide : le milieu de l'écran.
    public Vector2? Position { get; set; }
    public List<ProcAura> Items { get; set; } = new();
    // Jobs dont les auras de départ ont déjà été posées : supprimées, elles ne reviennent pas.
    public List<uint> Seeded { get; set; } = new();

    // Auras de départ. Numéros lus dans les données du jeu.
    private static readonly (uint Job, AuraWhen When, uint Id, string Art, AuraSpot Spot)[] Start =
    {
        (19, AuraWhen.Effect, 2673, "or", AuraSpot.Both), // Grâce divine
        (19, AuraWhen.Effect, 76, "or", AuraSpot.Above), // Combat acharné
        (21, AuraWhen.Effect, 2624, "energie", AuraSpot.Both), // Griffade primitive préparée
        (21, AuraWhen.Effect, 1177, "energie", AuraSpot.Above), // Relâchement bestial
        (32, AuraWhen.Effect, 3837, "ombre_violette", AuraSpot.Both), // Sillon de morgue préparé
        (32, AuraWhen.Effect, 1972, "ombre_violette", AuraSpot.Above), // Delirium de sang
        (37, AuraWhen.Effect, 3840, "foudre_bleue", AuraSpot.Both), // Combo du cœur préparé
        (37, AuraWhen.Effect, 1831, "foudre_bleue", AuraSpot.Above), // Sans pitié
        (24, AuraWhen.Effect, 3879, "lys", AuraSpot.Both), // Giga Chatoiement préparé
        (24, AuraWhen.Effect, 157, "sainte", AuraSpot.Above), // Présence d'esprit
        (28, AuraWhen.Effect, 3882, "ailes", AuraSpot.Both), // Impaction venimeuse préparée
        (28, AuraWhen.Effect, 1896, "poussiere", AuraSpot.Above), // Récitation
        (33, AuraWhen.Effect, 3893, "etoiles", AuraSpot.Both), // Oracle préparé
        (33, AuraWhen.Effect, 1878, "etoiles", AuraSpot.Above), // Divination
        (40, AuraWhen.Ready, 37033, "givre_clair", AuraSpot.Both), // Psyché
        (20, AuraWhen.Effect, 3843, "feu_or", AuraSpot.Left), // Grondement du feu
        (20, AuraWhen.Effect, 3842, "vent", AuraSpot.Right), // Grondement du vent
        (20, AuraWhen.Effect, 1181, "feu_or", AuraSpot.Above), // Énigme du feu
        (22, AuraWhen.Effect, 1243, "feu_bleu", AuraSpot.Left), // Piqué mirage préparé
        (22, AuraWhen.Effect, 3845, "feu_bleu", AuraSpot.Right), // Envol du dragon préparé
        (22, AuraWhen.Effect, 1864, "oeil_rouge", AuraSpot.Above), // Lance acérée
        (30, AuraWhen.Effect, 2690, "ombre_rose", AuraSpot.Both), // Technique de Raijû préparée
        (30, AuraWhen.Effect, 3851, "ombre_rose", AuraSpot.Above), // Tenri Jindô préparé
        (34, AuraWhen.Effect, 2959, "sabre", AuraSpot.Both), // Ôgi : Namikiri préparée
        (34, AuraWhen.Effect, 1233, "sabre", AuraSpot.Above), // Meikyô Shisui
        (39, AuraWhen.Effect, 2587, "ombre_rouge", AuraSpot.Both), // Moissonneur d'âmes
        (39, AuraWhen.Effect, 2593, "ombre_rouge", AuraSpot.Above), // Lémure
        (41, AuraWhen.Effect, 3671, "serpents", AuraSpot.Both), // Réminiscence préparée
        (41, AuraWhen.Effect, 3670, "lames", AuraSpot.Above), // Réminiscence
        (23, AuraWhen.Effect, 3861, "cordes", AuraSpot.Both), // Œil de faucon
        (23, AuraWhen.Effect, 3862, "vent", AuraSpot.Above), // Flèche résonante préparée
        (31, AuraWhen.Effect, 3865, "foudre_turquoise", AuraSpot.Left), // Excavation préparée
        (31, AuraWhen.Effect, 3866, "foudre_turquoise", AuraSpot.Right), // Rafale de métal préparée
        (31, AuraWhen.Effect, 2688, "foudre_turquoise", AuraSpot.Above), // Surchauffe
        (38, AuraWhen.Effect, 2693, "soie", AuraSpot.Left), // Lancer synchrone
        (38, AuraWhen.Effect, 2694, "soie", AuraSpot.Right), // Lancer asynchrone
        (38, AuraWhen.Effect, 1820, "eventail", AuraSpot.Above), // Danse de l'éventail III préparée
        (25, AuraWhen.Effect, 165, "feu", AuraSpot.Left), // Pyromane
        (25, AuraWhen.Effect, 3870, "foudre_blanche", AuraSpot.Right), // Électrifié
        (25, AuraWhen.Effect, 1211, "givre", AuraSpot.Above), // Triple sort
        (27, AuraWhen.Effect, 2701, "feu_vert", AuraSpot.Both), // Giga Ruine préparée
        (27, AuraWhen.Effect, 3873, "feu_vert", AuraSpot.Above), // Étoile ardente préparée
        (35, AuraWhen.Effect, 1234, "feu_rouge", AuraSpot.Left), // VerFeu préparé
        (35, AuraWhen.Effect, 1235, "foudre_blanche", AuraSpot.Right), // VerTerre préparée
        (35, AuraWhen.Effect, 1238, "feu_rouge", AuraSpot.Above), // Accélération
        (42, AuraWhen.Effect, 3681, "peinture", AuraSpot.Both), // Prisme d'étoiles préparé
        (42, AuraWhen.Effect, 3680, "peinture_rose", AuraSpot.Above), // Combo Marteau préparé
    };

    // Vrai quand des auras viennent d'être posées.
    internal bool Seed(uint job)
    {
        if (job == 0 || Seeded.Contains(job)) return false;
        Seeded.Add(job);
        Items.AddRange(Start.Where(s => s.Job == job).Select(s => new ProcAura { Job = job, When = s.When, Id = s.Id, Art = s.Art, Spot = s.Spot, CombatOnly = s.When == AuraWhen.Ready }));
        return true;
    }

    // Premier dessin proposé pour ce job.
    internal static string ArtFor(uint job) => (ProcArt.All.FirstOrDefault(a => a.Job == job) ?? ProcArt.All[0]).Id;
}

public sealed partial class Overlay
{
    internal const string ProcAurasId = "aurasproc", ProcAurasName = "Auras de proc";
    internal readonly ProcArt ProcArt = new();
    // Ce qui se voit de chaque aura (0 à 1), et le temps qu'il lui restait.
    private readonly Dictionary<Guid, (float Shown, float Left)> procShown = new();
    private readonly Dictionary<Guid, Entry> procEntries = new();
    private Vector2? procDrag;

    // Mesures du dessin : son cadre, le centre du cercle dont le croissant est un morceau, et le rayon.
    private static readonly Vector2 ArtBox = new(230, 330), ArtPivot = new(262, 165);
    private const float ArtRadius = 172;

    private static Vector2 ProcPlace(ProcAuraConfig c) => c.Position ?? ImGui.GetMainViewport().Size / 2;
    private static Vector2 ProcSize() => new(MathF.Round(260 * ImGuiHelpers.GlobalScale));

    // Ce que l'aura surveille, sous la forme que GameData sait lire.
    internal Entry ProcEntry(ProcAura aura)
    {
        if (!procEntries.TryGetValue(aura.Key, out var entry)) procEntries[aura.Key] = entry = new Entry { FollowCombo = false, NoAuto = true };
        (entry.Kind, entry.Id) = (aura.When == AuraWhen.Ready ? Kind.Cooldown : Kind.Buff, aura.Id);
        return entry;
    }

    private void DrawProcAuras(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, bool immersed)
    {
        var config = Config.ProcAuras;
        if (!config.Enabled) { ProcArt.Sweep(); return; }
        var job = CooldownList.Job(player.ClassJob.RowId);
        if (config.Seed(job)) plugin.Save();

        var viewport = ImGui.GetMainViewport();
        var place = ProcPlace(config);
        var center = viewport.Pos + new Vector2(Snap(place.X), Snap(place.Y));
        var half = ProcSize() / 2;
        var hidden = immersed || covers.Any(c => center.X - half.X < c.Max.X && center.X + half.X > c.Min.X && center.Y - half.Y < c.Max.Y && center.Y + half.Y > c.Min.Y);
        var step = ImGui.GetIO().DeltaTime;
        var scale = ImGuiHelpers.GlobalScale;

        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##jolieaurasproc", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            var draw = ImGui.GetWindowDrawList();
            // Plusieurs auras du même côté : chacune un peu plus loin que la précédente.
            var (left, right, above) = (0f, 0f, 0f);
            foreach (var aura in config.Items)
            {
                if (aura.Job != 0 && aura.Job != job) continue;
                // Celles du job restent prêtes : elles s'affichent dès la première image du proc.
                if (aura.Enabled) ReadyArt(aura);
                var (on, time) = ProcOn(aura, player);
                var (shown, last) = procShown.GetValueOrDefault(aura.Key);
                if (on) last = time;
                on &= !hidden;
                shown = Math.Clamp(shown + (on ? step / 0.18f : -step / 0.3f), 0, 1);
                procShown[aura.Key] = (shown, last);
                if (shown <= 0) continue;

                var alpha = shown * shown * (3 - 2 * shown) * Math.Clamp(aura.Alpha, 5, 100) / 100f;
                // Bientôt fini : l'aura clignote.
                if (on && Config.Locked && aura.When == AuraWhen.Effect && time > 0 && time <= aura.EndingUnder)
                    alpha *= 0.62f + 0.38f * MathF.Cos((float)ImGui.GetTime() * 9);

                var size = Math.Clamp(aura.Size, 20, 400) / 100f * scale;
                var thick = Math.Clamp(aura.Thickness, 20, 400) / 100f * scale;
                var art = ProcArt.Of(aura.Art);
                var (one, two) = aura.Swap ? (art.Right ?? art.Left, art.Left) : (art.Left, art.Right ?? art.Left);
                var lift = new Vector2(0, -aura.Lift * scale);
                var further = 38 * thick;
                Vector2? middle = null;
                if (aura.Spot is AuraSpot.Both or AuraSpot.Left)
                {
                    middle = center + lift - new Vector2(aura.Gap * scale + left, 0);
                    Crescent(draw, aura, one, middle.Value, AuraSpot.Left, size, thick, alpha);
                    left += further;
                }

                if (aura.Spot is AuraSpot.Both or AuraSpot.Right)
                {
                    var at = center + lift + new Vector2(aura.Gap * scale + right, 0);
                    Crescent(draw, aura, two, at, AuraSpot.Right, size, thick, alpha);
                    middle ??= at;
                    right += further;
                }

                if (aura.Spot == AuraSpot.Above)
                {
                    // Un peu plus petite et plus haute : elle passe au-dessus de la tête.
                    middle = center + lift - new Vector2(0, aura.Gap * 1.4f * scale + above);
                    Crescent(draw, aura, one, middle.Value, AuraSpot.Above, size * 0.72f, thick * 0.72f, alpha);
                    above += further * 0.8f;
                }

                if (!aura.ShowTime || aura.When != AuraWhen.Effect || last <= 0 || middle is not { } spot) continue;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, Math.Max(0.001f, shown));
                var tall = Math.Clamp(aura.Time.Points, 8, 80);
                WriteBeside(last >= 10 ? $"{last:0}" : $"{last:0.0}", aura.Time, Side.Below, spot - new Vector2(0, tall / 2f + 6 * scale), Vector2.Zero);
                ImGui.PopStyleVar();
            }

            if (!Config.Locked) ProcHandle(draw, center, scale);
        }

        ProcArt.Sweep();

        ImGui.End();
        ImGui.PopStyleVar();
        if (Config.Locked) return;
        var (offset, box) = ProcHandleSpot(scale);
        DragModule(ProcAurasId, center + offset, box, place + offset, ref procDrag, p => config.Position = p - offset);
    }

    private void ReadyArt(ProcAura aura)
    {
        var art = ProcArt.Of(aura.Art);
        Vector4? color = aura.Tint ? aura.Color : null;
        ProcArt.Get(art.Left, color);
        if (art.Right != null) ProcArt.Get(art.Right, color);
    }

    // Faut-il la montrer, et le temps qu'il lui reste.
    private (bool On, float Left) ProcOn(ProcAura aura, IBattleChara player)
    {
        if (!aura.Enabled) return (false, 0);
        if (!Config.Locked) return (true, 8); // déverrouillé : toutes celles du job, en exemple
        if (aura.Id == 0 || Hushed(aura.CombatOnly, aura.CalmOnly)) return (false, 0);
        var state = plugin.Data.Read(ProcEntry(aura), player, null);
        return aura.When == AuraWhen.Effect
            ? (state.Active, state.Remaining)
            : (state.Active && !state.Unavailable && !state.Unusable && !state.LackMp, 0);
    }

    // Petite étiquette sous le personnage, pour tout déplacer sans gêner les clics au milieu de l'écran.
    private static (Vector2 Offset, Vector2 Size) ProcHandleSpot(float scale)
    {
        var size = new Vector2(Snap(ImGui.CalcTextSize(ProcAurasName).X + 16 * scale), Snap(ImGui.GetTextLineHeight() + 8 * scale));
        return (new Vector2(-Snap(size.X / 2), Snap(140 * scale)), size);
    }

    private static void ProcHandle(ImDrawListPtr draw, Vector2 center, float scale)
    {
        var (offset, size) = ProcHandleSpot(scale);
        var at = center + offset;
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0.04f, 0.04f, 0.08f, 0.8f)), 4 * scale);
        draw.AddRect(at, at + size, ImGui.GetColorU32(Ui.Gold), 4 * scale);
        draw.AddText(at + new Vector2(8, 4) * scale, ImGui.GetColorU32(Ui.Cream), ProcAurasName);
    }

    // Un croissant, son milieu à cet endroit. Dessiné sur un quadrillage : avec la pulsation, il ondule et respire à peine.
    private void Crescent(ImDrawListPtr draw, ProcAura aura, string file, Vector2 middle, AuraSpot side, float size, float thick, float alpha)
    {
        if (ProcArt.Get(file, aura.Tint ? aura.Color : null) is not { } texture) return;
        const int wide = 12, tall = 24;
        var time = (float)ImGui.GetTime();
        var phase = (aura.Key.GetHashCode() & 0xFF) / 40f + (int)side * 1.3f;
        var wave = aura.Pulse ? 1.7f : 0;
        if (aura.Pulse)
        {
            alpha *= 0.93f + 0.07f * MathF.Sin(time * 2.1f + phase);
            var breath = 1 + 0.012f * MathF.Sin(time * 1.6f + phase);
            (size, thick) = (size * breath, thick * breath);
        }

        var color = ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, Math.Clamp(alpha, 0, 1)));
        draw.PushTextureID(texture);
        draw.PrimReserve(wide * tall * 6, (wide + 1) * (tall + 1));
        var first = draw.VtxCurrentIdx;
        for (var y = 0; y <= tall; y++)
        for (var x = 0; x <= wide; x++)
        {
            var part = new Vector2((float)x / wide, (float)y / tall);
            // La hauteur agrandit le cercle, l'épaisseur seulement ce qui en dépasse, dedans et dehors : la courbe garde sa forme.
            var ray = part * ArtBox - ArtPivot;
            var length = MathF.Max(0.01f, ray.Length());
            // Depuis le milieu du croissant ; le bord extérieur bouge plus que le bord intérieur.
            var point = ray / length * MathF.Max(0, ArtRadius * size + (length - ArtRadius) * thick) + new Vector2(ArtRadius * size, 0);
            var loose = wave * (1.4f - part.X);
            point += new Vector2(MathF.Sin(time * 1.9f + part.Y * 7 + phase), 0.7f * MathF.Sin(time * 1.4f + part.Y * 5 + part.X * 3 + phase)) * loose * thick;
            if (aura.Flip) point.X = -point.X;
            point = side switch
            {
                AuraSpot.Right => new Vector2(-point.X, point.Y),
                AuraSpot.Above => new Vector2(-point.Y, point.X),
                _ => point,
            };
            draw.PrimWriteVtx(middle + point, part, color);
        }

        for (var y = 0; y < tall; y++)
        for (var x = 0; x < wide; x++)
        {
            var corner = (uint)(first + y * (wide + 1) + x);
            draw.PrimWriteIdx((ushort)corner);
            draw.PrimWriteIdx((ushort)(corner + 1));
            draw.PrimWriteIdx((ushort)(corner + wide + 2));
            draw.PrimWriteIdx((ushort)corner);
            draw.PrimWriteIdx((ushort)(corner + wide + 2));
            draw.PrimWriteIdx((ushort)(corner + wide + 1));
        }

        draw.PopTextureID();
    }
}

public sealed partial class SettingsWindow
{
    private const string ProcPage = Overlay.ProcAurasName;
    private static readonly string[] ProcSpots = { "Les deux", "Gauche", "Droite", "Au-dessus" };
    private Guid? selectedProc;
    private string procSearch = string.Empty;

    private string ProcName(ProcAura aura) => aura.Id == 0 ? "Nouvelle aura" : plugin.Data.EntryName(plugin.Display.ProcEntry(aura));

    private void DrawProcPage()
    {
        var all = Config.ProcAuras;
        var job = SceneJob() is var picked && picked != 0 ? CooldownList.Job(picked) : 0;
        if (!Ui.Collecting && all.Seed(job)) touched = true;
        var mine = all.Items.Where(a => a.Job == job).ToList();
        var aura = mine.FirstOrDefault(a => a.Key == selectedProc) ?? mine.FirstOrDefault();

        Ui.Row("##auraproc");
        Ui.FromLeft = true;
        Ui.List(job == 0 ? "Tous les jobs" : plugin.Data.JobName(job), () => JobList(job, true, 0, id => editJob = (int)id), ImGui.GetFontSize() * 10, "job");
        if (aura != null)
            Ui.List(ProcName(aura), () =>
            {
                foreach (var a in mine)
                    if (ImGui.Selectable($"{ProcName(a)}{(a.Enabled ? string.Empty : " (désactivée)")}###{a.Key}", a == aura)) selectedProc = a.Key;
            }, ImGui.GetFontSize() * 13, "aura");
        if (Ui.PlaceButton("Ajouter"))
        {
            var created = new ProcAura { Job = job, Art = ProcAuraConfig.ArtFor(job) };
            later = () => all.Items.Add(created);
            selectedProc = created.Key;
        }

        if (aura != null)
        {
            if (DeleteButton()) { later = () => all.Items.Remove(aura); selectedProc = null; }
            if (OnButton(aura.Enabled)) { aura.Enabled = !aura.Enabled; touched = true; }
            if (Ui.PlaceButton("Dupliquer"))
            {
                var copy = Newtonsoft.Json.JsonConvert.DeserializeObject<ProcAura>(Newtonsoft.Json.JsonConvert.SerializeObject(aura))!;
                copy.Key = Guid.NewGuid();
                later = () => all.Items.Add(copy);
                selectedProc = copy.Key;
            }
        }

        Ui.EndRow();
        if (aura == null) { Ui.Note("Aucune aura pour ce job. « Ajouter » en crée une."); return; }
        Ui.Gap();
        ImGui.PushID(aura.Key.ToString());
        DrawProcSettings(aura, job);
        ImGui.PopID();
    }

    private void DrawProcSettings(ProcAura c, uint job)
    {
        Ui.Columns();
        Ui.Card("Apparence", "Déverrouille pour voir toutes les auras de ton job en même temps.");
        Ui.Row("Dessin", "Tous les dessins sont utilisables par tous les jobs. Ceux du job sont en premier.");
        // La liste montre les dessins en grand.
        ImGui.SetNextWindowSizeConstraints(new Vector2(ImGui.GetFontSize() * 33, 0), new Vector2(ImGui.GetFontSize() * 33, ImGui.GetFontSize() * 30));
        Ui.List(ProcArt.Of(c.Art).Name, () => ProcArtList(c, job), id: "dessin");
        Ui.EndRow();
        TogTint("Autre couleur", c.Tint, v => c.Tint = v, c.Color, v => c.Color = v, "Éteint : les couleurs d'origine du dessin.");
        Num("Hauteur", c.Size, 20, 400, v => { c.Thick ??= c.Size; c.Size = v; }, "La longueur du croissant, d'une pointe à l'autre. Son épaisseur ne change pas.", "%d %%");
        Num("Épaisseur", c.Thickness, 20, 400, v => c.Thick = v, "La largeur du trait. La hauteur ne change pas.", "%d %%");
        AlphaRow(c.Alpha, v => c.Alpha = v);
        Tog("Pulsation légère", c.Pulse, v => c.Pulse = v, "L'aura respire et ondule à peine, comme si elle était vivante.");
        Ui.EndCard();
        Ui.Card("Côtés");
        Seg("Place", ProcSpots, (int)c.Spot, v => c.Spot = (AuraSpot)v);
        Num("Écart", c.Gap, 0, 1200, v => c.Gap = v, "Distance entre le personnage et l'aura. Avec « Les deux », elles s'écartent ensemble.");
        Num("Décalage Y", c.Lift, -800, 800, v => c.Lift = v, "Vers le haut.");
        Tog("Inverser les côtés", c.Swap, v => c.Swap = v, "Le dessin de gauche passe à droite, et l'inverse. Se voit avec les dessins à deux couleurs, comme « Feu et givre ».");
        Tog("Retourner", c.Flip, v => c.Flip = v, "Le creux du croissant vers l'extérieur.");
        Ui.EndCard();
        PositionCard(Overlay.ProcAurasId);
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        Seg("Condition", new[] { "Buff ou proc", "Sort prêt" }, (int)c.When, v => (c.When, c.Id) = ((AuraWhen)v, 0), "Buff ou proc : tant que l'effet est sur toi.\nSort prêt : tant que le sort est utilisable.");
        Ui.Row(c.When == AuraWhen.Ready ? "Sort" : "Effet");
        Ui.List(c.Id == 0 ? "Choisir..." : ProcName(c), () => ProcWatchList(c, job), id: "surveille");
        Ui.EndRow();
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        if (c.When == AuraWhen.Effect || Ui.Collecting)
            Num("Clignote sous", c.EndingUnder, 0, 15, v => c.EndingUnder = v, "Quand l'effet va se terminer. 0 : jamais.", "%d s");
        Ui.EndCard();
        if (c.When == AuraWhen.Effect || Ui.Collecting)
        {
            Ui.Card("Textes");
            TextRow("Temps restant", c.ShowTime, v => c.ShowTime = v, c.Time);
            Ui.EndCard();
        }

        Ui.Join();
    }

    private void ProcArtList(ProcAura c, uint job)
    {
        var first = ProcArt.All.Where(a => a.Job == job).ToList();
        if (first.Count > 0)
        {
            ImGui.TextColored(Ui.Gold, plugin.Data.JobName(job));
            Grid(first);
            ImGui.Spacing();
            ImGui.TextColored(Ui.Gold, "Tous les autres");
        }

        Grid(ProcArt.All.Where(a => !first.Contains(a)).ToList());

        void Grid(List<AuraArt> arts)
        {
            const int columns = 4;
            var em = ImGui.GetFontSize();
            var cell = new Vector2(MathF.Floor((ImGui.GetContentRegionAvail().X - 3 * 4) / columns), em * 6.6f);
            var from = ImGui.GetCursorScreenPos();
            for (var i = 0; i < arts.Count; i++)
            {
                var at = from + new Vector2(i % columns * (cell.X + 4), i / columns * (cell.Y + 4));
                ImGui.SetCursorScreenPos(at);
                var pressed = ImGui.InvisibleButton("##art" + arts[i].Id, cell);
                var draw = ImGui.GetWindowDrawList();
                var chosen = arts[i].Id == c.Art;
                draw.AddRectFilled(at, at + cell, ImGui.GetColorU32(Ui.Night(ImGui.IsItemHovered() ? 0.24f : 0.13f)), 6);
                if (chosen) draw.AddRect(at, at + cell, ImGui.GetColorU32(Ui.Gold), 6, ImDrawFlags.None, 2);
                // Le croissant seul : le dessin a des marges autour.
                Vector2 low = new(0.05f, 0.03f), high = new(0.82f, 0.97f);
                var tall = em * 5;
                var wide = tall * (0.77f * 230) / (0.94f * 330);
                var middle = at + new Vector2(cell.X / 2, 4);
                // Seuls les dessins visibles dans la liste sont chargés.
                var seen = ImGui.IsRectVisible(at, at + cell);
                if (seen && plugin.Display.ProcArt.Get(arts[i].Left, null) is { } left)
                    draw.AddImage(left, middle - new Vector2(wide, 0), middle + new Vector2(0, tall), low, high);
                if (seen && plugin.Display.ProcArt.Get(arts[i].Right ?? arts[i].Left, null) is { } right)
                    draw.AddImage(right, middle, middle + new Vector2(wide, tall), new Vector2(high.X, low.Y), new Vector2(low.X, high.Y));
                var name = ImGui.CalcTextSize(arts[i].Name).X;
                draw.AddText(at + new Vector2(MathF.Round((cell.X - name) / 2), em * 5.3f), ImGui.GetColorU32(chosen ? Ui.Gold : Ui.Cream), arts[i].Name);
                if (!pressed) continue;
                c.Art = arts[i].Id;
                touched = true;
                ImGui.CloseCurrentPopup();
            }

            ImGui.SetCursorScreenPos(from + new Vector2(0, (arts.Count + columns - 1) / columns * (cell.Y + 4)));
            ImGui.Dummy(new Vector2(1, 1));
        }
    }

    // Ce que l'aura surveille : un effet ou un sort du job, ou n'importe lequel en tapant son nom.
    private void ProcWatchList(ProcAura c, uint job)
    {
        if (ImGui.IsWindowAppearing()) { procSearch = string.Empty; ImGui.SetKeyboardFocusHere(); }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##procsearch", "Rechercher", ref procSearch, 40);
        if (job == 0) job = Plugin.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
        var wanted = procSearch.Trim();
        var found = c.When == AuraWhen.Ready
            ? plugin.Data.JobActions(job).Where(a => wanted.Length == 0 || GameData.Found(a.Name, wanted))
            : plugin.Data.SearchOwnStatuses(Kind.Buff, wanted, job).Concat(wanted.Length > 1 ? plugin.Data.SearchStatuses(Kind.Buff, wanted, job, true) : Array.Empty<SearchResult>());
        foreach (var result in found.DistinctBy(r => r.Id).ToList())
        {
            var picture = Plugin.Textures.GetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(result.IconId)).GetWrapOrEmpty();
            var (low, high) = Ui.Cut(picture);
            ImGui.Image(picture.Handle, new Vector2(ImGui.GetTextLineHeight()), low, high);
            ImGui.SameLine();
            if (!ImGui.Selectable($"{result.Name}##{result.Id}", result.Id == c.Id)) continue;
            c.Id = result.Id;
            touched = true;
        }
    }
}
