import readme from './generated/readme';

/** The text below a heading of the README, up to the next heading of the same or a higher level. */
export function section(title: string): string {
  const lines = readme.split('\n');
  let fenced = false;
  let level = 0;
  const found: string[] = [];
  for (const line of lines) {
    if (line.startsWith('```')) fenced = !fenced;
    const heading = fenced ? null : /^(#+) (.+)$/.exec(line);
    if (level && heading && heading[1].length <= level) break;
    if (level) found.push(line);
    else if (heading && heading[2].trim() === title) level = heading[1].length;
  }
  // Better a failed deployment, which leaves the old site up, than a page with a hole in it.
  if (!level) throw new Error(`The README has no section "${title}" any more. The website shows it, see website/README.md.`);
  return found.join('\n').trim();
}

/** The first code block of a section. */
export function codeIn(title: string): string {
  const code = /```\w*\n([\s\S]*?)```/.exec(section(title))?.[1];
  if (!code) throw new Error(`The README section "${title}" has no code block any more.`);
  return code.trimEnd();
}

/** The body rows of the first table of a section, cell by cell. */
export function rowsIn(title: string): string[][] {
  const rows = section(title).split('\n').filter(line => line.startsWith('|')).slice(2);
  if (!rows.length) throw new Error(`The README section "${title}" has no table any more.`);
  return rows.map(row => row.split('|').slice(1, -1).map(cell => cell.trim()));
}

/** The warning at the top of the README. */
export function disclaimer(): string {
  const text = /> \[!IMPORTANT\]\n((?:>.*\n)+)/.exec(readme)?.[1];
  if (!text) throw new Error('The README has no [!IMPORTANT] note any more.');
  return text.replace(/^> ?/gm, '').replace(/^\*\*.+?\*\*:\s*/, '').trim();
}

/** The oldest Windows the app runs on, as the installation section names it. */
export function oldestWindows(): string {
  const found = /Windows \d+(?: version \w+)?/.exec(section('Installation'))?.[0];
  if (!found) throw new Error('The README section "Installation" names no version of Windows any more.');
  return found;
}
