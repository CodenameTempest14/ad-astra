# Target: connection-status-indicator

The targets for component template `connection-status-indicator` (Tabler signal bars with a label). P06-UI-02, s106: the lab PC's link to the teacher's PC and how many submissions wait on this PC. Each page shows the component alone in a card, still (the real component pulses while reconnecting; a pulse cannot be compared).

| State | What it shows |
|---|---|
| `online.html` | green, three bars, "Online" |
| `reconnecting.html` | amber, one bar, "Reconnecting…" (pulses in the app) |
| `offline-queued.html` | red, one bar, "Offline – 2 queued" |
| `wrong-host.html` | red, no bars, "Wrong PC" (D-046: nothing retries it) |

Ad Astra changes: the template shows priority levels; here the bars show the link (3 online, 1 down, 0 wrong host) and the words carry the state, so colour is never the only signal. The pages were written by a scratch generator in s106; the `*.png` files come from `npm run capture-targets -- connection-status-indicator` in the four themes. `last-pass.json` records the latest `npm run pass -- connection-status-indicator`.
