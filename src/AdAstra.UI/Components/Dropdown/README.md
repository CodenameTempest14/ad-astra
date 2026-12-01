# Dropdown

`AppDropdown.razor` is a toggle button with a menu (template `dropdown`, Tabler); `AppDropdownItem.razor` is one row (`Active`, `Disabled`, `OnClick`; extra attributes such as `data-*` are passed through). Headers and dividers are plain `dropdown-header` / `dropdown-divider` elements. Open and close are plain Blazor (no Bootstrap JS, D-029): toggle button, item click, Escape, or a click outside. `Static` shows the menu always open and is used only by the UI-GATE specimen.

Options (s09): `ToggleContent` puts an icon on the toggle instead of the `Label` text (the label becomes the accessible name and tooltip, no caret); `MenuEnd` lines the menu up with the toggle's right edge. The menu uses Bootstrap's `data-bs-popper="static"` placement (just below the toggle).

Seen working in the real app (s09, through the top-bar theme switcher, `npm run app-smoke`): opening, the active row, closing on a choice, on Escape and on an outside click. Not tested: keyboard movement between rows (arrow keys; not built).
