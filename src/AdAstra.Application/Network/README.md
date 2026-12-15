# Network (Application)

Phase 6 classroom network: rules and contracts shared by the host and the lab client, with no server or
socket code (D-045..D-049).

- `ConnectionCode` — the code a lab PC types to trust the host: the first 80 bits of the SHA-256 of the host
  certificate, in Crockford base32 (`XXXX-XXXX-XXXX-XXXX`). The client accepts a server only on an exact match.
- `HostContracts` — the requests a lab PC sends and the responses the host sends back. Every response
  implements `IHostResponse`; the hidden-data contract test (D-049) checks every one of them.
- `IHostClient` — the lab PC's way to the host; each call answers a `HostCallResult<T>` (a response, or
  unreachable / wrong host / signed out / refused). The HTTPS implementation comes with the first endpoint.
- `StudentProjection` — the one way stored assessment rows become what a student receives: frozen copy
  only, tests through `TestCaseVisibility.ForStudent` (hidden tests only counted), no reference solution.
