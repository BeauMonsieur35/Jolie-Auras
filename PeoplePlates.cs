using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using ActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using UIModule = FFXIVClientStructs.FFXIV.Client.UI.UIModule;

namespace JolieAuras;

// Le numéro est enregistré : ajouter à la fin seulement.
public enum PersonShow { Always, Targeted, Never, Game }
public enum PersonKind { Me, Party, Friend, Player, Npc, Pet, Thing }

public sealed class PersonLook
{
    public PersonShow Show { get; set; }
    public Vector4 Color { get; set; } = Vector4.One;
}

// Nameplates des joueurs, des PNJ et du reste. Celles des ennemis ont leurs propres réglages.
public sealed class PeopleConfig
{
    public bool Enabled { get; set; }
    public PersonLook Me { get; set; } = new() { Show = PersonShow.Targeted, Color = new Vector4(0.816f, 0.898f, 0.878f, 1f) };
    public PersonLook Party { get; set; } = new() { Color = new Vector4(0.816f, 0.898f, 0.878f, 1f) };
    public PersonLook Friends { get; set; } = new() { Color = new Vector4(0.922f, 0.384f, 0.067f, 1f) };
    public PersonLook Others { get; set; } = new() { Color = new Vector4(0.569f, 0.733f, 0.847f, 1f) };
    public PersonLook Npcs { get; set; } = new() { Color = new Vector4(0.82f, 0.898f, 0.784f, 1f) };
    public PersonLook Pets { get; set; } = new() { Show = PersonShow.Targeted, Color = new Vector4(0.82f, 0.898f, 0.784f, 1f) };
    public PersonLook Things { get; set; } = new();
    public PersonLook Of(PersonKind kind) => kind switch
    {
        PersonKind.Me => Me, PersonKind.Party => Party, PersonKind.Friend => Friends, PersonKind.Player => Others, PersonKind.Npc => Npcs, PersonKind.Pet => Pets, _ => Things,
    };

    // Nom des joueurs à la couleur de leur job.
    public bool JobColor { get; set; }
    // Nom et titre à la couleur de l'onglet « Qui » ; éteint : la couleur de leur propre texte.
    public bool NameByKind { get; set; } = true;
    public bool TitleByKind { get; set; } = true;
    public int MaxDistance { get; set; } = 50;
    public int WallAlpha { get; set; }

    public bool ShowName { get; set; } = true;
    public string NameTag { get; set; } = "[nom]";
    public CdText Name { get; set; } = new() { Font = Fonts.Expressway, Points = 20 };
    public bool ShowTitle { get; set; } = true;
    public CdText Title { get; set; } = new() { Font = Fonts.Expressway, Points = 16 };
    public bool ShowJob { get; set; } = true;
    public int JobSize { get; set; } = 30;
    // Mentor, absent, jeu de rôle, déconnecté...
    public bool ShowStatus { get; set; } = true;
    public int StatusSize { get; set; } = 30;
    // Tailles d'icônes d'avant (28 et 24) passées une seule fois à 30, si personne ne les a changées.
    public bool IconsSized { get; set; }

    [System.Runtime.Serialization.OnSerializing]
    internal void OnSaving(System.Runtime.Serialization.StreamingContext _) => IconsSized = true;

    [System.Runtime.Serialization.OnDeserialized]
    internal void OnLoaded(System.Runtime.Serialization.StreamingContext _)
    {
        if (IconsSized) return;
        if (JobSize == 28) JobSize = 30;
        if (StatusSize == 24) StatusSize = 30;
        IconsSized = true;
    }

    public bool ShowBar { get; set; } = true;
    public bool HurtOnly { get; set; } = true;
    public int Width { get; set; } = 120;
    public int Height { get; set; } = 10;
    public string Texture { get; set; } = string.Empty;
    public Vector4 BackColor { get; set; } = new(0, 0, 0, 0.667f);
    public bool Border { get; set; } = true;
    public int BorderWidth { get; set; } = 1;
    public Vector4 BorderColor { get; set; } = new(0, 0, 0, 1);
    public bool TargetBorder { get; set; } = true;
    public int TargetBorderWidth { get; set; } = 2;
    public Vector4 TargetBorderColor { get; set; } = Vector4.One;
}

public sealed partial class Overlay
{
    private sealed class Person
    {
        public IGameObject? Object;
        public ulong Id;
        public Vector2 Foot;
        public string Name = string.Empty, Title = string.Empty;
        public bool TitleFirst, Player, IsTarget, HasLife;
        public uint Job, Status;
        public int Level;
        public float Hp, MaxHp, Shield, Distance, Alpha = 1;
        public Vector4 Color;
        public Vector2 ClickMin, ClickMax;
    }

    // Les glyphes du jeu (icônes dans les noms) et ses césures invisibles n'existent pas dans nos polices.
    private static string PlainName(string text) => string.Concat(text.Where(c => c is not ((>= '\uE000' and <= '\uF8FF') or '\u00AD') && !char.IsControl(c))).Trim();

    // Texte brut du jeu : ses codes (césure, couleur...) sont retirés.
    private static string PlainName(ReadOnlySpan<byte> text) => PlainName(Dalamud.Game.Text.SeStringHandling.SeString.Parse(text).TextValue);

    private static PersonKind? KindOf(IGameObject thing, IBattleChara player)
    {
        switch (thing.ObjectKind)
        {
            case ObjectKind.Pc:
                if (thing.GameObjectId == player.GameObjectId) return PersonKind.Me;
                var flags = thing is ICharacter chara ? chara.StatusFlags : 0;
                return flags.HasFlag(StatusFlags.PartyMember) || flags.HasFlag(StatusFlags.AllianceMember) ? PersonKind.Party : flags.HasFlag(StatusFlags.Friend) ? PersonKind.Friend : PersonKind.Player;
            case ObjectKind.BattleNpc:
                return thing is not IBattleNpc npc ? null : npc.BattleNpcKind switch
                {
                    BattleNpcSubKind.Pet or BattleNpcSubKind.Buddy => PersonKind.Pet,
                    BattleNpcSubKind.NpcPartyMember => PersonKind.Party,
                    _ => PersonKind.Npc,
                };
            case ObjectKind.EventNpc or ObjectKind.Retainer: return PersonKind.Npc;
            case ObjectKind.Companion: return PersonKind.Pet;
            case ObjectKind.Treasure or ObjectKind.Aetheryte or ObjectKind.GatheringPoint or ObjectKind.EventObj or ObjectKind.HousingEventObject: return PersonKind.Thing;
            default: return null;
        }
    }

    // Seulement ceux à qui le jeu donne une nameplate : ses propres réglages d'affichage des noms restent valables.
    private unsafe List<Person> ReadPeople(PeopleConfig config, IBattleChara player, double time)
    {
        var people = new List<Person>();
        var ui = UIModule.Instance();
        var module = ui == null ? null : ui->GetUI3DModule();
        var atk = RaptureAtkModule.Instance();
        var addon = (AddonNamePlate*)Addons.Find("NamePlate");
        if (Plugin.ClientState.IsPvP || module == null || atk == null || addon == null || addon->NamePlateObjectArray == null) return people;
        ReadGameBadges();
        var target = Plugin.Targets.Target?.GameObjectId ?? 0;
        var step = Math.Clamp(ImGui.GetIO().DeltaTime * 10, 0, 1);
        var infos = module->NamePlateObjectInfoPointers;
        for (var i = 0; i < Math.Min(infos.Length, module->NamePlateObjectInfoCount); i++)
        {
            var info = infos[i].Value;
            if (info == null || info->GameObject == null || info->NamePlateIndex >= AddonNamePlate.NumNamePlateObjects) continue;
            var raw = info->GameObject;
            if (Plugin.Objects.CreateObjectReference((nint)raw) is not { } thing || KindOf(thing, player) is not { } kind) continue;
            var look = config.Of(kind);
            if (look.Show == PersonShow.Game) continue;
            // Un ennemi mort n'est pas un personnage : il n'a plus de nom.
            if (thing is IBattleNpc fallen && DeadEnemy(fallen, time)) continue;
            var id = thing.GameObjectId;
            if (!plateMemory.TryGetValue(id, out var memory)) plateMemory[id] = memory = new PlateMemory();
            memory.Seen = time;
            if (thing is IBattleNpc)
            {
                // Les ennemis ont leur propre module.
                if (time - memory.AttackAt > 1)
                {
                    memory.AttackAt = time;
                    memory.Attackable = ActionManager.CanUseActionOnTarget(7, raw);
                }

                if (memory.Attackable) continue;
            }

            if (!addon->NamePlateObjectArray[info->NamePlateIndex].IsVisible) continue;
            plateOwners.Add((nint)raw);
            var isTarget = id == target;
            if (look.Show == PersonShow.Never || (look.Show == PersonShow.Targeted && !isTarget)) { memory.Alpha = 0; continue; }

            var away = Vector3.Distance(player.Position, thing.Position);
            FFXIVClientStructs.FFXIV.Common.Math.Vector3 spot = default;
            raw->GetNamePlateWorldPosition(&spot);
            Vector3 world = spot;
            if (world == Vector3.Zero) world = thing.Position + new Vector3(0, raw->GetHeight() + 0.4f, 0);
            // Assis, sur une monture, à terre : la hauteur change d'un coup, le nom y glisse.
            var height = world.Y - thing.Position.Y;
            memory.Height = time - memory.PlacedAt > 0.5 ? height : height + (memory.Height - height) * MathF.Exp(-7 * ImGui.GetIO().DeltaTime);
            world.Y = thing.Position.Y + memory.Height;
            if ((away > config.MaxDistance && !isTarget) || !Plugin.GameGui.WorldToScreen(world, out var foot, out var seen) || !seen) { memory.Alpha = 0; continue; }
            // Décalé d'un ennemi à l'autre : tous les murs ne sont pas cherchés à la même image.
            if (time - memory.WallAt > 0.2 + i % 8 * 0.02)
            {
                memory.WallAt = time;
                memory.Wall = !isTarget && kind != PersonKind.Me && BehindWall(world);
            }

            // S'efface sur les derniers mètres.
            var alpha = isTarget ? 1 : Math.Clamp((config.MaxDistance - away) / MathF.Max(1, config.MaxDistance * 0.2f), 0, 1);
            if (memory.Wall) alpha *= config.WallAlpha / 100f;
            if (Talks(raw)) alpha = 0; // sa bulle prend la place
            memory.Alpha += (alpha - memory.Alpha) * step;
            if (memory.Alpha < 0.02f) continue;

            var person = new Person
            {
                Object = thing, Id = id, Foot = foot, Name = PlainName(thing.Name.TextValue), Distance = away, Alpha = memory.Alpha, IsTarget = isTarget, Color = look.Color, Player = thing.ObjectKind == ObjectKind.Pc,
            };
            if (info->NamePlateIndex < atk->NamePlateInfoEntries.Length)
            {
                ref var words = ref atk->NamePlateInfoEntries[info->NamePlateIndex];
                if ((ulong)words.ObjectId == id) (person.Title, person.TitleFirst) = (PlainName(words.Title.AsSpan()), words.IsPrefix);
            }

            if (gameBadges.TryGetValue((nint)raw, out var badge)) person.Status = (uint)Math.Max(0, badge.Name);
            // Le jeu réutilise ses nameplates : un PNJ peut garder l'icône du joueur d'avant (novice, mentor...).
            if (!person.Player) person.Status = 0;
            if (thing is ICharacter one)
            {
                person.Level = one.Level;
                if (person.Player || kind == PersonKind.Party) person.Job = one.ClassJob.RowId;
                if (config.JobColor && person.Job != 0 && JobTints.Of(person.Job) is { } tint) person.Color = tint;
                // Le jeu met parfois l'icône du job à cette place : pas deux fois.
                if (config.ShowJob && person.Status is >= 62000 and < 62300) person.Status = 0;
                (person.Hp, person.MaxHp, person.Shield) = (one.CurrentHp, one.MaxHp, one.ShieldPercentage / 100f);
                person.HasLife = one is IBattleChara && one.CurrentHp > 0 && one.MaxHp > 0;
            }

            people.Add(person);
        }

        return people;
    }

    private void DrawPeople(IBattleChara player, List<(Vector2 Min, Vector2 Max)> covers, double time)
    {
        var config = Config.People;
        if (!config.Enabled) return;
        platesAt = time;
        var people = ReadPeople(config, player, time);
        if (people.Count == 0 || Away("Noms")) return; // lus quand même : ceux du jeu restent cachés aussi
        var viewport = ImGui.GetMainViewport();
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos, ImGuiCond.Always);
        ImGui.SetNextWindowSize(viewport.Size, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (ImGui.Begin("##joliepersonnes", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            PlatesOverDelvUi();
            foreach (var person in people.OrderBy(p => p.IsTarget).ThenByDescending(p => p.Distance))
            {
                // Sous une fenêtre du jeu : pas dessinée.
                Vector2 min = person.Foot - new Vector2(config.Width / 2f, config.Height + 30) * ImGuiHelpers.GlobalScale, max = person.Foot + new Vector2(config.Width / 2f, 0) * ImGuiHelpers.GlobalScale;
                if (covers.Any(c => min.X < c.Max.X && max.X > c.Min.X && min.Y < c.Max.Y && max.Y > c.Min.Y)) continue;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, person.Alpha);
                DrawPerson(config, person, ImGuiHelpers.GlobalScale);
                ImGui.PopStyleVar();
                if (person.Object is { } who) plateSpots.Add((who.Address, person.Id, person.ClickMin - viewport.Pos, person.ClickMax - viewport.Pos));
            }
        }

        ImGui.End();
        ImGui.PopStyleVar();
    }

    // Place d'un nom à l'écran. En mouvement, il suit au plus près sans sauter de pixel en pixel ;
    // à l'arrêt, il se pose en douceur sur un pixel entier (texte net) et ignore le balancement du personnage.
    private static Vector2 Follow(PlateMemory memory, Vector2 wanted, double time, float delta)
    {
        if (time - memory.PlacedAt > 0.5 || Vector2.Distance(memory.Corner, wanted) > 150)
        {
            // Vient d'apparaître, ou la caméra a sauté.
            (memory.Corner, memory.Wanted, memory.Speed, memory.Resting) = (new Vector2(Snap(wanted.X), Snap(wanted.Y)), wanted, 0, true);
            memory.PlacedAt = time;
            return memory.Corner;
        }

        memory.PlacedAt = time;
        delta = Math.Clamp(delta, 0.001f, 0.1f);
        var speed = Vector2.Distance(wanted, memory.Wanted) / delta;
        memory.Speed += (speed - memory.Speed) * (1 - MathF.Exp(-12 * delta));
        memory.Wanted = wanted;
        if (memory.Resting && Vector2.Distance(memory.Corner, wanted) < 1.2f) return memory.Corner;

        memory.Resting = false;
        var still = memory.Speed < 6;
        var goal = still ? new Vector2(Snap(wanted.X), Snap(wanted.Y)) : wanted;
        var gap = goal - memory.Corner;
        // Doux pour un petit écart, de plus en plus vif pour un grand : le nom ne traîne pas quand la caméra tourne.
        memory.Corner += gap * (1 - MathF.Exp(-(8 + 25 * gap.Length()) * delta));
        if (still && Vector2.Distance(goal, memory.Corner) < 0.03f) (memory.Corner, memory.Resting) = (goal, true);
        return memory.Corner;
    }

    // De bas en haut : barre de vie, titre et nom (ou nom et titre). L'icône de quête est celle du jeu.
    private void DrawPerson(PeopleConfig config, Person person, float scale)
    {
        using var own = Looks.Of("noms");
        var draw = ImGui.GetWindowDrawList();
        var size = new Vector2(MathF.Round(config.Width * scale), MathF.Max(2, MathF.Round(config.Height * scale)));
        var min = new Vector2(person.Foot.X - size.X / 2, person.Foot.Y - size.Y);
        if (plateMemory.TryGetValue(person.Id, out var memory)) min = Follow(memory, min, ImGui.GetTime(), ImGui.GetIO().DeltaTime);
        // Tout est dessiné sur des pixels entiers, puis décalé de la fraction restante : le nom avance sans à-coups.
        var exact = min;
        min = new Vector2(Snap(min.X), Snap(min.Y));
        var rest = exact - min;
        var from = draw.VtxBuffer.Size;
        var max = min + size;
        // La place de la barre est toujours gardée : le nom ne bouge pas quand elle apparaît.
        var room = Glide(config, person.Id, 7, person.HasLife && config.ShowBar ? 1 : 0);
        var top = Snap(max.Y - (size.Y + Snap(2 * scale)) * room);
        (person.ClickMin, person.ClickMax) = (new Vector2(person.Foot.X, top), new Vector2(person.Foot.X, top));

        if (config.ShowBar && person.HasLife && (!config.HurtOnly || person.Hp < person.MaxHp))
        {
            var life = Math.Clamp(person.Hp / person.MaxHp, 0, 1);
            if (Shared.Smooth) life = Glide(config, person.Id, 0, life);
            Looks.Ground(draw, min, max, ImGui.GetColorU32(config.BackColor));
            PlateFill(config.Texture, min, max, life, person.Color);
            DrawShield(Shared.Shield, Shared.ShieldColor, person.Shield, life, min, max, scale);
            var marked = person.IsTarget && config.TargetBorder;
            FrameEdge(marked || config.Border, min, max, (marked ? config.TargetBorderWidth : config.BorderWidth) * scale, marked ? config.TargetBorderColor : config.BorderColor, marked);
            (person.ClickMin, person.ClickMax) = (min, max);
        }

        var name = config.ShowName ? Fill(config.NameTag, new TagSource(person.Object, person.Name, person.Player, person.Level, person.Job, person.Hp, person.MaxHp, 0, 0, person.Shield, person.Distance, false, null, string.Empty, string.Empty)) : string.Empty;
        var title = config.ShowTitle && person.Title.Length > 0 ? $"<{person.Title}>" : string.Empty;
        if (person.TitleFirst) { Name(); Title(); }
        else { Title(); Name(); }

        person.ClickMin.Y = MathF.Min(person.ClickMin.Y, top);
        if (rest != Vector2.Zero)
            for (var p = from; p < draw.VtxBuffer.Size; p++)
            {
                ref var point = ref draw.VtxBuffer.Ref(p);
                point.Pos += rest;
            }

        void Title()
        {
            if (title.Length == 0) return;
            Line(config.Title, title);
        }

        void Name()
        {
            if (name.Length == 0) return;
            var (left, right, middle) = Line(config.Name, name);
            // Le job devant le nom, le statut derrière. Le nom reste centré.
            if (config.ShowJob && person.Job != 0) Beside(0, config.JobSize, false);
            if (config.ShowStatus && person.Status != 0) Beside(person.Status, config.StatusSize, true);

            void Beside(uint icon, int points, bool after)
            {
                var side = Snap(points * scale);
                var gap = Snap(2 * scale);
                var x = after ? Snap(right) + gap : left - side - gap;
                var at = new Vector2(x, Snap(middle - side / 2));
                if (icon == 0) draw.AddImage(Jobs.Picture(person.Job, true), at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One)); // son job
                else Icon(icon, at, side);
                person.ClickMin.X = MathF.Min(person.ClickMin.X, x);
                person.ClickMax.X = MathF.Max(person.ClickMax.X, x + side);
            }
        }

        (float Left, float Right, float Middle) Line(CdText style, string text)
        {
            var line = Snap((style.Points + 2) * scale);
            top -= line;
            var (left, wide) = PlateText(style, text, new Vector2(min.X, top), new Vector2(size.X, line), 0, Align.Center, 1, (style == config.Title ? config.TitleByKind : config.NameByKind) ? person.Color : style.Color);
            person.ClickMin.X = MathF.Min(person.ClickMin.X, left);
            person.ClickMax.X = MathF.Max(person.ClickMax.X, left + wide);
            person.ClickMax.Y = MathF.Max(person.ClickMax.Y, top + line);
            return (left, left + wide, top + line / 2 + style.Y);
        }

        void Icon(uint icon, Vector2 at, float side)
        {
            if (Plugin.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var texture))
                draw.AddImage(texture.GetWrapOrEmpty().Handle, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        }
    }
}

public sealed partial class SettingsWindow
{
    private static readonly string[] PersonShows = { "Toujours", "Si ciblé", "Jamais", "Celle du jeu" };

    private void DrawPeoplePage(int tab)
    {
        var c = Config.People;
        Ui.Split();
        if (tab == 0)
        {
            Ui.Card("Qui", "Toujours, ou seulement quand c'est ta cible.\nCelle du jeu : Jolie-Auras n'y touche pas.\nLes ennemis se règlent à côté, dans « Nameplates ».");
            void Who(string label, PersonLook look, string help = "")
            {
                Ui.Row(label, help);
                Tint(look.Color, v => look.Color = v);
                Choice(PersonShows, (int)look.Show, v => look.Show = (PersonShow)v, ImGui.GetFontSize() * 7.5f, "quand");
                Ui.EndRow();
            }

            Who("Mon personnage", c.Me);
            Who("Groupe et alliance", c.Party);
            Who("Amis", c.Friends);
            Who("Autres joueurs", c.Others);
            Who("PNJ", c.Npcs);
            Who("Familiers et mascottes", c.Pets);
            Who("Objets", c.Things, "Éthérites, points de récolte, coffres...");
            Ui.EndCard();
            Ui.SecondColumn();
            Ui.Card("Couleurs");
            Tog("Joueurs à la couleur du job", c.JobColor, v => c.JobColor = v);
            Ui.EndCard();
            Ui.Card("Distance");
            Num("Distance maximale", c.MaxDistance, 5, 100, v => c.MaxDistance = v, format: "%d m");
            Num("Derrière un mur", c.WallAlpha, 0, 100, v => c.WallAlpha = v, "Opacité. 0 : cachée.", "%d %%");
            Ui.EndCard();
        }
        else if (tab == 1)
        {
            Ui.Card("Textes");
            // Choisir une couleur dans le style suffit : le texte ne suit plus l'onglet « Qui ».
            var (nameInk, titleInk) = (c.Name.Color, c.Title.Color);
            TextRow("Nom", c.ShowName, v => c.ShowName = v, c.Name);
            if (c.Name.Color != nameInk) c.NameByKind = false;
            Tog("Nom à la couleur de « Qui »", c.NameByKind, v => c.NameByKind = v, "Désactivé : la couleur choisie dans son style.");
            Pick("Affichage du nom", TextTags.Names.Select(n => n.Label).ToArray(), Math.Max(0, Array.FindIndex(TextTags.Names, n => n.Tag == c.NameTag)), v => c.NameTag = TextTags.Names[v].Tag);
            TextRow("Titre", c.ShowTitle, v => c.ShowTitle = v, c.Title);
            if (c.Title.Color != titleInk) c.TitleByKind = false;
            Tog("Titre à la couleur de « Qui »", c.TitleByKind, v => c.TitleByKind = v, "Désactivé : la couleur choisie dans son style.");
            Ui.EndCard();
            Ui.SecondColumn();
            if (TogCard("Icône du job", c.ShowJob, v => c.ShowJob = v)) Num("Taille", c.JobSize, 8, 100, v => c.JobSize = v);
            Ui.EndCard();
            if (TogCard("Icône de statut", c.ShowStatus, v => c.ShowStatus = v, "À droite du nom : novice, mentor, absent, jeu de rôle, déconnecté...")) Num("Taille", c.StatusSize, 8, 100, v => c.StatusSize = v);
            Ui.EndCard();
        }
        else
        {
            if (TogCard("Barre de vie", c.ShowBar, v => c.ShowBar = v))
            {
                Tog("Seulement si blessé", c.HurtOnly, v => c.HurtOnly = v);
                Num("Largeur", c.Width, 20, 500, v => c.Width = v);
                Num("Hauteur", c.Height, 2, 80, v => c.Height = v);
                One("Fond", c.BackColor, v => c.BackColor = v);
                Texture(c.Texture, v => c.Texture = v);
            }

            Ui.EndCard();
            Ui.SecondColumn();
            Ui.Card("Bordures");
            Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
            Edge("Bordure de ma cible", c.TargetBorder, v => c.TargetBorder = v, c.TargetBorderWidth, 8, v => c.TargetBorderWidth = v, c.TargetBorderColor, v => c.TargetBorderColor = v);
            Ui.EndCard();
        }

        Ui.Join();
    }
}
