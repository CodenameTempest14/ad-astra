using AdAstra.Application;
using AdAstra.Application.Settings;
using AdAstra.Application.Theming;
using AdAstra.Infrastructure.Database;
using AdAstra.Infrastructure.Logging;
using AdAstra.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AdAstra.Desktop;

// Written as System.Windows.Application on purpose: inside the AdAstra.* namespaces the bare name
// "Application" means our own AdAstra.Application layer (MASTER-PLAN §8), not WPF's Application class.
public partial class App : System.Windows.Application
{
    /// <summary>The composition root: every service the app uses is registered here (dependency injection).</summary>
    public IServiceProvider Services { get; private set; } = null!;

    private Task? _hostStart;
    private AdAstra.Host.HostRuntime? _host;
    private System.Security.Cryptography.X509Certificates.X509Certificate2? _hostCertificate;

    /// <summary>
    /// P06-07: the host's certificate (made once, kept DPAPI-protected), then the HTTPS server and the grading worker as one
    /// <see cref="AdAstra.Host.HostRuntime"/>, listening on every address of this PC (the lab PCs reach it by the PC's address and
    /// the connection code). A busy port or an unreadable certificate is a problem for the teacher to read, not a crash.
    /// </summary>
    private async Task StartHostAsync(AppPaths paths, AppSettings settings, ILogger log)
    {
        var status = Services.GetRequiredService<AdAstra.Application.Network.HostStatus>();
        try
        {
            var found = new AdAstra.Infrastructure.Network.HostCertificateStore(paths.HostCertificateFile, Environment.MachineName, TimeProvider.System).LoadOrCreate();
            if (found.Certificate is null)
            {
                status.Problem = found.Problem;
                log.LogError("Classroom host not started: {Problem}", found.Problem);
                return;
            }
            _hostCertificate = found.Certificate;
            status.ConnectionCode = AdAstra.Application.Network.ConnectionCode.For(found.Certificate.RawData);
            if (found.Created) log.LogInformation("A new host certificate was made, so the connection code is new: lab PCs must type the new code.");

            var started = await AdAstra.Host.HostRuntime.StartAsync(found.Certificate, System.Net.IPAddress.Any, settings.HostPort,
                Services.GetRequiredService<AdAstra.Host.HostServices>(), Services.GetRequiredService<AdAstra.Application.Network.GradingWorker>().RunAsync,
                Services.GetRequiredService<ILogger<AdAstra.Host.HostRuntime>>(), TimeSpan.FromSeconds(10), CancellationToken.None);
            if (started.Runtime is null)
            {
                status.Problem = started.Problem;
                log.LogError("Classroom host not started: {Problem}", started.Problem);
                return;
            }
            _host = started.Runtime;
            status.Port = _host.Port;
            status.Running = true;
            log.LogInformation("Classroom host listening on port {Port}. If lab PCs cannot connect, allow the port in Windows Firewall (as administrator): {Command}",
                _host.Port, AdAstra.Application.Network.HostFirewall.AddRuleCommand(_host.Port));
        }
        catch (Exception ex)
        {
            status.Problem = "The classroom host could not start. See the log for details.";
            log.LogError(ex, "Classroom host not started");
        }
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        // P06-07: close the door and stop grading before anything else goes away (a run in flight is cut short; its row goes back to Queued).
        // Task.Run: this thread is the window's; the host's stop must not wait for it.
        try { Task.Run(async () => { if (_hostStart is not null) await _hostStart; if (_host is not null) await _host.DisposeAsync(); }).Wait(TimeSpan.FromSeconds(20)); }
        catch (Exception ex) { Services?.GetService<ILogger<App>>()?.LogWarning(ex, "The classroom host did not stop cleanly"); }
        _hostCertificate?.Dispose();
        // Services is still null when start-up stopped early (for example a bad --cdp-port): nothing to log or dispose then.
        Services?.GetService<ILogger<App>>()?.LogInformation("Ad Astra exiting with code {ExitCode}", e.ApplicationExitCode);
        (Services as IDisposable)?.Dispose();           // flushes the log file
        base.OnExit(e);
    }

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        VisualTestMode visualTest;
        try { visualTest = VisualTestMode.Parse(e.Args); }
        catch (ArgumentException ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "Ad Astra cannot start", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        if (visualTest.Enabled)
        {
            // Open WebView2's debug port on this PC only, for Playwright. Must be set before the first WebView2 is created.
            // Only the explicit --visual-test flag does this; a normal start never opens a port, keeps the GPU and the PC's scale.
            // What each argument is for: VisualTestMode.BrowserArguments.
            Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", visualTest.BrowserArguments);
        }

        var paths = AppPaths.ForCurrentUser();
        var settingsStore = new JsonSettingsStore(paths.SettingsFile);
        var settings = settingsStore.Load();            // never throws: a broken file gives defaults and a problem text

        var services = new ServiceCollection();
        services.AddSingleton(visualTest);
        services.AddSingleton(visualTest.CreateTimeProvider());   // D-030: all code reads time from here, never DateTime.Now
        services.AddSingleton(paths);
        services.AddSingleton<StartupState>();          // set when start-up fails; AppRoot then shows the error page
        services.AddSingleton<ISettingsStore>(settingsStore);
        services.AddSingleton(settings.Settings);
        services.AddSingleton<AdAstra.Application.Notifications.ToastService>();   // template `toast`: Show(...) from anywhere
        services.AddSingleton<ThemeService>();          // F-PLT-05: the selected theme, remembered in settings.json
        services.AddSingleton<AdAstra.Execution.Toolchains.IExecutableLocator, AdAstra.Execution.Toolchains.PathExecutableLocator>();
        services.AddSingleton<AdAstra.Execution.Toolchains.IProcessRunner, AdAstra.Execution.Toolchains.SystemProcessRunner>();
        services.AddSingleton<AdAstra.Application.Toolchains.IToolchainService, AdAstra.Execution.Toolchains.ToolchainService>();   // template `shared-toolchain-status`
        // The execution engine (P03), wired into the app in s69 for the reference-solution check. ONE LanguageExecutor (its
        // toolchain answer is detected once) behind ONE ConcurrencyLimitedExecutor: every caller on this PC shares the same
        // line, so the limit means something (D-036). Nothing may build its own executor; ask for ICodeExecutor.
        services.AddSingleton<AdAstra.Execution.Running.IUntrustedProcessRunner, AdAstra.Execution.Running.UntrustedProcessRunner>();
        services.AddSingleton(sp => new AdAstra.Execution.Languages.LanguageExecutor(
            sp.GetRequiredService<AdAstra.Application.Toolchains.IToolchainService>(),
            sp.GetRequiredService<AdAstra.Execution.Running.IUntrustedProcessRunner>(),
            [new AdAstra.Execution.Languages.CAdapter(), new AdAstra.Execution.Languages.CppAdapter(), new AdAstra.Execution.Languages.JavaAdapter(),
             new AdAstra.Execution.Languages.PythonAdapter(), new AdAstra.Execution.Languages.CSharpAdapter()],
            paths.RunsFolder));
        services.AddSingleton<AdAstra.Application.Execution.ICodeExecutor>(sp => new AdAstra.Application.Execution.ConcurrencyLimitedExecutor(
            sp.GetRequiredService<AdAstra.Execution.Languages.LanguageExecutor>(), AdAstra.Application.Execution.ConcurrencyLimitedExecutor.DefaultLimit));
        // P06-13 (D-048): only the teacher's PC (Host role) has a database, accounts, backups and the classroom host. A lab PC
        // (Student role) registers none of them, so nothing in its process can open SQLite (app-smoke --lab-pc checks the running process).
        if (settings.Settings.Role == AppRole.Host) AddHostRoleServices(services, paths);
        else AddLabRoleServices(services, paths, settings.Settings);
        services.AddAdAstraLogging(paths.LogFolder);
        services.AddWpfBlazorWebView();                 // what the BlazorWebView control needs to run
        Services = services.BuildServiceProvider();

        var log = Services.GetRequiredService<ILogger<App>>();
        log.LogInformation("Ad Astra starting. Data folder: {DataFolder}", paths.DataFolder);
        if (visualTest.Enabled) log.LogInformation("Visual-test mode on: frozen clock {Moment}, debug port {Port}", VisualTestMode.FrozenMoment, visualTest.CdpPort);
        if (settings.Problem is not null) log.LogWarning("{Problem}", settings.Problem);
        SweepRunFolders(paths, log);

        if (settings.Settings.Role == AppRole.Student)
        {
            // P06-13: a lab PC opens no database, makes no backup and starts no host: it talks to the teacher's PC (D-048).
            log.LogInformation("Lab PC mode (Student role): no database on this PC");
            SweepDrafts(Services.GetRequiredService<AdAstra.LabClient.LabDraftStore>(), log);
        }
        else if (new DatabaseInitializer(paths.DatabaseFile, Services.GetRequiredService<ILogger<DatabaseInitializer>>()).Initialize() is { Success: false } database)
        {
            // The window still opens: AppRoot sees the StartupProblem and shows the error page (shared-error-page) instead of
            // the app, so the person reads what / why / what to do in the app's own look. Nothing is deleted or repaired.
            log.LogError("Start-up problem: {What} {Why}", database.Problem!.What, database.Problem.Why);
            Services.GetRequiredService<StartupState>().Problem = new StartupProblem(database.Problem, paths.LogFolder);
        }
        else if (!visualTest.Enabled)
        {
            // P04-F04: only on a database that opened, and never in visual-test mode (frozen clock; the passes need a fixed list).
            Services.GetRequiredService<AdAstra.Application.Backup.ScheduledBackupRunner>().Start();
            // P06-07: the classroom host starts with the teacher's app, only in Host role, only on a database that opened, and never
            // in visual-test mode (no port and no grading in the screenshot passes). It never stops the app: a problem is logged and kept in HostStatus.
            _hostStart = StartHostAsync(paths, settings.Settings, log);
        }
        if (!visualTest.Enabled) _ = DetectToolchainsAsync(Services.GetRequiredService<AdAstra.Execution.Languages.LanguageExecutor>(), log);

        new MainWindow(Services).Show();
    }

    /// <summary>A lab PC only (Student role, D-048): the connect screen and the encrypted drafts. Nothing here reads a database.</summary>
    private static void AddLabRoleServices(ServiceCollection services, AppPaths paths, AppSettings settings)
    {
        // P06-UI-01: the connect screen, over the pinned HTTPS client (D-046). A fresh view model per screen; nothing it holds is written.
        services.AddSingleton<AdAstra.Application.Network.IHostConnector, AdAstra.LabClient.LabHostConnector>();
        services.AddTransient(sp => new AdAstra.Application.Network.LabConnectViewModel(
            sp.GetRequiredService<AdAstra.Application.Network.IHostConnector>(), settings.HostPort));
        // P06-13: the only thing a lab PC keeps on disk: encrypted drafts under the data folder (SECURITY.md §13).
        services.AddSingleton(new AdAstra.LabClient.LabDraftStore(paths.DraftsFolder, TimeProvider.System));
        // P06-15: Run on the lab PC, through this PC's own shared engine (ICodeExecutor above) and no network.
        services.AddSingleton<AdAstra.Application.Network.VisibleTestRunner>();
    }

    /// <summary>A lab PC's start-up (P06-13): drafts past their deadline, leftover temporary files and unreadable files go. Never stops the app.</summary>
    private static void SweepDrafts(AdAstra.LabClient.LabDraftStore drafts, ILogger log)
    {
        try
        {
            var removed = drafts.Sweep();
            if (removed > 0) log.LogInformation("Removed {Count} expired or unreadable draft file(s) from {Folder}", removed, drafts.Folder);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            log.LogWarning(ex, "Could not sweep the drafts folder {Folder}", drafts.Folder);
        }
    }

    /// <summary>
    /// The teacher's PC only (Host role, D-008 / D-048): the database and every service that reads it, the account and admin
    /// pages' view models, backup and restore, and the classroom host's services. A lab PC registers none of these.
    /// </summary>
    private static void AddHostRoleServices(ServiceCollection services, AppPaths paths)
    {
        services.AddSingleton<AdAstra.Application.Data.IAppDbContextFactory>(new AppDbContextFactory(paths.DatabaseFile));   // P04-05: one short-lived context per service operation
        services.AddSingleton<AdAstra.Application.Accounts.IPasswordHasher, AdAstra.Infrastructure.Security.Pbkdf2PasswordHasher>();   // P04-02, D-037 (stateless)
        services.AddSingleton<AdAstra.Application.Accounts.ICurrentSession, AdAstra.Application.Accounts.CurrentSession>();   // P04-04 (the signed-in actor)
        services.AddSingleton<AdAstra.Application.Accounts.Guard>();                                                         // P04-04 (permission check + Refused audit row)
        services.AddSingleton<AdAstra.Application.Accounts.AccountAdministrationService>();                                  // P04-03a/04 (roles, deactivate)
        services.AddSingleton<AdAstra.Application.Academic.AcademicStructureService>();   // P04-F03, F-ADM-04 (stateless; one context per call)
        services.AddSingleton<AdAstra.Application.Academic.MyClassesService>();   // P04-F06, F-TCH-02 (read-only; a teacher sees only their own sections)
        services.AddSingleton<AdAstra.Application.Assessments.QuestionService>();   // P05-02, F-TCH-03/04 (stateless; one context per call)
        services.AddSingleton<AdAstra.Application.Assessments.TestCaseService>();   // P05-03, F-TCH-07 (stateless; one context per call)
        services.AddSingleton<AdAstra.Application.Assessments.AssessmentService>();   // P05-04, D-044 (stateless; one context per call)
        services.AddSingleton<AdAstra.Application.Assessments.ReferenceSolutionService>();   // P05-F04/F05, F-TCH-05/06 (runs through the shared ICodeExecutor)
        services.AddSingleton<AdAstra.Application.Dashboard.TeacherDashboardService>();   // P05-F01, F-TCH-01 (read-only; own classes and assessments only)
        services.AddTransient<AdAstra.Application.Dashboard.TeacherDashboardViewModel>();   // P05-UI-02 (one per visit to /, so the figures are read again)
        services.AddTransient<AdAstra.Application.Assessments.AssessmentListViewModel>();   // P05-UI-03 (one per visit to /assessments; filters and dialog start fresh)
        services.AddTransient<AdAstra.Application.Assessments.AssessmentEditorViewModel>();   // P05-UI-04 (one per visit to the editor; the form starts fresh)
        services.AddTransient<AdAstra.Application.Assessments.QuestionEditorViewModel>();   // P05-UI-05 (one per visit to the question editor)
        services.AddTransient<AdAstra.Application.Assessments.QuestionBankViewModel>();   // P05-UI-07 (one per visit to /question-bank; filters and dialog start fresh)
        services.AddTransient<AdAstra.Application.Assessments.AssessmentPreviewViewModel>();   // P05-UI-06 (one per visit to the preview)
        services.AddSingleton<AdAstra.Application.Import.IClassListFileReader, AdAstra.Infrastructure.Import.ClassListFileReader>();   // P04-F02, D-039 (.csv / .xlsx, stateless)
        services.AddSingleton<AdAstra.Application.Import.ClassListImportService>();   // P04-F02, F-ADM-03 (stateless; one context per call)
        services.AddSingleton<AdAstra.Application.Accounts.AuthenticationService>();   // P04-03 (stateless; one context per call)
        // The classroom host (P06, D-045): the student API and the grading worker run inside this process, on this PC's one database.
        services.AddSingleton<AdAstra.Application.Network.NetworkSessionService>();
        services.AddSingleton<AdAstra.Application.Network.MyAssessmentsService>();
        services.AddSingleton<AdAstra.Application.Network.AttemptService>();
        services.AddSingleton<AdAstra.Application.Network.IHiddenTestRunner, AdAstra.Application.Network.ExecutorHiddenTestRunner>();   // the ONE shared executor (D-036); low-privilege account = P09 (D-035)
        services.AddSingleton<AdAstra.Application.Network.GradingService>();
        services.AddSingleton(AdAstra.Application.Network.GradingWorkerOptions.Default);
        services.AddSingleton<AdAstra.Application.Network.GradingWorker>();
        services.AddSingleton<AdAstra.Application.Network.HostStatus>();
        services.AddSingleton<AdAstra.Application.Network.LabPcService>();   // P06 step 4 (F-ADM-15): the lab PCs known to the host
        services.AddSingleton<AdAstra.Application.Network.IHostAddresses, AdAstra.Infrastructure.Network.LocalHostAddresses>();   // P06-UI-03
        services.AddSingleton<AdAstra.Application.Network.IFirewallProbe, AdAstra.Infrastructure.Network.NetshFirewallProbe>();   // P06-UI-03 (reads the firewall rule, never changes it)
        services.AddSingleton<AdAstra.Application.Network.IConnectedLabPcs, AdAstra.Application.Network.ConnectedLabPcs>();   // P06-UI-03
        services.AddTransient<AdAstra.Application.Network.HostNetworkSettingsViewModel>();   // P06-UI-03 (one per visit to /settings; read again each time)
        services.AddSingleton<AdAstra.Host.HostServices>();
        services.AddTransient<AdAstra.Application.Accounts.LoginViewModel>();           // P04-UI-02 (one per visit to /login)
        services.AddTransient<AdAstra.Application.Accounts.FirstRunViewModel>();        // P04-UI-02b (one per visit to /first-run)
        services.AddTransient<AdAstra.Application.Accounts.ChangePasswordViewModel>();     // P04-UI-03 (one per shell layout; the typed passwords never outlive it)
        services.AddTransient<AdAstra.Application.Accounts.AccountManagementViewModel>();   // P04-UI-03 (one per visit to /accounts; a temporary password never outlives the visit)
        services.AddTransient<AdAstra.Application.Backup.BackupRestoreViewModel>();   // P04-UI-04 (one per visit to /backup)
        services.AddTransient<AdAstra.Application.Academic.AcademicStructureViewModel>();   // P04-UI-05 (one per visit to /academic)
        services.AddSingleton<AdAstra.Application.SystemSettings.SystemSettingsService>();   // P04-F05, F-ADM-12 (stateless; one context per call)
        services.AddTransient<AdAstra.Application.SystemSettings.SystemSettingsViewModel>();   // P04-UI-07 (one per visit to /settings)
        services.AddTransient<AdAstra.Application.Import.ClassImportViewModel>();   // P04-UI-06 (one per visit to /import; the one-time passwords never outlive the visit)
        services.AddSingleton<AdAstra.Application.IDatabaseInitializer>(sp => new DatabaseInitializer(paths.DatabaseFile, sp.GetRequiredService<ILogger<DatabaseInitializer>>()));   // P04-07 (restore re-runs the start-up path)
        services.AddSingleton<AdAstra.Application.Backup.IBackupService>(sp => new SqliteBackupService(                       // P04-06/07 backup + restore
            paths.DatabaseFile, paths.BackupFolder,
            sp.GetRequiredService<AdAstra.Application.Accounts.Guard>(), sp.GetRequiredService<AdAstra.Application.Data.IAppDbContextFactory>(),
            sp.GetRequiredService<AdAstra.Application.Accounts.ICurrentSession>(), sp.GetRequiredService<AdAstra.Application.IDatabaseInitializer>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<SqliteBackupService>>()));
        services.AddSingleton<AdAstra.Application.Backup.ScheduledBackupRunner>();   // P04-F04: daily backup while open, a missed one at start (disposed with the container at exit)
    }

    /// <summary>
    /// s21 carry (done s69): probe the five toolchains in the background at start-up, so the first run (a teacher's reference
    /// check) does not wait seconds for it. The window does not wait. Not in visual-test mode: the passes need no compilers,
    /// and starting gcc/java/dotnet there only slows them. Logs what was found; never stops start-up.
    /// </summary>
    private static async Task DetectToolchainsAsync(AdAstra.Execution.Languages.LanguageExecutor engine, ILogger log)
    {
        try
        {
            foreach (var t in await engine.DetectToolchainsAsync())
            {
                if (t.Found) log.LogInformation("Toolchain {Language}: {Version} at {Path}", t.DisplayName, t.Version, t.Path);
                else log.LogWarning("Toolchain {Language} not usable: {Why}", t.DisplayName, t.Problem?.Why);
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Toolchain detection at start-up failed; every run will answer with an internal error until Ad Astra is restarted");
        }
    }

    /// <summary>
    /// P03-02 cleanup policy, step 3: remove run folders a crash left behind. Folders younger than 10 minutes are kept (another
    /// Ad Astra window may be using them; a run lasts well under a minute). Uses the real clock, not the app's TimeProvider:
    /// folder dates on disk are real time, and visual-test mode freezes the app clock. Housekeeping only: never stops start-up.
    /// </summary>
    private static void SweepRunFolders(AppPaths paths, ILogger log)
    {
        try
        {
            var removed = AdAstra.Execution.Running.RunWorkspace.SweepLeftovers(paths.RunsFolder, TimeSpan.FromMinutes(10), TimeProvider.System);
            if (removed > 0) log.LogInformation("Removed {Count} leftover run folder(s) from {RunsFolder}", removed, paths.RunsFolder);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            log.LogWarning(ex, "Could not sweep leftover run folders in {RunsFolder}", paths.RunsFolder);
        }
    }
}
