// Since the start-up gate (P04-UI-02c, s46) the real app opens /login (or /first-run on an empty database) instead of the shell.
// The smoke and contrast checks need the shell, so they seed one placeholder administrator into their throwaway data folder
// (tools/seed-account: the real PBKDF2 hasher) and sign in through the real sign-in page, like a person. Never a real account.
import { execFileSync } from 'node:child_process';
import path from 'node:path';

export const ACCOUNT = { user: 'smoke.admin', password: 'Smoke-Test-2026!' };

/** Creates adastra.db in the folder with ACCOUNT as first administrator. Call before starting the app. */
export function seedAccount(root, dataFolder) {
  execFileSync('dotnet', ['run', '--project', path.join(root, 'tools', 'seed-account'), '--', dataFolder, ACCOUNT.user, ACCOUNT.password], { stdio: 'ignore' });
}

/** If the page shows the sign-in form, signs in as ACCOUNT. Returns true when it did. */
export async function signInIfAsked(page) {
  if (!(await page.$('#login-username').catch(() => null))) return false;
  await page.fill('#login-username', ACCOUNT.user);
  await page.fill('#login-password', ACCOUNT.password);
  await page.press('#login-password', 'Enter');
  await page.waitForSelector('.page-header .page-title', { timeout: 20000 });   // PBKDF2 takes a moment
  return true;
}
