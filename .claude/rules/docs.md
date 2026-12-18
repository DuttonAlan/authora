---
paths:
  - "docs/**"
---

# Documentation

Diátaxis; `docs/README.md` is the index:
- `tutorials/`: learning by doing. The commands were run against the real container; re-run them after changing the flows they show.
- `how-to/`: task guides for operators and integrators.
- `reference/`: exact facts (every setting, endpoint, event, default and limit).
- `explanation/`: design and reasoning.

Website: VitePress builds `docs/` into https://getauthora.dev/. `.github/workflows/docs.yml` combines two versions:
- The homepage and the design (`docs/index.md`, `docs/.vitepress/`, `docs/public/`) come from `main` and go online when merged. Do not mention features there that are not released yet.
- The documentation pages and their sidebar (`docs/.vitepress/sidebar.mts`) come from the latest release, so changes to them go online with the next one.
- The build copies `examples/quick-start/compose.yaml` from `main` to https://getauthora.dev/compose.yaml (`buildEnd` in `docs/.vitepress/config.mts`). The homepage, `README.md` and the Getting started tutorial download it from there, so keep that address working.

Working on it:
- A new page must be added to the sidebar in `docs/.vitepress/sidebar.mts`.
- `docs/index.md` is the homepage, `docs/README.md` becomes `/overview`. Links that leave `docs/` are rewritten to GitHub at build time.
- Check with `npm ci && npm run build` in `docs/` (fails on dead links); preview with `npm run dev`.

To find which pages a code change affects, use the `sync-docs` skill.
