// parents: @.frostline/graph/s-testing.xml
#load "flat.csx"
using Microtools;
using System.Reflection;
using System.Runtime.CompilerServices;

static class Performance
{
    const int Frames = 600;
    const int Warmup = 120;
    static readonly Assembly Product = typeof(MicrotoolsMapComponent).Assembly;

    public static async Task<Flat> Build()
    {
        var world = await Flat.Build(48);
        Find.CameraDriver.JumpToCurrentMapLoc(world.Center);
        Find.CameraDriver.SetRootSize(20);
        string[] defs = { "Steel", "WoodLog", "Gold", "Jade", "Cloth", "Silver",
                          "RawRice", "ComponentIndustrial", "MedicineHerbal", "Chocolate" };
        for (int i = 0; i < 1000; i++)
            RwhThings.Spawn(defs[i % defs.Length], new IntVec3(4 + i % 40, 0, 12 + i / 40));
        foreach (var system in world.Map.flecks.Systems) system.RemoveAllFlecks(_ => true);
        return world;
    }

    static MethodInfo[] Methods()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static;
        return Product.GetTypes()
            .Where(t => !t.ContainsGenericParameters && !t.IsDefined(typeof(CompilerGeneratedAttribute)))
            .SelectMany(t => t.GetMethods(flags))
            .Where(m => !m.IsSpecialName && !m.ContainsGenericParameters && !m.IsAbstract &&
                !m.IsDefined(typeof(CompilerGeneratedAttribute)) && m.GetMethodBody() != null)
            .ToArray();
    }

    static async Task<(int frames, double ms)> FrameTime()
    {
        await Rwh.WaitFrames(Warmup);
        int start = Time.frameCount;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await Rwh.WaitFrames(Frames);
        int elapsed = Time.frameCount - start;
        return (elapsed, timer.Elapsed.TotalMilliseconds / elapsed);
    }

    static void Report(string phase, DpaSnapshot sample)
    {
        if (sample.Mode != DpaMode.Update || sample.Cycles <= 0 || sample.Entries.Count == 0)
            throw new Exception($"Missing DPA sample for {phase}");
        foreach (var row in sample.Entries)
        {
            var method = row.Method;
            string name = $"{method.DeclaringType.FullName}.{method.Name}";
            string signature = string.Join(",", method.GetParameters().Select(p => p.ParameterType.Name));
            Console.WriteLine(FormattableString.Invariant($"DPA\t{phase}\t{sample.Cycles}\t{name}({signature})\t{row.TotalMs:R}\t{row.AverageMs:R}\t{row.MaxMs:R}\t{row.TotalCalls}\t{row.MaxCalls}"));
        }
    }

    public static async Task Measure(Func<Task> activate, Func<Task> deactivate, Func<int> count)
    {
        // Measure wall time before DPA rewrites the methods. Compare the same selected storage.
        var baseline = await FrameTime();
        await activate();
        var active = await FrameTime();
        int things = count();
        await deactivate();
        await Rwh.WaitFrames(Warmup);

        var targets = Methods();
        Rwh.DPA.Start(targets, DpaMode.Update);
        try
        {
            await Rwh.WaitFrames(Warmup);
            Rwh.DPA.Reset();
            await activate();
            await Rwh.WaitFrames(Warmup);
            var startup = Rwh.DPA.Snapshot();
            Rwh.DPA.Reset();
            await Rwh.WaitFrames(Frames);
            var steady = Rwh.DPA.Snapshot();
            if (steady.Cycles < Frames || !steady.Entries.Any(e =>
                e.Method.DeclaringType == typeof(MicrotoolsMapComponent) &&
                e.Method.Name == nameof(MicrotoolsMapComponent.MapComponentUpdate) &&
                e.TotalCalls == steady.Cycles))
                throw new Exception($"Incomplete DPA coverage across {steady.Cycles} frames");
            if (count() != things) throw new Exception("Workload changed during profiling");
            Rwh.DPA.Reset();
            await deactivate();
            await Rwh.WaitFrames(Warmup);
            var shutdown = Rwh.DPA.Snapshot();

            Report("activation", startup);
            Report("active", steady);
            Report("deactivation", shutdown);
            string mods = string.Join(",", LoadedModManager.RunningModsListForReading.Select(m => m.PackageId));
            string build = Product.GetCustomAttribute<AssemblyConfigurationAttribute>().Configuration;
            Console.WriteLine(FormattableString.Invariant($"PERF\t{things}\t{Frames}\t{Warmup}\t{targets.Length}\t{baseline.frames}\t{active.frames}\t{baseline.ms:R}\t{active.ms:R}\t{build}\t{mods}\t{Find.CameraDriver.RootSize}\t{Screen.width}x{Screen.height}"));
        }
        finally { await Rwh.DPA.Stop(); }
    }
}
