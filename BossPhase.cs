using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Lumina.Excel.Sheets;

namespace JolieAuras;

// Affrontement de boss en cours : tant qu'il dure, une interphase (tu sors de combat, le boss change de forme…) ne coupe pas le combat.
// Donjons et raids en alliance : de la fermeture à la réouverture de l'arène. Défis et raids à un seul boss : jusqu'à la victoire ou à l'échec.
public sealed class BossPhase : IDisposable
{
    // Messages du jeu : « L'arène sera fermée dans 15 secondes », « fermée », « rouverte ».
    private const uint Closing = 0x7DC, Closed = 0x7DD, Opened = 0x7DE;

    private readonly object sync = new();
    private int count;          // un numéro par affrontement
    private int open;           // 0 : aucun en cours
    private int fought;         // dernier affrontement où tu t'es battue
    private double openedAt;
    private bool calm = true;   // hors de combat au moins une fois depuis le début de l'affrontement
    private bool single;        // instance à un seul boss
    private uint territory;
    private double downAt = -10;

    public int Open { get { lock (sync) return open; } }
    public int Fought { get { lock (sync) return fought; } }

    // Le combat qui a eu lieu pendant cet affrontement continue-t-il ?
    public bool Continues(int fight) { lock (sync) return fight != 0 && fight == open; }

    public void Listen()
    {
        Plugin.Chat.LogMessage += OnMessage;
        Plugin.Duty.DutyWiped += OnWiped;
        Plugin.Duty.DutyCompleted += OnCompleted;
        MeterClient.Wiped += Failed;
    }

    public void Dispose()
    {
        Plugin.Chat.LogMessage -= OnMessage;
        Plugin.Duty.DutyWiped -= OnWiped;
        Plugin.Duty.DutyCompleted -= OnCompleted;
        MeterClient.Wiped -= Failed;
    }

    private void OnMessage(ILogMessage message) => Message(message.LogMessageId, Now);
    private void OnWiped(Dalamud.Game.DutyState.IDutyStateEventArgs args) => Failed();
    private void OnCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs args) => Won();

    private static double Now => Environment.TickCount64 / 1000.0;

    // À chaque image.
    public void Update()
    {
        uint zone = Plugin.ClientState.TerritoryType;
        if (zone != 0 && zone != territory) Enter(zone, SingleBoss(zone));
        Tick(Plugin.Condition[ConditionFlag.InCombat], Plugin.Condition[ConditionFlag.Unconscious], Plugin.Condition[ConditionFlag.BetweenAreas], Now);
    }

    // Défis, raids fatals, raids chaotiques, et raids à huit depuis Oméga (avant, des groupes de monstres précèdent souvent le boss).
    internal static bool SingleBoss(uint zone) =>
        Plugin.DataManager.GetExcelSheet<TerritoryType>().TryGetRow(zone, out var row) && row.ContentFinderCondition.ValueNullable is { RowId: not 0 } duty
        && (duty.ContentType.RowId is 4 or 28 or 37 or 39 || (duty.ContentType.RowId == 5 && !duty.AllianceRoulette && duty.ClassJobLevelRequired >= 70));

    internal void Enter(uint zone, bool one)
    {
        lock (sync)
        {
            (territory, single, open, fought) = (zone, one, 0, 0);
            if (one) Begin(0);
        }
    }

    internal void Tick(bool combat, bool down, bool loading, double now)
    {
        lock (sync)
        {
            if (down) downAt = now;
            // Mort puis retour au point de départ : l'essai est fini, même si l'arène n'est pas encore rouverte.
            if (loading && now - downAt < 3 && open != 0) { downAt = -10; if (single) Begin(now); else open = 0; }
            if (!combat) { calm = true; return; }
            // Trois secondes : un groupe de monstres qui finit de mourir à la fermeture de l'arène ne compte pas comme le boss.
            if (open != 0 && calm && now - openedAt >= 3) fought = open;
        }
    }

    internal void Message(uint id, double now)
    {
        lock (sync)
        {
            if (single) return;
            if (id is Closing or Closed) { if (open == 0) { Begin(now); calm = true; } }
            else if (id == Opened) open = 0;
        }
    }

    // Tout le groupe est à terre : le prochain essai est un autre combat.
    internal void Failed() { lock (sync) { if (single) Begin(Now); else open = 0; } }
    internal void Won() { lock (sync) open = 0; }

    private void Begin(double now) => (open, openedAt, calm) = (++count, now, false);
}
