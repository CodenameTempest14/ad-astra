# Network (integration tests)

Phase 6 tests that start a real classroom host (Kestrel on loopback, HTTPS with our own certificate) and call it
from the lab client's pinned handler or from a second process (`curl.exe`). Spikes 1 and 2 of the phase plan
live here as `HostTransportTests`.

`HiddenDataContractTests` is the sentinel half of the hidden-data contract (D-049, P06-09): hidden tests and a
reference solution made of sentinel strings go through the host's projection; no response may contain one.
Since s98 every response type is a real call over the link (results with the feedback released); the completeness
test fails on a hand-made sample. `ResultsTests` (s98) hold the results rules: own attempt, latest graded submission,
passes counted apart, the feedback release (after close: Closed or everyone's last end, accommodations included).

`NetworkSessionServiceTests` is the security core (plan step 4, s92; SECURITY.md §12): network sign-in through the P04
rules, the token (only its SHA-256 stored), sliding and maximum expiry, the lab-PC binding, one session per student,
lab-PC registration and blocking. Two tests hold two requests together with a `Barrier` in a fake password hasher, so
a race happens on every run instead of by chance.

`HostApiTests` (s93) call the student API over the real pinned HTTPS link: sign-in (status codes, one refusal body for
every account reason, body limits), sign-out (the session headers) and my assessments (s94: 200 with the own list,
401 for every session that does not count) and start attempt (s95: 200 new or resumed, 404 / 409 refusals, session
checked before the body) and save draft (s96: 200 with the host's time, one 404, 409, the two 413s, a full-length
escaped program accepted) and submit (s97: 200 receipt, the same key the same body, one 404, the three 409s, the two
413s, 8 bodies that are not a submission) and results (s98: 200, withheld fields travel as null, one 404 for 4 cases, 401). `SubmitTests` (s97) hold the submit rules: own attempt first, the re-sent key
(after deadline, close and limit too), running attempt, size, numbering and limit per question, three forced races and
two parallel runs, students only, audit. `SaveDraftTests` (s96) hold the draft rules: own attempt, own question, running attempt,
size, overwrite (race forced), students only, no audit row. `MyAssessmentsServiceTests` (s94) hold the listing rules: which assessments, whose window,
one line per assessment, order, students only. `AttemptServiceTests` (s95) hold the start rules: which assessments,
the own window, the recorded start and deadline, one attempt resumed, students only, audit. `HostTestServer` starts a host on a test
database with a fast stand-in for PBKDF2 and gives a pinned client; `HiddenDataContractTests` uses it too. Since s105 it can
stop and start again on the same port and certificate: `OutboxOverTheLinkTests` (P06-14) pull the cable mid-exam and check
that each queued submission reaches the host exactly once, in order, also after a lost answer, a lost session and the deadline.
`VisibleRunOfflineTests` (s107, P06-15) get an attempt from a real host, stop the host (a ping proves it is gone) and Run
the visible tests through the real Python engine: right, wrong-by-rule and syntax-error programs; the hidden input never reaches the engine.
`FailureOverTheLinkTests` (s108, P06-22) hold the failures the other files do not: the teacher's app restarted as a new
process (`HostTestServer.RestartAsNewProcessAsync`: new services, same database, certificate and port), the lab app restarted
while the cable is out on a PC whose clock runs 5 h ahead, another host (another certificate) on the host's port mid-exam,
and a lab PC clock outside the certificate's dates.
`ClassroomExamEndToEndTests` (s109, P06-20): one Exam from start to end with THREE lab PCs (own PC names, students, encrypted
draft folders and engines) working at the same time through the lab PC's real client stack, against a host made the way the
app makes it (certificate store, `HostRuntime`, grading worker, real Python). Each student gets only their own marks (worked out
by hand); nobody reads or submits into another's attempt; a copied token ends the session (sign in again: same attempt and key);
the time runs out at each student's own deadline (15 extra minutes for one). Time passes 5 minutes at a time with every lab PC
calling the host, because a session ends after 60 minutes with no call (D-047).
`ClassroomLoadTests` (s110, P06-21, trait `Load`): 40 lab PCs (LAB-01..LAB-40, own pinned client each, so own TLS connection)
sign in and start, then ALL press Submit at the same moment through their outbox; every receipt must come within one minute,
the grading queue must drain (5-minute bound) and every mark be right (half the class right, half half-right). Two set-ups:
the app's own defaults and a small teacher PC (2 workers, 2 engine slots). The numbers go to the test output and, when
`ADASTRA_LOAD_REPORT` names a file, to that file. The class runs ALONE (`LoadCollection`, parallel running off) because at
full speed it made other timing tests beside it fail.

`PackageExportTests` (s113, P06-16) hold the teacher's export of an assessment package: contents and file name, no hidden
test or solution in the opened package or the file, a new package each time, the audit row, and the refusals (draft,
closed, another teacher, missing assessment or class, a class not given, short passphrase, no permission).
