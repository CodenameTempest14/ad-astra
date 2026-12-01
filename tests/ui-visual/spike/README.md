# tests/ui-visual/spike/

Throwaway spike for P01-18: **can Playwright attach to the WebView2 inside a WPF + Blazor Hybrid window and capture it?** Not product code; the real solution layout is decided in Phase 2.

- `AdAstraSpike/` — a .NET 10 WPF window with a `BlazorWebView` showing a heading, a click counter, a button and a timer-driven "host ticks" counter. Target framework is `net10.0-windows10.0.17763.0` (a plain `net10.0-windows` crashes at start: the WebView2 WPF control needs the Windows SDK projection assembly). NuGet package `Microsoft.AspNetCore.Components.WebView.Wpf` 10.0.x (`dotnet add package` picks 11.x, which did not work with this SDK).
- Build and run the check: `cd AdAstraSpike && dotnet build`, then `cd ../.. && npm run spike-attach`. The script starts the app with `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9222`, connects Playwright over CDP, runs four checks, saves a screenshot to `design/captures/phase-01/2026-12-01_s02/` and kills the app.
- Diagnostics: the app writes every Blazor/WebView log line to `%TEMP%\adastra-spike-blazor.log`.

## Results (2026-12-01, s01)
| Check | Result |
|---|---|
| Attach over CDP, read the Blazor-rendered page | PASS |
| Capture a screenshot | s01: 1690x914 (125 % display scaling). **s02: 1366x768** (CSS viewport and image both checked) |
| .NET → page (timer re-renders the page) | PASS |
| Page → .NET (button click runs the C# handler) | FAIL in s01; **PASS in s02** after the fix below (P01-18a) |

## P01-18a — solved (2026-12-01, s02)
**Cause:** the spike had no `_Imports.razor`. Without `@using Microsoft.AspNetCore.Components.Web` the Razor compiler does not know `@onclick`, so it emitted the button as static markup with a literal `@onclick="Increment"` attribute (seen in the generated `Home_razor.g.cs` with `dotnet build -p:EmitCompilerGeneratedFiles=true`). No handler existed, so nothing was dispatched. Blazor Hybrid itself was fine.
**Fix:** `AdAstraSpike/_Imports.razor` with the two standard usings. **Lesson for Phase 2:** every Razor project needs `_Imports.razor` (all Microsoft templates ship one); a missing one fails silently with no build warning.
**Check 4 now:** the page counts the clicks that reach the button and the .NET counter must rise by exactly that many. It does not expect "1", because in s02 real (trusted) mouse clicks from the desktop also reached the window, about three a second, before the script clicked: that was the owner clicking the button by hand while the script ran (owner, 2026-12-01). Removing `_Imports.razor` makes the check FAIL again ("rose by 0, page saw 1"), so it discriminates.

## Capture size — solved (2026-12-01, s02)
At 125 % Windows display scaling the s01 image was 1690x914 physical pixels. What did **not** work: sizing the window
in WPF units alone (1366 units rounded to a 1367 CSS px viewport) and Playwright's `screenshot({ scale: 'css' })`, which
is ignored over CDP (image stayed 1708x960). What works: emulate the template viewport through CDP
(`Emulation.setDeviceMetricsOverride` 1366x768, scale 1), capture with `Page.captureScreenshot` and a 1366x768 clip,
then clear the override. The window is also sized to its 1366x768 WebView (`SizeToContent`), so its own viewport is
near the template's. **For Phase 2:** the real pass script should capture the same way.
