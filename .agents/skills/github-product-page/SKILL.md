---
name: github-product-page
description: Runbook for maintaining and upgrading Pilgrim Cleaner's GitHub Pages product site (docs/), README.md, screenshots, Winget live install badges/CTAs, OpenGraph/SEO metadata, and .github community templates.
---

# GitHub Presence & Product Page Runbook

Use this workflow when upgrading Pilgrim Cleaner's GitHub landing page (`https://inectha.github.io/Pilgrim-Cleaner/`), `README.md`, or community templates.

## Step 1 — Audit Current Assets & Facts
Read:
- `Directory.Build.props` (current version)
- `README.md`
- `docs/index.html`, `docs/styles.css`, `docs/.nojekyll`
- List `docs/screenshots/` and `docs/assets/`
- `.github/ISSUE_TEMPLATE/*.yml` and `.github/PULL_REQUEST_TEMPLATE.md`

Verify live Winget state (read-only): `PilgrimSoftware.PilgrimCleaner` is merged via `microsoft/winget-pkgs#486301`.

## Step 2 — Check Visual, Brand & Honesty Standards
1. **Material 3 Cobalt + Acrylic Alignment:** Flag and harmonize any legacy `#00E5FF` / `#00FF9D` accents toward the current palette (`#0B57D0`, `#2575FC`, `#4C8DF6`, `#A8C7FA`, `#D3E3FD`, `#81C995`, dark slate-navy surfaces).
2. **Winget CTA:** Keep `winget install PilgrimSoftware.PilgrimCleaner` prominent with a working, accessible copy button — remove stale "initial submission PR" phrasing.
3. **Truthfulness:** Verify every feature claim, safety guarantee, CLI profile/flag, and screenshot matches current code (cross-check with `security-auditor` and `sysadmin-cli-dev` when unsure). Never add fake download counters, stars, or testimonials.
4. **Zero Tracking:** Never add analytics, cookies, tracking pixels, or unnecessary third-party scripts/CDNs that violate Pilgrim Cleaner's privacy stance.

## Step 3 — SEO, Accessibility & Link Validation
- Check `<title>`, `<meta name="description">`, `og:title`, `og:description`, `og:url`, `og:image`, `twitter:card`, and favicon.
- Verify every image has descriptive `alt` text and exists on disk.
- Verify every internal `#anchor` maps to a real `id="..."` and relative paths resolve cleanly.
- Check mobile responsiveness, heading hierarchy, color contrast, and keyboard navigation.

## Step 4 — Verification
Run a read-only PowerShell link/asset check against `docs/index.html` and `README.md` to confirm zero broken local paths, and list any external GitHub UI tasks the user needs to toggle manually (repo description, topics, social preview image, GitHub Pages source branch/folder).
