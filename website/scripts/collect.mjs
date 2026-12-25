// Brings in what the site shows of the rest of the repository: the README, the screenshots and
// the icon. It runs before every build, so a push to main that changes them changes the site.
import { cpSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const site = join(dirname(fileURLToPath(import.meta.url)), '..');
const repo = join(site, '..');

const readme = readFileSync(join(repo, 'README.md'), 'utf8').replaceAll('\r\n', '\n');
mkdirSync(join(site, 'lib/generated'), { recursive: true });
writeFileSync(join(site, 'lib/generated/readme.ts'), `export default ${JSON.stringify(readme)};\n`);

const shots = join(site, 'public/shots');
rmSync(shots, { recursive: true, force: true });
mkdirSync(shots, { recursive: true });
const found = readdirSync(join(repo, 'Assets')).filter(name => /^\d+-.+\.png$/.test(name));
for (const name of found) cpSync(join(repo, 'Assets', name), join(shots, name));

// A screenshot that a page shows and that is gone would only be noticed by a visitor.
const page = readFileSync(join(site, 'app/page.tsx'), 'utf8');
for (const [, name] of page.matchAll(/<Shot file="([^"]+)"/g)) {
  if (!found.includes(name)) throw new Error(`The start page shows Assets/${name}, which does not exist.`);
}

cpSync(join(repo, 'Assets/Source/AppIcon.svg'), join(site, 'public/icon.svg'));
console.log(`Collected the README, the icon and ${found.length} screenshots.`);
