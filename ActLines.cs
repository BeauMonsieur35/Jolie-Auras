using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using Newtonsoft.Json.Linq;

namespace JolieAuras;

// Tick de dégâts ou de soins sur la durée, tel qu'ACT le lit dans le journal de combat (ligne 24).
public readonly record struct ActTick(uint Target, uint Source, bool Heal, uint Amount, uint Status);

// Lignes du journal de combat reçues d'IINACT par son serveur WebSocket, comme le fait EmberOverlay.
// Elles sont rangées dans des files lues sur le fil principal (voir MeterClient.Update).
public sealed class ActLines : IDisposable
{
    // Adresse habituelle d'IINACT ; la vraie est donnée par IINACT lui-même (voir MeterClient.FindServer).
    public volatile string Address = "ws://127.0.0.1:10501/ws";
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentQueue<ActTick> queue = new();
    private readonly ConcurrentQueue<string[]> lines = new();

    private readonly ConcurrentQueue<string[]> enemies = new();
    // Qui les lit en ce moment. Personne : pas de connexion, et rien n'est gardé.
    private volatile bool wantLines, wantEnemies;

    // journal : le journal de combat. fights : la chronologie des boss et les combats à partager.
    public void Need(bool journal, bool fights)
    {
        if (wantLines && !journal) { lines.Clear(); queue.Clear(); }
        if (wantEnemies && !fights) enemies.Clear();
        (wantLines, wantEnemies) = (journal, fights);
    }

    public bool TryDequeueEnemy(out string[] line) => enemies.TryDequeue(out line!);

    // Identifiant de ton personnage, mis à jour par le fil principal.
    public volatile uint MyId;
    public volatile string Status = "Pas encore connecté";
    public volatile bool Connected;

    // Un serveur ouvert à tout le réseau (0.0.0.0, *) se joint par l'adresse de ce PC.
    public static string At(string? ip, int port, bool ssl)
    {
        var host = string.IsNullOrWhiteSpace(ip) || ip is "0.0.0.0" or "*" or "+" or "::" or "[::]" ? "127.0.0.1" : ip.Contains(':') && !ip.StartsWith('[') ? $"[{ip}]" : ip;
        return $"{(ssl ? "wss" : "ws")}://{host}:{(port is > 0 and < 65536 ? port : 10501)}/ws";
    }

    public ActLines()
    {
        Task.Run(() => Loop(stop.Token));
    }

    public bool TryDequeue(out ActTick tick) => queue.TryDequeue(out tick);

    // Lignes utiles au journal détaillé : 03 (combattant), 21 et 22 (compétences), 24 (ticks), 26 et 30 (effets posés et retirés), 37 et 38 (boucliers).
    public bool TryDequeueLine(out string[] line) => lines.TryDequeue(out line!);

    private async Task Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!wantLines && !wantEnemies)
            {
                Status = "Pas utilisées";
                try { await Task.Delay(500, token); }
                catch (OperationCanceledException) { return; }
                continue;
            }

            try
            {
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(new Uri(Address), token);
                var subscribe = Encoding.UTF8.GetBytes("{\"call\":\"subscribe\",\"events\":[\"LogLine\"]}");
                await socket.SendAsync(subscribe, WebSocketMessageType.Text, true, token);
                Status = "Connecté aux lignes d'ACT";
                Connected = true;
                var buffer = new byte[16384];
                var text = new StringBuilder();
                while (socket.State == WebSocketState.Open && !token.IsCancellationRequested && (wantLines || wantEnemies))
                {
                    text.Clear();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(buffer, token);
                        if (result.MessageType == WebSocketMessageType.Close) break;
                        text.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Close) break;
                    Read(text.ToString());
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                Status = "Lignes d'ACT indisponibles : " + e.GetType().Name;
            }

            Connected = false;
            try { await Task.Delay(5000, token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private static uint Hex(string text) => uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private void Read(string message)
    {
        try
        {
            if (!message.Contains("\"LogLine\"", StringComparison.Ordinal)) return;
            var data = JObject.Parse(message);
            if (data["type"]?.ToString() != "LogLine" || data["line"] is not JArray array || array.Count < 4) return;
            var type = array[0].ToString();
            // Chronologie des boss : ce que lancent les ennemis (20 à 22), et les messages du jeu (41 : fermeture d'une arène).
            if (wantEnemies && (type == "41" || (type is "20" or "21" or "22" && array[2].ToString().StartsWith('4'))))
            {
                enemies.Enqueue(array.Take(26).Select(t => t.ToString()).ToArray());
                while (enemies.Count > 500) enemies.TryDequeue(out _);
            }

            if (!wantLines || type is not ("03" or "21" or "22" or "24" or "25" or "26" or "30" or "37" or "38")) return;

            // Le journal détaillé lit toutes ces lignes (sur le fil principal).
            lines.Enqueue(array.Select(t => t.ToString()).ToArray());
            while (lines.Count > 20000) lines.TryDequeue(out _);

            // Ticks de tes effets : pour les chiffres flottants. 24 : 2 = cible, 4 = DoT ou HoT, 5 = effet, 6 = montant, 17 = source.
            if (type != "24" || array.Count < 19) return;
            var kind = array[4].ToString();
            if (kind is not ("DoT" or "HoT")) return;
            var me = MyId;
            var source = Hex(array[17].ToString());
            if (me == 0 || source != me) return;
            var amount = Hex(array[6].ToString());
            if (amount == 0) return;
            queue.Enqueue(new ActTick(Hex(array[2].ToString()), source, kind == "HoT", amount, Hex(array[5].ToString())));
            // Garde-fou : la file ne grossit pas si personne ne la lit (compteur désactivé).
            while (queue.Count > 200) queue.TryDequeue(out _);
        }
        catch { /* ligne illisible : ignorée */ }
    }

    public void Dispose()
    {
        stop.Cancel();
        stop.Dispose();
    }
}
