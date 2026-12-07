# AdAstra.UI

Razor pages, sections and components, plus CSS design tokens (adapted from Tabler, MIT). Folder names mirror template IDs in `design/TEMPLATE_REGISTRY.md` (for example, `Pages/Student/CodingWorkspace/` maps to `student-coding-workspace`), so every UI file traces to its template. Built one page at a time under UI-GATE.

`SessionGate.razor` (P04-UI-02c) wraps the routed page in `AppRoot` and sends a person to `/first-run` or `/login` (or home from those two) using `StartupGate`; it decides again when the session changes.
