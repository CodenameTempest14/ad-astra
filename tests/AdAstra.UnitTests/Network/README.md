# Network (unit tests)

Fast tests for the classroom-network rules of Phase 6 that need no server: the connection code and the pin
(D-046), and `HostContractShapeTests`, the shape half of the hidden-data contract (D-049): what a
student-facing response type may hold.
`SubmissionOutboxTests`, `LabOutboxStoreTests` and `HostLinkTests` (s105, P06-14) hold the lab PC's queue order, its
encrypted keeping, and the reconnect backoff (with `FakeTimeProvider`).
`VisibleTestRunnerTests` (s107, P06-15) hold the lab PC's Run against a scripted engine: visible tests only, each by its
own rule, compile error once, Ad Astra's failure as "could not run", cancel; and that the student view carries the rule.
Tests that start a real host are in `tests/AdAstra.IntegrationTests/Network/`.
