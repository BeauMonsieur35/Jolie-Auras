using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace JolieAuras;

// Le code d'un plugin est compilé la première fois qu'il sert : sans préparation, la première image bloque le jeu le temps de tout compiler.
// Ici, c'est fait dès le chargement, sur des fils à part et peu prioritaires ; l'affichage commence quand tout est prêt.
internal sealed class Warmup : IDisposable
{
    private const int Longest = 6000; // au-delà, on affiche quand même
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<Thread> threads = new();
    private readonly MethodBase[] methods;
    private int next = -1, left;
    private volatile bool stop;

    public bool Ready => Volatile.Read(ref left) == 0 || clock.ElapsedMilliseconds > Longest;
    public long Took { get; private set; } // millisecondes, une fois prêt

    public Warmup()
    {
        const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        methods = typeof(Warmup).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all)))
            .Where(m => !m.IsAbstract && !m.ContainsGenericParameters).ToArray();
        left = Math.Clamp(Environment.ProcessorCount / 4, 1, 4);
        for (var i = left; i > 0; i--)
        {
            var thread = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "JolieAuras : préparation" };
            threads.Add(thread);
            thread.Start();
        }
    }

    private void Work()
    {
        while (!stop && Interlocked.Increment(ref next) is var i && i < methods.Length)
        {
            try { RuntimeHelpers.PrepareMethod(methods[i].MethodHandle); }
            catch { } // sera compilée au moment de servir
        }

        if (Interlocked.Decrement(ref left) == 0) Took = clock.ElapsedMilliseconds;
    }

    // Rien ne doit tourner quand le plugin est déchargé.
    public void Dispose()
    {
        stop = true;
        foreach (var thread in threads) thread.Join(1000);
    }
}
