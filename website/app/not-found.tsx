import Link from 'next/link';

export default function NotFound() {
  return (
    <main className="reading">
      <h1>This breaker isn&rsquo;t wired to anything</h1>
      <p className="lead">There is no page at this address. <Link href="/">Back to the fuse box</Link>.</p>
    </main>
  );
}
