# Target: toast

`default.html` is the target for template `toast` (agent-approved under the owner's auto-pilot delegation, session s05; owner reviews at session end). The `*.png` files are generated from it by `npm run capture-targets -- toast` in the four themes. `last-pass.json` records the latest `npm run pass -- toast`.

The target lays the toasts out from the top-left, not in the real bottom-right corner. Only ONE toast is shown (owner decision, s05): with three stacked toasts the pass failed (0.67–1.22 %) because the app lays out fractionally at 125 % Windows scaling and the error adds up per toast; one toast matches (0.14–0.31 %). Also at 125 % scaling the app's right and bottom edges land on fractions of a pixel (measured: 0.4 px right shift), which makes any right- or bottom-anchored element differ from a plain-browser target. So the corner placement done by `ToastHost` (`position-fixed bottom-0 end-0`) is not covered by the pass.
