# Components/Lab

What a lab PC (Student role, D-048) shows. A lab PC has no database, so nothing here may ask for a service that reads one
(the composition root in `App.xaml.cs` registers none in that role).

- `LabConnect` (s104, P06-UI-01) — the first screen of a lab PC: owns a `LabConnectViewModel` (Application/Network; all the
  rules, tested without a window) and shows it through `LabConnectPanel`. `AppRoot` shows it instead of the router when the
  role is Student. It replaces the s102 stand-in.
- `LabConnectPanel` — template `lab-connect-to-host` (Tabler 2-step verification code): the teacher PC's address and the
  connection code in four boxes of four (a paste runs on into the next boxes), Connect; a failed link shows the danger alert
  with what to do; connected shows the address and Connect to another PC. Presentational: the specimen
  (`Pages/Specimens/LabConnectToHostDefault.razor`) passes fixed states for the UI-GATE pass.
