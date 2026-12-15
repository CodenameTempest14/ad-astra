# Network (integration tests)

Phase 6 tests that start a real classroom host (Kestrel on loopback, HTTPS with our own certificate) and call it
from the lab client's pinned handler or from a second process (`curl.exe`). Spikes 1 and 2 of the phase plan
live here as `HostTransportTests`.

`HiddenDataContractTests` is the sentinel half of the hidden-data contract (D-049, P06-09): hidden tests and a
reference solution made of sentinel strings go through the host's projection; no response may contain one.
Each new endpoint replaces its `PendingEndpoint` case with a real call.
