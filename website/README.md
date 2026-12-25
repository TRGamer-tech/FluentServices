# The website

A Next.js site that looks like the app and keeps itself current. Vercel builds it from the folder
`website` of the `main` branch.

| What the site shows | Where it comes from | When it changes |
| :--- | :--- | :--- |
| Version, downloads, sizes, SHA-256, release notes | The published releases on GitHub | Within about 10 minutes, on the next visit, without a deployment |
| Guide, commands, shortcuts, what the app leaves out, the disclaimer, the oldest Windows | The README of the repository | With every push to `main` |
| Screenshots and icon | `Assets` | With every push to `main` |

The headline, the texts next to the screenshots and the fuse box are written by hand in `app/page.tsx`
and `components/FuseBox.tsx`.

The site looks for sections of the README by their heading, and for screenshots by their file name.
If one is renamed, the build fails and says which, and the site that is up stays up.

If GitHub does not answer, visitors keep getting the last good page. GitHub allows 60 anonymous
requests an hour per address, and Vercel shares its addresses. Should the version ever lag behind,
set `GITHUB_TOKEN` in the Vercel project to a token without any permissions.

## Working on it

```bash
npm install
npm run dev
```

## Setting it up on Vercel

Import the repository and set **Root Directory** to `website`. Everything else is detected.
