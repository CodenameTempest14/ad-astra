# Components/Shell

The app shell parts that every signed-in page shares (templates `shell-*`).

| File | What it is |
|---|---|
| `NavSidebar.razor` | Navigation sidebar (template `shell-navigation-sidebar`, Tabler 1.7 vertical navbar): logo and name, nav rows, optional footer pinned to the bottom. |
| `NavSection.razor` | A titled group of rows ("Teaching", "Results"). |
| `NavItem.razor` | One row: icon + label; `Active` marks the current page (highlight + `aria-current`). |
| `SidebarUser.razor` | Signed-in user at the bottom: initials avatar, name, role, Sign out button. |
| `TopBar.razor` | Top bar (template `shell-top-bar`, Tabler 1.7 `header.navbar`): breadcrumb (section + current page) left, theme switcher right. |
| `ThemeSwitcher.razor` | Palette icon button with an `AppDropdown` of every theme (P02-12); choosing one calls `ThemeService.Select` (saved, applied at once, kept after a restart). Behaviour checked by `npm run app-smoke`. |
| `UserInitials.cs` | Initials for the avatar ("Sample Teacher" → "ST"); unit-tested in `tests/AdAstra.UnitTests/Shell`. |

Which rows a role sees, and which row is active for the current route, is decided by the shell layout (UI-12), not here.
