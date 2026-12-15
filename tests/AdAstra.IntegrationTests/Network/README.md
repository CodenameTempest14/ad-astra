# Network (integration tests)

Phase 6 tests that start a real classroom host (Kestrel on loopback, HTTPS with our own certificate) and call it
from the lab client's pinned handler or from a second process (`curl.exe`). Spikes 1 and 2 of the phase plan
live here as `HostTransportTests`.
