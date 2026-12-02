# Third-Party Notices

Ad Astra adapts or bundles the open-source works below. Each entry says what we use, where it comes from, and its licence. When a file in `src/` is adapted from one of them, its path is added to the "Adapted in" column (from Phase 2). The full licence texts ship with the installer (Phase 9).

Status of this file: **sources recorded in Phase 1 (P01-16)**. Nothing is adapted into `src/` yet; the template captures in `design/templates/` are reference screenshots only.

| Work | Used for | Source | Licence | Adapted in |
|---|---|---|---|---|
| Tabler (HTML UI kit, Bootstrap 5) | Primary design system: layout and markup adapted into Razor components; CSS variables themed by `design/themes/themes.json` | https://github.com/tabler/tabler | MIT | bundled unmodified: `src/AdAstra.UI/wwwroot/lib/tabler/tabler.min.css` (v1.7.1) |
| Tabler Icons | Icons used by Tabler templates | https://github.com/tabler/tabler-icons | MIT | path data copied into src/AdAstra.UI/Components/Icons/Icon.razor (chevron-left, chevron-right so far; D-033) |
| Bootstrap 5 | Underlying framework of Tabler | https://github.com/twbs/bootstrap | MIT | none yet |
| Monaco Editor 0.58.0 | Code editor component | https://github.com/microsoft/monaco-editor | MIT | bundled (min build, trimmed) in src/AdAstra.UI/wwwroot/lib/monaco by tools/bundle-monaco.mjs; licence in that folder |
| Judge0 IDE | Layout reference for the student coding workspace (editor, input, output panels); no code copied | https://github.com/judge0/ide | MIT | reference only |
| shadcn/ui examples | Comparison candidate only; React + Tailwind, not reusable in Razor; no code copied | https://github.com/shadcn-ui/ui | MIT | reference only |
| Inter (font) | UI font, bundled offline; chosen by the owner 2026-10-30, D-023 (design/DESIGN.md §4) | https://github.com/rsms/inter | SIL OFL 1.1 ("Inter" is a trademark of Rasmus Andersson) | bundled: `src/AdAstra.UI/wwwroot/fonts/inter/` (variable woff2, latin + latin-ext, from @fontsource-variable/inter 5.3.0; licence `OFL.txt`) |
| JetBrains Mono (font) | Code font, bundled offline; chosen by the owner 2026-10-30, D-023 | https://github.com/JetBrains/JetBrainsMono | SIL OFL 1.1 | bundled: `src/AdAstra.UI/wwwroot/fonts/jetbrains-mono/` (variable woff2, latin + latin-ext, from @fontsource-variable/jetbrains-mono 5.3.0; licence `OFL.txt`) |
| Playwright | Developer-only visual testing tool (not shipped) | https://github.com/microsoft/playwright | Apache-2.0 | not shipped |

## Rules we follow
- The licence of each source was checked when it was recorded (template manifest `sources`; fonts via web search, to be re-verified against the upstream repository when the files are downloaded).
- Ad Astra's own branding (colours, logo, fonts) overrides a template's; we never reuse a template's logos, illustrations or brand identity.
- Before release, the copyright line and full licence text of every shipped work are copied from the upstream release actually used (Phase 9 checklist).
- Add a row here in the same commit that first adapts or bundles a new work.

Note (2026-12-01): `design/templates/wireframes/` pages load the Tabler 1.4.0 stylesheet (MIT) from jsDelivr only when a reference image is captured. Nothing from them is shipped; adopting Tabler markup into the product is covered by the Tabler row above.
