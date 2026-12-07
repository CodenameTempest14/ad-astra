# Target: change-password-dialog

Component template `change-password-dialog` (P04-UI-03), variant **"Required at first sign-in (cannot be closed)"** of the Approved wireframe, drawn over the `teacher-account-management` default page frame (blurred behind the dialog, so the page behind does not matter and no second frame has to be kept in step). The `*.png` files come from `npm run capture-targets -- change-password-dialog`; `last-pass.json` records the latest `npm run pass`. The HTML files were written by a one-off generator (s49, not kept); edit the HTML.

| State | Shows |
|---|---|
| `default` | empty: all five rules as empty circles, no strength text, Save disabled |
| `typing` | "orbit": strength Weak, "At least 8 characters (5 so far)", lowercase ticked, Save disabled |
| `mismatch` | every rule met (Strong), confirmation different: red field and "The two passwords are different.", Save enabled |

Approved by the agent under auto-pilot (s49); the owner reviews (see `approved.json`).

## What differs from the wireframe (decisions, s49)

- **The "from the account menu" variant is not built here** (current password, Cancel, X): it comes with the account menu, which no checklist item has yet.
- **The confirm field has the show/hide eye too** (it is the same `PasswordField` component), the wireframe's has none.
- **The rule "An uppercase and a lowercase letter" is two rules** (D-041 lists them separately, the service reports them separately); five lines, not four.
- **No current-password field**: the person has just signed in with the temporary password (see `AuthenticationService.ChooseNewPasswordAsync`).
- **Found by this pass:** `PasswordField` with `Invalid` set only wrote `aria-invalid`, so an invalid password field never got Tabler's red border and icon. Fixed test-first; the `password-field` target ("Wrong password" card) had been drawn with the same bug and was re-captured and re-passed.
