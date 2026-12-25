import type { Metadata } from 'next';
import { toHtml } from '@/lib/markdown';
import { formatDate, getReleases } from '@/lib/releases';
import { repoUrl } from '@/lib/site';

export const revalidate = 600;
export const metadata: Metadata = { title: 'Release notes', description: 'Every release of FluentServices and what changed in it.' };

export default async function Changelog() {
  const releases = await getReleases();
  return (
    <main className="reading">
      <h1>Release notes</h1>
      {!releases.length && <p className="lead">GitHub isn&rsquo;t answering right now. The releases are <a href={`${repoUrl}/releases`}>over there</a>.</p>}
      {releases.map(release => (
        <article key={release.tag} className="release" id={release.tag}>
          <h2>{release.title}</h2>
          <p className="release-meta">
            <time dateTime={release.date}>{formatDate(release.date)}</time>
            <a href={release.url}>Files on GitHub</a>
          </p>
          {/* The notes open with the title once more. */}
          <div className="prose" dangerouslySetInnerHTML={{ __html: toHtml(release.notes.replace(/^\s*# .+\r?\n/, ''), { shift: 1, anchors: false }) }} />
        </article>
      ))}
    </main>
  );
}
