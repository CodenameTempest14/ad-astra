# Target: shell-content-area

`default.html` is the target for template `shell-content-area` (agent-approved under the owner's auto-pilot delegation, session s10; owner reviews at session end). The `*.png` files are generated from it by `npm run capture-targets -- shell-content-area` in the four themes. `last-pass.json` records the latest `npm run pass -- shell-content-area`.

The whole shell at 1366×768: the sidebar (Dashboard active), the top bar (breadcrumb Teaching / Dashboard, theme switcher), a page header (pretitle "Teaching", title "Dashboard", one "New assessment" button) and one card holding an empty state, all inside Tabler's `.page` / `.page-wrapper` / `.page-body` / `container-xl` / `row-cards`. It is composed from the approved sidebar, top-bar and empty-state targets plus Tabler's page-header markup. Not covered: other pages, scrolling content, narrow windows, the template's footer (not used).
