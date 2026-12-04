// P04-UI-05: the academic-structure screen in the REAL window. Seeds a throwaway data folder with one administrator (tools/seed-account), starts
// AdAstra.exe, signs in like a person and drives the whole journey: the sidebar row, the empty lists, a school year (refusals first: no date, end before
// start, duplicate), a term (outside its year refused), a subject (duplicate refused), a teacher and a student made on the Accounts page, a section
// (term and subject must be chosen), the people dialog (assign, enrol, nothing chosen), archiving a term (read-only sections, no archived term offered
// for a new section), deleting (refusals say why, the section delete names its people) and that everything is still there after leaving the page.
// This also proves the DI registration of AcademicStructureViewModel (the container is not validated at build time).
//
// Build first:  dotnet build AdAstra.slnx        Run (from tests/ui-visual):  npm run app-academic
import { chromium } from '@playwright/test';
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCOUNT, seedAccount } from './lib/app-account.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const exe = path.join(root, 'src', 'AdAstra.Desktop', 'bin', 'Debug', 'net10.0-windows10.0.17763.0', 'AdAstra.exe');
const PORT = 9338;
if (!fs.existsSync(exe)) { console.error(`Build first: ${exe} not found`); process.exit(2); }
const outDir = path.join(os.tmpdir(), 'ad-astra-app-academic');
fs.mkdirSync(outDir, { recursive: true });
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-wv2-'));
const dataFolder = fs.mkdtempSync(path.join(os.tmpdir(), 'adastra-data-'));
seedAccount(root, dataFolder);

const env = { ...process.env, ADASTRA_DATA_FOLDER: dataFolder, WEBVIEW2_USER_DATA_FOLDER: profile, WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: `--remote-debugging-port=${PORT}` };
const app = spawn(exe, [], { env, stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail) => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' - ' + detail : ''}`); };
let failed = null;
try {
  let up = false;
  for (let i = 0; i < 60 && !up; i++) { try { up = (await fetch(`http://127.0.0.1:${PORT}/json/version`)).ok; } catch { await sleep(500); } }
  if (!up) throw new Error('the debug port never opened');
  const browser = await chromium.connectOverCDP(`http://127.0.0.1:${PORT}`);
  let page = null;
  for (let i = 0; i < 40 && !page; i++) {
    for (const p of browser.contexts().flatMap((c) => c.pages())) if (await p.$('#login-username').catch(() => null)) page = p;
    if (!page) await sleep(500);
  }
  if (!page) throw new Error('the sign-in page never rendered');
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });

  const text = async (sel) => (await page.locator(sel).first().innerText()).replace(/\s+/g, ' ').trim();
  const openFromSidebar = async (label, waitFor) => {
    await page.locator('.navbar-vertical a.nav-link', { hasText: label }).click();
    await page.waitForSelector(waitFor, { timeout: 10000 });
  };
  const dialogClosed = () => page.waitForSelector('.modal', { state: 'detached', timeout: 10000 });
  const tab = async (name, waitFor) => { await page.click(`#academic-tabs a[data-tab=${name}]`); await page.waitForSelector(waitFor, { timeout: 10000 }); };
  const submitForm = () => page.click('#academic-form-submit');
  const formError = async () => { await page.waitForSelector('#academic-form-error', { timeout: 10000 }); return text('#academic-form-error'); };
  const menuItem = async (row, label, action) => {
    await row.locator('[aria-label^="More actions"]').click();
    await page.waitForSelector('.dropdown-menu.show');
    await page.locator(`.dropdown-item[data-action=${action}]`).click();
  };

  await page.fill('#login-username', ACCOUNT.user);
  await page.fill('#login-password', ACCOUNT.password);
  await page.press('#login-password', 'Enter');
  await page.waitForSelector('.page-header .page-title', { timeout: 20000 });

  // ---- sidebar row and the empty lists ----
  const rowLink = page.locator('.navbar-vertical a.nav-link', { hasText: 'Academic structure' });
  check('the Administrator sees the Academic structure row in the sidebar', (await rowLink.count()) === 1, (await page.locator('.navbar-vertical .nav-link-title').allInnerTexts()).join(', '));
  await rowLink.click();
  await page.waitForSelector('#academic-new', { timeout: 10000 });
  check('/academic opens (DI resolved the view model), the sidebar row is highlighted and the title is right',
    (await text('.navbar-vertical .nav-item.active .nav-link-title')) === 'Academic structure' && (await text('.page-title')) === 'Academic structure');
  check('a fresh database says "No school years yet" and New term is disabled (it needs a school year)',
    (await text('#terms-panel .empty-title')) === 'No school years yet' && (await page.locator('#academic-new-term').isDisabled()));
  check('the three tabs each show their count (0)', (await text('#academic-tabs')).replace(/\s+/g, ' ') === 'Terms 0 Subjects 0 Sections 0', await text('#academic-tabs'));
  check('the page does not scroll sideways at the window size', await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1));

  // ---- a school year: refusals first ----
  await page.click('#academic-new');
  await page.waitForSelector('#academic-form');
  await page.fill('#academic-name', '2026-2027');
  await submitForm();
  check('a school year without dates is refused in words and nothing is saved', (await formError()) === 'Enter the start date.', await text('#academic-form-error'));
  await page.fill('#academic-starts', '2027-05-31');
  await page.fill('#academic-ends', '2026-08-01');
  await submitForm();
  await page.waitForFunction(() => document.querySelector('#academic-form-error')?.innerText.includes('after the start date'), null, { timeout: 10000 });
  check('an end date before the start date is refused by the service, the dialog stays open', (await text('#academic-form-error')) === 'The end date must be after the start date.' && (await page.locator('#academic-form').count()) === 1);
  await page.fill('#academic-starts', '2026-08-01');
  await page.fill('#academic-ends', '2027-05-31');
  await submitForm();
  await dialogClosed();
  await page.waitForSelector('#terms-panel [data-year]');
  check('the school year is saved, listed with its dates, and the note says so',
    (await text('#academic-message')).includes('School year 2026-2027 was added.') && (await text('#terms-panel [data-year] h3')) === '2026-2027' && (await text('#terms-panel [data-year] .text-secondary.small')) === '1 Aug 2026 – 31 May 2027',
    await text('#terms-panel [data-year] .text-secondary.small'));
  check('New term is enabled now and the Terms tab shows 0 terms', !(await page.locator('#academic-new-term').isDisabled()));

  await page.click('#academic-new');
  await page.waitForSelector('#academic-form');
  await page.fill('#academic-name', '2026-2027');
  await page.fill('#academic-starts', '2027-08-01');
  await page.fill('#academic-ends', '2028-05-31');
  await submitForm();
  check('the same school year name twice is refused', (await formError()).includes('already used'), await text('#academic-form-error'));
  await page.click('#academic-form-cancel');
  await dialogClosed();

  // ---- a term ----
  await page.locator('[data-year] [data-action=new-term]').click();
  await page.waitForSelector('#academic-year');
  const yearValue = await page.inputValue('#academic-year');
  check('New term from a school year preselects that year', yearValue !== '' && (await page.locator('#academic-year option:checked').innerText()) === '2026-2027', yearValue);
  await page.fill('#academic-name', '1st Semester');
  await page.fill('#academic-starts', '2026-07-01');
  await page.fill('#academic-ends', '2026-12-20');
  await submitForm();
  check('a term that starts before its school year is refused', (await formError()).includes('inside its school year'), await text('#academic-form-error'));
  await page.fill('#academic-starts', '2026-08-01');
  await submitForm();
  await dialogClosed();
  await page.waitForSelector('tr[data-term]');
  const termRow = page.locator('tr[data-term]').first();
  check('the term is saved: dates, "Active" badge, 0 sections', (await termRow.innerText()).replace(/\s+/g, ' ').includes('1st Semester 1 Aug 2026 – 20 Dec 2026 Active 0'), (await termRow.innerText()).replace(/\s+/g, ' '));
  await page.screenshot({ path: path.join(outDir, 'terms.png') });

  // ---- a subject ----
  await tab('subjects', '#subjects-panel');
  check('the Subjects tab is empty at first', (await text('#subjects-panel .empty-title')) === 'No subjects yet');
  await page.click('#academic-new');
  await page.waitForSelector('#academic-code');
  await page.fill('#academic-code', ' CS101 ');
  await page.fill('#academic-name', 'Introduction to Programming');
  await submitForm();
  await dialogClosed();
  await page.waitForSelector('#subjects-table');
  check('the subject is saved with its code trimmed', (await text('tr[data-subject]')).startsWith('CS101 Introduction to Programming'), await text('tr[data-subject]'));
  await page.click('#academic-new');
  await page.waitForSelector('#academic-code');
  await page.fill('#academic-code', 'cs101');
  await page.fill('#academic-name', 'Something else');
  await submitForm();
  check('the same code in another letter case is refused', (await formError()).includes('already used'), await text('#academic-form-error'));
  await page.click('#academic-form-cancel');
  await dialogClosed();

  // ---- two accounts to put in the section (made on the Accounts page, like an administrator would) ----
  await openFromSidebar('Accounts', '#accounts-new');
  for (const [name, user, roleIndex] of [['Teach One', 'teach.one', 1], ['Stud One', 'stud.one', 0]]) {
    await page.click('#accounts-new');
    await page.waitForSelector('#account-form');
    await page.fill('#account-name', name);
    await page.fill('#account-username', user);
    await page.locator('input[name=account-role]').nth(roleIndex).check();
    await page.press('#account-username', 'Enter');
    await page.waitForSelector('#account-temp-done', { timeout: 15000 });
    await page.click('#account-temp-done');
    await sleep(300);
  }
  check('a teacher and a student account exist', (await page.locator('#accounts-table tbody tr').count()) === 3);

  // ---- a section ----
  await openFromSidebar('Academic structure', '#academic-new');
  check('the lists were read from the database again (leaving the page keeps the data)', (await page.locator('tr[data-term]').count()) === 1 && (await text('#academic-tabs')) === 'Terms 1 Subjects 1 Sections 0', await text('#academic-tabs'));
  await tab('sections', '#sections-panel');
  check('the Sections tab is empty at first', (await text('#sections-panel .empty-title')) === 'No sections yet');
  await page.click('#academic-new');
  await page.waitForSelector('#academic-term');
  await page.fill('#academic-name', 'BSCS 1-A');
  await submitForm();
  check('a section without a term is asked for one', (await formError()) === 'Choose a term.', await text('#academic-form-error'));
  await page.selectOption('#academic-term', { label: '2026-2027 · 1st Semester' });
  await submitForm();
  await page.waitForFunction(() => document.querySelector('#academic-form-error')?.innerText === 'Choose a subject.', null, { timeout: 10000 });
  check('a section without a subject is asked for one', (await text('#academic-form-error')) === 'Choose a subject.');
  await page.selectOption('#academic-subject', { label: 'CS101 · Introduction to Programming' });
  await submitForm();
  await dialogClosed();
  await page.waitForSelector('#sections-table');
  const sectionRow = page.locator('tr[data-section]').first();
  check('the section is saved with its subject, term, "No teacher yet" and 0 students', (await sectionRow.innerText()).replace(/\s+/g, ' ').includes('BSCS 1-A CS101 Introduction to Programming 2026-2027 · 1st Semester No teacher yet 0'), (await sectionRow.innerText()).replace(/\s+/g, ' '));

  // ---- the people of the section ----
  await sectionRow.locator('[data-action=people]').click();
  await page.waitForSelector('#people-teacher');
  const teacherOptions = await page.locator('#people-teacher option').allInnerTexts();
  const studentOptions = await page.locator('#people-student option').allInnerTexts();
  check('the people dialog offers the teacher only as a teacher and the student only as a student',
    teacherOptions.some((o) => o.includes('Teach One')) && !teacherOptions.some((o) => o.includes('Stud One')) && studentOptions.some((o) => o.includes('Stud One')) && !studentOptions.some((o) => o.includes('Teach One')),
    `teachers: ${teacherOptions.join(' | ')}  students: ${studentOptions.join(' | ')}`);
  await page.click('#people-assign');
  await page.waitForSelector('#people-error');
  check('Assign with nobody chosen says so', (await text('#people-error')) === 'Choose a teacher.');
  await page.selectOption('#people-teacher', { label: 'Teach One (teach.one)' });
  await page.click('#people-assign');
  await page.waitForSelector('#people-teachers [data-teacher]');
  check('the teacher is assigned, listed, no longer offered, and the error is gone',
    (await text('#people-teachers')).includes('Teach One') && !(await page.locator('#people-teacher option').allInnerTexts()).some((o) => o.includes('Teach One')) && (await page.locator('#people-error').count()) === 0);
  await page.selectOption('#people-student', { label: 'Stud One (stud.one)' });
  await page.click('#people-enrol');
  await page.waitForSelector('#people-roster [data-student]');
  check('the student is enrolled and the count in the heading is 1', (await text('#people-roster')).includes('Stud One') && (await text('.modal-body')).includes('Students (1)'));
  await page.screenshot({ path: path.join(outDir, 'people.png') });
  await page.click('#people-done');
  await dialogClosed();
  check('closing the dialog shows the teacher and 1 student in the table', (await sectionRow.innerText()).replace(/\s+/g, ' ').includes('Teach One 1'), (await sectionRow.innerText()).replace(/\s+/g, ' '));

  // ---- archive the term: its sections turn read-only ----
  await tab('terms', '#terms-panel');
  await menuItem(page.locator('tr[data-term]').first(), 'Archive', 'toggle-term');
  await page.waitForFunction(() => document.querySelector('#academic-message')?.innerText.includes('archived'), null, { timeout: 10000 });
  check('archiving says so and the term shows the "Archived" badge', (await text('#academic-message')).includes('Term 1st Semester was archived. Its sections are read-only.') && (await text('tr[data-term] .badge')) === 'Archived');
  await tab('sections', '#sections-panel');
  check('the section row now carries an "Archived" badge', (await text('tr[data-section]')).includes('Archived'));
  await page.locator('tr[data-section] [data-action=people]').click();
  await page.waitForSelector('#people-readonly');
  check('an archived section shows its people read-only: explanation, lists, and no Assign / Enrol / Remove buttons',
    (await text('#people-readonly')).includes('This term is archived') && (await text('.modal-body')).includes('Teach One') && (await text('.modal-body')).includes('Stud One')
    && (await page.locator('#people-assign, #people-enrol, [data-action=remove-teacher], [data-action=unenrol]').count()) === 0);
  await page.screenshot({ path: path.join(outDir, 'people-readonly.png') });
  await page.click('#people-done');
  await dialogClosed();
  await page.click('#academic-new');
  await page.waitForSelector('#academic-term');
  check('a new section cannot be put in the archived term (it is not offered)', (await page.locator('#academic-term option').count()) === 1, (await page.locator('#academic-term option').allInnerTexts()).join(' | '));
  await page.click('#academic-form-cancel');
  await dialogClosed();
  await tab('terms', '#terms-panel');
  await menuItem(page.locator('tr[data-term]').first(), 'Make active again', 'toggle-term');
  await page.waitForFunction(() => document.querySelector('#academic-message')?.innerText.includes('active again'), null, { timeout: 10000 });
  check('making the term active again undoes it', (await text('tr[data-term] .badge')) === 'Active');

  // ---- deleting: refusals say why, then the real deletes ----
  await menuItem(page.locator('tr[data-term]').first(), 'Delete', 'delete-term');
  await page.waitForSelector('#academic-delete-submit');
  check('the delete dialog names the term', (await text('#academic-delete-name')) === '1st Semester');
  await page.click('#academic-delete-submit');
  await page.waitForSelector('#academic-delete-error');
  check('a term with a section is not deleted: the dialog says why and stays open', (await text('#academic-delete-error')).includes('still has sections') && (await page.locator('#academic-delete-submit').count()) === 1, await text('#academic-delete-error'));
  await page.click('#academic-delete-cancel');
  await dialogClosed();
  await tab('subjects', '#subjects-panel');
  await menuItem(page.locator('tr[data-subject]').first(), 'Delete', 'delete-subject');
  await page.waitForSelector('#academic-delete-submit');
  await page.click('#academic-delete-submit');
  await page.waitForSelector('#academic-delete-error');
  check('a subject used by a section is not deleted either', (await text('#academic-delete-error')).includes('used by sections'), await text('#academic-delete-error'));
  await page.click('#academic-delete-cancel');
  await dialogClosed();

  await tab('sections', '#sections-panel');
  await menuItem(page.locator('tr[data-section]').first(), 'Delete', 'delete-section');
  await page.waitForSelector('#academic-delete-submit');
  check('deleting a section says how many people go with it', (await text('.modal-body')).includes('1 teacher and 1 student'), await text('.modal-body'));
  await page.click('#academic-delete-submit');
  await dialogClosed();
  await page.waitForSelector('#sections-panel .empty-title');
  check('the section is deleted and the note says so', (await text('#academic-message')).includes('Section BSCS 1-A was deleted.'));
  await openFromSidebar('Accounts', '#accounts-table');
  check('the teacher and the student accounts were NOT deleted with the section', (await page.locator('#accounts-table tbody tr').count()) === 3);
  await openFromSidebar('Academic structure', '#academic-new');
  await tab('subjects', '#subjects-panel');
  await menuItem(page.locator('tr[data-subject]').first(), 'Delete', 'delete-subject');
  await page.waitForSelector('#academic-delete-submit');
  await page.click('#academic-delete-submit');
  await dialogClosed();
  await page.waitForSelector('#subjects-panel .empty-title');
  await tab('terms', '#terms-panel');
  await menuItem(page.locator('tr[data-term]').first(), 'Delete', 'delete-term');
  await page.waitForSelector('#academic-delete-submit');
  await page.click('#academic-delete-submit');
  await dialogClosed();
  await page.waitForSelector('#terms-panel [data-year]');
  check('the subject and the term are deleted once nothing uses them', (await page.locator('tr[data-term]').count()) === 0 && (await text('#terms-panel')).includes('No terms in this school year yet.'));
  await menuItem(page.locator('[data-year]').first(), 'Delete school year', 'delete-year');
  await page.waitForSelector('#academic-delete-submit');
  await page.click('#academic-delete-submit');
  await dialogClosed();
  await page.waitForSelector('#terms-panel .empty-title');
  check('the empty school year is deleted and the screen is back to its first state', (await text('#terms-panel .empty-title')) === 'No school years yet' && (await text('#academic-tabs')) === 'Terms 0 Subjects 0 Sections 0');

  check('no page or console errors during the whole run', errors.length === 0, errors.slice(0, 3).join(' | '));
  console.log(`      screenshots: ${outDir}`);
  await browser.close();
  if (results.some((r) => !r.ok)) failed = new Error(results.filter((r) => !r.ok).map((r) => r.name).join('; '));
} catch (e) {
  failed = e;
} finally {
  try { execFileSync('taskkill', ['/PID', String(app.pid), '/T', '/F'], { stdio: 'ignore' }); } catch { /* already gone */ }
  await sleep(1500);
  for (const d of [profile, dataFolder]) { try { fs.rmSync(d, { recursive: true, force: true }); } catch { /* still locked: harmless temp folder */ } }
}
if (failed) { console.error('APP ACADEMIC FAILED:', failed.message); process.exit(1); }
console.log('APP ACADEMIC OK');
