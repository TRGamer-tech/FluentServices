import type { Metadata, Viewport } from 'next';
import type { ReactNode } from 'react';
import { Pane } from '@/components/Pane';
import { coffeeUrl, repoUrl, siblingUrl, siteUrl } from '@/lib/site';
import '@fontsource/selawik/400.css';
import '@fontsource/selawik/600.css';
import './globals.css';

const description =
  'A free, open-source Windows app that shows what every Windows service is doing, starts and stops them, and tells you why one fell over.';

export const metadata: Metadata = {
  metadataBase: new URL(siteUrl),
  title: { default: 'FluentServices: the fuse box of Windows', template: '%s | FluentServices' },
  description,
  icons: { icon: '/icon.svg' },
  openGraph: { type: 'website', siteName: 'FluentServices', description, images: [{ url: '/og.png', width: 1200, height: 630, alt: 'A fuse box with labelled breakers, one for each Windows service' }] },
  twitter: { card: 'summary_large_image' },
};

export const viewport: Viewport = {
  themeColor: [
    { media: '(prefers-color-scheme: light)', color: '#f3f3f3' },
    { media: '(prefers-color-scheme: dark)', color: '#202020' },
  ],
};

// Before the first paint, so that a chosen theme does not flash up in the other one.
const applyTheme = `try{const t=localStorage.getItem('theme');if(t)document.documentElement.dataset.theme=t}catch{}`;

export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <body>
        <script dangerouslySetInnerHTML={{ __html: applyTheme }} />
        <a className="skip" href="#content">Skip to content</a>
        <Pane />
        <div className="content" id="content">
          {children}
          <footer>
            <p>
              Doing the same for scheduled tasks: <a href={siblingUrl}>FluentTaskScheduler</a>, the older sibling.
            </p>
            <p>
              <a href={`${repoUrl}/issues`}>Report a problem</a>
              <a href={`${repoUrl}/blob/main/LICENSE`}>MIT License</a>
              <a href={coffeeUrl}>Buy me a coffee</a>
            </p>
          </footer>
        </div>
      </body>
    </html>
  );
}
