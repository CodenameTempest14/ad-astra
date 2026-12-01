// Shared settings for the UI-GATE tools (D-032): where targets live, how files are named, which themes exist.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

export const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..');
export const targetsDir = path.join(repoRoot, 'design', 'targets');
export const VIEWPORT = { width: 1366, height: 768 };
export const VIEWPORT_NAME = `${VIEWPORT.width}x${VIEWPORT.height}`;

const themesConfig = JSON.parse(fs.readFileSync(path.join(repoRoot, 'design', 'themes', 'themes.json'), 'utf8'));
export const themes = Object.entries(themesConfig.themes).map(([id, t]) => ({ id, base: t.base, label: t.label }));

/** "--name value" from an argument list; removes both from the list. */
export function takeFlag(args, name, fallback) {
  const i = args.indexOf(name);
  return i >= 0 ? args.splice(i, 2)[1] : fallback;
}
/** "--name" without a value; removes it from the list. */
export function takeSwitch(args, name) {
  const i = args.indexOf(name);
  if (i >= 0) args.splice(i, 1);
  return i >= 0;
}

/** Target states of an element: the names of the .html files in design/targets/<id>/ (without ".html"). */
export function targetStates(id) {
  const dir = path.join(targetsDir, id);
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).filter((f) => f.endsWith('.html')).map((f) => f.slice(0, -5)).sort();
}

export const targetImage = (id, state, themeId) => path.join(targetsDir, id, `${state}__${themeId}__${VIEWPORT_NAME}.png`);

/** design/targets/approved.json: the owner's one-time approval of a target against its template (D-032). */
export function readApprovals() {
  const file = path.join(targetsDir, 'approved.json');
  return fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, 'utf8')) : {};
}
