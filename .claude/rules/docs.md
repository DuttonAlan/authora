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

Website: VitePress builds `docs/` into https://getauthora.dev/. It is published only with a release, so it shows the latest release, not `main`.
- A new page must be added to the sidebar in `docs/.vitepress/config.mts`.
- `docs/index.md` is the homepage, `docs/README.md` becomes `/overview`. Links that leave `docs/` are rewritten to GitHub at build time.
- Check with `npm ci && npm run build` in `docs/` (fails on dead links); preview with `npm run dev`.

To find which pages a code change affects, use the `sync-docs` skill.
