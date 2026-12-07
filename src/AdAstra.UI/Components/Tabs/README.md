# Tabs

Template `tabs` (Tabler card-header tabs, no Tabler JS: D-029).

- `AppTabs` — a card whose header holds the tabs (`TabItem`: key, title, optional count badge, icon, disabled) and whose body is the one tab panel. The caller shows the content of the `Active` tab inside it (`@bind-Active`). Buttons with `role="tab"`; only the chosen tab is in the Tab order; arrow keys, Home and End move and choose.
- `RovingSelection` — the arrow-key rule shared with `SegmentedControl` (skips disabled choices, wraps around). Unit-tested in `RovingSelectionTests`.

`AcademicTabs` (P04) predates this component and keeps its own `<a>` markup.
