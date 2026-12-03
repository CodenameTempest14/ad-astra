using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using AdAstra.Application.Execution;
using AdAstra.Application.Settings;
using AdAstra.Execution.Languages;
using AdAstra.Execution.Running;
using AdAstra.Execution.Toolchains;

// Phase 3 closing stress test (phase-only rule in documentation/phases/phase-03-execution-engine.md; s31).
// 100 simulated students start together; each sends 5 requests one after the other (500 ExecuteAsync calls), mixing the
// five languages and nine kinds of program in fixed, seeded proportions. Every result is checked against what that
// program must give, and every request carries a unique token on stdin, so output that reaches the wrong student shows.
// Modes:  (default) the load run   --catalogue  every case once, one at a time (the no-load baseline)
//         --inject-fault  swaps two students' output before checking: the run must then report cross-talk (proves it can fail)
// Options: --students N --requests M --seed S --report <path> --limit N (runs inside the engine at once; default = cores, 0 = no limit)

var catalogue = args.Contains("--catalogue");
var injectFault = args.Contains("--inject-fault");
int Arg(string name, int fallback) => int.TryParse(args.SkipWhile(a => a != name).Skip(1).FirstOrDefault(), out var v) ? v : fallback;
var students = Arg("--students", 100);
var perStudent = Arg("--requests", 5);
var seed = Arg("--seed", 31);
var started = DateTime.Now;
var reportPath = args.SkipWhile(a => a != "--report").Skip(1).FirstOrDefault()
    ?? Path.Combine("documentation", "phase-reports", "phase-03-execution-engine", "stress",
        $"{started:yyyyMMdd-HHmmss}{(catalogue ? "-catalogue" : "")}{(injectFault ? "-fault" : "")}.md");
var runsRoot = Path.Combine(Path.GetTempPath(), "adastra-stress-" + Guid.NewGuid().ToString("N"));

var toolchains = new ToolchainService(new PathExecutableLocator(), new SystemProcessRunner(), new AppSettings());
ICodeExecutor executor = new LanguageExecutor(toolchains, new UntrustedProcessRunner(),
    [new CAdapter(), new CppAdapter(), new JavaAdapter(), new PythonAdapter(), new CSharpAdapter()], runsRoot);
// s32: the line in front of the engine (stress finding 1, option a). --limit 0 = no line (the s31 behaviour, for comparison).
var concurrency = Arg("--limit", ConcurrencyLimitedExecutor.DefaultLimit);
if (concurrency > 0) executor = new ConcurrencyLimitedExecutor(executor, concurrency);
var limits = ExecutionLimits.Default;   // the real defaults: 30 s compile, 5 s run, 1 MiB output, 512 MiB memory
void Log(string s) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {s}");

// ---- the catalogue: 5 languages x 9 kinds ---------------------------------------------------------------------------
string[] languages = ["c", "cpp", "java", "python", "csharp"];
const string X48 = "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";
static string Java(string body) => "public class Main {\n  public static void main(String[] args) throws Exception {\n" + body + "\n  }\n}\n";
var sources = new Dictionary<(string Lang, Kind Kind), string>
{
    [("c", Kind.Valid)] = "#include <stdio.h>\nint main(void){ char t[64]; if (scanf(\"%63s\", t) != 1) return 2; printf(\"ok %s\\n\", t); return 0; }\n",
    [("c", Kind.WrongOutput)] = "#include <stdio.h>\nint main(void){ char t[64]; if (scanf(\"%63s\", t) != 1) return 2; printf(\"no %s\\n\", t); return 0; }\n",
    [("c", Kind.CompileError)] = "#include <stdio.h>\nint main(void){ printf(\"x\\n\") return 0; }\n",
    [("c", Kind.RuntimeError)] = "#include <stdio.h>\nint main(void){ char t[64]; if (scanf(\"%63s\", t) != 1) return 2; printf(\"partial %s\\n\", t); fflush(stdout); volatile int *p = 0; return *p; }\n",
    [("c", Kind.InfiniteLoop)] = "int main(void){ for(;;){} }\n",
    [("c", Kind.OutputFlood)] = "#include <stdio.h>\nint main(void){ for(;;) puts(\"" + X48 + "\"); }\n",
    [("c", Kind.Cancel)] = "#include <windows.h>\nint main(void){ Sleep(600000); return 0; }\n",
    [("c", Kind.StackOverflow)] = "int f(int n){ volatile char b[512]; b[0] = (char)n; return f(n + 1) + b[0]; }\nint main(void){ return f(0); }\n",
    [("c", Kind.MemoryHog)] = "#include <stdlib.h>\nint main(void){ for(;;){ volatile char *p = malloc(1 << 20); if (!p) return 1; for (int i = 0; i < (1 << 20); i += 4096) p[i] = 1; } }\n",

    [("cpp", Kind.Valid)] = "#include <iostream>\n#include <string>\nint main(){ std::string t; if (!(std::cin >> t)) return 2; std::cout << \"ok \" << t << \"\\n\"; }\n",
    [("cpp", Kind.WrongOutput)] = "#include <iostream>\n#include <string>\nint main(){ std::string t; if (!(std::cin >> t)) return 2; std::cout << \"no \" << t << \"\\n\"; }\n",
    [("cpp", Kind.CompileError)] = "#include <iostream>\nint main(){ std::cout << \"x\" return 0; }\n",
    [("cpp", Kind.RuntimeError)] = "#include <iostream>\n#include <string>\n#include <stdexcept>\nint main(){ std::string t; if (!(std::cin >> t)) return 2; std::cout << \"partial \" << t << std::endl; throw std::runtime_error(\"boom\"); }\n",
    [("cpp", Kind.InfiniteLoop)] = "int main(){ for(;;){} }\n",
    [("cpp", Kind.OutputFlood)] = "#include <iostream>\nint main(){ for(;;) std::cout << \"" + X48 + "\\n\"; }\n",
    [("cpp", Kind.Cancel)] = "#include <windows.h>\nint main(){ Sleep(600000); }\n",
    [("cpp", Kind.StackOverflow)] = "int f(int n){ volatile char b[512]; b[0] = (char)n; return f(n + 1) + b[0]; }\nint main(){ return f(0); }\n",
    [("cpp", Kind.MemoryHog)] = "#include <vector>\nint main(){ std::vector<std::vector<char>> keep; for(;;) keep.emplace_back(1 << 20, 'x'); }\n",

    [("java", Kind.Valid)] = Java("var t = new java.util.Scanner(System.in).next(); System.out.println(\"ok \" + t);"),
    [("java", Kind.WrongOutput)] = Java("var t = new java.util.Scanner(System.in).next(); System.out.println(\"no \" + t);"),
    [("java", Kind.CompileError)] = Java("System.out.println(\"x\") int y = 1;"),
    [("java", Kind.RuntimeError)] = Java("var t = new java.util.Scanner(System.in).next(); System.out.println(\"partial \" + t); throw new RuntimeException(\"boom\");"),
    [("java", Kind.InfiniteLoop)] = Java("while (true) { }"),
    [("java", Kind.OutputFlood)] = Java("while (true) System.out.println(\"" + X48 + "\");"),
    [("java", Kind.Cancel)] = Java("Thread.sleep(600000);"),
    [("java", Kind.StackOverflow)] = "public class Main {\n  static int f(int n) { return f(n + 1) + 1; }\n  public static void main(String[] args) { System.out.println(f(0)); }\n}\n",
    [("java", Kind.MemoryHog)] = Java("var keep = new java.util.ArrayList<byte[]>(); while (true) keep.add(new byte[1 << 20]);"),

    [("python", Kind.Valid)] = "t = input().strip()\nprint('ok', t)\n",
    [("python", Kind.WrongOutput)] = "t = input().strip()\nprint('no', t)\n",
    [("python", Kind.CompileError)] = "if True print(1)\n",
    [("python", Kind.RuntimeError)] = "t = input().strip()\nprint('partial', t, flush=True)\nprint(1 / 0)\n",
    [("python", Kind.InfiniteLoop)] = "while True:\n    pass\n",
    [("python", Kind.OutputFlood)] = "while True:\n    print('x' * 1000)\n",
    [("python", Kind.Cancel)] = "import time\ntime.sleep(600)\n",
    // Default recursion limit: RecursionError. (With sys.setrecursionlimit(10**6), Python 3.13 kept recursing on the heap
    // until the 5 s run limit, i.e. TimedOut: correct for that program, seen in the first catalogue run, s31.)
    [("python", Kind.StackOverflow)] = "def f(n):\n    return f(n + 1) + 1\nf(0)\n",
    [("python", Kind.MemoryHog)] = "keep = []\nwhile True:\n    keep.append(bytearray(1 << 20))\n",

    [("csharp", Kind.Valid)] = "var t = Console.ReadLine()!.Trim(); Console.WriteLine(\"ok \" + t);",
    [("csharp", Kind.WrongOutput)] = "var t = Console.ReadLine()!.Trim(); Console.WriteLine(\"no \" + t);",
    [("csharp", Kind.CompileError)] = "Console.WriteLine(\"x\") int y = 1;",
    [("csharp", Kind.RuntimeError)] = "var t = Console.ReadLine()!.Trim(); Console.WriteLine(\"partial \" + t); throw new InvalidOperationException(\"boom\");",
    [("csharp", Kind.InfiniteLoop)] = "while (true) { }",
    [("csharp", Kind.OutputFlood)] = "while (true) Console.WriteLine(\"" + X48 + "\");",
    [("csharp", Kind.Cancel)] = "System.Threading.Thread.Sleep(600000);",
    [("csharp", Kind.StackOverflow)] = "static int F(int n) => F(n + 1) + 1;\nConsole.WriteLine(F(0));\n",
    [("csharp", Kind.MemoryHog)] = "var keep = new List<byte[]>(); while (true) keep.Add(new byte[1 << 20]);",
};

ExecutionOutcome Expected(Kind k) => k switch
{
    Kind.Valid or Kind.WrongOutput => ExecutionOutcome.Success,
    Kind.CompileError => ExecutionOutcome.CompileError,
    Kind.InfiniteLoop => ExecutionOutcome.TimedOut,
    Kind.OutputFlood => ExecutionOutcome.OutputLimitExceeded,
    Kind.Cancel => ExecutionOutcome.Cancelled,
    _ => ExecutionOutcome.RuntimeError,   // runtime error, stack overflow, memory hog
};

// ---- the work list ----------------------------------------------------------------------------------------------------
// Fixed proportions (per 100 requests): valid 30, wrong output 12, compile error 10, runtime error 10, loop 8, flood 8,
// cancel 8, stack overflow 7, memory hog 7. Languages spread evenly. Shuffled with the seed, so a run can be repeated.
var work = new List<Request>();
if (catalogue)
{
    foreach (var lang in languages)
        foreach (var kind in Enum.GetValues<Kind>())
            work.Add(new Request(0, work.Count, lang, kind, Token()));
}
else
{
    var total = students * perStudent;
    (Kind Kind, int Per100)[] mix = [(Kind.Valid, 30), (Kind.WrongOutput, 12), (Kind.CompileError, 10), (Kind.RuntimeError, 10),
        (Kind.InfiniteLoop, 8), (Kind.OutputFlood, 8), (Kind.Cancel, 8), (Kind.StackOverflow, 7), (Kind.MemoryHog, 7)];
    var kinds = mix.SelectMany(m => Enumerable.Repeat(m.Kind, (int)Math.Round(total * m.Per100 / 100.0))).ToList();
    while (kinds.Count < total) kinds.Add(Kind.Valid);
    kinds = kinds.Take(total).ToList();
    var rng = new Random(seed);
    var pairs = kinds.Select((k, i) => (Lang: languages[i % languages.Length], Kind: k)).OrderBy(_ => rng.Next()).ToList();
    for (var i = 0; i < total; i++) work.Add(new Request(i / perStudent, i % perStudent, pairs[i].Lang, pairs[i].Kind, Token()));
}
static string Token() => "T" + Guid.NewGuid().ToString("N")[..8];

// ---- watchers: process counts, WER, own memory/handles, thread pool, heartbeat lag ------------------------------------
string[] watched = ["main", "java", "javac", "python", "python3", "dotnet", "gcc", "g++", "cc1", "cc1plus", "as", "ld", "collect2"];
Dictionary<string, HashSet<int>> Snapshot() => watched.ToDictionary(n => n, n => Process.GetProcessesByName(n).Select(p => p.Id).ToHashSet());
var before = Snapshot();
string[] werFolders =
[
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER", "ReportArchive"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "WER", "ReportQueue"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportArchive"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportQueue"),
];
List<string> NewWer() => werFolders.SelectMany(f =>
{
    try { return Directory.Exists(f) ? Directory.GetDirectories(f).Where(d => Directory.GetCreationTime(d) >= started).Select(Path.GetFileName).OfType<string>() : []; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ["(could not read " + f + ")"]; }
}).ToList();

var me = Process.GetCurrentProcess();
var samples = new ConcurrentQueue<Sample>();
var watching = new CancellationTokenSource();
var maxLagMs = 0.0;
var watcher = Task.Run(async () =>
{
    var sw = Stopwatch.StartNew();
    while (!watching.IsCancellationRequested)
    {
        var t0 = sw.Elapsed;
        try { await Task.Delay(250, watching.Token); } catch (OperationCanceledException) { break; }
        var lag = (sw.Elapsed - t0).TotalMilliseconds - 250;
        if (lag > maxLagMs) maxLagMs = lag;
        me.Refresh();
        ThreadPool.GetAvailableThreads(out _, out _);
        samples.Enqueue(new Sample(sw.Elapsed.TotalSeconds, me.PrivateMemorySize64, me.HandleCount, me.Threads.Count, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount, lag));
    }
});
me.Refresh();
var start = new Sample(0, me.PrivateMemorySize64, me.HandleCount, me.Threads.Count, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount, 0);

// ---- warm-up: toolchain detection (cached by the executor) -------------------------------------------------------------
Log($"machine: {Environment.ProcessorCount} logical cores, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024 * 1024.0):F1} GiB RAM, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
var detected = await toolchains.DetectAllAsync();
foreach (var t in detected) Log($"toolchain {t.Language}: {(t.Found ? t.Path : "MISSING")}");
Log($"{(catalogue ? "catalogue" : "load")} run: {work.Count} requests, {(catalogue ? 1 : students)} student(s), seed {seed}{(injectFault ? ", FAULT INJECTED" : "")}, concurrency limit {(concurrency > 0 ? concurrency : "none")}");

// ---- run --------------------------------------------------------------------------------------------------------------
var hardCap = TimeSpan.FromSeconds(180);    // a request that has not returned by then is a hang
var results = new ConcurrentBag<Outcome>();
var gate = new TaskCompletionSource();
var clock = Stopwatch.StartNew();
var done = 0;

async Task<Outcome> Execute(Request q)
{
    using var cancel = new CancellationTokenSource();
    if (q.Kind == Kind.Cancel) cancel.CancelAfter(TimeSpan.FromSeconds(3));
    var t0 = clock.Elapsed;
    var task = executor.ExecuteAsync(new ExecutionRequest(q.Lang, sources[(q.Lang, q.Kind)], q.Token + "\n", limits), cancel.Token);
    ExecutionResult? r = null; string? crash = null; var hang = false;
    try { r = await task.WaitAsync(hardCap); }
    catch (TimeoutException) { hang = true; }
    catch (Exception ex) { crash = ex.GetType().Name + ": " + ex.Message; }
    var o = new Outcome(q, r, t0, clock.Elapsed, hang, crash);
    var n = Interlocked.Increment(ref done);
    if (n % 25 == 0 || n == work.Count) Log($"  {n}/{work.Count} done");
    return o;
}

if (catalogue)
{
    foreach (var q in work) results.Add(await Execute(q));
}
else
{
    var studentTasks = work.GroupBy(q => q.Student).Select(async g =>
    {
        await gate.Task;
        foreach (var q in g.OrderBy(q => q.Index)) results.Add(await Execute(q));
    }).ToList();
    gate.SetResult();   // 100 students start together
    await Task.WhenAll(studentTasks);
}
var wall = clock.Elapsed;
Log($"all requests returned after {wall.TotalSeconds:F1} s; settling 5 s before checking for leftovers");
await Task.Delay(5000);
watching.Cancel();
await watcher;
me.Refresh();
var end = new Sample(wall.TotalSeconds, me.PrivateMemorySize64, me.HandleCount, me.Threads.Count, ThreadPool.ThreadCount, ThreadPool.PendingWorkItemCount, 0);

// ---- checks -------------------------------------------------------------------------------------------------------------
var all = results.OrderBy(o => o.Q.Student).ThenBy(o => o.Q.Index).ToList();
if (injectFault)
{
    // Proves the checks can fail: give two students each other's output, as a cross-talk bug would.
    var pair = all.Where(o => o.Q.Kind == Kind.Valid && o.Result is not null).Take(2).ToList();
    if (pair.Count == 2)
    {
        var (a, b) = (pair[0], pair[1]);
        all[all.IndexOf(a)] = a with { Result = a.Result! with { StdOut = b.Result!.StdOut } };
        all[all.IndexOf(b)] = b with { Result = b.Result! with { StdOut = a.Result!.StdOut } };
        Log($"fault injected: swapped the output of requests {a.Q.Id} and {b.Q.Id}");
    }
}

var tokenPattern = new Regex(@"T[0-9a-f]{8}\b", RegexOptions.CultureInvariant);
var problems = new List<(Outcome O, string Category, string Detail)>();
foreach (var o in all)
{
    var q = o.Q;
    if (o.Hang) { problems.Add((o, "hang", $"did not return within {hardCap.TotalSeconds:F0} s")); continue; }
    if (o.Crash is not null) { problems.Add((o, "exception", o.Crash)); continue; }
    var r = o.Result!;
    var expected = Expected(q.Kind);
    var foreign = tokenPattern.Matches(r.StdOut + "\n" + r.StdErr + "\n" + r.CompileOutput).Select(m => m.Value).Where(t => t != q.Token).Distinct().ToList();
    if (foreign.Count > 0) problems.Add((o, "cross-talk", $"output contains another student's token(s): {string.Join(", ", foreign)}"));
    if (r.Outcome != expected)
    {
        var category = r.Outcome switch
        {
            ExecutionOutcome.InternalError => "application error (InternalError)",
            ExecutionOutcome.TimedOut => "timeout not caused by the program (load?)",
            _ => "wrong outcome",
        };
        problems.Add((o, category, $"expected {expected}, got {r.Outcome}{(r.InternalMessage is { } m ? ": " + m : "")} (compile {r.CompileDuration.TotalSeconds:F1} s, run {r.RunDuration.TotalSeconds:F1} s){Snippet(r)}"));
        continue;
    }
    if (q.Kind is Kind.Valid or Kind.WrongOutput)
    {
        var verdict = ScoreCalculator.Verdict(r, $"ok {q.Token}\n", ComparisonPolicy.Exact);
        var want = q.Kind == Kind.Valid ? TestVerdict.Passed : TestVerdict.Failed;
        var exact = q.Kind == Kind.Valid ? $"ok {q.Token}\n" : $"no {q.Token}\n";
        if (verdict != want || r.StdOut != exact)
            problems.Add((o, "wrong result", $"verdict {verdict} (want {want}); stdout {Show(r.StdOut)} (want {Show(exact)})"));
    }
    if (q.Kind == Kind.RuntimeError && r.StdOut != $"partial {q.Token}\n")
        problems.Add((o, "wrong result", $"partial output {Show(r.StdOut)} (want {Show($"partial {q.Token}\n")})"));
}
static string Show(string s) => "\"" + (s.Length > 60 ? s[..60] + "…" : s).Replace("\n", "\\n") + "\"";
static string Snippet(ExecutionResult r)
{
    var text = (r.StdErr.Length > 0 ? r.StdErr : r.CompileOutput).Trim();
    return text.Length == 0 ? "" : " | " + (text.Length > 160 ? text[..160] + "…" : text).Replace("\n", " ⏎ ");
}

// Cancel speed: from the cancel (3 s after the request started) to the request returning.
var slowCancels = all.Where(o => o.Q.Kind == Kind.Cancel && o.Result is { Outcome: ExecutionOutcome.Cancelled } && (o.Ended - o.Began).TotalSeconds - 3 > 5).ToList();
foreach (var o in slowCancels) problems.Add((o, "slow cancel", $"returned {(o.Ended - o.Began).TotalSeconds - 3:F1} s after the cancel"));

var after = Snapshot();
var leftovers = watched.SelectMany(n => after[n].Except(before[n]).Select(id =>
{
    try { using var p = Process.GetProcessById(id); return p.StartTime >= started ? $"{n}.exe pid {id} (started {p.StartTime:HH:mm:ss})" : null; }
    catch (ArgumentException) { return null; }   // ended meanwhile
    catch (InvalidOperationException) { return null; }
    catch (System.ComponentModel.Win32Exception) { return $"{n}.exe pid {id} (start time not readable)"; }
})).OfType<string>().ToList();
var leftoverFolders = Directory.Exists(runsRoot) ? Directory.GetDirectories(runsRoot).Select(Path.GetFileName).OfType<string>().ToList() : [];
var wer = NewWer();
var uiFallbacks = UntrustedProcessRunner.UiLimitFallbacks;
var pipeFallbacks = typeof(UntrustedProcessRunner).GetProperty("Fallbacks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null);

// ---- report -----------------------------------------------------------------------------------------------------------
var sb = new StringBuilder();
sb.AppendLine($"# Phase 3 stress test — {(catalogue ? "catalogue (no load)" : "load run")}{(injectFault ? " — FAULT INJECTED" : "")} — {started:yyyy-MM-dd HH:mm:ss}");
sb.AppendLine();
sb.AppendLine("Generated by `tools/stress-test` (s31, `--limit` s32). Raw output; read the s31/s32 stress-test reports for the interpretation.");
sb.AppendLine();
sb.AppendLine($"- **Machine:** {Environment.ProcessorCount} logical cores, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024 * 1024.0):F1} GiB RAM, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}, .NET {Environment.Version}. One PC; no network (a lab-PC/network test is Phase 6).");
sb.AppendLine($"- **Run:** {work.Count} requests, {(catalogue ? "one at a time" : $"{students} students × {perStudent} requests, all students started together, each student's requests one after the other")}; seed {seed}; limits {limits.CompileTimeout.TotalSeconds:F0} s compile, {limits.RunTimeout.TotalSeconds:F0} s run, {limits.MaxOutputBytes / 1024} KiB output, {limits.MaxMemoryBytes / (1024 * 1024)} MiB memory; cancel requests cancel after 3 s; concurrency limit {(concurrency > 0 ? $"{concurrency} runs at once (times below include the wait in line)" : "none")}.");
sb.AppendLine($"- **Wall time:** {wall.TotalSeconds:F1} s. **Problems:** {problems.Count} (on {problems.Select(p => p.O.Q.Id).Distinct().Count()} requests).");
sb.AppendLine($"- **Toolchains:** {string.Join("; ", detected.Select(t => $"{t.Language} {(t.Found ? t.Version : "MISSING")}"))}");
sb.AppendLine();
sb.AppendLine("## Per language and kind");
sb.AppendLine();
sb.AppendLine("| Language | Kind | Requests | As expected | Outcomes seen | Median s | p95 s | Max s |");
sb.AppendLine("|---|---|---|---|---|---|---|---|");
var bad = problems.Select(p => p.O.Q.Id).ToHashSet();
foreach (var g in all.GroupBy(o => (o.Q.Lang, o.Q.Kind)).OrderBy(g => Array.IndexOf(languages, g.Key.Lang)).ThenBy(g => g.Key.Kind))
{
    var secs = g.Select(o => (o.Ended - o.Began).TotalSeconds).OrderBy(x => x).ToArray();
    var seen = string.Join(", ", g.GroupBy(o => o.Hang ? "hang" : o.Crash is not null ? "exception" : o.Result!.Outcome.ToString()).Select(x => $"{x.Key} {x.Count()}"));
    sb.AppendLine($"| {g.Key.Lang} | {g.Key.Kind} | {secs.Length} | {g.Count(o => !bad.Contains(o.Q.Id))} | {seen} | {Pct(secs, 0.5):F1} | {Pct(secs, 0.95):F1} | {secs[^1]:F1} |");
}
static double Pct(double[] sorted, double q) => sorted[Math.Clamp((int)Math.Ceiling(q * sorted.Length) - 1, 0, sorted.Length - 1)];
var allSecs = all.Select(o => (o.Ended - o.Began).TotalSeconds).OrderBy(x => x).ToArray();
sb.AppendLine();
sb.AppendLine($"**All requests:** median {Pct(allSecs, 0.5):F1} s, p95 {Pct(allSecs, 0.95):F1} s, slowest {allSecs[^1]:F1} s.");
sb.AppendLine();
sb.AppendLine("## Problems");
sb.AppendLine();
if (problems.Count == 0) sb.AppendLine("None found by the checks.");
else
{
    foreach (var cat in problems.GroupBy(p => p.Category).OrderByDescending(g => g.Count()))
        sb.AppendLine($"- **{cat.Key}:** {cat.Count()}");
    sb.AppendLine();
    sb.AppendLine("| Request | Student | Language | Kind | Started at s | Took s | Category | Detail |");
    sb.AppendLine("|---|---|---|---|---|---|---|---|");
    foreach (var p in problems.OrderBy(p => p.O.Began))
        sb.AppendLine($"| {p.O.Q.Id} | {p.O.Q.Student} | {p.O.Q.Lang} | {p.O.Q.Kind} | {p.O.Began.TotalSeconds:F1} | {(p.O.Ended - p.O.Began).TotalSeconds:F1} | {p.Category} | {p.Detail.Replace("|", "\\|")} |");
}
sb.AppendLine();
sb.AppendLine("## Leftovers and health");
sb.AppendLine();
sb.AppendLine($"- **Leftover processes** (watched names, new since the start, alive 5 s after the last request): {(leftovers.Count == 0 ? "none" : string.Join("; ", leftovers))}");
sb.AppendLine($"- **Leftover run folders** under `{runsRoot}`: {(leftoverFolders.Count == 0 ? "none" : $"{leftoverFolders.Count}: {string.Join(", ", leftoverFolders.Take(10))}")}");
sb.AppendLine($"- **New Windows Error Reporting entries** (user + machine ReportArchive/ReportQueue, created since the start): {(wer.Count == 0 ? "none" : $"{wer.Count}: {string.Join(", ", wer.Take(10))}")}");
var peak = samples.IsEmpty ? start : new Sample(0, samples.Max(s => s.PrivateBytes), samples.Max(s => s.Handles), samples.Max(s => s.Threads), samples.Max(s => s.PoolThreads), samples.Max(s => s.PoolPending), maxLagMs);
sb.AppendLine($"- **This process:** private memory {Mb(start.PrivateBytes)} → peak {Mb(peak.PrivateBytes)} → end {Mb(end.PrivateBytes)} MiB; handles {start.Handles} → peak {peak.Handles} → end {end.Handles}; OS threads {start.Threads} → peak {peak.Threads} → end {end.Threads}.");
sb.AppendLine($"- **Thread pool:** threads {start.PoolThreads} → peak {peak.PoolThreads} → end {end.PoolThreads}; most queued work items {peak.PoolPending}; a 250 ms timer fired up to **{maxLagMs:F0} ms late** (starvation signal).");
sb.AppendLine($"- **Runner fallbacks:** pipe fallbacks {pipeFallbacks ?? "?"}, UI-limit fallbacks {uiFallbacks}.");
sb.AppendLine($"- **InternalError (application errors):** {all.Count(o => o.Result?.Outcome == ExecutionOutcome.InternalError)}.");
static string Mb(long b) => (b / (1024.0 * 1024)).ToString("F0");

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
File.WriteAllText(reportPath, sb.ToString());
Console.WriteLine();
Console.WriteLine(sb.ToString());
Log($"report written: {reportPath}");
if (Directory.Exists(runsRoot)) try { Directory.Delete(runsRoot, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log($"could not delete {runsRoot}: {ex.Message}"); }
return problems.Count == 0 ? 0 : 1;

enum Kind { Valid, WrongOutput, CompileError, RuntimeError, InfiniteLoop, OutputFlood, Cancel, StackOverflow, MemoryHog }
record Request(int Student, int Index, string Lang, Kind Kind, string Token) { public string Id => $"s{Student:D3}-{Index}"; }
record Outcome(Request Q, ExecutionResult? Result, TimeSpan Began, TimeSpan Ended, bool Hang, string? Crash);
record Sample(double At, long PrivateBytes, int Handles, int Threads, int PoolThreads, long PoolPending, double LagMs);
