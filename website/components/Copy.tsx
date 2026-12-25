'use client';

import { useState } from 'react';
import { Icon } from './Icon';

export function Copy({ text, label }: { text: string; label: string }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    } catch {
      // The browser said no. The text can still be selected by hand.
    }
  };
  return (
    <button className="button copy" onClick={copy} aria-label={copied ? 'Copied' : label}>
      <Icon name={copied ? 'done' : 'copy'} size={16} />
      <span aria-live="polite">{copied ? 'Copied' : 'Copy'}</span>
    </button>
  );
}
