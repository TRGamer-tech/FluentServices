import type { Metadata } from 'next';
import { slug, toHtml } from '@/lib/markdown';
import { section } from '@/lib/readme';
import { repoUrl } from '@/lib/site';

export const metadata: Metadata = {
  title: 'Guide',
  description: 'How to install FluentServices, what every part of it does, and how to use it from scripts.',
};

// The parts of the README that are about using the app, in its order.
const parts = [
  'Installation',
  'What it does',
  'Command line',
  'Administrator rights',
  'When the app is closed',
  'What it leaves out',
  'Where the app keeps its files',
];

export default function Guide() {
  return (
    <main className="reading">
      <h1>Guide</h1>
      <p className="lead">
        This is the README of the project. Something wrong or missing? <a href={`${repoUrl}/blob/main/README.md`}>Fix it there</a> and
        it changes here.
      </p>
      <nav className="toc" aria-label="On this page">
        <strong>On this page</strong>
        {parts.map(part => <a key={part} href={`#${slug(part)}`}>{part}</a>)}
      </nav>
      <div className="prose">
        {parts.map(part => (
          <section key={part} dangerouslySetInnerHTML={{ __html: toHtml(`## ${part}\n\n${section(part)}`) }} />
        ))}
      </div>
    </main>
  );
}
