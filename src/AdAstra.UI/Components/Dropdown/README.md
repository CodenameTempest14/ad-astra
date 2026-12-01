# Dropdown

`AppDropdown.razor` is a toggle button with a menu (template `dropdown`, Tabler); `AppDropdownItem.razor` is one row (`Active`, `Disabled`, `OnClick`). Headers and dividers are plain `dropdown-header` / `dropdown-divider` elements. Open and close are plain Blazor (no Bootstrap JS, D-029): toggle button, item click, Escape, or a click outside. `Static` shows the menu always open and is used only by the UI-GATE specimen. The pass is visual only: opening, closing and keyboard were not exercised.
