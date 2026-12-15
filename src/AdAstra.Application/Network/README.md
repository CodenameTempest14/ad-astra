# Network (Application)

Phase 6 classroom network: rules and contracts shared by the host and the lab client, with no server or
socket code (D-045..D-049).

- `ConnectionCode` — the code a lab PC types to trust the host: the first 80 bits of the SHA-256 of the host
  certificate, in Crockford base32 (`XXXX-XXXX-XXXX-XXXX`). The client accepts a server only on an exact match.
