# Import components

The class-list import wizard (P04-UI-06, F-ADM-03, template `admin-class-import`, Tabler wizard): `ClassImportWizard.razor` draws the three steps
(choose section and file, preview with error rows in red, done with the one-time passwords) and raises events. It holds no rules: the state lives in
`ClassImportViewModel` (Application/Import, tested) and the service decides what is allowed. The page `Pages/ClassImport.razor` wires it to the view
model; `Pages/Specimens/AdminClassImportDefault.razor` feeds it fixed made-up data for the UI-GATE targets.

Two layout rules learnt in s56 (both made every state a Mismatch before): fixed widths (a 44 rem box, a 15 rem progress bar, fixed table columns),
never percentage columns, so text never sits at a fractional pixel; and the native file input is hidden behind a Tabler input group because its
`::file-selector-button` kept the previous theme's colours after a theme switch.
