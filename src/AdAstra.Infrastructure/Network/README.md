# Network (Infrastructure)

Phase 6 code that touches certificates and sockets (D-046):

- `HostCertificate` — makes the host's self-signed certificate (ECDSA P-256, valid 10 years, server authentication).
  `CreatePkcs12` gives the bytes the store keeps.
- `HostCertificateStore` (s101) — keeps that certificate and its key in `host-certificate.dat`, DPAPI-protected for the current Windows user; made once, loaded at every start; an unreadable file is reported, never replaced.
- `PinnedHostHandler` — the lab client's `SocketsHttpHandler`: accepts a server only when its certificate matches
  the connection code (`ConnectionCode.Matches`), whatever Windows thinks of the chain; refuses everything else.
