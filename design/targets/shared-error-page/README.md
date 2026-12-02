# Target: shared-error-page

`default.html` and `not-found.html` are the targets for template `shared-error-page` (agent-approved under the owner's auto-pilot delegation, session s12; owner reviews at session end). The `*.png` files are generated from them by `npm run capture-targets -- shared-error-page`.

A bare centred page (Tabler `empty`, no shell): alert icon, what happened (title), why, what to do, and either the log-folder path (`default`, the start-up problem) or a "Take me home" button (`not-found`). The Tabler template's illustrations are not used (an icon instead). Not covered: the "server error" illustration variant, narrow windows, other error kinds.
