# tests/ui-visual/spike/

Throwaway spike for P01-18: **can Playwright attach to the WebView2 inside a WPF + Blazor Hybrid window and capture it?** Not product code; the real solution layout is decided in Phase 2.

- `AdAstraSpike/` — a .NET 10 WPF window with a `BlazorWebView` showing a heading, a click counter, a button and a timer-driven "host ticks" counter. Target framework is `net10.0-windows10.0.17763.0` (a plain `net10.0-windows` crashes at start: the WebView2 WPF control needs the Windows SDK projection assembly). NuGet package `Microsoft.AspNetCore.Components.WebView.Wpf` 10.0.x (`dotnet add package` picks 11.x, which did not work with this SDK).
- Build and run the check: `cd AdAstraSpike && dotnet build`, then `cd ../.. && npm run spike-attach`. The script starts the app with `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9222`, connects Playwright over CDP, runs four checks, saves a screenshot to `design/captures/phase-01/2026-12-01_s01/` and kills the app.
- Diagnostics: the app writes every Blazor/WebView log line to `%TEMP%\adastra-spike-blazor.log`.

## Results (2026-12-01, s01)
| Check | Result |
|---|---|
| Attach over CDP, read the Blazor-rendered page | PASS |
| Capture a screenshot | PASS (image is 1690x914, not the template's 1366x768; the window client area differs, so a real pass must fix the window or viewport size) |
| .NET → page (timer re-renders the page) | PASS |
| **Page → .NET (button click runs the C# handler)** | **FAIL** (P01-18a, open) |

The click failure is **not caused by Playwright**: a page script that clicks its own button also never reaches .NET, with or without the debug port, and the Blazor log shows no event dispatch. Tried without effect: real mouse click, DOM `click()`, package 10.0.0 versus 10.0.130. Not yet tried: other WebView2 runtime versions, `AddBlazorWebViewDeveloperTools`, a plain `BlazorWebView` sample from Microsoft to compare, running the window in the foreground with a real mouse click.
