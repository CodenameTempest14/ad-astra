# Network (Infrastructure)

Phase 6 code that touches certificates and sockets (D-046):

- `HostCertificate` — makes the host's self-signed certificate (ECDSA P-256, valid 10 years, server authentication).
  `CreatePkcs12` gives the bytes the store keeps.
- `HostCertificateStore` (s101) — keeps that certificate and its key in `host-certificate.dat`, DPAPI-protected for the current Windows user; made once, loaded at every start; an unreadable file is reported, never replaced.
- `PinnedHostHandler` moved to `src/AdAstra.LabClient` in s102: the lab PC's code must not need this database layer.
- `LocalHostAddresses` and `NetshFirewallProbe` (s111, P06-UI-03) — this PC's private IPv4 addresses (adapters that are up), and a read-only `netsh advfirewall firewall show rule` (never adds or changes a rule; a missing netsh or a timeout is null = *Not checked*).
