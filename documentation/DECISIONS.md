# DECISIONS

Durable technical decisions: what was chosen, the alternatives, and why. Append-only;
a reversed decision gets a new entry that references the old one.

## D-001 — UI rendering: WPF host + Blazor Hybrid (WebView2) — 2026-10-29
- **Decided by:** owner ("Yes, continue"), on the agent's recommendation.
- **Alternatives:** pure WPF XAML (simpler stack, but Playwright cannot drive it; FlaUI instead).
- **Why:** the owner's rule requires Playwright comparisons of every page; Playwright attaches
  to WebView2 over CDP (https://playwright.dev/docs/webview2). Online templates are HTML/CSS and
  translate directly to Razor. Monaco runs naturally in WebView2.
- **Costs accepted:** the owner learns Razor/HTML/CSS as well as C#; WebView2 runtime needed on
  Windows 10 (built into Windows 11); browser dev tools join the debugging path.

## D-002 — Playwright flavour: Playwright Test for Node, version 1.56.1 — 2026-10-29
- **Alternatives:** Playwright for .NET (one language, but no built-in screenshot comparison).
- **Why:** built-in `toHaveScreenshot` baselines and HTML report. Confined to `tests/ui-visual/`.

## D-003 — Design images in Git LFS; retention — 2026-10-29
- **Why:** 99 template images are already ~13 MB and captures will grow every phase.
- **Retention:** keep templates, baselines and phase-closing captures; prune intermediate session
  captures at phase close.

## D-004 — Template sources: open-licensed only — 2026-10-29
- **Chosen:** Tabler (MIT) as the primary design system; Judge0 IDE (MIT) for the coding workspace
  layout; Monaco (MIT) for the editor; shadcn/ui (MIT) as comparison candidates only.
- **Why Tabler:** plain HTML/CSS (adaptable into Razor, unlike React-based kits), a large set of
  dark-mode demo pages that cover almost every page in the inventory, and an MIT license.
- **Decided by:** the agent; the owner delegated template choice ("you don't need my approval").

## D-005 — Project naming: `AdAstra.*`, repo root `ad-astra/` — 2026-10-29
- **Why:** MASTER-PLAN §1.1 requires consistent product naming.

## D-006 — Template records are folder README.md files — 2026-10-29
- **Why:** owner rule "a README in every folder"; GitHub shows README.md automatically, so each
  template folder explains itself. Replaces the earlier `TEMPLATE.md` name.

## D-007 — Roles: the Administrator is a teacher with an extra admin role — 2026-10-29
- **Decided by:** owner (Q1: "Yes").
- **Meaning:** one account can hold Teacher + Administrator. The Admin Console is extra pages for
  that account, not a separate login. Students are a separate role. Permissions are checked in services.

## D-008 — Classroom network is in V1 (new Phase 6) — 2026-10-29
- **Decided by:** owner (Q2: "Yes"), on the agent's recommendation.
- **Context:** owner stated that the Teacher/Admin Console runs on the teacher's own PC and students use lab PCs.
- **Decision:** the teacher's PC runs the Ad Astra Host (the only database). Lab PCs run the Student app and
  connect over the classroom network (no internet). Visible tests run on lab PCs; **hidden tests run only on the host**.
  The USB package fallback stays (F-PLT-03).
- **Supersedes:** MASTER-PLAN §12 "future LAN" and the §17 rule "do not begin LAN before…" (amended).
- **Consequences:** a new Phase 6 (Classroom Network and Host Service); the old Phases 6/7/8 become 7/8/9;
  template phase numbers updated; CLASSROOM-SETUP.md describes this layout.

## D-009 — Multiple-choice questions are not in scope yet — 2026-10-29
- **Decided by:** owner (Q3: "Do not include yet, let's look at the progress first of the coding portion").
- **Meaning:** F-TCH-23 is deferred. Revisit after the coding workflow (Phase 7) is working. The data model should
  not block adding question types later, but no MC work is planned.

## D-010 — Exam integrity = record evidence and flag for review — 2026-10-29
- **Decided by:** owner (Q4: "Yes").
- **Meaning:** Ad Astra records integrity events and raises "review suggested" flags. It never claims to prevent
  cheating or labels a student as a cheater. Classroom supervision remains required.

## D-011 — Students run freely against visible tests — 2026-10-29
- **Decided by:** owner (P00-08), on the agent's recommendation.
- **Meaning:** unlimited **Run** on the lab PC against visible tests, plus a custom-input box. Hidden tests run only on the host at **Submit**; students see only pass/fail counts for them, never test data (D-008, MASTER-PLAN §9.4).
- **Note:** a run limit per question can be added later if trial-and-error guessing becomes a problem.

## D-012 — Scoring: partial credit by test weight — 2026-10-29
- **Decided by:** owner (P00-09).
- **Meaning:** score = weight of passed tests ÷ total weight × question points. A teacher may switch a question to all-or-nothing. Attempt penalties (F-TCH-11) are **not** part of this decision; they stay awaiting approval.

## D-013 — Timer expiry: auto-submit the saved code — 2026-10-29
- **Decided by:** owner (P00-10).
- **Meaning:** each student's timer starts from the host's recorded time. At zero, the latest autosaved code is submitted and the editor locks. The teacher can extend an individual student's time from the console (F-TCH-10, F-ADM-14 still awaiting approval).

## D-014 — Isolation: practical lab protection — 2026-10-29
- **Decided by:** owner (P00-12).
- **Meaning:** standard Windows student account, Job Objects (time, memory, output limits, kill process tree), a separate temp folder per run, no shell-string building. This stops accidents and casual abuse. It does **not** stop a determined attacker, and SECURITY.md must say so (MASTER-PLAN §10, never claim a sandbox without evidence). Stronger isolation can be re-evaluated in Phase 3 if the owner's threat model changes.

## D-015 — Screens and theme: dark only, 1366×768 and 1920×1080 — 2026-10-29
- **Decided by:** owner (P00-05). Every page is designed, built and Playwright-compared at these two sizes in the dark theme. Light theme is **not** planned (parking lot). The approved templates were captured at 1366×768; 1920×1080 captures are added per page when that page is built.

## D-016 — Retention: keep per term, archive on request — 2026-10-29
- **Decided by:** owner (P00-11). Submissions and source code are kept for the current school year/term; the administrator can archive or delete a finished term. Temporary run folders are deleted immediately after each run. Archive tooling is F-ADM-13 (awaiting approval); until then, "delete a term" is the minimum to build.

## D-017 — Exports: Excel (.xlsx) only — 2026-10-29 (SUPERSEDED by D-019)
- **Decided by:** owner (P00-13), who selected Excel and not CSV or PDF. Gradebook and assessment results export to .xlsx. CSV and PDF reports are **not** planned (propose again if needed). Importing class lists (F-ADM-03) is a separate feature, still awaiting approval.

## D-018 — Feature approvals, first batch — 2026-10-29
- **Decided by:** owner (P00-07d), on the agent's recommendation: approve version-1 features now, hold the rest until the coding portion is reviewed.
- **Approved (51 total):** Admin Console 13 (incl. Live Monitor and lab-PC panel), Teacher 18, Student 11, Integrity 5, Platform 4. Each is in a phase checklist under "Approved features to build".
- **Held (10), revisit after the coding portion:** F-ADM-05, 06, 13; F-TCH-12, 18, 21, 22, 24; F-STU-11; F-INT-05.
- **Declined / deferred (2):** F-TCH-23 multiple choice (D-009); F-PLT-05 light theme (D-015).
- **Scope note:** 51 features across phases 3–9 is a large plan. Each phase opening re-checks that its list is still realistic, and any feature can be moved or held with the owner's word.

## D-019 — Exports: both Excel (.xlsx) and CSV (.csv) — 2026-10-29
- **Decided by:** owner, after reviewing the session ("I decided to use both .xlsx and .csv"). **Supersedes D-017** (which recorded Excel only).
- **Meaning:** gradebook, assessment results and reports export to **.xlsx and .csv**. PDF reports are still **not** planned.
- **Design notes:** CSV is UTF-8 with a byte-order mark so Excel opens names with accents correctly; one header row; no formulas. Both formats come from the same result rows, so they cannot disagree (test: export both and compare the values).

## D-020 — Multiple themes; every theme must work with the templates — 2026-10-29
- **Decided by:** owner ("I plan to add multiple themes, make sure each theme works well with the templates"). **Supersedes the "dark only" part of D-015**; the two screen sizes (1366×768, 1920×1080) stand.
- **Starter set (the agent's proposal; owner may rename, remove or add):** `astra-dark` (default), `astra-light`, `high-contrast-dark`, `high-contrast-light`. The two high-contrast themes also deliver the accessibility option F-STU-12.
- **How themes are defined:** one file, `design/themes/themes.json`, holding Tabler CSS variables per theme. Rule that keeps every theme readable: **dark themes use bright fills with dark text; light themes use dark fills with white text**. UI uses **semantic colours only** (primary, secondary, success, warning, danger, info), never Tabler's demo palette (`btn-yellow`, `text-red`).
- **How "works with the templates" is proven:** `cd tests/ui-visual && npm run theme-check` applies each theme to 10 real Tabler pages, measures the WCAG AA contrast of every visible text element, and saves screenshots. Result 2026-10-29: **4 themes × 10 pages, 15,640 text checks, 0 semantic failures, 0 unchecked pages** (`design/themes/THEME_REPORT.md`). Screenshots were reviewed by eye; this caught weak card borders in the high-contrast themes, which the text check cannot see.
- **Known limits:** the check measures text contrast only. Non-text contrast (borders, focus rings, icons) is checked by eye for now; a checker for it is a Phase 1 item. The Judge0 and Monaco templates were captured in one theme; Monaco has built-in matching themes (`vs-dark`, `vs`, `hc-black`, `hc-light`, mapped in themes.json).
- **Cost control for UI-GATE:** a page is compared at **both screen sizes in the default theme**. At each phase close, a **theme sweep** runs every theme at 1366×768 with the contrast scanner. Baselines are kept for the default theme at both sizes and for the other themes at 1366×768.

## D-021 — Two-person collaboration: personal branches, own-branch pushes only — 2026-10-29
- **Decided by:** owner ("create two branches for me and my colleague, Shem Dumpor … you must only push to my branch name, since Shem will be pushing on his branch").
- **Branches:** `codenametempest14` (owner), `shem-dumpor` (Shem Dumpor), both created from the same commit. `main` is left at the first push (`65d6d83`) and changes only by a reviewed merge.
- **HARD RULE (SEC-13):** each person's Claude Code pushes only to their own branch, never to `main` or the other branch. (Amended by the owner 2026-12-16, s102: pushing to your OWN branch no longer needs a question first; the agent pushes after commits that leave build and tests green and says what it pushed. Merges to `main`, force-pushes and history rewrites still need the owner's yes.) Enforced by `.githooks/pre-push` (identity from `git config user.email`, mapping in `.githooks/branch-owners.txt`). The owner's machine additionally denies pushes to `shem-dumpor` and `main` in the untracked `.claude/settings.local.json`.
- **Note:** Shem Dumpor's GitHub username is not recorded here. The branch name is only a label; add him as a collaborator on GitHub so he can push (owner action in repository settings).
- **Open:** work split and merge reviewer are proposals in COLLABORATION.md (checklist P00-28).

## D-022 — Theme list approved; collaboration protocol agreed — 2026-10-29
- **Decided by:** owner ("Themes are approved", "Collaboration done").
- **Themes:** the four starter themes in `design/themes/themes.json` are the approved set (Ad Astra Dark default, Ad Astra Light, High Contrast Dark, High Contrast Light). New themes still need to pass `npm run theme-check`.
- **Collaboration:** the owner reports the protocol with Shem Dumpor is agreed. The agreed work split and merge reviewer are **not yet recorded**; the owner should add them to `documentation/guides/COLLABORATION.md` or tell the agent to.

## D-023 — Fonts: Inter (UI) and JetBrains Mono (code), bundled offline — 2026-10-30
- **Decided by:** owner ("Accept the Inter & JetBrains Mono").
- **Meaning:** both are SIL OFL 1.1 and ship inside the app (no CDN), so the offline classroom and Playwright screenshots render identically. Fallbacks: Segoe UI / Cascadia Mono / Consolas. Licence texts go into THIRD_PARTY_NOTICES.md and the installer. The files are downloaded in Phase 2; their licences are re-verified against the upstream repositories at that point.

## D-024 — Logo direction: concept D1 (B's A inside C's ring) — 2026-10-30
- **Decided by:** owner ("Lets get logo D.1, and send some enhancement").
- **Meaning:** the symbol is a bold A with a curved cyan crossbar (the orbital arc) inside a blue ring, with one white four-point star riding the ring, on a deep navy rounded square. Concepts A, B, C, D2, E1 and E2 are kept in `assets/branding/source/concepts/` for reference only.
- **Enhancements (approved by the owner 2026-10-30, "proceed to D1 enhanced"):** the ring opens around the star (true gap instead of a navy disc), a faint glow behind the A, heavier strokes, and a separate **small-size master** (16/24/32 px) with an even bolder A, crossbar and ring because fine detail disappears at tiny sizes.
- **Note:** the concepts are hand-authored SVG, not output of an image generator; the plan's generation prompt (§1.1) was used as the brief.
- **Amendment (owner, 2026-12-01 s03, "sharpen it so it is still clear after being 16px"):** 16 px now comes from a separate pixel-grid master `ad-astra-icon-16.svg` (every shape on whole pixels). At 16 px the four-point star became a "+", which made the icon read as "A+" (a grade). It is drawn as a 2x2 point in the ring's gap instead (variant C of three shown to the owner). The logo itself and the 32/48/256 px exports are unchanged.

## D-025 — Logging: ILogger<T> in code, Serilog as the output — 2026-12-01
- **Decided by:** owner approved the Phase 2 plan (s01); details are the agent's.
- **Decision:** code logs through `ILogger<T>` (Microsoft.Extensions.Logging). Serilog is only the sink: a rolling JSON file in `%LOCALAPPDATA%\AdAstra\logs`, 14 days kept. No student code or personal data in log messages.
- **Why:** Microsoft.Extensions.Logging has no file output; Serilog's file sink is mature and its JSON lines are easy to search in Phase 8 diagnostics.
- **Rejected:** a hand-written file logger (the spike's): no rolling, no structure.

## D-026 — Settings: Options pattern + JSON user file — 2026-12-01
- **Decision:** machine defaults in `appsettings.json`; per-user overrides in a JSON file under `%LOCALAPPDATA%\AdAstra\`, written atomically (temp file + rename).
- **Why:** standard .NET, easy to test, and it needs no database. Settings that locate the database must not live in the database.
- **Rejected:** settings in SQLite.
- **Note:** the theme choice is stored here per Windows user until accounts exist (Phase 4), then moves to the account row.

## D-027 — Database access: EF Core 10 + SQLite — 2026-12-01
- **Decision:** `Microsoft.EntityFrameworkCore.Sqlite` 10.0.x, migrations with `dotnet ef`, foreign keys on, WAL mode. The first migration holds only `SchemaInfo` and `AppEvent`; the real tables come in Phase 4.
- **Why:** migration history and transactions come with it, the owner can read the C# models, and MASTER-PLAN §7.2 asks for migrations.
- **Rejected:** Dapper + hand-written SQL migrations (more SQL to own, no model).

## D-028 — Tests: xUnit v3 on Microsoft.Testing.Platform — 2026-12-01
- **Decision:** xunit.v3 4.0.x. On the .NET 10 SDK, `dotnet test` must opt in to the new runner (`"test": { "runner": "Microsoft.Testing.Platform" }` in `global.json`); the VSTest packages are not used. Run: `dotnet test --solution AdAstra.slnx`.
- **Evidence:** 6 tests pass; restore from an empty NuGet feed succeeds (packages come from the local cache), so `dotnet test` works offline after one restore.
- **Rejected:** NUnit (equal quality, fewer current examples).

## D-029 — Tabler bundled offline; no Tabler/Bootstrap JavaScript — 2026-12-01
- **Decision:** `@tabler/core` 1.7.1 CSS is bundled in `AdAstra.UI/wwwroot` (1.7.1 is the version the template captures show; 1.7.5 exists). Dropdown, modal and toast state live in the Razor components. The MIT licence goes into `THIRD_PARTY_NOTICES.md`.
- **Why:** the app runs offline. Bootstrap's JavaScript and Blazor would both change the same HTML, and Blazor would lose track of the page.

## D-030 — Time goes through TimeProvider — 2026-12-01
- **Decision:** all code reads time from .NET `TimeProvider`. Visual-test mode freezes it at 2026-03-02 09:00 with `FakeTimeProvider`.
- **Why:** the frozen clock the visual passes need (MASTER-PLAN §3.5), and Phase 7 exam timers become testable.

## D-031 — Window chrome: native Windows title bar, tinted dark — 2026-12-01
- **Decided by:** owner (s01, "native, dark-tinted").
- **Decision:** keep the native title bar (window icon, title "Ad Astra", system buttons, snap layouts). Dark themes switch it with `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE)`. Its template is a screenshot of the native bar, checked by eye, not by Playwright.
- **Rejected:** a custom HTML title bar (drag, double-click maximise, snap layouts, resize edges and high-DPI would all need rebuilding).

## D-032 — UI-GATE comparison: approved target image per element — 2026-12-01
- **Decided by:** owner (s01, answer to P02-OPEN-10).
- **Decision:** templates are style references, so each element gets an Ad Astra *target* (the template's markup with our content, theme, bundled CSS and fonts). The owner approves the target against the template once. The real screen in visual-test mode must then match the approved target (`compareImages()`, at most 0.5 % differing pixels).
- **Why:** a raw pixel compare against a template with other content reports Mismatch almost always; this keeps Mismatch automatic.
- **Rejected:** a reviewed checklist only (every verdict a judgement call).

## D-033 — Icons: inline SVG through one `Icon` component — 2026-12-01
- **Decided by:** owner delegated the choice to the agent (s04, "proceed on your recommendation").
- **Decision:** the Tabler CSS has no icon font, so icons are inline SVGs from the MIT-licensed `@tabler/icons` set, one `<Icon Name="..."/>` Razor component holding only the icons we use. Added when the first component needs one (UI-02 onward); the licence goes in THIRD_PARTY_NOTICES.md.
- **Why:** offline, tiny (a few KB, not the ~1 MB webfont), colour follows `currentColor` so every theme works, no font-loading flash that would disturb screenshot comparisons.
- **Rejected:** `@tabler/icons-webfont` (large, loads late). Template markup uses `ti ti-star` classes; we adapt that to `<Icon Name="star"/>`.

## D-025..D-033 — Owner review — 2026-12-01
- **Decided by:** owner (s06): D-025 to D-033 reviewed and approved as written.

## D-034 — Runner hardening in Phase 3 — 2026-12-03
- **Decided by:** owner (s30, answer to SECURITY.md §7 point 1).
- **Decision:** the runner gets, in Phase 3: an explicit, minimal environment for every program (closes G1); a process-count limit and a whole-run memory limit on the job (G4); Windows UI limits on the job (G6), with a check that a runner inside another job still works (nesting).
- **Why:** small, runner-only, and testable with the probes that already exist; it removes lab-PC differences (`JAVA_TOOL_OPTIONS`, `DOTNET_*`, `CPATH`) and fork bombs.
- **Not covered:** files, network, WMI (G2, G3, G5, G7): see D-035.

## D-035 — Hidden-test runs on the host use a separate low-privilege account — 2026-12-03
- **Decided by:** owner (s30, answer to SECURITY.md §7 point 2).
- **Decision:** before the host runs hidden tests (P06), student code on the teacher PC runs under a **separate low-privilege local Windows account** with no access to the Ad Astra data folder, plus a **firewall rule** blocking that account's network. AppContainer is the second option, to be evaluated with a small spike if the account route fails. Account and rule are set up by the installer (P09).
- **Why:** today a submitted program runs with the teacher's rights next to the database and hidden tests (SECURITY.md §2). Plain file permissions work on Windows Home and are easy to explain.
- **Rejected:** Windows Sandbox as the base design (not on Windows Home); a full VM (too heavy).
- **Spike 3 result (owner ran it elevated, 2026-12-15 18:06; `tools/spikes/spike3-low-privilege-runner.ps1`, Windows 11 Home 10.0.26300):** a new local account in Users only (`adastra-spike3`) ran a `cmd` probe through the Secondary Logon service. As that account: `whoami` = the temporary account (YES); reading a stand-in secret in the owner's profile = **Access is denied** (PASS); listing the real Ad Astra data folder = **Access is denied** (PASS); writing its own work folder = **allowed** (PASS). Everything it made was removed. **The account route works on Windows Home with plain file permissions; AppContainer is not needed.** Not covered yet: the firewall rule (network), a compiled program instead of `cmd`, and the installer setup (P09); the grading worker must still run hidden tests through `IHiddenTestRunner` (D-049). The probe's exit code printed blank (a known PowerShell quirk after `WaitForExit(timeout)`); the verdict comes from the probe's own output.

## D-036 — A line in front of the execution engine (concurrency limit) — 2026-12-03
- **Decided by:** owner (s32, "do the recommended options" = s31 stress-test option (a)).
- **Decision:** every caller reaches the engine through `ConcurrencyLimitedExecutor` (`AdAstra.Application/Execution`): at most N runs inside at once (default = logical cores), the others wait their turn; the wait happens before the compile and run limits start, and a run cancelled while waiting ends as `Cancelled` without starting. One shared instance per PC (P05/P07 register it in DI; P06 sets N for the host).
- **Why:** s31 stress test, 100 students × 5 runs on 16 cores: 140–145 of 500 correct runs ended TimedOut because the 5 s wall-clock run limit included JVM/.NET start-up on an overloaded PC (SECURITY.md G8). s32 with the line: 0 of 500 in two runs, wall time unchanged (76–77 s vs 73 s without; the control run without the line gave 110).
- **Rejected for now:** (b) CPU-time limit instead of wall-clock (more work, changes G8; may still be considered in P08); (c) retry a TimedOut run (hides the symptom, doubles the load).
- **Limits:** measured on one 16-core PC only; a teacher PC with fewer cores is untested. A student now waits longer for a result under load (median 14 s in the run) instead of losing marks.

## D-037 — Password hashing: PBKDF2-HMAC-SHA256, built into .NET — 2026-12-03
- **Decided by:** owner (s37, Phase 4 plan, choice 1 of 4, the recommended option).
- **Decision:** PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte random salt per password, 32-byte hash, via `Rfc2898DeriveBytes.Pbkdf2`; compared with `CryptographicOperations.FixedTimeEquals`. Stored as `PBKDF2-SHA256$<iterations>$<salt>$<hash>` so the settings travel with the hash; a hash with weaker settings is redone at the user's next sign-in.
- **Why:** OWASP Password Storage Cheat Sheet (re-read s37): "600,000 iterations" for PBKDF2-HMAC-SHA256; upgrade "when the user next authenticates". No third-party package to trust.
- **Rejected:** Argon2id (OWASP's first choice, but needs a third-party NuGet package).
- **Implementation (s39, P04-02):** `Pbkdf2PasswordHasher`. Two details settled while building it: the password is normalised to **NFKC** before hashing (NIST SP 800-63B; must never change once hashes exist), and a stored value asking for more than **10,000,000** iterations counts as damaged (a planted row can't freeze sign-in). Checked against the RFC 7914 §11 vectors; one verify at 600,000 iterations took 63 ms on the development PC.

## D-038 — First administrator: a first-run state of the login page — 2026-12-03
- **Decided by:** owner (s37, choice 2 of 4, recommended option).
- **Decision:** when the database holds no accounts, the login page shows "Create the administrator account" (built from `shared-login` + `form-controls`). No account ships with a known password. P9's `shared-first-run-setup` wizard wraps this step later.
- **Rejected:** building the P9 wizard now (more pages, wider scope); a default `admin` account with a forced change (known default password).

## D-039 — Class-list import: ClosedXML for .xlsx, own parser for CSV — 2026-12-03
- **Decided by:** owner (s37, choice 3 of 4, recommended option).
- **Decision:** F-ADM-03 reads .xlsx with ClosedXML (MIT, offline) and CSV with a small tested parser of our own. ClosedXML is reused for the .xlsx exports (D-019).
- **Rejected:** CSV only in Phase 4; ExcelDataReader (read-only, a second package needed for exports).

## D-040 — F-TCH-02 "My classes": service in Phase 4, screen in Phase 5 — 2026-12-03
- **Decided by:** owner (s37, choice 4 of 4, recommended option).
- **Decision:** the service (a teacher's classes and rosters, read from the academic structure) is built and tested in Phase 4; its screen comes with `teacher-dashboard` (approved template) in Phase 5. P04-F06 is ticked with that note.
- **Rejected:** capturing a new "my classes" template now.

## D-041 — Password policy: at least 8 characters with upper, lower, number and special character — 2026-12-03
- **Decided by:** owner (s37 close, answer to Opening Report question 1).
- **Decision:** a new or changed password needs **at least 8 characters** and **at least one uppercase letter, one lowercase letter, one digit and one special character**. The minimum length is a System Setting (F-ADM-12) that can't go below 8. The check sits in the service (P04-03), not only in the form, and the form shows which rules are still unmet.
- **Why:** the owner's choice for a classroom where students sign in on lab PCs under a teacher's eye.
- **Known difference from the source (recorded, not re-opened):** NIST SP 800-63B rev 4 asks for 15 characters for password-only sign-in and says composition rules SHALL NOT be imposed (Opening Report, OPEN-04). SECURITY.md records this difference at P04-CLOSE-04.
- **Supersedes:** plan choice 5's "minimum 8, no composition rules".

## D-042 — Sign-in failures always show one generic message; teachers see and clear locks — 2026-12-03
- **Decided by:** owner (s37 close, answer to Opening Report question 2, option a).
- **Decision:** a wrong username, wrong password, deactivated account or locked account all get the **same** message on the login page (OWASP Authentication Cheat Sheet), plus a hint to ask the teacher after repeated failures. The account list (P04-UI-03) shows "Locked" to teachers/administrators, who can unlock. The `shared-login` "locked" state is therefore drawn as the generic error with that hint.
- **Rejected:** telling the student "locked" (reveals that the username exists).

## D-043 — UI-GATE also has a local limit: 40 differing pixels per 32×32 tile — 2026-12-04
- **Decided by:** owner (s44, "Yes" to the proposal in the s44 Close Report).
- **Decision:** `compare.mjs` keeps the page-wide limit (0.5 %) and adds a second one: the image is cut into 32×32 tiles and a tile with more than 40 differing pixels (about 4 %) is a Mismatch. `maxTilePx` and `tile` are options; `Infinity` switches the local limit off (tests only). An Acceptable deviation (`deviations.json`) still covers a Mismatch up to its pixel cap.
- **Why:** square avatars drawn round moved 652 px = 0.06 % of the page and the pass said Match. With the tile limit the same break is a Mismatch (118 px in one tile). All 19 existing elements still pass (their worst case is 28 px on the whole page).
- **Rejected:** lowering the page-wide limit (would fail the next large page for noise), a limit per element (more settings to forget). Known blind spot that remains: a difference below the per-pixel colour tolerance (e.g. astra-dark square avatar fill vs the card colour, 0 px) is invisible to every pixel check.

## D-044 — Assessment rules for P5: freeze at publish; attempt limit with a flat percentage penalty — 2026-12-07
- **Decided by:** owner (s63, answers in plan mode, on the agent's recommendation).
- **Decision:** (1) Publishing an assessment stores a **copy** of each question and its tests; later edits to a bank question change only new assessments. (2) Attempt penalties (F-TCH-11, left open in D-012): the teacher sets a maximum number of submissions (or unlimited) and an optional flat percentage taken off the score for each submission after the first, never below 0. No other penalty types in V1. Scoring stays as in D-012 (partial credit by weight, or all-or-nothing).
- **Why:** a running exam must not change under the students; a flat percentage is the approved example (-10 % per extra submission) and is easy to explain and test.
- **Rejected:** a live link to the bank question that is only locked while running (a teacher would have to unpublish to fix a test); attempt limit only (leaves F-TCH-11's penalty half unbuilt); a score floor (extra setting nobody asked for).

## D-045 — The host is Kestrel inside the teacher app — 2026-12-15
- **Decided by:** owner (s88, plan approved in plan mode, on the agent's recommendation).
- **Decision:** the Ad Astra Host is an ASP.NET Core (Kestrel, minimal APIs) server started by the teacher app in Host mode, in a new project `AdAstra.Host` that uses the same Application services and the same SQLite file. Only the host process opens the database. It is stopped before a restore. The port comes from settings.
- **Why:** one install and one process on the teacher PC, no extra service to set up, the domain and application layers are reused unchanged, and a client never sees the database file (MASTER-PLAN §12).
- **Rejected:** a separate Windows service (needs administrator rights and the installer, and the console would then also be a client); sharing the SQLite file over the network (corruption and locking, MASTER-PLAN §12).
- **Unproven:** Kestrel started inside a WPF process: a spike test comes first.
- **Details settled in s101 (agent, auto-pilot; confirmed by the owner 2026-12-16, after the s103 close; port 47443 confirmed):** the host starts in `App.OnStartup` for `Role = Host` only, after the database opened and never in visual-test mode; it listens on every address of the PC (`IPAddress.Any`), HTTPS only, on `HostPort` from settings.json (default 47443; outside 1024–65535 the file counts as broken, like an unknown `Role`); `HostRuntime` starts the server first and the grading worker second (no door for students = nothing graded), and at exit closes the door, cancels the worker and waits up to 10 s; a busy port or an unreadable certificate is logged and kept in `HostStatus`, never a crash. Proven by `HostRuntimeTests`, `HostEndToEndTests` and the real-window checks in app-smoke. Not yet: stopping the host before a restore.

## D-046 — Transport: HTTPS with a self-signed certificate pinned through the connection code — 2026-12-15
- **Decided by:** owner (s88, plan approved, on the agent's recommendation).
- **Decision:** the host makes one self-signed certificate at first run (key protected with DPAPI, kept in the data folder). The lab connection code carries a truncated SHA-256 fingerprint of it; the lab client accepts a server only if its certificate's fingerprint matches exactly, and fails closed otherwise. Lab PCs find the host by a typed address and the code; there is no discovery in V1. Replacing the certificate means a new code for every lab PC.
- **Why:** the classroom has no internet and no certificate authority; a typed code already exists in CLASSROOM-SETUP.md; pinning stops a man-in-the-middle and a wrong host.
- **Rejected:** plain HTTP (passwords and source code in the clear); trusting any certificate; installing our certificate into every lab PC's Windows store (administrator step per PC); broadcast discovery (a feature nobody asked for).
- **Details settled in s89 (agent, auto-pilot; confirmed by the owner 2026-12-15), proven by `HostTransportTests`, `PinnedHostHandlerTests`, `ConnectionCodeTests` and 6 mutations:** the code is the first 80 bits (10 bytes) of the certificate's SHA-256, in Crockford base32 as `XXXX-XXXX-XXXX-XXXX` (typed O read as 0, I/L as 1; any other character, or a length other than 16, is refused); the certificate is ECDSA P-256, `CN=<host name>`, valid from a day before creation for ten years, server authentication only; it is re-imported as PKCS#12 after creation because Windows' TLS cannot serve with an in-memory key; the lab client's pin (`PinnedHostHandler.Accepts`) ignores Windows' verdict in both directions (an untrusted chain or a name mismatch does not refuse the right certificate; a certificate Windows trusts is still refused without the right fingerprint) and uses no proxy.
- **Details settled in s101 (agent, auto-pilot; confirmed by the owner 2026-12-16, after the s103 close; port 47443 confirmed):** the certificate and its private key are one PKCS#12 blob protected with DPAPI (current Windows user) in `host-certificate.dat` in the data folder, written once (temp file, then move) and loaded at every start, so the connection code survives restarts; a file that cannot be read (copied to another PC or user, damaged) is reported and left exactly as it is, never replaced: the teacher deletes it on purpose to accept a new code. New package `System.Security.Cryptography.ProtectedData` 10.0.16 (Microsoft). The Windows Firewall rule is TCP, the one port, `remoteip=LocalSubnet`, private and domain profiles only; the app only shows the command (it is not elevated), `tools/host-firewall.ps1` runs it, the installer (P09) will do it for a real classroom.

## D-047 — Network sessions: sign in through the host, opaque token, nothing stored on the lab PC — 2026-12-15
- **Decided by:** owner (s88, plan approved, on the agent's recommendation).
- **Decision:** a student signs in through the host with the P04 account rules (hashing, lockout, generic failure message D-042, audit). The host returns a random opaque token, stored hashed, with a sliding expiry, bound to the registered lab PC. The lab PC stores no password and no token on disk. Every endpoint calls a service method guarded by `Guard.Require`; the token only identifies the actor.
- **Why:** the service layer stays authoritative (a hidden button or a forged request gets the same refusal); a stolen lab PC disk holds no credential.
- **Rejected:** JWT (nothing to verify offline, harder to revoke); a client certificate per lab PC (setup cost); storing a refresh token on the lab PC.
- **Details settled in s92 (agent, auto-pilot; decision 12 answered by the owner in s93; decisions 1–11 confirmed by the owner 2026-12-16, after the s103 close):** `NetworkSessionService` + `LabPcService` (SECURITY.md §12). Token = 32 random bytes in base64url, SHA-256 stored; expiry 60 minutes after the last use, at most 8 hours after sign-in; one open session per student (a new sign-in ends the others); a token from another lab PC is refused and ended; only Student accounts sign in from a lab PC (a teacher's right password is refused the same way and not counted); a lab PC is registered at its first successful sign-in and blocked by an administrator (`Permission.ManageLabPcs`), which ends its open sessions; a blocked PC is refused before the account is looked up. The wrong-password count is now one atomic `UPDATE`, so concurrent requests each count. **Owner, 2026-12-15 (s92 decision 12):** a student whose password must be changed (`MustChangePassword`) is refused a lab sign-in until they change it at the teacher's PC; the host gets no change-password endpoint (to be built in s93).
- **Details settled in s93 (agent, auto-pilot; confirmed by the owner 2026-12-15, after the s93 close):** decision 12 built: `NetworkSignInError.PasswordChangeRequired`, given only after the right password and after the lockout, status and student checks; audited as a refused sign-in; the account left as it was. First endpoints in `AdAstra.Host` (`HostEndpoints`): `POST /api/sign-in` (200 `SignInResponse`; 401 `SignInFailed` for every account reason, byte-identical; 403 `PasswordChangeRequired` / `LabPcBlocked`; 400 `InvalidLabPc` / `BadRequest`; 413 `TooLarge` over 4 KB) and `POST /api/sign-out` (204, or 401 `SignedOut` with `WWW-Authenticate: Bearer`). Every refusal is one `HostRefusal(Code, Message)` with a fixed sentence per code; session calls send `Authorization: Bearer <token>` and `X-AdAstra-Lab-Pc: <name>`; every answer `Cache-Control: no-store` (SECURITY.md §12, s93 additions). **Confirmed by the owner (2026-12-15, s93 decisions 1–9).**
- **Details settled in s94 (agent, auto-pilot; confirmed by the owner 2026-12-15, after the s94 close):** `GET /api/my-assessments` → `MyAssessmentsService.ListAsync` (new `Permission.TakeAssessments`, Student only, checked in the service although a network session can only be a student's). Listed: Published assessments given to a class of an Active term the student is enrolled in, with the student's own window (`AccommodationRules.Effective`, their own accommodation only); upcoming ones listed, ended ones (own closing time reached) left out; two classes given the same assessment make one line (closes last, then opens first, then longer limit); order open-now then upcoming. A listing writes no audit row. Bad session, and an account refused by the service after the session check, both answer 401 `SignedOut` (SECURITY.md §12, s94 additions). **Confirmed by the owner (2026-12-15, s94 decisions 1–8).**
- **Details settled in s95 (agent, auto-pilot; confirmed by the owner 2026-12-15, after the s95 close):** `POST /api/attempts` (`StartAttemptRequest` → `AttemptResponse`) → `AttemptService.StartAsync` (`Permission.TakeAssessments`). Given = the "my assessments" rule (now `StudentWindows`), Closed included so it can answer Ended; not given = 404 `AssessmentNotFound` (one answer); 409 `NotOpenYet` / `AssessmentEnded`; the session checked before the body (1 KB limit). The host records the start and the deadline (earlier of start + own limit and own closing time) once; a second call resumes as stored; one `StartAttempt` audit row per new attempt (SECURITY.md §12, s95 additions). **Confirmed by the owner (2026-12-15, s95 decisions 1–10).**
- **Details settled in s96 (agent, auto-pilot; confirmed by the owner 2026-12-15, after the s96 close):** `PUT /api/drafts` (`SaveDraftRequest` → `DraftSavedResponse`) → `AttemptService.SaveDraftAsync` (`Permission.TakeAssessments`). Only the student's own attempt, still given to them, a position it has; else 404 `AttemptNotFound` (one answer). Running = in progress, before the stored deadline, not Closed; else 409 `AssessmentEnded`. Code at most 50,000 characters (413 `CodeTooLong`); body at most 6 x 50,000 + 4 KB (413 `TooLarge`). One row per question, overwritten, host time; no audit row per save (SECURITY.md §12, s96 additions). **Confirmed by the owner (2026-12-15, s96 decisions 1–10).**

## D-048 — One program, two modes; run visible tests on the lab PC, grade on the host; offline queue — 2026-12-15
- **Decided by:** owner (s88, plan approved, on the agent's recommendation).
- **Decision:** one executable with `Role = Host | Student` in settings.json. Student mode registers no database and no admin pages. Run (visible tests) uses the lab PC's own engine; Submit sends source only, and the host grades it against all tests through the one shared `ConcurrencyLimitedExecutor` (D-036). The lab PC keeps DPAPI-encrypted drafts and a queue of submissions, each with an idempotency key, sent again when the link returns; a repeated key returns the first submission. The timer runs from the host-recorded start time. P6 adds the minimal persistence (lab PCs, client sessions, attempts, drafts, submissions, results) and the API calls; P7 builds the attempt rules on top.
- **Why:** half the build and test cost of two programs; the lab PC never holds hidden tests (D-008); a cable pull does not lose work.
- **Rejected:** two executables; trusting the lab PC's clock; moving P07-01/02 into P6.
- **Details settled in s90 (agent, auto-pilot; confirmed by the owner 2026-12-15):** `AppSettings.Role` (`AppRole.Host` | `AppRole.Student`) is saved as text (`"Role": "Student"`), read in any case; a file without it reads as `Host` (every earlier install is a teacher's PC); a number or an unknown word makes the file "broken" like any unreadable value (kept aside as `.corrupt-…`, defaults used). Proven by `JsonSettingsStoreTests` (4 of the new cases red against a stub first). Wiring the role into the app's start-up is a later step.
- **Details settled in s91 (agent, auto-pilot; confirmed by the owner 2026-12-15):** the persistence is migration `ClassroomNetwork` (DATABASE.md §2.3). One attempt per student and assessment (unique pair, so a repeated start resumes it). The host stores `StartedUtc` and `DeadlineUtc` once, at start. The idempotency key is unique **per attempt** (`AttemptId`, `IdempotencyKey`), not across the whole database: a student who sends another student's key gets a new submission, never someone else's receipt. Submissions are numbered per attempt and question from 1. Status words: attempt `InProgress` / `Finished` / `TimedOut`; submission `Queued` / `Grading` / `Graded` (a crash leaves `Grading` rows that go back to `Queued` at start). Results point at the frozen `AssessmentTestCases`. D-047's token is stored only as its SHA-256 (64 hex characters, unique). A plain hash is enough because the token is random and long; PBKDF2 is for passwords people choose.
- **Details settled in s97 (agent, auto-pilot; confirmed by the owner 2026-12-15):** `POST /api/submissions` (`SubmitRequest` → `SubmissionReceipt`) → `AttemptService.SubmitAsync` (`Permission.TakeAssessments`). Order: ownership (404 `AttemptNotFound`, one answer) → a key already used in this attempt returns the FIRST receipt (also after the deadline, after the attempt finished or the assessment closed, and after the limit is used up: a retry of a hand-in made in time), but only for the same question and code, else 409 `IdempotencyKeyReused` → running (409 `AssessmentEnded`) → code ≤ 50,000 (413 `CodeTooLong`) → the frozen `MaxSubmissions` per question through `SubmissionRules.CheckNext` (409 `SubmissionLimitReached`). 200 for a new and a re-sent submission alike. A missing code or key is 400 (a missing JSON field reads as the empty key). The row is Queued with the host's time, written with one `Submit` audit row in one transaction; Ended and LimitReached write a Refused audit row. Races are settled by the two unique indexes and a read-again loop (at most 10 rounds). Proven by `SubmitTests` (36) and `HostApiTests.Submit_*` (23), both red first.
- **Details settled in s102 (agent, auto-pilot; confirmed by the owner 2026-12-16, after the s103 close):** the lab PC's code is its own project, `AdAstra.LabClient`, which references Application only; nothing in its reference closure knows SQLite or Infrastructure (`SolutionWiringTests`). `PinnedHostHandler` moved there from Infrastructure. `HttpHostClient` implements `IHostClient`: no answer, a timeout (15 s), a 5xx or an unreadable 2xx body = `Unreachable` (safe to retry); a refused certificate = `WrongHost`; 401 = `SignedOut` unless the host's body names another reason; any other 4xx = `Refused` with the host's code (new `HostCallResult.RefusalCode`) and sentence, or a fixed sentence and no code when the body is not the host's. Bodies are read strictly (a missing or null required value = unreadable). In the Student role the composition root registers no database, accounts, admin view models, backup or host (`AddHostRoleServices` only in Host role), runs no database start-up, and the window shows the lab screen (a stand-in until P06-UI-01); the execution engine stays registered for the local Run (P06-15). Checked on the real process by `app-smoke -- --lab-pc` (no database file, `e_sqlite3.dll` never loaded, no listening port), with Host-role controls.
- **Changed in s103 (owner, 2026-12-16; the s103 details confirmed by the owner 2026-12-16, after the s103 close): the lab PC's drafts are NOT keyed by DPAPI.** Lab Windows accounts are pooled (a student picks any numbered account, e.g. MM001, on any PC), so DPAPI "current user" would let the next student read the last one's drafts. Instead the host makes a **per-attempt draft key** (32 random bytes, `Attempts.DraftKey`, migration `AttemptDraftKey`; attempts made before it get their own random key in the migration) and returns it only in the start / resume answer (`AttemptResponse.DraftKey`, base64url), which only the attempt's own student receives. The lab PC holds it in memory only and encrypts each question's draft with AES-256-GCM (`LabDraftStore`, `AdAstra.LabClient`), binding host, attempt, question, version and expiry as associated data. Drafts are wiped when the attempt is handed in or over, and swept once the deadline has passed (no deadline: 30 days after the last save). **Changed in s108 (agent, auto-pilot; confirmed by the owner 2026-12-17, s109; P06-22): swept a WEEK after the deadline** (`LabDraftStore.KeepAfterDeadline`), queued submissions too: the deadline is the host's time and the sweep runs on the lab PC's clock, so a lab PC whose clock ran ahead (no internet time server; a wrong time zone alone is up to 14 h) deleted a running attempt's drafts and queued submissions at start-up (red test first). The files stay unreadable without the attempt's key. **After a restart with the host unreachable** the drafts stay on disk, unreadable, until the student signs in again and resumes the attempt (the same key comes back); signing in needs the host anyway (no passwords on the lab PC). Rejected: DPAPI (pooled accounts); a key from the student's password (offline guessing against the file, drafts lost on a reset); no local drafts (work typed while the link is down is lost on a crash).
- **Details settled in s105 (agent, auto-pilot; confirmed by the owner 2026-12-16 after the s105 close), P06-14:** the queue is `SubmissionOutbox` (Application/Network) over an `IOutboxStore`; on the lab PC the store is `AttemptDrafts` (one AES-256-GCM file per queued submission, `{sequence}.outbox`, bound to host, attempt and number, the same attempt key as the drafts), so a crash of the lab app loses nothing the student handed in. A Submit press is kept BEFORE anything is sent, with its own idempotency key and the next number. A round sends oldest first, one at a time, and one round runs at a time: a receipt removes the submission; a host refusal (any `Refused`: time over, limit reached, key used for other code …) removes it and is reported with the host's code and sentence, and the round goes on; no answer, the wrong host or a lost session stop the round and keep it and every later one, so nothing overtakes; the next round sends them with the SAME key (the host answers a re-sent key with the first receipt, s97). **The host's clock decides what is in time:** a submission pressed in time but reaching the host after the deadline is refused there (`AssessmentEnded`) and reported; **no grace period (owner, 2026-12-16):** the deadline on the teacher's PC is final for submissions and drafts alike (this settles s103 decision 6). The wipe at hand-in leaves queued submissions (they go when the host answers, or with the sweep after the deadline). `HostLink` (Application/Network) watches every call's outcome: no answer → Reconnecting and pings after 2, 4, 8, 16, then every 30 s; any answer (from a ping or a real call; also after WrongHost, because the client is pinned) → Online, pings stop, and the "back online" work (send the queue) runs once; the wrong host stops the pings. Proven by `SubmissionOutboxTests` (17), `LabOutboxStoreTests` (13), `HostLinkTests` (14), all red first against stubs, and `OutboxOverTheLinkTests` (4, a real host stopped and started again on the same port and certificate), with mutations (s105 Close Report). Rejected: queue in memory only (lost on a crash); a new key per send (a lost answer would make a second submission); skipping a stuck submission to send later ones (order).

## D-049 — Hidden-test boundary: one projection, a contract test, one runner seam — 2026-12-15
- **Decided by:** owner (s88, plan approved, on the agent's recommendation).
- **Decision:** every student-facing response is built from one projection (extending `TestCaseVisibility.ForStudent`). A contract test reflects over all response types for forbidden members and calls every endpoint with hidden-test sentinel strings in the database, asserting they appear in no response, log line or audit row; each new endpoint is added to it first. Student code on the host runs only through `IHiddenTestRunner`; the low-privilege account and firewall rule of D-035 are built behind that seam (spike in P6, installer in P9). Until that is proven on real hardware, no document says the host protects hidden tests or marks (SECURITY.md §7.3).
- **Why:** a rule that is tested once per endpoint cannot be forgotten at the next endpoint; the seam lets D-035 land without touching the grading code.
- **Rejected:** trusting each endpoint's author; running hidden tests on the lab PC.
- **Details settled in s90 (agent, auto-pilot; confirmed by the owner 2026-12-15):** every body the host sends implements the marker `IHostResponse` (`Application/Network/HostContracts.cs`); `HostCallResult<T>` only accepts such types, so an `IHostClient` call cannot return anything else. The one projection is `StudentProjection` (frozen copy only, a draft refused, tests through `TestCaseVisibility.ForStudent`, the reference solution never read). The contract test has two halves: **shape** (`HostContractShapeTests`, unit: a response holds only plain values, enums, `IReadOnlyList` and contract records plus `StudentTestView`/`StudentTestCase`; no member named like a solution, a secret or a hidden test except `HiddenCount`/`HiddenTotal`/`HiddenPassed`; the list of response types is fixed in the test) and **sentinels** (`HiddenDataContractTests`, integration: a published assessment whose hidden tests and reference solution are sentinel strings, projected and serialised, no sentinel found; one case per response type, the ones without an endpoint marked `PendingEndpoint` until the endpoint's real HTTPS call replaces them). Proven by 6 mutations, all red. Result details: hidden tests are only counted (`HiddenTotal`, and `HiddenPassed` only once feedback is released).
- **Details settled in s98 (agent, auto-pilot; latest-not-best by the owner, s98; the rest confirmed by the owner 2026-12-15):** results come from `AttemptService.ResultsAsync` behind `GET /api/attempts/{id}/results`. Per question the LATEST graded submission (highest number with status Graded). `ResultsResponse` gained `FeedbackReleased` and `QuestionResult` gained `SubmissionNumber` (null = nothing graded), so a lab PC can tell "not graded yet" from "not released". Visible passes and totals are always shown; `Score` and `HiddenPassed` only when `FeedbackRules.MayShow` allows it. "After close" = status Closed, or the last end of every class window with and without every accommodation of the assessment has passed; a window with no end waits for the teacher to close the assessment (fail-closed). **P06-09:** with results, every response type is checked from a real host answer, and the completeness test now refuses a hand-made sample.
- **Details settled in s99 (agent, auto-pilot; confirmed by the owner 2026-12-16, after the s103 close):** the grading step is `GradingService.GradeNextAsync` and the loop is `GradingWorker`, both in `Application/Network`, so they have no hosting dependency. `IHiddenTestRunner` is the one seam student code on the host runs through; `ExecutorHiddenTestRunner` wraps the shared `ConcurrencyLimitedExecutor` (D-036). Until D-035's account exists the runner uses the host's own Windows account, so **no document may say the host protects hidden tests or marks yet** (SECURITY.md §7.3). Rows are taken oldest first by one conditional update (Queued → Grading), so two workers never share a row. A test Ad Astra could not run (InternalError, a cancelled run, an exception) grades nothing: the row goes back to Queued and the worker retries it after a delay without blocking the rows behind it. The score is `ScoreCalculator` × the penalty factor, rounded to 2 decimals (halves up) once more after the penalty. A build failure on the first test fails every test without running the rest. The database CHECK `CK_Submissions_Graded` (Graded means GradedUtc and Score are set) is a second guard against a half-graded row.
- **Details settled in s100 (agent, auto-pilot; confirmed by the owner 2026-12-16, after the s103 close):** grading writes one `SubmissionGraded` audit row (actor null = the host; details "attempt A, number N, score S") in the same transaction as the mark. It holds the mark only: no code, input, output, per-test or hidden-test figure. A failed audit write leaves the submission Queued with no results.

## D-050 — USB fallback packages — 2026-12-15
- **Decided by:** owner (s88, plan approved, on the agent's recommendation).
- **Decision:** a package is a zip with a manifest. The assessment package is encrypted with a passphrase the teacher chooses (AES-GCM, key from PBKDF2-SHA256, 600,000 iterations stored in the package) and contains **no hidden tests**. Each lab PC's results package is encrypted and HMAC-signed; the teacher's PC imports it and grades it with the hidden tests like a network submission. Honest limit: a lab PC that holds the signing key can forge its own results, so the teacher's review stays the control (D-010).
- **Why:** F-PLT-03 asks for an encrypted package that works when the network fails; the hidden tests stay on the teacher's PC in both routes.
- **Rejected:** hidden tests inside the package (would put them on every lab PC); public-key signatures per lab PC (key registration needs the network that failed).
- **Details settled in s113 (agent, auto-pilot; owner reviews at the s113 close) — P06-16, the assessment package:**
  the file is a zip of exactly two entries: `manifest.json` (format `ad-astra-package`, version 1, kind `assessment`, a new
  package id per export, `PBKDF2-SHA256` with 600,000 iterations and a 16-byte salt, `AES-256-GCM` with a 12-byte nonce;
  nothing of the exam) and `payload.bin` (16-byte tag, then the ciphertext of the contents as JSON). The EXACT manifest
  bytes are the associated data, so no byte of either entry can be changed. The passphrase is NFC-normalised before UTF-8
  (the same word from another keyboard gives the same key), needs at least 10 characters not counting outer spaces, and is
  never stored, logged or audited. Opening checks the cheap things first (32 MB cap, two entries, 4 KB manifest, known
  format / kdf / cipher, iterations between 600,000 and 10,000,000, salt and nonce lengths) and only then derives a key, so a
  crafted file cannot make a lab PC spend minutes on PBKDF2; a wrong passphrase and an edited byte give one answer
  (`WrongPassphraseOrDamaged`). The contents (`AssessmentPackage`) are one published assessment for ONE class: its window and
  time limit, the questions through `StudentProjection.Question` (hidden tests as a count; no reference solution), no
  student and no accommodation (who takes it, and extra time, are settled at import, P06-17 / P06-19). It implements
  `IHostResponse`, so the shape and sentinel halves of D-049 cover it (the sentinel case is a real export, opened; the file
  bytes are searched too). Export: `ManageAssessments`, owner only, a class the assessment is given to (all else NotFound),
  Published only (draft and closed refused), one `PackageExported` audit row (title, class, package id). File extension
  `.adastra-exam`. **The s113 details were confirmed by the owner (s114).**
- **Owner's answers (s114, "go with recommendation"):** (b) offline, a student names themselves with a **typed username and
  no password**; the teacher's import (P06-19) matches it to the class. (c) The results package's key is **derived from the
  same passphrase with its own label** (P06-18), so the teacher's PC stores no new secret.
- **Details settled in s114 (agent, auto-pilot; owner reviews at the s114 close) — P06-17, the exam offline:** the
  passphrase gives one key (PBKDF2 as above); every key in use is derived from it with HKDF-SHA256 (expand) and a label:
  `ad-astra/package/v1/payload` (the payload key, never handed out), `ad-astra/offline/v1/folder` (HMAC key that names
  the student's folder from package id + username) and `ad-astra/offline/v1/drafts` + username (the key of the record,
  drafts and Submit presses). The format stays version 1 (nothing was released). The username follows the account rule,
  is trimmed and lower-cased, and is checked before any key is derived. One attempt per student and package: the first
  start needs the window open and fixes the deadline (the host's rule); its record (`attempt.offline`, encrypted, bound to
  the folder) makes every later start a resume with the same start and deadline; past the deadline it does not start.
  Drafts and Submit presses go into the existing lab store (`AttemptDrafts`, attempt id 0); each Submit press is numbered
  per question, has its own idempotency key and counts against the limit on the lab PC. Nothing is wiped at the end: the
  presses wait for the results package, and the lab sweep removes all of it a week after the deadline (30 days after the
  start when the exam has no deadline). **The s114 details were confirmed by the owner (s115), with (d) yes: a missing or
  damaged record starts a new attempt, and the import flags it.**
- **Details settled in s115 (agent, auto-pilot; owner reviews at the s115 close) — P06-18, the results package:** one
  file per lab PC and assessment package, written by `OfflineExams.ExportResults(package file, passphrase, lab PC name)`.
  The same zip as the assessment package, kind `results`; the manifest also names `assessmentPackageId` and copies the
  assessment package's salt and iteration count, so the teacher's PC opens it with the class passphrase alone. Key: HKDF
  of the package key with `ad-astra/package/v1/results` + a zero byte + the results id (one key per file). "HMAC-signed" is
  met by the AES-GCM tag (a MAC over the bound manifest and the payload); no second HMAC. Contents (`ResultsPackage`):
  results id, assessment package id, assessment and section ids, lab PC name, export time (lab clock), and per student the
  username, first start and deadline (null when the record is gone), latest drafts and every Submit press (sequence,
  question, code, idempotency key, time). To find its students the lab PC keeps a list per package (`students.offline`:
  encrypted, own label `ad-astra/offline/v1/index`, folder named by a keyed hash of the package id), written by every start
  BEFORE the attempt's record; it is kept until its latest student's files expire. The export deletes nothing, works while
  a student is still working, leaves out a listed student with nothing left on the disk, and refuses: the package's own
  errors, nobody to export (`NothingToExport`, no empty file), a file over the 32 MB the teacher's PC opens.
