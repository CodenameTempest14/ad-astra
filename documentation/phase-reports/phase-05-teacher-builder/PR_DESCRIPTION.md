## Phase 5 (part 2, complete): Teacher Assessment Builder, sessions s77–s87

Merges `codenametempest14` into `main`. This completes Phase 5. Part 1 (s63–s76) was merged as PR #10 (`c561203`); this pull request carries everything since then. **The owner signed off Phase 5 on 2026-12-09** and confirmed the decisions of every session in this range. After the merge the tag `phase-05-complete` is created (on the owner's yes).

### What this part delivers
- **Question bank page** (`/question-bank`, P05-UI-07): personal and shared questions, filters (show / difficulty / language / tags), Open / Clone / Delete. It replaces the stand-in.
- **Assessment rules** (pure rules plus stored settings; nothing calls them for students until P07):
  - modes that only *suggest* rules (owner ruling s80); the teacher can change every one;
  - submission limit with a percentage penalty, and feedback release (`SubmissionRules`, `FeedbackRules`);
  - run limit per question (F-TCH-11b, new migration `AssessmentRunLimit`);
  - default rules per mode in System settings (F-ADM-12).
- **Scheduling** (F-TCH-09): an assessment is given to the teacher's classes, each with an opening / closing time (stored in UTC, typed in local time) and a time limit. New editor tab *Classes and schedule*.
- **Accommodations** (F-TCH-10): extra minutes or an own window per student; `AccommodationRules.Effective` gives P07 one answer. New editor tab *Accommodations*.
- **Phase close fixes (s86–s87):**
  - **Security:** Markdown autolinks (`<javascript:...>`) became live links in statements. Fixed in `StatementRenderer`; see `documentation/SECURITY.md` §11.
  - **Code review:** a student who signs in now sees a neutral placeholder on `/` instead of an error; the dashboard leaves out archived-term windows; a class the admin moved to another teacher no longer blocks schedule saves; a stored time with seconds no longer blocks saving a locked row.

### Evidence
- Build clean (warnings are errors). **`dotnet test`: 1846 of 1846 passed** (s87, log in `documentation/phase-reports/phase-05-teacher-builder/2026-12-09_s87_DOTNET_TEST.log`).
- **Full Playwright regression (s86): 35 of 35 elements, every state, 4 themes, no Mismatch.** The dashboard's new `student` state passed 12/12 (s87).
- `app-smoke` (real window): 54 PASS. `app-contrast`: 240 combinations, 0 failures.
- `/security-review` and `/code-review medium` on the whole Phase 5 diff (`f16c926..HEAD`), with fixes tested first. Mutation checks per session in each Close Report.

### Where to start reading
1. `documentation/phase-reports/phase-05-teacher-builder/PHASE_CLOSING.md`: what was built, the reviews, known limits, what P07 must do.
2. `documentation/phases/phase-05-teacher-builder.md`: every item with its evidence.
3. `src/AdAstra.Application/Assessments/`: `AssessmentService` (schedule, accommodations), `SubmissionRules.cs`, `ModeDefaults.cs`, `StatementRenderer.cs`.

### Known limits (read these before approving)
- **Nothing in Phase 5 has a student caller yet.** P07 must call `AccommodationRules.Effective`, count runs per question, and call `SubmissionRules`, `FeedbackRules` and `TestCaseVisibility.ForStudent`.
- Three small review findings are carried to P08 (settings messages over two saves, "5.0" counted as a change, a rare crash in the question editor). None harms data.
- A clone of a shared question copies its reference solution and hidden tests, on purpose (owner decision s66 #3).
- Student code is still **not sandboxed** (`documentation/SECURITY.md` §1).
- Most UI targets were approved by the agent under auto-pilot; the owner confirmed them all.
- The diff is large, mostly design captures and targets (`design/captures`, `design/targets`, including the s86 regression images). The code is in `src/` and `tests/`.

### After the review
The merge needs the owner's yes, naming `main`. Then the tag `phase-05-complete` on the merge commit, pushed only on the owner's yes.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
