import Image from 'next/image';
import Link from 'next/link';
import { Copy } from '@/components/Copy';
import { FuseBox } from '@/components/FuseBox';
import { Icon } from '@/components/Icon';
import { toHtml } from '@/lib/markdown';
import { codeIn, disclaimer, oldestWindows, rowsIn, section } from '@/lib/readme';
import { formatDate, getReleases } from '@/lib/releases';
import { repoUrl } from '@/lib/site';

export const revalidate = 600;

const downloads = [
  { file: 'Setup-x64.msi', what: 'Installer', who: 'Most computers' },
  { file: 'Portable-x64.zip', what: 'Portable', who: 'Most computers, nothing to install' },
  { file: 'Setup-arm64.msi', what: 'Installer', who: 'Windows on ARM' },
  { file: 'Portable-arm64.zip', what: 'Portable', who: 'Windows on ARM, nothing to install' },
];

function Shot({ file, alt }: { file: string; alt: string }) {
  return <Image className="shot" src={`/shots/${file}`} alt={alt} width={1280} height={800} sizes="(min-width: 1100px) 800px, 100vw" />;
}

export default async function Home() {
  const [latest] = await getReleases();
  const asset = (file: string) => latest?.assets.find(a => a.name === file);
  // GitHub sends this address to the newest release by itself.
  const urlOf = (file: string) => asset(file)?.url ?? `${repoUrl}/releases/latest/download/${file}`;
  const commands = codeIn('Command line');

  return (
    <main>
      <section id="top" className="hero">
        <FuseBox>
          <h1>The fuse box of Windows, with labels on it.</h1>
          <div className="hero-side">
            <p>
              Hundreds of services run behind your desktop. FluentServices shows what each one is for and what it&rsquo;s
              doing, and gives you the switch. When one trips, it tells you why.
            </p>
            <p className="hero-actions">
              <a className="button primary" href={urlOf('Setup-x64.msi')}>
                <Icon name="download" />
                Download {latest?.tag ?? 'for Windows'}
              </a>
              <a href="#download">ARM64 and portable</a>
            </p>
            <p className="hero-note">Free and open source. {oldestWindows()} or later.</p>
          </div>
        </FuseBox>
      </section>

      <section id="questions" className="questions">
        <article className="q wide">
          <div>
            <h2>What should be running and isn&rsquo;t?</h2>
            <p>
              The dashboard counts the services that start with Windows and are stopped anyway, and lists everything that
              went wrong in the last seven days. Some of them have simply done their job and gone home. The rest are your
              evening.
            </p>
          </div>
          <Shot file="2-Dashboard.png" alt="The dashboard: 267 services, one that should be running, three problems in the last seven days" />
        </article>

        <article className="q right">
          <Shot file="3-Details.png" alt="The details of Photo Sync: stopped, the network path was not found, with its history below" />
          <div>
            <h2>Why did it stop?</h2>
            <p>
              Click a service for the error it ended with, the program behind it, what it depends on, and its crashes and
              failed starts from the event log. You don&rsquo;t have to open Event Viewer. You&rsquo;re welcome.
            </p>
          </div>
        </article>

        <article className="q left">
          <div>
            <h2>And the next time it fails?</h2>
            <p>
              Windows can restart a service, run a program or restart the computer, with a separate answer for the first,
              second and every later failure. All of it fits in one dialog, next to the startup type.
            </p>
            <p>
              Pin the services you care about and you get a notification when one of them stops by itself.
            </p>
          </div>
          <Shot file="4-Startup-And-Recovery.png" alt="Startup and recovery of Photo Sync: restart after the first and second failure, then run a program" />
        </article>

        <article className="q right">
          <Shot file="6-Search.png" alt="All services, searched for the word network" />
          <div>
            <h2>What is svchost.exe hiding this time?</h2>
            <p>
              Type the process number from Task Manager into the search box and you see which services live in it. Names,
              descriptions and program paths work too.
            </p>
          </div>
        </article>
      </section>

      <section id="command-line" className="cli">
        <div className="cli-text">
          <h2>It takes orders from scripts</h2>
          <p>
            The same program answers on the command line without opening a window. It returns 0 when it worked, 1 when it
            didn&rsquo;t and 2 when it had no idea what you meant.
          </p>
          <p><Link href="/guide#command-line">Read this before you script it</Link>: PowerShell doesn&rsquo;t always wait for the answer.</p>
        </div>
        <div className="code">
          <Copy text={commands} label="Copy the commands" />
          <pre tabIndex={0}><code>{commands.split('\n').map((line, i) => (
            <span key={i} className={line.startsWith('#') ? 'comment' : undefined}>{line}{'\n'}</span>
          ))}</code></pre>
        </div>
      </section>

      <section className="pair">
        <div>
          <h2>Keys</h2>
          <table className="keys">
            <tbody>
              {rowsIn('Keyboard shortcuts').map(([keys, action]) => (
                <tr key={keys}>
                  <th scope="row">{keys.replaceAll('`', '').split(' + ').map(key => <kbd key={key}>{key}</kbd>)}</th>
                  <td>{action}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div>
          <h2>What it leaves out</h2>
          <div className="prose" dangerouslySetInnerHTML={{ __html: toHtml(section('What it leaves out')) }} />
        </div>
      </section>

      <section id="download" className="download">
        <h2>{latest ? `Download ${latest.tag}` : 'Download'}</h2>
        <p className="download-lead">
          {latest && <>Released on {formatDate(latest.date)}. <Link href="/changelog">What&rsquo;s in it</Link>. </>}
          The app brings its own .NET, and asks before it installs an update.
        </p>
        <ul className="files">
          {downloads.map(({ file, what, who }) => {
            const found = asset(file);
            return (
              <li key={file}>
                <div className="file-name">
                  <strong>{file}</strong>
                  <small>{what}. {who}.</small>
                </div>
                {found && <span className="file-size">{Math.round(found.size / 1024 / 1024)} MB</span>}
                {found?.sha256 && (
                  <div className="file-hash">
                    <small>SHA-256</small>
                    <code>{found.sha256}</code>
                    <Copy text={found.sha256} label={`Copy the SHA-256 of ${file}`} />
                  </div>
                )}
                <a className={`button ${file === 'Setup-x64.msi' ? 'accent' : ''}`} href={urlOf(file)} aria-label={`Download ${file}`}>Download</a>
              </li>
            );
          })}
        </ul>
        <div className="infobar">
          <Icon name="amiss" />
          <div>
            <strong>Before you flip things at random</strong>
            <p>{disclaimer()}</p>
          </div>
        </div>
      </section>
    </main>
  );
}
