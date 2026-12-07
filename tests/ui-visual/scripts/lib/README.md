# scripts/lib

Shared settings for the UI-GATE scripts: viewport, theme list, target file names, argument helpers.

`app-account.mjs` (s46): seeds a placeholder administrator into a throwaway data folder and signs in through the real sign-in page. The start-up gate opens `/login`, so `app-smoke` and `app-contrast` need it to reach the shell.
