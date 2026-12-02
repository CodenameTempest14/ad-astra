# Modal

`AppModal.razor` is the dialog (template `modal-dialog`, Tabler). Parameters: `Open`, `Title`, `OnClose`, `Footer`, body as child content. It shows and hides itself with plain Blazor (no Bootstrap JS, D-029): when `Open` is false nothing is rendered. `Static` lays it out in the page without the backdrop and is used only by the UI-GATE specimen. The pass is visual only: backdrop, focus trap and Escape were not exercised; no focus trap is built yet.
