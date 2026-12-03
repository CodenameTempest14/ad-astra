# Phase 3 — regression pass of the Phase 2 baselines (P03-CLOSE-01), s33, 2026-12-03

**Result: BLOCKED.** 9 of 17 approved elements Match in all states and themes; 8 are Mismatch. **Proven: Phase 3 did not
cause it** (experiment below). **Not known: what changed on the machine.** The owner could not check the display today and
asked for the worst case: nothing is marked Acceptable, the item stays open.

## Pass on the current code (`dd510e5`), twice, same numbers both times
| Element | Result | Differing pixels (4 themes; error page 8 checks) |
|---|---|---|
| toast, modal-dialog, dropdown, empty-state, loading-indicator, alert-validation, shell-navigation-sidebar, shell-top-bar, shared-startup-splash | Match | ≤ 0.5 % |
| button | Mismatch | 0.90–1.06 % |
| card | Mismatch | 1.53–2.91 % |
| form-controls, data-table, status-badge, shell-content-area, shared-toolchain-status | Mismatch | > 0.5 % (see PASS_REPORT) |
| shared-error-page | 7 Mismatch, 1 Match | 0.50–0.71 % |

Reports: `design/captures/phase-02/2026-12-03_s33/<element>/PASS_REPORT.md`.

## What the difference is
The images look the same to the eye. The diff shows text and box edges about 1 px off: button widths, the second row of
cards. Today's app capture also differs from the app's own s14 capture (2026-12-02), not only from the target.

## Experiment: is it Phase 3?
The tagged Phase 2 code (`phase-02-complete`) was built in a temporary worktree and run through the same `pass` for the 8
failing elements. **All 8 gave exactly the same differing-pixel counts as today's code** (e.g. card 16000 / 17897 / 30561 /
29713). Same code as on 2026-12-02, different pixels today → the rendering environment changed, not the app.

## Ruled out
- App code: Phase 3 changed no UI code (only the run-folder sweep in `App.xaml.cs`, which draws nothing); the experiment above.
- WebView2: 158.0.4370.45, installed 2026-11-27, before the P02 pass matched.
- Fonts: Inter and JetBrains Mono are bundled in `wwwroot/fonts`, unchanged.

## Not checked (why)
Display scaling/DPI, monitor, ClearType and the Windows Update history: the commands to read them were refused by auto mode.

## To unblock (owner)
1. Check Settings → Display (scale 100 %? same monitor as on 2026-12-02?) and Windows Update history for 2026-12-02/03.
2. If a setting changed: restore it, re-run `pass` on the 8 elements; expect Match.
3. If nothing explains it: decide between re-capturing the targets on this machine (a new approval) or recording
   Acceptable deviations naming this evidence.
