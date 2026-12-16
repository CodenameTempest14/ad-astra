# Network (unit tests)

Fast tests for the classroom-network rules of Phase 6 that need no server: the connection code and the pin
(D-046), and `HostContractShapeTests`, the shape half of the hidden-data contract (D-049): what a
student-facing response type may hold.
`SubmissionOutboxTests`, `LabOutboxStoreTests` and `HostLinkTests` (s105, P06-14) hold the lab PC's queue order, its
encrypted keeping, and the reconnect backoff (with `FakeTimeProvider`).
Tests that start a real host are in `tests/AdAstra.IntegrationTests/Network/`.
