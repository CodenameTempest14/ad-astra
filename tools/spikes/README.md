# tools/spikes

Short scripts that prove (or disprove) a design point on a real machine before code depends on it. Each one
changes the machine only for its own run and undoes it at the end. They are run by the **owner**, not by the
agent (machine changes need the owner's hands; memory rule "machine checks via owner script").

- `spike3-low-privilege-runner.ps1` — Phase 6 spike 3 (D-035): student code on the teacher's PC as a separate
  low-privilege local account with no access to the Ad Astra data folder. Run in an elevated PowerShell:
  `powershell -ExecutionPolicy Bypass -File tools\spikes\spike3-low-privilege-runner.ps1`. It creates the
  account `adastra-spike3` and two folders, runs one probe as that account, prints a verdict, saves it to
  `%TEMP%\adastra-spike3-result.txt` and removes everything it made. Your real Ad Astra data is only read
  (a directory listing attempt), never changed.
