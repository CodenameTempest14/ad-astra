# Setup (Windows dev machine)

## You need

- Windows 10 1809 or later (build target `net10.0-windows10.0.17763.0`) with the **WebView2 runtime** (included with current Windows 11 and Edge).
- **.NET SDK 10.0.403** or a later feature band (`global.json`, `rollForward: latestFeature`).
- **Node.js 24** and npm, for the Playwright tooling and the repo scripts in `tools/`.
- Git. Optional but useful: Java, gcc/g++, Python, .NET SDK on PATH, so the toolchain page has something to find.

## First time

```
git clone https://github.com/CodenameTempest14/ad-astra.git
cd ad-astra
git checkout <your branch>              # codenametempest14 or shem-dumpor
git config core.hooksPath .githooks     # turns on the pre-push branch guard
dotnet build AdAstra.slnx               # warnings are errors
cd tests/ui-visual && npm ci            # Playwright + scripts
```

## Run

`src/AdAstra.Desktop/bin/Debug/net10.0-windows10.0.17763.0/AdAstra.exe`

Data (database, settings, logs) lives in the per-user data folder from `AppPaths`; set `ADASTRA_DATA_FOLDER` to use another folder. Add `--visual-test [--cdp-port=N]` for the repeatable mode used by Playwright (frozen clock, no animations, software painting).

## Before you push

Pushes go only to your own branch and are checked by `.githooks/pre-push`. `main` changes only through a pull request that the other person reviews (`documentation/guides/COLLABORATION.md`).
