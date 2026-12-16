# src/

Application source. Each folder becomes one .NET project in Phase 2 (`dotnet new` into the existing folder; keep the README). Dependencies point inward: Desktop/UI → Application → Domain; Infrastructure and Execution implement what Application needs. See MASTER-PLAN §8.

Phase 6 added two: `AdAstra.Host` (the classroom host's HTTPS API, references Application only) and `AdAstra.LabClient`
(the lab PC's pinned client, references Application only and nothing that knows SQLite).
