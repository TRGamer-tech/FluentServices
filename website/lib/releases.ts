import { repo } from './site';

export type Asset = { name: string; size: number; url: string; sha256: string | null };
export type Release = { tag: string; title: string; date: string; notes: string; url: string; assets: Asset[] };

type GitHubRelease = {
  tag_name: string;
  name: string | null;
  body: string | null;
  html_url: string;
  published_at: string;
  draft: boolean;
  prerelease: boolean;
  assets: { name: string; size: number; browser_download_url: string; digest: string | null }[];
};

/**
 * The published releases, newest first.
 *
 * Once the site is up, a request that fails throws: Next.js then keeps serving the last good page
 * and tries again. Only a build has no last good page, so there it gives an empty list, and the
 * pages link to GitHub until the first refresh.
 */
export async function getReleases(): Promise<Release[]> {
  try {
    const response = await fetch(`https://api.github.com/repos/${repo}/releases?per_page=100`, {
      headers: {
        Accept: 'application/vnd.github+json',
        'User-Agent': 'website',
        // Optional. Without it GitHub allows 60 requests an hour per address, and Vercel shares its addresses.
        ...(process.env.GITHUB_TOKEN && { Authorization: `Bearer ${process.env.GITHUB_TOKEN}` }),
      },
      next: { revalidate: 600 },
    });
    if (!response.ok) throw new Error(`GitHub answered ${response.status} when asked for the releases.`);

    const releases = (await response.json()) as GitHubRelease[];
    return releases
      .filter(release => !release.draft && !release.prerelease)
      .sort((a, b) => b.published_at.localeCompare(a.published_at))
      .map(release => ({
        tag: release.tag_name,
        title: withoutEmoji(release.name || release.tag_name),
        date: release.published_at,
        notes: release.body ?? '',
        url: release.html_url,
        assets: release.assets.map(asset => ({
          name: asset.name,
          size: asset.size,
          url: asset.browser_download_url,
          sha256: asset.digest?.replace('sha256:', '').toUpperCase() ?? null,
        })),
      }));
  } catch (error) {
    if (process.env.NEXT_PHASE !== 'phase-production-build') throw error;
    console.warn('Building without the releases:', error);
    return [];
  }
}

export function withoutEmoji(text: string) {
  return text.replace(/\p{Extended_Pictographic}\uFE0F?\s*/gu, '');
}

export function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' });
}
