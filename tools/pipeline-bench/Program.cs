using System.Diagnostics;
using System.Text.Json;
using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;

// Benchmark of the shared pipeline (LanguageExecutor) with real Python and GCC. Writes results.json for run.mjs/report.mjs.
// Sections: 1 baseline (raw runner vs pipeline), 2 sequential per scenario, 3 concurrency sweeps, 4 mixed stress with
// outcome verification, 5 large input/output, 6 leak soak. Every run is checked against its expected outcome.

var quick = args.Contains("--quick");
var mixedOnly = args.Contains("--mixed-only");          // experiment mode: only the 64-way mixed stress
var minThreads = int.TryParse(args.SkipWhile(a => a != "--min-threads").Skip(1).FirstOrDefault(), out var mt) ? mt : 0;
if (minThreads > 0) ThreadPool.SetMinThreads(minThreads, minThreads);   // experiment: pre-grow the thread pool
var pre = !mixedOnly;
var outPath = args.SkipWhile(a => a != "--out").Skip(1).FirstOrDefault() ?? Path.Combine("tools", "pipeline-bench", "out", "results.json");
var runsRoot = Path.Combine(Path.GetTempPath(), "adastra-bench-" + Guid.NewGuid().ToString("N"));

var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
var runner = new UntrustedProcessRunner();
var executor = new LanguageExecutor(toolchains, runner, [new PythonAdapter(), new CAdapter()], runsRoot);
var status = await toolchains.DetectAllAsync();
string Tool(string id) => status.First(s => s.Language == id) is { Found: true, Path: { } p } ? p : throw new InvalidOperationException($"{id} toolchain missing");
var pythonPath = Tool("python");

var baseLimits = new ExecutionLimits(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5), 1024 * 1024, 512L * 1024 * 1024);
var loopLimits = baseLimits with { RunTimeout = TimeSpan.FromSeconds(1) };

// ---- the catalogue of requests -------------------------------------------------------------------------------------
Case Py(string name, string code, ExecutionOutcome expect, string stdin = "", ExecutionLimits? limits = null, int? cancelMs = null)
    => new(name, "python", code, stdin, limits ?? baseLimits, expect, cancelMs);
Case C(string name, string code, ExecutionOutcome expect, string stdin = "")
    => new(name, "c", code, stdin, baseLimits, expect, null);

var pyHello = Py("py_hello", "print('hello')", ExecutionOutcome.Success);
var pyStdin = Py("py_stdin", "n = int(input())\nprint(sum(range(n)))\n", ExecutionOutcome.Success, "100000\n");
var pyCompute = Py("py_compute", "print(sum(i * i for i in range(2_000_000)))\n", ExecutionOutcome.Success);
var pyRuntime = Py("py_runtime_error", "print(1 / 0)\n", ExecutionOutcome.RuntimeError);
var pySyntax = Py("py_syntax_error", "if True print(1)\n", ExecutionOutcome.CompileError);
var pyLoop = Py("py_infinite_loop_1s", "while True:\n    pass\n", ExecutionOutcome.TimedOut, limits: loopLimits);
var pyFlood = Py("py_output_flood", "while True:\n    print('x' * 1000)\n", ExecutionOutcome.OutputLimitExceeded);
var pyCancel = Py("py_cancel_300ms", "import time\ntime.sleep(30)\n", ExecutionOutcome.Cancelled, limits: baseLimits with { RunTimeout = TimeSpan.FromSeconds(60) }, cancelMs: 300);
var cHello = C("c_hello", "#include <stdio.h>\nint main(void){ puts(\"hello\"); return 0; }\n", ExecutionOutcome.Success);
var cError = C("c_compile_error", "int main(void){ return 0 }\n", ExecutionOutcome.CompileError);

var scenarios = new List<ScenarioResult>();
var machine = new
{
    os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
    cores = Environment.ProcessorCount,
    dotnet = Environment.Version.ToString(),
    python = pythonPath,
    gcc = Tool("c"),
    quick,
    started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
};

async Task<Sample> Once(Case c)
{
    using var cts = c.CancelMs is { } ms ? new CancellationTokenSource(ms) : new CancellationTokenSource();
    var sw = Stopwatch.StartNew();
    var r = await executor.ExecuteAsync(new ExecutionRequest(c.Language, c.Source, c.Stdin, c.Limits), cts.Token);
    sw.Stop();
    var wall = sw.Elapsed.TotalMilliseconds;
    return new Sample(c.Name, r.Outcome.ToString(), wall, r.CompileDuration.TotalMilliseconds, r.RunDuration.TotalMilliseconds, r.Outcome == c.Expect,
        r.Outcome == ExecutionOutcome.InternalError ? r.InternalMessage : null);
}

ScenarioResult Summarise(string section, string name, string language, int concurrency, List<Sample> samples, double totalWallMs)
{
    var walls = samples.Select(s => s.WallMs).OrderBy(x => x).ToArray();
    double P(double q) => walls[Math.Clamp((int)Math.Ceiling(q * walls.Length) - 1, 0, walls.Length - 1)];
    var overhead = samples.Select(s => Math.Max(0, s.WallMs - s.CompileMs - s.RunMs)).ToArray();
    return new ScenarioResult(
        section, name, language, concurrency, samples.Count, totalWallMs, samples.Count / (totalWallMs / 1000.0),
        new Stats(walls[0], walls.Average(), P(0.5), P(0.95), P(0.99), walls[^1]),
        samples.Average(s => s.CompileMs), samples.Average(s => s.RunMs), overhead.Average(),
        samples.GroupBy(s => s.Outcome).ToDictionary(g => g.Key, g => g.Count()),
        samples.Count(s => !s.AsExpected),
        samples.Select(s => s.Error).FirstOrDefault(e => e is not null));
}

async Task<ScenarioResult> Sequential(string section, Case c, int runs)
{
    var samples = new List<Sample>();
    var sw = Stopwatch.StartNew();
    for (var i = 0; i < runs; i++) samples.Add(await Once(c));
    sw.Stop();
    return Summarise(section, c.Name, c.Language, 1, samples, sw.Elapsed.TotalMilliseconds);
}

async Task<(List<Sample> Samples, double TotalMs)> Concurrent(IReadOnlyList<Case> work, int concurrency)
{
    var samples = new List<Sample>(work.Count);
    var gate = new object();
    var sw = Stopwatch.StartNew();
    await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = concurrency }, async (c, _) =>
    {
        var s = await Once(c);
        lock (gate) samples.Add(s);
    });
    sw.Stop();
    return (samples, sw.Elapsed.TotalMilliseconds);
}

int PythonProcessCount() => Process.GetProcessesByName("python").Length + Process.GetProcessesByName("python3").Length;
int MainExeCount() => Process.GetProcessesByName("main").Length;
int FolderCount() => Directory.Exists(runsRoot) ? Directory.GetDirectories(runsRoot).Length : 0;
void Log(string s) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {s}");

// ---- warm-up (first run pays JIT + toolchain detection; reported separately) ----------------------------------------
Log("warm-up");
var cold = await Once(pyHello);
for (var i = 0; i < 3; i++) await Once(pyHello);
await Once(cHello);

// ---- experiment (s23): where does the C per-run overhead go? ---------------------------------------------------------
// Repeats the executor's steps by hand with a stopwatch on each: create folder, write source, compile, run the new exe
// twice, delete the folder. The delete is retried every 5 ms (the app retries every 100 ms) and the failed attempts are
// counted, to see whether a fresh main.exe stays locked for a while after it exits (e.g. an antivirus scan).
if (args.Contains("--overhead"))
{
    var n = 30;
    var rows = new List<double[]>();   // create, write, compileWall, compileProc, run1Wall, run1Proc, run2Wall, run2Proc, delete, deleteFails, copyWall, copyProc
    var gcc = Tool("c");
    for (var i = 0; i < n; i++)
    {
        var t = Stopwatch.StartNew();
        double Lap() { var ms = t.Elapsed.TotalMilliseconds; t.Restart(); return ms; }
        var folder = Path.Combine(runsRoot, "ovh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder); var create = Lap();
        File.WriteAllText(Path.Combine(folder, "main.c"), "#include <stdio.h>\nint main(void){ puts(\"hello\"); return 0; }\n"); var write = Lap();
        var b = await runner.RunAsync(new ProcessSpec(gcc, ["-std=c17", "-O1", "-o", "main.exe", "main.c", "-lm"], folder, "", TimeSpan.FromSeconds(30), 512L * 1024 * 1024, 1024 * 1024)); var compile = Lap();
        var exe = Path.Combine(folder, "main.exe");
        var r1 = await runner.RunAsync(new ProcessSpec(exe, [], folder, "", TimeSpan.FromSeconds(5), 512L * 1024 * 1024, 1024 * 1024)); var run1 = Lap();
        var r2 = await runner.RunAsync(new ProcessSpec(exe, [], folder, "", TimeSpan.FromSeconds(5), 512L * 1024 * 1024, 1024 * 1024)); var run2 = Lap();
        var copy = Path.Combine(folder, "copy.exe"); File.Copy(exe, copy); Lap();     // same bytes, new file
        var r3 = await runner.RunAsync(new ProcessSpec(copy, [], folder, "", TimeSpan.FromSeconds(5), 512L * 1024 * 1024, 1024 * 1024)); var run3 = Lap();
        var fails = 0;
        while (true)
        {
            try { Directory.Delete(folder, true); break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (++fails > 400) break; Thread.Sleep(5); }
        }
        var delete = Lap();
        if (b.ExitCode != 0 || r1.ExitCode != 0 || r2.ExitCode != 0) Log($"  run {i}: unexpected exit codes {b.ExitCode}/{r1.ExitCode}/{r2.ExitCode}");
        rows.Add([create, write, compile, b.Duration.TotalMilliseconds, run1, r1.Duration.TotalMilliseconds, run2, r2.Duration.TotalMilliseconds, delete, fails, run3, r3.Duration.TotalMilliseconds]);
    }
    string[] names = ["create folder", "write source", "compile (wall)", "compile (process)", "run #1 (wall)", "run #1 (process)", "run #2 (wall)", "run #2 (process)", "delete folder", "delete failures", "copy run (wall)", "copy run (process)"];
    Console.WriteLine($"\nC overhead experiment, {n} runs (ms; failures = count)\n{"step",-20}{"p50",10}{"mean",10}{"max",10}");
    for (var k = 0; k < names.Length; k++)
    {
        var v = rows.Select(r => r[k]).OrderBy(x => x).ToArray();
        Console.WriteLine($"{names[k],-20}{v[v.Length / 2],10:F1}{v.Average(),10:F1}{v[^1],10:F1}");
    }
    Console.WriteLine($"runs where the first delete failed: {rows.Count(r => r[9] > 0)} of {n}");
    if (Directory.Exists(runsRoot)) try { Directory.Delete(runsRoot, true); } catch { /* left for the OS temp cleanup */ }
    return 0;
}

var pythonBefore = PythonProcessCount();

// ---- 1 baseline: raw runner (1 process) vs pipeline (syntax check + run = 2 processes) --------------------------------
Log("1 baseline");
if (pre)
{
    var n = quick ? 20 : 60;
    var rawSamples = new List<Sample>();
    var sw = Stopwatch.StartNew();
    for (var i = 0; i < n; i++)
    {
        var folder = Path.Combine(Path.GetTempPath(), "adastra-bench-raw");
        Directory.CreateDirectory(folder);
        var t = Stopwatch.StartNew();
        var r = await runner.RunAsync(new ProcessSpec(pythonPath, ["-X", "utf8", "-I", "-B", "-c", "print('hello')"], folder, "", TimeSpan.FromSeconds(10), 512L * 1024 * 1024, 1024 * 1024));
        t.Stop();
        rawSamples.Add(new Sample("raw_runner_python_hello", r.End.ToString(), t.Elapsed.TotalMilliseconds, 0, r.Duration.TotalMilliseconds, r.End == ProcessEnd.Exited && r.ExitCode == 0, null));
    }
    sw.Stop();
    scenarios.Add(Summarise("baseline", "raw_runner_python_hello", "python", 1, rawSamples, sw.Elapsed.TotalMilliseconds));
    scenarios.Add(await Sequential("baseline", pyHello, n));
}

// ---- 2 sequential, one scenario at a time --------------------------------------------------------------------------
Log("2 sequential scenarios");
if (pre) foreach (var (c, n) in new (Case, int)[]
{
    (pyStdin, 30), (pyCompute, 15), (pyRuntime, 30), (pySyntax, 30), (pyLoop, 6), (pyFlood, 10), (pyCancel, 8),
    (cHello, 20), (cError, 20),
})
    scenarios.Add(await Sequential("sequential", c, quick ? Math.Max(3, n / 4) : n));

// ---- 3 concurrency sweeps ------------------------------------------------------------------------------------------
Log("3 concurrency sweep (python hello)");
if (pre) foreach (var level in new[] { 1, 2, 4, 8, 16, 32, 64, 128 })
{
    var runs = Math.Min(quick ? 96 : 256, Math.Max(32, level * 4));
    var (samples, total) = await Concurrent(Enumerable.Repeat(pyHello, runs).ToList(), level);
    scenarios.Add(Summarise("concurrency_python", $"py_hello x{level}", "python", level, samples, total));
    Log($"   python concurrency {level}: {runs} runs, {runs / (total / 1000.0):F1} runs/s");
}

Log("3 concurrency sweep (c hello, compile-heavy)");
if (pre) foreach (var level in new[] { 1, 2, 4, 8, 16, 32 })
{
    var runs = quick ? Math.Max(8, level * 2) : Math.Max(12, level * 3);
    var (samples, total) = await Concurrent(Enumerable.Repeat(cHello, runs).ToList(), level);
    scenarios.Add(Summarise("concurrency_c", $"c_hello x{level}", "c", level, samples, total));
    Log($"   c concurrency {level}: {runs} runs, {runs / (total / 1000.0):F1} runs/s");
}

// ---- 4 mixed stress: every outcome at once, 64 at a time, each result checked ----------------------------------------
Log("4 mixed stress");
List<Sample> mixedSamples;
{
    var rng = new Random(20261202);
    var palette = new[] { pyHello, pyHello, pyHello, pyStdin, pyCompute, pyRuntime, pySyntax, pyLoop, pyFlood, pyCancel, cHello, cError };
    var runs = quick ? 120 : 400;
    var work = Enumerable.Range(0, runs).Select(_ => palette[rng.Next(palette.Length)]).ToList();
    var (samples, total) = await Concurrent(work, 64);
    mixedSamples = samples;
    scenarios.Add(Summarise("mixed", $"mixed x64 ({runs} runs, 12 kinds)", "mixed", 64, samples, total));
    Log($"   mixed: {runs} runs in {total / 1000:F1}s, unexpected outcomes {samples.Count(s => !s.AsExpected)}");
}

// ---- 5 large input / output ----------------------------------------------------------------------------------------
Log("5 large I/O");
if (pre)
{
    var bigIn = new string('a', 1_000_000) + "\n";
    var echo = Py("py_stdin_1MB", "import sys\nd = sys.stdin.read()\nprint(len(d))\n", ExecutionOutcome.Success, bigIn);
    var bigOut = Py("py_stdout_900KB", "print('x' * 900_000)\n", ExecutionOutcome.Success);
    var n = quick ? 3 : 8;
    scenarios.Add(await Sequential("large_io", echo, n));
    scenarios.Add(await Sequential("large_io", bigOut, n));
}

// ---- 6 leak soak: sequential runs, host-process health sampled along the way -----------------------------------------
Log("6 soak");
var soak = new List<SoakPoint>();
if (pre)
{
    var total = quick ? 90 : 300;
    var step = quick ? 15 : 30;
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    SoakPoint Point(int n)
    {
        using var me = Process.GetCurrentProcess();
        return new SoakPoint(n, GC.GetTotalMemory(true) / 1048576.0, me.PrivateMemorySize64 / 1048576.0, me.HandleCount, me.Threads.Count);
    }
    soak.Add(Point(0));
    var times = new List<double>();
    for (var i = 1; i <= total; i++)
    {
        times.Add((await Once(pyHello)).WallMs);
        if (i % step == 0) soak.Add(Point(i));
    }
    scenarios.Add(Summarise("soak", $"py_hello soak ({total} runs)", "python", 1,
        times.Select(t => new Sample("py_hello", "Success", t, 0, 0, true, null)).ToList(), times.Sum()));
}

// ---- end-of-run hygiene --------------------------------------------------------------------------------------------
await Task.Delay(1500);
var hygiene = new Hygiene(FolderCount(), PythonProcessCount() - pythonBefore, MainExeCount(),
    scenarios.Sum(s => s.Unexpected), scenarios.Sum(s => s.Runs));
Log($"hygiene: leftover run folders {hygiene.LeftoverFolders}, extra python processes {hygiene.ExtraPython}, leftover main.exe {hygiene.LeftoverMainExe}, unexpected outcomes {hygiene.Unexpected}/{hygiene.TotalRuns}");

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
var json = JsonSerializer.Serialize(new
{
    machine = new { machine.os, machine.cores, machine.dotnet, machine.python, machine.gcc, machine.quick, machine.started, minThreads, mixedOnly },
    coldStartMs = cold.WallMs,
    scenarios,
    mixed = mixedSamples.Select(s => new { s.Scenario, s.Outcome, wallMs = Math.Round(s.WallMs, 1), s.AsExpected }),
    soak,
    hygiene,
}, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
File.WriteAllText(outPath, json);
Log($"wrote {outPath}");
if (Directory.Exists(runsRoot)) try { Directory.Delete(runsRoot, true); } catch { /* left for the OS temp cleanup */ }
return hygiene.Unexpected == 0 && hygiene.LeftoverFolders == 0 ? 0 : 1;

internal sealed record Case(string Name, string Language, string Source, string Stdin, ExecutionLimits Limits, ExecutionOutcome Expect, int? CancelMs);
internal sealed record Sample(string Scenario, string Outcome, double WallMs, double CompileMs, double RunMs, bool AsExpected, string? Error);
internal sealed record Stats(double Min, double Mean, double P50, double P95, double P99, double Max);
internal sealed record ScenarioResult(string Section, string Name, string Language, int Concurrency, int Runs, double TotalWallMs, double Throughput,
    Stats Wall, double MeanCompileMs, double MeanRunMs, double MeanOverheadMs, Dictionary<string, int> Outcomes, int Unexpected, string? FirstError);
internal sealed record SoakPoint(int Runs, double ManagedMB, double PrivateMB, int Handles, int Threads);
internal sealed record Hygiene(int LeftoverFolders, int ExtraPython, int LeftoverMainExe, int Unexpected, int TotalRuns);
