# Target: host-network-settings

Section template `host-network-settings` (P06-UI-03, s111): the teacher PC's place on the classroom network. It is the third group, **Classroom network**, of the System settings page (administrator shell, **Settings** row active), drawn from the Approved Tabler settings layout (a list of setting groups on the left, cards on the right). The HTML files were taken from the rendered specimen (`Pages/Specimens/HostNetworkSettingsDefault.razor`) and looked at against the template; the `*.png` files come from `npm run capture-targets -- host-network-settings`; `last-pass.json` records the latest `npm run pass`.

| State | Shows |
|---|---|
| `default` | host running: one address, port 47443, connection code, 18 lab PCs signed in; firewall rule open |
| `firewall-not-set` | no firewall rule: red badge and the exact command to run as administrator |
| `not-running` | the host did not start (port busy): red alert with the reason, no port or code, firewall not checked |
| `no-network` | running but this PC has no classroom address: the note in place of the address |

Differences from the template: read-only (no Save / Discard on this group), no Regenerate button and no Copy buttons (not approved features), lab PCs are counted, not listed (P06-UI-06 lists them). Approved by the agent under auto-pilot (s111); the owner reviews (see `approved.json`).
