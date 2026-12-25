import { Marked } from 'marked';
import { withoutEmoji } from './releases';
import { repoUrl } from './site';

/** The anchor GitHub gives a heading, so that links inside the README keep working here. */
export function slug(text: string) {
  return text.toLowerCase().replace(/[^\p{L}\p{N}\s-]/gu, '').trim().replace(/\s/g, '-');
}

/** Turns Markdown of this repository into HTML. Headings move down so that the page keeps one h1. */
export function toHtml(markdown: string, { shift = 0, anchors = true } = {}) {
  const marked = new Marked({
    renderer: {
      heading({ tokens, depth, text }) {
        const level = Math.min(depth + shift, 6);
        const id = anchors ? ` id="${slug(text)}"` : '';
        return `<h${level}${id}>${withoutEmoji(this.parser.parseInline(tokens))}</h${level}>\n`;
      },
      link({ href, tokens }) {
        const target = /^(https?:|#|mailto:)/.test(href) ? href : `${repoUrl}/blob/main/${href.replace(/^\//, '')}`;
        return `<a href="${target}">${this.parser.parseInline(tokens)}</a>`;
      },
      table(token) {
        const cells = (row: typeof token.header, tag: string) =>
          `<tr>${row.map(cell => `<${tag}>${this.parser.parseInline(cell.tokens)}</${tag}>`).join('')}</tr>`;
        return `<div class="scroll" tabindex="0"><table><thead>${cells(token.header, 'th')}</thead><tbody>${token.rows.map(row => cells(row, 'td')).join('')}</tbody></table></div>`;
      },
    },
  });
  return marked.parse(markdown, { async: false });
}
