# Target: lab-connect-to-host

The targets for page template `lab-connect-to-host` (Tabler 2-step verification code: logo above a card-md, centred title and sentence, a short code in separate boxes, one primary action, a line under the card). P06-UI-01, s104: what a lab PC (Student role) shows first.

| State | What it shows |
|---|---|
| `default.html` | the empty form: address of the teacher's PC, connection code in four boxes of four, Connect |
| `invalid.html` | refused before anything is sent: `http://` address and a 10-character code, each with its message under the field |
| `unreachable.html` | filled in, the host did not answer: danger alert with what to check |
| `wrong-host.html` | filled in, the certificate does not match the code: danger alert |
| `connected.html` | the same card: connected to `192.168.1.10:47443`, Connect to another PC |

Ad Astra changes: no "don't ask again" box (nothing is stored on a lab PC, P06-13), no Cancel. The code boxes are 5.5 rem with 0.9375 rem dashes so the row fills the field exactly in whole pixels.

The pages were written by a scratch generator in s104 (same markup for every state); the `*.png` files come from `npm run capture-targets -- lab-connect-to-host` in the four themes. `last-pass.json` records the latest `npm run pass -- lab-connect-to-host`.
