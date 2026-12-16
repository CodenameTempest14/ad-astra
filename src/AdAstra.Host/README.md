# AdAstra.Host

The classroom host (D-045): ASP.NET Core / Kestrel minimal APIs running inside the teacher app's process, HTTPS
only, with the host's own certificate (D-046). Lab PCs reach it over the classroom network; only this process opens
the SQLite database. References Application only; endpoints call Application services (each starts with
`Guard.Require`).

- `HostServer` — starts and stops Kestrel on a given address and port with a given certificate. It always serves
  `GET /api/ping`; given `HostServices`, it also serves the student API.
- `HostRuntime` (s101, P06-07) — the host as one thing: `HostServer` plus background work (the grading worker) started together (server first) and stopped together (door closed, work cancelled, waited for up to a grace period). A busy port is a `HostStartResult.Problem`, not an exception. The app starts it in `App.xaml.cs` for the Host role.
- `HostEndpoints` — the student API (P06-08), added endpoint by endpoint, each one inside the hidden-data contract
  test (D-049). So far: `POST /api/sign-in`, `POST /api/sign-out` (s93), `GET /api/my-assessments` (s94) `POST /api/attempts` (s95: start or resume an attempt), `PUT /api/drafts` (s96: save a draft) , `POST /api/submissions` (s97: submit, idempotent per attempt) and `GET /api/attempts/{id}/results` (s98: the permitted results). Each endpoint reads the request, calls one
  Application service and writes its answer; every refusal is one `HostRefusal` with a fixed sentence per code;
  session calls read `Authorization: Bearer` + `X-AdAstra-Lab-Pc` (SECURITY.md §12).
