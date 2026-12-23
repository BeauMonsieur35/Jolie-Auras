using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.FlyText;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;

namespace JolieAuras;

// Dégâts flottants (expérimental) : les chiffres des coups que tu portes, dessinés par JolieAuras au-dessus des ennemis,
// avec la police, les couleurs et l'animation choisies. Les chiffres du jeu remplacés sont cachés.
public sealed class DamageNumbers : IDisposable
{
    private sealed class Number
    {
        public uint TargetId;
        public Vector3 Position;
        public string Text = "";
        public uint Icon;
        public bool Crit;
        public bool Direct;
        public DateTime Start;
        public int Lane;
        public Vector2 Offset;
        public string Name = "";
        public int Value;
        public bool Pending;
        public bool Heal;
        public bool Tick; // tick de HoT sur un allié
        public bool Shield;
        public string ShieldText = ""; // pourcentage de bouclier posé par ce soin, affiché à la suite
        public DateTime Created;
    }

    private readonly Plugin plugin;
    private readonly Random random = new();
    private readonly Fonts fonts = new();
    private readonly List<Number> numbers = new();
    private readonly object sync = new();
    // Chiffres déjà dessinés par nous : le texte du jeu de même valeur, qui arrive juste après, est caché.
    private readonly List<(int Value, DateTime Time)> replaced = new();

    private Config Config => plugin.Config;

    // Tous les textes à l'écran du jeu passent par cette fonction, avec la cible et la source : c'est elle qui permet
    // d'afficher tes HoT sur les alliés (Dalamud ne signale que les textes affichés sur ton personnage).
    private readonly Dalamud.Hooking.Hook<FFXIVClientStructs.FFXIV.Client.Game.BattleLog.Delegates.AddToScreenLogWithScreenLogKind>? screenHook;

    public DamageNumbers(Plugin plugin)
    {
        this.plugin = plugin;
        MeterClient.Hit += OnHit;
        MeterClient.ActionUsed += OnActionUsed;
        MeterClient.Tick += OnGameTick;
        MeterClient.ActTick += OnActTick;
        MeterClient.Miss += OnMiss;
        Plugin.FlyText.FlyTextCreated += OnGameFlyText;
        try
        {
            unsafe
            {
                screenHook = Plugin.GameInterop.HookFromAddress<FFXIVClientStructs.FFXIV.Client.Game.BattleLog.Delegates.AddToScreenLogWithScreenLogKind>(
                    FFXIVClientStructs.FFXIV.Client.Game.BattleLog.Addresses.AddToScreenLogWithScreenLogKind.Value, OnScreenLog);
            }

            screenHook.Enable();
        }
        catch (Exception e) { Plugin.Log.Warning(e, "Lecture des textes à l'écran impossible"); }
    }

    // Textes « Invulnérable » / « Raté » déjà dessinés par nous : celui du jeu, qui arrive juste après, est caché.
    private readonly List<(string Text, DateTime Time)> replacedTexts = new();

    private void OnMiss(uint casterId, uint targetId, string text)
    {
        if (!Config.FlyEnabled) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        var mine = casterId == me.EntityId
                   || (Config.FlyPets && Plugin.Objects.SearchByEntityId(casterId) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.OwnerId == me.EntityId);
        if (!mine) return;
        var target = Plugin.Objects.SearchByEntityId(targetId);
        lock (sync)
        {
            numbers.Add(new Number
            {
                TargetId = targetId,
                Position = target?.Position ?? Vector3.Zero,
                Text = text,
                Value = -2,
                Pending = true,
                Created = DateTime.UtcNow,
                Start = DateTime.UtcNow,
            });
            if (numbers.Count > 60) numbers.RemoveAt(0);
            replacedTexts.Add((text, DateTime.UtcNow));
        }
    }

    private unsafe void OnScreenLog(FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara* target, FFXIVClientStructs.FFXIV.Client.Game.Character.BattleChara* source,
        int logKind, byte option, byte actionKind, uint actionId, int value1, int value2, int value3)
    {
        var hide = false;
        try
        {
            if (target != null)
                hide = AllyHot(target->EntityId, source != null ? source->EntityId : 0u, (FlyTextKind)logKind, value1, actionKind, actionId);
        }
        catch (Exception e) { Plugin.Log.Verbose(e, "Texte à l'écran illisible"); }

        if (!hide) screenHook!.Original(target, source, logKind, option, actionKind, actionId, value1, value2, value3);
    }

    private int unknownHeals;
    private int unknownTicks;

    // Tick d'un de tes HoT sur un allié. Vrai = le texte du jeu est remplacé par le nôtre. Toi-même : voir HotFromGame.
    private bool AllyHot(uint targetId, uint sourceId, FlyTextKind kind, int value, byte actionKind, uint actionId)
    {
        if (!Config.FlyEnabled || kind is not (FlyTextKind.Healing or FlyTextKind.HealingCrit) || value <= 0) return false;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null || targetId == me.EntityId) return false;
        if (Plugin.Objects.SearchByEntityId(targetId) is not Dalamud.Game.ClientState.Objects.Types.IBattleChara target) return false;
        var regen = target.StatusList.FirstOrDefault(s => s.StatusId != 0 && s.SourceId == me.EntityId && IsRegen(s.StatusId));
        if (regen != null) Plugin.Log.Information($"[JolieAuras] soin sur allié : cible={targetId:X} source={sourceId:X} valeur={value} actionKind={actionKind} actionId={actionId} effet={regen.StatusId}");
        else if (unknownHeals < 300)
        {
            // Diagnostic : soin sur un allié non reconnu comme le tien (par ex. Asile). Statuts de l'allié : id:source (moi = toi), R = reconnu comme soin dans la durée.
            unknownHeals++;
            var statuses = string.Join(",", target.StatusList.Where(s => s.StatusId != 0).Select(s => $"{s.StatusId}:{(s.SourceId == me.EntityId ? "moi" : s.SourceId.ToString("X"))}{(IsRegen(s.StatusId) ? "R" : "")}"));
            Plugin.Log.Information($"[JolieAuras] soin allié non reconnu : cible={targetId:X} source={sourceId:X} valeur={value} actionKind={actionKind} actionId={actionId} statuts=[{statuses}]");
        }
        // Tick sans effet de toi sur l'allié (par ex. Asile, posé au sol) : seule la ligne d'ACT dit s'il vient de toi.
        // Le texte du jeu est caché ; s'il est déjà dessiné par nous, tant mieux, sinon il attend la ligne d'ACT (voir ReleaseHeld).
        if (regen == null && Config.FlyHideGame && Config.FlyHeals && Config.FlyHots && Config.FlyHealsOnOthers && sourceId == targetId)
        {
            lock (sync)
            {
                replaced.RemoveAll(r => (DateTime.UtcNow - r.Time).TotalSeconds > 3);
                var index = replaced.FindIndex(r => r.Value == value);
                if (index >= 0)
                {
                    replaced.RemoveAt(index);
                    return true;
                }

                held.Add(new HeldHeal { Target = targetId, Value = value, Crit = kind == FlyTextKind.HealingCrit, Time = DateTime.UtcNow });
                return true;
            }
        }

        // Le jeu donne parfois pour un tick une source vide ou la cible elle-même : on se fie à ton effet présent sur l'allié.
        if (sourceId != me.EntityId && sourceId != 0 && sourceId != targetId && sourceId != 0xE0000000) return false;
        if (regen == null || !Config.FlyHeals || !Config.FlyHots || !Config.FlyHealsOnOthers) return false;

        lock (sync)
        {
            // Un soin direct de même valeur est déjà dessiné par nous : ce n'est pas un tick.
            if (numbers.Any(n => n.Heal && !n.Tick && !n.Shield && n.TargetId == targetId && n.Value == value && (DateTime.UtcNow - n.Created).TotalSeconds < 3)) return false;
            if (value < Config.FlyMinHeal) return Config.FlyHideGame;
            // Déjà dessiné d'après la ligne d'ACT : pas de second chiffre.
            if (SeenElsewhere(targetId, (uint)value, false)) return Config.FlyHideGame;

            var icon = 0u;
            var name = "";
            if ((Config.FlyIcons || Config.FlyNames) && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(regen.StatusId, out var status))
            {
                if (Config.FlyIcons) icon = ActionIcon(status.Name.ExtractText()) is var own && own != 0 ? own : status.Icon;
                if (Config.FlyNames) name = status.Name.ExtractText();
            }

            var number = new Number
            {
                TargetId = targetId,
                Position = target.Position,
                Text = (Config.FlyHealPlus ? "+" : "") + Format((uint)value, false, false),
                Name = name,
                Icon = icon,
                Crit = kind == FlyTextKind.HealingCrit,
                Heal = true,
                Tick = true,
                Value = value,
                Created = DateTime.UtcNow,
            };
            numbers.Add(number);
            Show(number);
            if (numbers.Count > 60) numbers.RemoveAt(0);
            return Config.FlyHideGame;
        }
    }

    public void Dispose()
    {
        MeterClient.Hit -= OnHit;
        MeterClient.ActionUsed -= OnActionUsed;
        MeterClient.Tick -= OnGameTick;
        MeterClient.ActTick -= OnActTick;
        MeterClient.Miss -= OnMiss;
        screenHook?.Dispose();
        Plugin.FlyText.FlyTextCreated -= OnGameFlyText;
        fonts.Dispose();
    }

    // Coup lu dans le jeu (fil principal) : seulement les tiens, et ceux de ton familier si demandé.
    private void OnHit(MeterHit hit)
    {
        if (!Config.FlyEnabled) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        var mine = hit.CasterId == me.EntityId;
        if (!mine && hit.FromPet && Config.FlyPets)
            mine = Plugin.Objects.SearchByEntityId(hit.CasterId) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.OwnerId == me.EntityId;
        if (!mine) return;
        if (hit.Heal) { OnHeal(hit); return; }
        var auto = hit.ActionType == 1 && hit.ActionId is 7 or 8;
        // Attaques automatiques retirées : ni notre chiffre, ni celui du jeu.
        if (auto && !Config.FlyAutoAttacks)
        {
            lock (sync) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
            return;
        }

        // Types de coups masqués et petits coups : ni notre chiffre, ni celui du jeu.
        var shown = hit.Crit && hit.Direct ? Config.FlyShowCritDirect : hit.Crit ? Config.FlyShowCrit : hit.Direct ? Config.FlyShowDirect : Config.FlyShowNormal;
        if (hit.Damage < Config.FlyMinDamage) shown = false;

        var target = Plugin.Objects.SearchByEntityId(hit.TargetId);
        var icon = 0u;
        var name = "";
        if (hit.ActionType == 1 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(hit.ActionId, out var action))
        {
            if (Config.FlyIcons && !auto) icon = action.Icon;
            if (Config.FlyNames && !auto) name = action.Name.ExtractText();
        }

        lock (sync)
        {
            if (!shown)
            {
                if (Config.FlyHideGame) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
                return;
            }

            // En attente : il apparaîtra quand le jeu voudra afficher le sien (au moment où l'animation touche).

            numbers.Add(new Number
            {
                TargetId = hit.TargetId,
                Position = target?.Position ?? Vector3.Zero,
                Text = Format(hit.Damage, hit.Crit, hit.Direct),
                Name = name,
                Icon = icon,
                Crit = hit.Crit,
                Direct = hit.Direct,
                Value = (int)hit.Damage,
                Pending = true,
                Created = DateTime.UtcNow,
                Start = DateTime.UtcNow,
            });
            if (numbers.Count > 60) numbers.RemoveAt(0);
            // Le chiffre du jeu de même valeur sera caché ; le nôtre apparaît après le délai choisi.
            if (Config.FlyHideGame) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
        }
    }

    // Boucliers : le jeu ne donne que le pourcentage de PV max. On le suit sur chaque joueur ; s'il monte juste après une de tes actions,
    // la hausse est ton bouclier (montant approché, au pourcent de PV max près).
    private readonly Dictionary<uint, byte> lastShield = new();
    private DateTime shieldUntil;

    private void OnActionUsed(uint casterId, uint actionId)
    {
        var me = Plugin.Objects.LocalPlayer;
        if (me != null && casterId == me.EntityId) shieldUntil = DateTime.UtcNow.AddSeconds(1.6);
    }

    private void WatchShields()
    {
        var active = Config.FlyHeals && Config.FlyShields && DateTime.UtcNow < shieldUntil;
        var seen = new HashSet<uint>();
        foreach (var obj in Plugin.Objects)
        {
            if (obj is not Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter player) continue;
            seen.Add(player.EntityId);
            var hpNow = (int)player.CurrentHp;
            if (player.EntityId == Plugin.Objects.LocalPlayer?.EntityId && lastHp.TryGetValue(player.EntityId, out var hpPrev) && hpNow < hpPrev)
                lock (myLoss) { myLoss.Add((hpPrev - hpNow, DateTime.UtcNow)); myLoss.RemoveAll(l => (DateTime.UtcNow - l.Time).TotalSeconds > 2); }
            if (lastHp.TryGetValue(player.EntityId, out var hpBefore) && hpNow > hpBefore) hpGain[player.EntityId] = (hpNow - hpBefore, DateTime.UtcNow);
            lastHp[player.EntityId] = hpNow;
            var now = player.ShieldPercentage;
            lastShield.TryGetValue(player.EntityId, out var before);
            lastShield[player.EntityId] = now;
            if (!active || now <= before || player.MaxHp == 0) continue;
            if (!Config.FlyHealsOnOthers && player.EntityId != Plugin.Objects.LocalPlayer?.EntityId) continue;
            var amount = (int)MathF.Round((now - before) / 100f * player.MaxHp);
            if (amount <= 0) continue;
            lock (sync)
            {
                numbers.Add(new Number
                {
                    TargetId = player.EntityId,
                    Position = player.Position,
                    // Le jeu tronque le pourcentage (25 % donne souvent 24) : on arrondit vers le haut, sauf multiple de 5 déjà juste.
                    Text = $"({((now - before) % 5 == 0 ? now - before : now - before + 1)}%)",
                    Shield = true,
                    Value = -1,
                    Pending = true,
                    Created = DateTime.UtcNow,
                    Start = DateTime.UtcNow,
                });
            }
        }

        foreach (var gone in lastShield.Keys.Where(k => !seen.Contains(k)).ToList()) lastShield.Remove(gone);
    }

    // Tick d'un effet sur la durée (DoT ou HoT) que tu as posé : dessiné au-dessus de la cible, comme un coup (dégâts) ou un soin.
    private void OnGameTick(uint targetId, uint sourceId, bool heal, uint amount, uint statusId) => OnTick(targetId, sourceId, heal, amount, statusId, false);

    // Tick lu dans les lignes d'ACT : la source (toi) a déjà été vérifiée par ACT.
    private void OnActTick(uint targetId, uint sourceId, bool heal, uint amount, uint statusId) => OnTick(targetId, sourceId, heal, amount, statusId, true);

    // Ticks déjà dessinés (jeu ou ACT) : un même tick lu par les deux n'est dessiné qu'une fois.
    private sealed class SeenTick
    {
        public uint Target;
        public uint Amount;
        public DateTime Time;
        public bool FromAct;
        public bool Matched;
    }

    private readonly List<SeenTick> seenTicks = new();

    // Vrai si l'autre source (jeu ou ACT) a déjà dessiné ce tick ; sinon il est noté comme dessiné. À appeler sous « sync ».
    private bool SeenElsewhere(uint targetId, uint amount, bool fromAct)
    {
        var now = DateTime.UtcNow;
        seenTicks.RemoveAll(t => (now - t.Time).TotalSeconds > 3);
        var twin = seenTicks.FirstOrDefault(t => t.FromAct != fromAct && !t.Matched && t.Target == targetId && t.Amount == amount);
        if (twin != null)
        {
            twin.Matched = true;
            return true;
        }

        seenTicks.Add(new SeenTick { Target = targetId, Amount = amount, Time = now, FromAct = fromAct });
        return false;
    }

    // Soins sur la durée d'un allié dont le texte du jeu est caché en attendant la ligne d'ACT qui dit s'il vient de toi (par ex. Asile).
    private sealed class HeldHeal
    {
        public uint Target;
        public int Value;
        public bool Crit;
        public DateTime Time;
    }

    private readonly List<HeldHeal> held = new();

    // Aucune ligne d'ACT n'est venue confirmer ce tick : on le dessine quand même, sans icône, à la place du texte du jeu caché.
    private void ReleaseHeld(HeldHeal wait)
    {
        if (Plugin.Objects.SearchByEntityId(wait.Target) is not Dalamud.Game.ClientState.Objects.Types.IBattleChara target) return;
        var number = new Number
        {
            TargetId = wait.Target,
            Position = target.Position,
            Text = (Config.FlyHealPlus ? "+" : "") + Format((uint)wait.Value, false, false),
            Crit = wait.Crit,
            Heal = true,
            Tick = true,
            Value = wait.Value,
            Created = DateTime.UtcNow,
        };
        numbers.Add(number);
        Show(number);
        if (numbers.Count > 60) numbers.RemoveAt(0);
    }

    private void OnTick(uint targetId, uint sourceId, bool heal, uint amount, uint statusId, bool fromAct)
    {
        if (!Config.FlyEnabled) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        var mine = fromAct || sourceId == me.EntityId
                   || (Config.FlyPets && Plugin.Objects.SearchByEntityId(sourceId) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc npc && npc.OwnerId == me.EntityId);
        if (!mine)
        {
            // Diagnostic : tick de soin que le plugin ne considère pas comme le tien.
            if (heal && unknownTicks < 200)
            {
                unknownTicks++;
                var owner = Plugin.Objects.SearchByEntityId(sourceId) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc source ? source.OwnerId.ToString("X") : "-";
                Plugin.Log.Information($"[JolieAuras] tick de soin non reconnu : cible={targetId:X} source={sourceId:X} propriétaire={owner} valeur={amount} effet={statusId} moi={me.EntityId:X}");
            }

            return;
        }

        if (heal ? !Config.FlyHots : !Config.FlyTicks) return;
        if (heal && (!Config.FlyHeals || (!Config.FlyHealsOnOthers && targetId != me.EntityId))) return;
        var name = "";
        if (Config.FlyNames && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(statusId, out var status))
            name = status.Name.ExtractText();
        var target = Plugin.Objects.SearchByEntityId(targetId);
        lock (sync)
        {
            // Le même tick vu par l'autre source (jeu ou ACT) : déjà dessiné, on ne le redessine pas.
            if (SeenElsewhere(targetId, amount, fromAct)) return;
            // Un texte du jeu mis en attente pour ce tick (voir AllyHot) : c'est le nôtre qui le remplace.
            if (fromAct && heal)
            {
                var wait = held.FirstOrDefault(h => h.Target == targetId && h.Value == (int)amount);
                if (wait != null) held.Remove(wait);
            }

            if (amount <(heal ? Config.FlyMinHeal : Config.FlyMinDamage))
            {
                if (Config.FlyHideGame) replaced.Add(((int)amount, DateTime.UtcNow));
                return;
            }

            numbers.Add(new Number
            {
                TargetId = targetId,
                Position = target?.Position ?? Vector3.Zero,
                Text = (heal && Config.FlyHealPlus ? "+" : "") + Format(amount, false, false),
                Name = name,
                Heal = heal,
                Value = (int)amount,
                Pending = true,
                Created = DateTime.UtcNow,
                Start = DateTime.UtcNow,
            });
            if (numbers.Count > 60) numbers.RemoveAt(0);
            if (Config.FlyHideGame) replaced.Add(((int)amount, DateTime.UtcNow));
        }
    }

    // Soin lu dans le jeu : seulement les tiens (et ceux de ton familier si demandé), au-dessus de la cible soignée.
    private void OnHeal(MeterHit hit)
    {
        if (!Config.FlyHeals) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        if (!Config.FlyHealsOnOthers && hit.TargetId != me.EntityId) return;
        var target = Plugin.Objects.SearchByEntityId(hit.TargetId);
        var icon = 0u;
        var name = "";
        if (hit.ActionType == 1 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(hit.ActionId, out var action))
        {
            if (Config.FlyIcons) icon = action.Icon;
            if (Config.FlyNames) name = action.Name.ExtractText();
        }

        lock (sync)
        {
            // Petits soins retirés : ni notre chiffre, ni celui du jeu.
            if (hit.Damage < Config.FlyMinHeal)
            {
                if (Config.FlyHideGame) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
                return;
            }

            numbers.Add(new Number
            {
                TargetId = hit.TargetId,
                Position = target?.Position ?? Vector3.Zero,
                Text = (Config.FlyHealPlus ? "+" : "") + Format(hit.Damage, false, false), // pas de marque « ! » : seulement l'agrandissement
                Name = name,
                Icon = icon,
                Crit = hit.Crit,
                Heal = true,
                Value = (int)hit.Damage,
                Pending = true,
                Created = DateTime.UtcNow,
                Start = DateTime.UtcNow,
            });
            if (numbers.Count > 60) numbers.RemoveAt(0);
            if (Config.FlyHideGame) replaced.Add(((int)hit.Damage, DateTime.UtcNow));
        }
    }

    private string Format(uint damage, bool crit, bool direct)
    {
        var text = Config.FlyShort && damage >= 10_000
            ? (damage >= 1_000_000 ? (damage / 1_000_000f).ToString("0.0", CultureInfo.InvariantCulture) + "M" : (damage / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + "k")
            : damage.ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")).Replace(' ', ' ');
        if (Config.FlyMarks)
        {
            if (crit && direct) text += "!!";
            else if (crit) text += "!";
            else if (direct) text += "*";
        }

        return text;
    }

    private bool Replaced(int value)
    {
        lock (sync)
            return replaced.Any(r => r.Value == value && (DateTime.UtcNow - r.Time).TotalSeconds <= 3)
                   || numbers.Any(n => n.Pending && n.Value == value);
    }

    // Soins sur la durée : le jeu affiche lui-même chaque tick de HoT (texte flottant « soin » que nous n'avons pas dessiné).
    // Le texte du jeu ne dit pas qui est soigné : c'est un joueur qui porte un effet posé par toi (de préférence celui dont les PV viennent de monter de ce montant).
    private readonly Dictionary<uint, int> lastHp = new();
    private readonly Dictionary<uint, (int Delta, DateTime Time)> hpGain = new();


    // Un effet de soin sur la durée (HoT) se reconnaît à sa description : « Des PV sont récupérés périodiquement » / « Regenerating HP over time ».
    private readonly Dictionary<uint, bool> regenCache = new();

    // Icône carrée de l'action qui pose l'effet (même nom : Aurore, Récup…), comme pour les autres chiffres ; 0 si aucune.
    private readonly Dictionary<string, uint> actionIconCache = new();

    private uint ActionIcon(string name)
    {
        if (name.Length == 0) return 0;
        if (actionIconCache.TryGetValue(name, out var known)) return known;
        var icon = 0u;
        foreach (var row in Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>())
            if (row.IsPlayerAction && row.Icon != 0 && row.Name.ExtractText() == name) { icon = row.Icon; break; }
        actionIconCache[name] = icon;
        return icon;
    }

    private bool IsRegen(uint statusId)
    {
        if (regenCache.TryGetValue(statusId, out var known)) return known;
        var text = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(statusId, out var row) ? row.Description.ExtractText().ToLowerInvariant() : "";
        var regen = text.Contains("hp over time") || text.Contains("regenerating hp") || (text.Contains("pv") && text.Contains("périodiquement"));
        regenCache[statusId] = regen;
        return regen;
    }

    // Un de tes dégâts sur la durée est actif sur un ennemi (description « dégâts périodiques » / « damage over time »).
    private readonly Dictionary<uint, bool> dotCache = new();

    // PV perdus par ton personnage ces dernières secondes : un texte de dégâts sans icône est un coup subi si tes PV viennent de baisser.
    private readonly List<(int Amount, DateTime Time)> myLoss = new();

    private bool LostHpRecently(int value)
    {
        var me = Plugin.Objects.LocalPlayer;
        var total = 0;
        lock (myLoss) total = myLoss.Where(l => (DateTime.UtcNow - l.Time).TotalSeconds < 1.0).Sum(l => l.Amount);
        if (me != null && lastHp.TryGetValue(me.EntityId, out var before) && (int)me.CurrentHp < before) total += before - (int)me.CurrentHp;
        return total > 0 && total >= value * 0.5;
    }

    private bool IsDot(uint statusId)
    {
        if (dotCache.TryGetValue(statusId, out var known)) return known;
        var text = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(statusId, out var row) ? row.Description.ExtractText().ToLowerInvariant() : "";
        var dot = text.Contains("damage over time") || text.Contains("dégâts périodiques");
        dotCache[statusId] = dot;
        return dot;
    }

    private bool HasMyDotOnEnemy()
    {
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return false;
        foreach (var obj in Plugin.Objects)
            if (obj is Dalamud.Game.ClientState.Objects.Types.IBattleChara b && b.ObjectKind == Dalamud.Game.ClientState.Objects.Enums.ObjectKind.BattleNpc
                && b.StatusList.Any(s => s.StatusId != 0 && s.SourceId == me.EntityId && IsDot(s.StatusId))) return true;
        return false;
    }

    private void HotFromGame(int value, bool crit, uint gameIcon, ref bool handled)
    {
        // Le jeu met parfois 0 ou -1 (0xFFFFFFFF) quand le texte n'a pas d'icône : ce n'est pas un identifiant valide.
        if (gameIcon == 0 || gameIcon > 1_000_000) gameIcon = 0;
        HotFromGameCore(value, crit, gameIcon, ref handled);
    }

    private void HotFromGameCore(int value, bool crit, uint gameIcon, ref bool handled)
    {
        if (!Config.FlyHeals || !Config.FlyHots || value <= 0) return;
        var me = Plugin.Objects.LocalPlayer;
        if (me == null) return;
        var candidates = new List<Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter>();
        foreach (var obj in Plugin.Objects)
        {
            if (obj is not Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter p) continue;
            if (!Config.FlyHealsOnOthers && p.EntityId != me.EntityId) continue;
            if (p.StatusList.Any(s => s.StatusId != 0 && s.SourceId == me.EntityId && IsRegen(s.StatusId))) candidates.Add(p);
        }

        if (candidates.Count == 0) return;
        var target = candidates.FirstOrDefault(p => hpGain.TryGetValue(p.EntityId, out var g) && g.Delta == value && (DateTime.UtcNow - g.Time).TotalSeconds < 1.5)
                     ?? candidates.FirstOrDefault(p => p.EntityId == me.EntityId) ?? candidates[0];
        var mine = target.StatusList.Where(s => s.StatusId != 0 && s.SourceId == me.EntityId).ToList();
        var icon = 0u;
        var name = "";
        if (Config.FlyIcons && gameIcon != 0) icon = gameIcon;
        // L'effet de soin sur la durée qui tick ; à défaut (langue inconnue), le seul effet que tu as posé.
        var regen = mine.Where(s => IsRegen(s.StatusId)).ToList();
        var shown = regen.Count > 0 ? regen[0] : mine.Count == 1 ? mine[0] : default;
        if ((Config.FlyIcons || Config.FlyNames) && shown.StatusId != 0 && Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().TryGetRow(shown.StatusId, out var status))
        {
            if (Config.FlyIcons) icon = ActionIcon(status.Name.ExtractText()) is var own && own != 0 ? own : gameIcon != 0 ? gameIcon : status.Icon;
            if (Config.FlyNames) name = status.Name.ExtractText();
        }
        if (value < Config.FlyMinHeal) { handled = Config.FlyHideGame; return; }
        // Déjà dessiné d'après la ligne d'ACT : pas de second chiffre.
        if (SeenElsewhere(target.EntityId, (uint)value, false)) { handled = Config.FlyHideGame; return; }

        numbers.Add(new Number
        {
            TargetId = target.EntityId,
            Position = target.Position,
            Text = (Config.FlyHealPlus ? "+" : "") + Format((uint)value, false, false),
            Name = name,
            Icon = icon,
            Crit = crit,
            Heal = true,
            Value = value,
            Pending = true,
            Created = DateTime.UtcNow,
            Start = DateTime.UtcNow,
        });
        if (numbers.Count > 60) numbers.RemoveAt(0);
        if (Config.FlyHideGame) handled = true;
    }

    // Texte flottant du jeu : caché s'il correspond à un coup qu'on vient de dessiner (même valeur, moins de 3 s).
    private void OnGameFlyText(ref FlyTextKind kind, ref int val1, ref int val2, ref SeString text1, ref SeString text2,
        ref uint color, ref uint icon, ref uint damageTypeIcon, ref float yOffset, ref bool handled)
    {
        if (!Config.FlyEnabled) return;
        // Textes du jeu restants, masqués à la demande (attention : aussi ceux qui s'affichent sur toi).
        // « Invulnérable » / « Raté » dessinés par nous : celui du jeu (même texte, moins de 3 s) est caché.
        var missName = kind is FlyTextKind.Invulnerable ? "Invulnérable" : kind is FlyTextKind.Miss or FlyTextKind.NamedMiss ? "Raté" : "";
        if (missName.Length > 0)
            lock (sync)
            {
                replacedTexts.RemoveAll(r => (DateTime.UtcNow - r.Time).TotalSeconds > 3);
                var found = replacedTexts.FindIndex(r => r.Text == missName);
                if (found >= 0)
                {
                    replacedTexts.RemoveAt(found);
                    handled = true;
                    return;
                }
            }

        // Gain de PM (Rêve lucide…) : selon le cas le jeu l'annonce comme un autre type de texte, on le reconnaît à l'unité.
        if (Config.FlyHideGameResource && System.Text.RegularExpressions.Regex.IsMatch(text1.TextValue + " " + text2.TextValue, @"\b(PM|MP)\b"))
        {
            handled = true;
            return;
        }

        if (Config.FlyHideGameDots && kind is FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotDh or FlyTextKind.AutoAttackOrDotCritDh
            && !Replaced(val1))
        {
            handled = true;
            return;
        }

        if (Config.FlyHideGameStatus && kind is FlyTextKind.Buff or FlyTextKind.Debuff or FlyTextKind.BuffFading or FlyTextKind.DebuffFading
            or FlyTextKind.DebuffNoEffect or FlyTextKind.DebuffResisted or FlyTextKind.DebuffInvulnerable)
        {
            handled = true;
            return;
        }

        if (Config.FlyHideGameExp && kind is FlyTextKind.Exp or FlyTextKind.IslandExp or FlyTextKind.PhantomExp)
        {
            handled = true;
            return;
        }

        // Dégâts subis, quel que soit leur type : un texte de dégât du jeu (icône de type de dégâts) que nous n'avons pas dessiné.
        // Les mentions « Blocage », « Parade »… sont cachées avec lui, aussi.
        if (Config.FlyHideGameTaken)
        {
            var words = (text1.TextValue + " " + text2.TextValue).ToLowerInvariant();
            var blocked = words.Contains("blocage") || words.Contains("parade") || words.Contains("block") || words.Contains("parry");
            var damageText = damageTypeIcon != 0 && val1 > 0 && kind is not (FlyTextKind.Healing or FlyTextKind.HealingCrit);
            // Les dégâts subis ont une couleur propre dans le jeu (rouge sombre, 0x8A0000 en RVB) : repère le plus fiable.
            var redText = kind is (FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotDh or FlyTextKind.AutoAttackOrDotCritDh
                or FlyTextKind.Damage or FlyTextKind.DamageCrit or FlyTextKind.DamageDh or FlyTextKind.DamageCritDh) && (color & 0xFFFFFF) == 0x00008A;
            if (blocked || redText || (damageText && !Replaced(val1) && (!HasMyDotOnEnemy() || LostHpRecently(val1))))
            {
                handled = true;
                return;
            }
        }

        if (Config.FlyHideGameResource && kind is FlyTextKind.MpRegen)
        {
            handled = true;
            return;
        }

        if (Config.FlyHideGameMiss && kind is FlyTextKind.Miss or FlyTextKind.NamedMiss or FlyTextKind.Dodge or FlyTextKind.NamedDodge
            or FlyTextKind.FullyResisted or FlyTextKind.HasNoEffect or FlyTextKind.Resist or FlyTextKind.Reflect or FlyTextKind.Reflected or FlyTextKind.Interrupted)
        {
            handled = true;
            return;
        }

        if (kind is not (FlyTextKind.Damage or FlyTextKind.DamageCrit or FlyTextKind.DamageDh or FlyTextKind.DamageCritDh
            or FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotDh or FlyTextKind.AutoAttackOrDotCritDh
            or FlyTextKind.Healing or FlyTextKind.HealingCrit)) return;
        lock (sync)
        {
            var value = val1;

            // Coups à cacher (remplacés par les nôtres, ou retirés) : la liste ne contient que ceux-là.
            replaced.RemoveAll(r => (DateTime.UtcNow - r.Time).TotalSeconds > 3);
            var index = replaced.FindIndex(r => r.Value == value);
            if (index < 0)
            {
                if (kind is FlyTextKind.Healing or FlyTextKind.HealingCrit)
                {
                    HotFromGame(value, kind == FlyTextKind.HealingCrit, icon, ref handled);
                    // Ni un soin que nous avons dessiné ni un de tes HoT : c'est un soin reçu d'un autre joueur.
                    if (!handled && Config.FlyHideGameHealsTaken) handled = true;
                }
                // Dégât que nous n'avons pas dessiné : il est subi (tes propres coups sont tous dans la liste).
                else if (Config.FlyHideGameTaken && kind is FlyTextKind.Damage or FlyTextKind.DamageCrit or FlyTextKind.DamageDh or FlyTextKind.DamageCritDh)
                    handled = true;
                // Coups d'un ennemi (ou DoT) sans icône : subis. Gardés tant qu'un de tes DoT est sur un ennemi, car le jeu ne dit pas à qui est le texte.
                else if (Config.FlyHideGameTaken && kind is FlyTextKind.AutoAttackOrDot or FlyTextKind.AutoAttackOrDotCrit or FlyTextKind.AutoAttackOrDotDh or FlyTextKind.AutoAttackOrDotCritDh
                         && (!Config.FlyTicks || !HasMyDotOnEnemy() || LostHpRecently(value)))
                    handled = true;

                return;
            }

            replaced.RemoveAt(index);
            handled = true;
        }
    }


    // Le chiffre apparaît : il prend une colonne libre sur cet ennemi (0, +1, -1, +2, -2…) pour ne pas en chevaucher un autre.
    private void Show(Number number)
    {
        var life = Math.Clamp(Config.FlyDuration, 3, 40) / 10f;
        var busy = numbers.Where(n => !n.Pending && n.TargetId == number.TargetId && (DateTime.UtcNow - n.Start).TotalSeconds < life * 0.6f)
            .Select(n => n.Lane).ToHashSet();
        var lane = 0;
        for (var k = 1; busy.Contains(lane) && k < 12; k++) lane = k % 2 == 1 ? (k + 1) / 2 : -(k / 2);
        number.Lane = lane;
        // Petit décalage au hasard dans une zone limitée (ovale, plus large que haute) : pas toujours au même endroit.
        var angle = random.NextDouble() * Math.PI * 2;
        var radius = Math.Sqrt(random.NextDouble());
        number.Offset = number.Heal ? Vector2.Zero : new Vector2((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius * 0.5));
        number.Pending = false;
        number.Start = DateTime.UtcNow;
    }

    public void Draw()
    {
        if (!Config.FlyEnabled) return;
        WatchShields();
        List<Number> shown;
        lock (sync)
        {
            var life = Math.Clamp(Config.FlyDuration, 3, 40) / 10f;
            // Un soin qui pose aussi un bouclier : le pourcentage suit le chiffre du soin au lieu d'apparaître à part.
            foreach (var shield in numbers.Where(n => n.Shield).ToList())
            {
                var heal = numbers.Where(n => n.Heal && !n.Shield && n.TargetId == shield.TargetId && n.ShieldText.Length == 0
                                              && Math.Abs((n.Created - shield.Created).TotalSeconds) < 2)
                    .OrderBy(n => Math.Abs((n.Created - shield.Created).TotalSeconds)).FirstOrDefault();
                if (heal == null) continue;
                heal.ShieldText = shield.Text;
                numbers.Remove(shield);
            }

            // Le jeu n'a rien affiché (texte caché, hors écran…) : le chiffre apparaît quand même après un court délai.
            // Texte du jeu mis en attente et jamais confirmé par une ligne d'ACT (soin d'un autre) : dessiné quand même.
            foreach (var wait in held.Where(h => (DateTime.UtcNow - h.Time).TotalSeconds >= 0.8).ToList())
            {
                held.Remove(wait);
                ReleaseHeld(wait);
            }

            var delay = Math.Clamp(Config.FlyDelay, 0, 20) / 10.0;
            foreach (var n in numbers.Where(n => n.Pending && (DateTime.UtcNow - n.Created).TotalSeconds >= delay).ToList()) Show(n);
            numbers.RemoveAll(n => !n.Pending && (DateTime.UtcNow - n.Start).TotalSeconds > life);
            shown = numbers.Where(n => !n.Pending).ToList();
        }

        if (shown.Count == 0 && !(Config.FlyPreview && plugin.Settings.IsOpen)) return;
        var scale = ImGuiHelpers.GlobalScale;
        var draw = ImGui.GetBackgroundDrawList();
        var size = Math.Clamp(Config.FlyDamageSize > 0 ? Config.FlyDamageSize : Config.FlySize, 10, 80) * scale;
        var healSize = Math.Clamp(Config.FlyHealSize > 0 ? Config.FlyHealSize : Config.FlySize, 10, 80) * scale;
        var critFactor = Math.Clamp(Config.FlyCritSize, 100, 250) / 100f;
        var critSize = size * critFactor;
        var healCritSize = healSize * critFactor;
        var duration = Math.Clamp(Config.FlyDuration, 3, 40) / 10f;

        // Police chargée à la plus grande taille (critiques) : les autres chiffres sont réduits, donc restent nets.
        using var font = fonts.Push(Config.FlyFont.Length > 0 ? Config.FlyFont : Fonts.Expressway, GameFontFamily.Axis, MathF.Max(critSize, healCritSize), Config.ExpresswayPath);

        // Aperçu : quelques chiffres au-dessus de ta cible (ou de toi) tant que les réglages sont ouverts.
        if (Config.FlyPreview && plugin.Settings.IsOpen)
        {
            var anchor = Plugin.Targets.Target ?? Plugin.Objects.LocalPlayer;
            if (anchor != null && Plugin.GameGui.WorldToScreen(anchor.Position + new Vector3(0, Config.FlyHeight / 10f, 0), out var at))
            {
                at += new Vector2(Config.FlyOffsetX * scale, Config.FlyOffsetY * scale);
                var t = (float)(DateTime.UtcNow.TimeOfDay.TotalSeconds % 2.0) / 2f;
                DrawNumber(draw, at + new Vector2(-90 * scale, 0), Format(12_345, false, false), 0, false, false, t, size, critSize);
                DrawNumber(draw, at, Format(48_210, true, false), 0, true, false, (t + 0.33f) % 1, size, critSize, Config.FlyNames ? "Compétence" : "");
                DrawNumber(draw, at + new Vector2(90 * scale, 0), Format(31_400, false, true), 0, false, true, (t + 0.66f) % 1, size, critSize);
                DrawNumber(draw, at + new Vector2(0, 45 * scale), "+" + Format(9_800, false, false), 0, false, false, (t + 0.5f) % 1, healSize, healCritSize, heal: true);
            }
        }

        foreach (var n in shown)
        {
            // L'ennemi bouge : on suit sa position tant qu'il existe.
            var target = Plugin.Objects.SearchByEntityId(n.TargetId);
            if (target != null) n.Position = target.Position;
            if (n.Position == Vector3.Zero) continue;
            if (!Plugin.GameGui.WorldToScreen(n.Position + new Vector3(0, Config.FlyHeight / 10f, 0), out var at)) continue;
            var progress = (float)((DateTime.UtcNow - n.Start).TotalSeconds / duration);
            DrawNumber(draw, at + new Vector2(Config.FlyOffsetX * scale, Config.FlyOffsetY * scale) + new Vector2(n.Lane * Config.FlyLaneGap * scale, 0) + n.Offset * Config.FlyRandom * scale, n.Text, n.Icon, n.Crit, n.Direct, progress, n.Heal || n.Shield ? healSize : size, n.Heal || n.Shield ? healCritSize : critSize, n.Name, n.Heal, n.Shield, n.ShieldText);
        }
    }

    // Un chiffre : il monte, grossit un instant au départ (critique), puis s'efface. Nom de la compétence à droite (option).
    private void DrawNumber(ImDrawListPtr draw, Vector2 at, string text, uint icon, bool crit, bool direct, float progress, float size, float critSize, string name = "", bool heal = false, bool shield = false, string shieldText = "")
    {
        var scale = ImGuiHelpers.GlobalScale;
        progress = Math.Clamp(progress, 0, 1);
        var color = shield ? Config.FlyShieldColor : heal ? Config.FlyHealColor : crit && direct ? Config.FlyCritDirectColor : crit ? Config.FlyCritColor : direct ? Config.FlyDirectColor : Config.FlyColor;
        var alpha = progress < 0.65f ? 1f : 1f - (progress - 0.65f) / 0.35f;
        var pop = crit ? 1f + 0.35f * MathF.Max(0, 1 - progress / 0.12f) : 1f;
        var height = (crit ? critSize : size) * pop;
        var font = ImGui.GetFont();
        var textSize = ImGui.CalcTextSize(text) * (height / ImGui.GetFontSize());
        var rise = Config.FlyRise * scale * EaseOut(progress);
        var pos = new Vector2(at.X - textSize.X / 2, at.Y - textSize.Y / 2 - rise);

        void Write(string value, Vector2 where, float px, Vector4 col)
        {
            if (Config.FlyOutline)
            {
                var w = Math.Clamp(Config.FlyOutlineWidth, 1, 4) * MathF.Max(1, MathF.Round(scale));
                var edge = ImGui.GetColorU32(Config.FlyOutlineColor with { W = Config.FlyOutlineColor.W * alpha });
                for (var dx = -w; dx <= w; dx++)
                for (var dy = -w; dy <= w; dy++)
                    if (dx != 0 || dy != 0) draw.AddText(font, px, where + new Vector2(dx, dy), edge, value);
            }

            draw.AddText(font, px, where, ImGui.GetColorU32(col with { W = col.W * alpha }), value);
        }

        if (icon != 0 && icon <= 1_000_000 && Plugin.Textures.TryGetFromGameIcon(new GameIconLookup(icon), out var iconTexture))
        {
            var side = height * 0.9f;
            var iconAt = new Vector2(pos.X - side - 4 * scale, pos.Y + (textSize.Y - side) / 2);
            draw.AddImage(iconTexture.GetWrapOrEmpty().Handle, iconAt, iconAt + new Vector2(side),
                Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, alpha)));
        }

        Write(text, pos, height, color);
        if (name.Length > 0)
        {
            var small = size * 0.6f;
            var nameSize = ImGui.CalcTextSize(name) * (small / ImGui.GetFontSize());
            Write(name, new Vector2(pos.X + textSize.X + 5 * scale, pos.Y + textSize.Y - nameSize.Y - textSize.Y * 0.08f), small, Config.FlyNameColor);
        }

        if (shieldText.Length > 0)
        {
            var after = pos.X + textSize.X + 6 * scale;
            if (name.Length > 0) after += ImGui.CalcTextSize(name).X * (size * 0.6f / ImGui.GetFontSize()) + 6 * scale;
            Write(shieldText, new Vector2(after, pos.Y), height, Config.FlyShieldColor);
        }
    }

    private static float EaseOut(float t) => 1 - (1 - t) * (1 - t);
}
