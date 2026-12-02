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
| `AppShell.razor` | The shell frame (template `shell-content-area` around the sidebar and top bar): sidebar rows from `NavCatalog`, top bar, the page (ChildContent) and the one `ToastHost`. `Current` is the row of the page shown. |
| `ShellLayout.razor` | The layout every page gets (set as `DefaultLayout` in `AppRoot`): works out `Current` from the route and wraps the page in `AppShell`. |
| `BareLayout.razor` | No shell. Used by the test-only pages (UI-GATE specimens, Monaco check). |
| `PageHeader.razor` | Page header: pretitle, title, actions on the right (Tabler `.page-header`). |
| `PageBody.razor` | Content area under the header: Tabler `.page-body` + `container-xl` + `row-cards`. |
| `NavCatalog.cs` | Which rows each `ShellRole` sees and which row belongs to a route (`Find`); unit-tested in `tests/AdAstra.UnitTests/Shell`. Only Teacher exists until accounts (Phase 4). |
| `UserInitials.cs` | Initials for the avatar ("Sample Teacher" → "ST"); unit-tested in `tests/AdAstra.UnitTests/Shell`. |

Which rows a role sees and which row is active are decided by `NavCatalog` and `ShellLayout`; the single components above only draw what they are given.
