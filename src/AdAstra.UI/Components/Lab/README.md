# Components/Lab

What a lab PC (Student role, D-048) shows. A lab PC has no database, so nothing here may ask for a service that reads one
(the composition root in `App.xaml.cs` registers none in that role).

- `LabStandIn` (s102) — a temporary screen until P06-UI-01 `lab-connect-to-host` is built: the empty-state template in a card
  on a bare centred page. `AppRoot` shows it instead of the router when the role is Student.
