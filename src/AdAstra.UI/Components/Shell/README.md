# Components/Shell

The app shell parts that every signed-in page shares (templates `shell-*`).

| File | What it is |
|---|---|
| `NavSidebar.razor` | Navigation sidebar (template `shell-navigation-sidebar`, Tabler 1.7 vertical navbar): logo and name, nav rows, optional footer pinned to the bottom. |
| `NavSection.razor` | A titled group of rows ("Teaching", "Results"). |
| `NavItem.razor` | One row: icon + label; `Active` marks the current page (highlight + `aria-current`). |
| `SidebarUser.razor` | Signed-in user at the bottom: initials avatar, name, role, Sign out button. |
| `UserInitials.cs` | Initials for the avatar ("Sample Teacher" → "ST"); unit-tested in `tests/AdAstra.UnitTests/Shell`. |

Which rows a role sees, and which row is active for the current route, is decided by the shell layout (UI-12), not here.
