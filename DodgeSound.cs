using Dalamud.Bindings.ImGui;

namespace JolieAuras;

public sealed class DodgeSoundConfig
{
    public bool Enabled { get; set; }
    public string File { get; set; } = string.Empty; // vide : au hasard dans le dossier
    public int Volume { get; set; } = 50; // part du volume du jeu
    public int Delay { get; set; } = 5; // secondes
    public bool Ground { get; set; } = true;
    public bool Gaze { get; set; } = true;
    public bool Other { get; set; } = true;
}

public enum Dodge { None, Ground, Gaze, Other }

// Joue un son quand un ennemi te touche avec une attaque que tu pouvais éviter.
public sealed class DodgeSound : IDisposable
{
    private readonly Func<DodgeSoundConfig> config;
    private readonly Dictionary<uint, bool> shown = new();
    private HashSet<uint>? weaken;
    private DateTime last;
    private readonly Dictionary<uint, DateTime> struck = new(); // dernier coup évitable reçu, par attaque
    // Le jeu annonce un coup dès la fin de l'incantation, bien avant qu'il arrive à l'écran : le son attend ce moment.
    private const double Longest = 3; // secondes : au-delà, il part quand même
    private readonly List<(uint Action, DateTime At, uint Life)> coming = new();
    private (uint Action, DateTime At) landed;
    private bool watching;

    public DodgeSound(Func<DodgeSoundConfig> config)
    {
        this.config = config;
        SoundBox.Start();
        SoundBox.Fill();
        MeterClient.Struck += OnStruck;
        DamageNumbers.Landed += OnLanded;
    }

    public void Dispose()
    {
        MeterClient.Struck -= OnStruck;
        DamageNumbers.Landed -= OnLanded;
        Watch(false);
        SoundBox.Stop();
    }

    private void Watch(bool on)
    {
        if (on == watching) return;
        watching = on;
        if (on) Plugin.Framework.Update += Wait;
        else Plugin.Framework.Update -= Wait;
    }

    // Vie et bouclier ensemble : un coup absorbé compte aussi.
    private static uint Life(Dalamud.Game.ClientState.Objects.Types.ICharacter me) => me.CurrentHp + (uint)(me.MaxHp * (ulong)me.ShieldPercentage / 100);

    // Le texte d'une attaque s'affiche sur toi : c'est l'instant du coup.
    private void OnLanded(uint action)
    {
        landed = (action, DateTime.UtcNow);
        if (coming.RemoveAll(c => c.Action == action) > 0) Play();
    }

    // Textes du jeu coupés : la vie qui baisse dit la même chose.
    private void Wait(Dalamud.Plugin.Services.IFramework framework)
    {
        if (Plugin.Objects.LocalPlayer is not { } me) coming.Clear();
        else
        {
            var (now, life) = (DateTime.UtcNow, Life(me));
            if (coming.RemoveAll(c => life < c.Life || (now - c.At).TotalSeconds > Longest) > 0) Play();
        }

        if (coming.Count == 0) Watch(false);
    }

    private void Play()
    {
        var c = config();
        if (c.Enabled) SoundBox.Play(c.File, c.Volume);
    }

    // statuses : effets posés sur toi par ce coup. targets : personnes touchées en même temps.
    private void OnStruck(uint action, bool damage, List<uint> statuses, int targets)
    {
        var c = config();
        if (!c.Enabled || Plugin.ClientState.IsPvP) return;
        weaken ??= Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>(Dalamud.Game.ClientLanguage.English)
            .Where(s => s.Name.ExtractText() is "Vulnerability Up" or "Damage Down").Select(s => s.RowId).ToHashSet();
        var most = targets >= Math.Max(3, Math.Ceiling(PartySize() * 0.75));
        var kind = Judge(action, damage, statuses.Count > 0, statuses.Any(weaken.Contains), most);
        if (!(kind switch { Dodge.Ground => c.Ground, Dodge.Gaze => c.Gaze, Dodge.Other => c.Other, _ => false })) return;
        // Jamais deux sons rapprochés ; et une attaque qui touche en continu ne rejoue rien tant qu'elle ne s'est pas arrêtée.
        var now = DateTime.UtcNow;
        var delay = TimeSpan.FromSeconds(Math.Max(1, c.Delay));
        // Rester dans une zone qui frappe toutes les trois secondes : un seul son, même avec un délai plus court.
        var going = struck.TryGetValue(action, out var before) && now - before < TimeSpan.FromSeconds(Math.Max(4, c.Delay));
        if (struck.Count > 200) struck.Clear();
        struck[action] = now;
        if (going || now - last < delay) return;
        last = now;
        if (Plugin.Objects.LocalPlayer is not { } me || (landed.Action == action && (now - landed.At).TotalMilliseconds < 200)) { Play(); return; }
        coming.Add((action, now, Life(me)));
        Watch(true);
    }

    private static unsafe int PartySize() => FFXIVClientStructs.FFXIV.Client.Game.Group.GroupManager.Instance()->MainGroup.MemberCount;

    // Vérifié sur de vrais combats : un regard évité ne pose ni dégât ni effet.
    private Dodge Judge(uint id, bool damage, bool status, bool weakened, bool most)
    {
        if (!Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(id, out var action)) return Dodge.None;
        var known = Mechanics.Sure(id);
        if (known == Mechanic.Look) return damage || status ? Dodge.Gaze : Dodge.None;
        if (!damage) return Dodge.None;
        // Dégâts selon la distance ou à tout le monde : personne n'y échappe.
        if (action.CastType is 2 or 5 && action.EffectRange >= 30 && known is null or Mechanic.Other or Mechanic.Zone && most) return Dodge.None;
        if (Mechanics.Learner is { } learner && learner.Known.TryGetValue(id, out var s)
            && (s.Casts >= 3 && s.All * 10 >= s.Casts * 7 || s.Casts >= 2 && s.Apart * 10 >= s.Casts * 6)) return Dodge.None;
        if (known is Mechanic.Zone or Mechanic.Puddle or Mechanic.Chase) return Dodge.Ground;
        if (known is not (null or Mechanic.Other) || most || action.CastType <= 1) return Dodge.None;
        if (!shown.TryGetValue(id, out var ground)) shown[id] = ground = Announced(action);
        return ground ? Dodge.Ground : weakened ? Dodge.Other : Dodge.None;
    }

    // Zone dessinée au sol par le jeu. Le coup est souvent un sort jumeau, sans dessin, de celui qui l'annonce.
    private static bool Announced(Lumina.Excel.Sheets.Action action)
    {
        static bool Drawn(Lumina.Excel.Sheets.Action a) => a.Omen.RowId != 0 && a.CastType > 1 && !(a.CastType is 2 or 5 && a.EffectRange >= 30);
        if (action.Omen.RowId != 0) return Drawn(action);
        var name = action.Name.ExtractText();
        // Nom commun à des dizaines d'ennemis : le voisin n'est pas un jumeau.
        if (name.Length == 0 || name is "Attaque" or "Attack" or "Attacke" or "攻撃") return false;
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        for (var i = action.RowId > 25 ? action.RowId - 25 : 1; i <= action.RowId + 25; i++)
            if (i != action.RowId && sheet.TryGetRow(i, out var twin) && twin.EffectRange == action.EffectRange && Drawn(twin) && twin.Name.ExtractText() == name) return true;
        return false;
    }
}

public sealed partial class SettingsWindow
{
    private void DrawDodgePage()
    {
        var c = Config.DodgeSound;
        var files = SoundBox.Files();
        Ui.Split();
        Ui.Card("Son", "26 sons sont fournis. Ajoute les tiens dans le dossier : mp3, wav, ogg, m4a ou flac. 20 secondes au plus.");
        var names = files.Prepend("Au hasard").ToArray();
        Ui.Row("Son joué");
        if (Ui.PlayButton()) SoundBox.Play(c.File, c.Volume);
        Choice(names, Math.Max(0, Array.IndexOf(names, c.File)), v => c.File = v == 0 ? string.Empty : names[v]);
        Ui.EndRow();
        Num("Volume", c.Volume, 0, 100, v => c.Volume = v, "Suit aussi le volume principal du jeu.", "%d %%");
        Num("Délai entre deux sons", c.Delay, 1, 30, v => c.Delay = v, "Une attaque qui te touche en continu ne joue qu'un seul son, jusqu'à ce qu'elle s'arrête.", "%d s");
        if (ImGui.Button("Ouvrir le dossier##sons"))
            try
            {
                SoundBox.Start();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SoundBox.Folder) { UseShellExecute = true });
            }
            catch { }

        if (SoundBox.GameVolume() <= 0) ImGui.TextDisabled("Le volume principal du jeu est coupé.");
        if (files.Length == 0) ImGui.TextDisabled("Le dossier est vide.");
        Ui.EndCard();
        Ui.SecondColumn();
        Ui.Card("Quand tu es touché par");
        Tog("Zones au sol", c.Ground, v => c.Ground = v);
        Tog("Regards", c.Gaze, v => c.Gaze = v, "Tu regardais l'ennemi au lieu de lui tourner le dos.");
        Tog("Autres mécaniques", c.Other, v => c.Other = v, "Le coup te laisse Vulnérabilité augmentée ou Malus de dégâts, sans toucher tout le groupe.");
        Ui.EndCard();
        Ui.Join();
    }
}
