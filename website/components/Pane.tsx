'use client';

import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { useEffect, useState } from 'react';
import { repoUrl } from '@/lib/site';
import { Icon, type IconName } from './Icon';

const items: { href: string; label: string; icon: IconName }[] = [
  { href: '/', label: 'Fuse box', icon: 'home' },
  { href: '/#questions', label: 'What it answers', icon: 'search' },
  { href: '/#command-line', label: 'Command line', icon: 'code' },
  { href: '/#download', label: 'Download', icon: 'download' },
];
const pages: typeof items = [
  { href: '/guide', label: 'Guide', icon: 'book' },
  { href: '/changelog', label: 'Release notes', icon: 'history' },
];

/** The navigation pane of the app: a column on wide screens, a drawer behind a button on small ones. */
export function Pane() {
  const path = usePathname();
  const [open, setOpen] = useState(false);
  const [part, setPart] = useState('');

  // On the start page the marker follows what is being read.
  useEffect(() => {
    setPart('');
    if (path !== '/') return;
    const parts = [...document.querySelectorAll<HTMLElement>('main > section[id]')];
    const look = () => {
      const line = window.innerHeight * 0.4;
      const atEnd = window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 4;
      const current = atEnd ? parts.at(-1) : parts.findLast(p => p.getBoundingClientRect().top <= line);
      setPart(current && current.id !== 'top' ? `#${current.id}` : '');
    };
    look();
    window.addEventListener('scroll', look, { passive: true });
    return () => window.removeEventListener('scroll', look);
  }, [path]);

  useEffect(() => {
    if (!open) return;
    const close = (event: KeyboardEvent) => event.key === 'Escape' && setOpen(false);
    window.addEventListener('keydown', close);
    return () => window.removeEventListener('keydown', close);
  }, [open]);

  const link = ({ href, label, icon }: (typeof items)[number]) => (
    <Link key={href} href={href} className="nav-item" aria-current={href === path + part ? 'page' : undefined} onClick={() => setOpen(false)}>
      <Icon name={icon} />
      {label}
    </Link>
  );

  return (
    <header className="pane" data-open={open || undefined}>
      <div className="pane-top">
        <button className="pane-button" aria-label="Menu" aria-expanded={open} aria-controls="pane-items" onClick={() => setOpen(!open)}>
          <Icon name="menu" />
        </button>
        <Link href="/" className="brand" onClick={() => setOpen(false)}>
          <img src="/icon.svg" alt="" width="28" height="28" />
          FluentServices
        </Link>
      </div>
      <nav id="pane-items" aria-label="Main">
        {items.map(link)}
        <hr />
        {pages.map(link)}
        <div className="pane-end">
          <a className="nav-item" href={repoUrl}>
            <Icon name="source" />
            Source on GitHub
          </a>
          <Theme />
        </div>
      </nav>
      {open && <button className="pane-shade" aria-label="Close menu" onClick={() => setOpen(false)} />}
    </header>
  );
}

/** The same choice as in the app's settings, OLED mode included. */
function Theme() {
  const [theme, setTheme] = useState('');
  useEffect(() => setTheme(document.documentElement.dataset.theme ?? ''), []);

  const choose = (value: string) => {
    setTheme(value);
    if (value) document.documentElement.dataset.theme = value;
    else delete document.documentElement.dataset.theme;
    try {
      localStorage.setItem('theme', value);
    } catch {
      // Without storage the choice lasts as long as the page.
    }
  };

  return (
    <label className="nav-item theme">
      <Icon name="theme" />
      <span>Theme</span>
      <select value={theme} onChange={event => choose(event.target.value)}>
        <option value="">System</option>
        <option value="light">Light</option>
        <option value="dark">Dark</option>
        <option value="oled">OLED black</option>
      </select>
    </label>
  );
}
