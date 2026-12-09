# Downloads website

This branch contains the GitHub Pages site for Downloads for Command Palette. The local homepage preview includes a Command Palette Home screenshot and a Dock showcase with List, Grid, and Gallery views.

## Local development

Use Node.js 24 and run these commands from the website checkout.

```sh
npm ci
npm run dev
```

Open `http://127.0.0.1:4321/DownloadsExtension/`. Run `npm run check` and `npm run build` to validate the site and generate the static output in `dist/`.

## GitHub Pages

In **Settings > Pages**, choose **GitHub Actions** as the build source. Once enabled, pushes to `pages` run the same Astro check, build, and deployment workflow as System Center.

The workflow reads the host and base path from GitHub Pages. To preview a custom domain locally, set `SITE_URL` to the origin and `BASE_PATH` to `/` before building.

The workflow publishes the homepage and privacy policy. Set `PUBLIC_PRIVACY_ONLY=1` for a privacy-only build that redirects the homepage to `/privacy/`.
