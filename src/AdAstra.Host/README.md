# AdAstra.Host

The classroom host (D-045): ASP.NET Core / Kestrel minimal APIs running inside the teacher app's process, HTTPS
only, with the host's own certificate (D-046). Lab PCs reach it over the classroom network; only this process opens
the SQLite database. References Application only; endpoints call Application services (each starts with
`Guard.Require`).

- `HostServer` — starts and stops Kestrel on a given address and port with a given certificate. Today it serves
  only `GET /api/ping`; the API (P06-08) is added endpoint by endpoint, each one inside the hidden-data contract
  test (D-049).
