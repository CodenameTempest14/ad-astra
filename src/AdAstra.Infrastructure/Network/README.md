# Network (Infrastructure)

Phase 6 code that touches certificates and sockets (D-046):

- `HostCertificate` — makes the host's self-signed certificate (ECDSA P-256, valid 10 years, server authentication).
  Storing it protected with DPAPI comes with the security-core step.
- `PinnedHostHandler` — the lab client's `SocketsHttpHandler`: accepts a server only when its certificate matches
  the connection code (`ConnectionCode.Matches`), whatever Windows thinks of the chain; refuses everything else.
