import type { ReactNode } from 'react';
import { Footer, Header } from '../shell/shell';

// The same files the app ships: one source, two outputs. They are bundled at build time, so the
// page asks the network for nothing.
const files = import.meta.glob<string>('../../../../OfflineCPA/frontend/src/features/help/content/*.md', {
  query: '?raw',
  import: 'default',
  eager: true,
});

const articles = Object.keys(files)
  .sort()
  .map((path) => {
    const [first, ...rest] = files[path].replace(/\r\n/g, '\n').split('\n');
    return { id: path.replace(/^.*\/\d*-?|\.md$/g, ''), title: first.replace(/^# /, ''), body: rest };
  });

/** Bold, code and links: the only inline marks the articles use. */
function inline(text: string): ReactNode[] {
  return text.split(/(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))/).map((part, i) => {
    if (part.startsWith('**')) return <strong key={i}>{inline(part.slice(2, -2))}</strong>;
    if (part.startsWith('`')) return <code key={i}>{part.slice(1, -1)}</code>;
    const link = /^\[([^\]]+)\]\(([^)]+)\)$/.exec(part);
    if (link) return <a key={i} href={link[2]}>{link[1]}</a>;
    return part;
  });
}

/** Headings, lists, fenced code and one-line paragraphs: the only blocks the articles use. */
function blocks(lines: string[]): ReactNode[] {
  const out: ReactNode[] = [];
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    const item = /^(- |\d+\. )/.exec(line)?.[1];
    if (line.startsWith('```')) {
      const code: string[] = [];
      while (++i < lines.length && !lines[i].startsWith('```')) code.push(lines[i]);
      out.push(<pre key={i}>{code.join('\n')}</pre>);
    } else if (item) {
      const marker = item === '- ' ? /^- / : /^\d+\. /;
      const items: ReactNode[] = [];
      for (; i < lines.length && marker.test(lines[i]); i++) items.push(<li key={i}>{inline(lines[i].replace(marker, ''))}</li>);
      i--;
      out.push(item === '- ' ? <ul key={i}>{items}</ul> : <ol key={i} start={parseInt(item, 10)}>{items}</ol>);
    } else if (line.startsWith('## ')) {
      out.push(<h3 key={i}>{inline(line.slice(3))}</h3>);
    } else if (line.trim()) {
      out.push(<p key={i}>{inline(line)}</p>);
    }
  }
  return out;
}

export function HelpPage() {
  return (
    <>
      <Header active="Help" />
      <main className="main help">
        <section className="masthead">
          <h1 className="masthead__title">Help</h1>
        </section>
        <p className="sub">The same articles the app ships with.</p>
        <nav className="help__toc" aria-label="Articles">
          {articles.map((article) => (
            <a key={article.id} href={`#${article.id}`}>
              {article.title}
            </a>
          ))}
        </nav>
        {articles.map((article) => (
          <article key={article.id} id={article.id} className="help__article">
            <h2>{article.title}</h2>
            {blocks(article.body)}
          </article>
        ))}
      </main>
      <Footer />
    </>
  );
}
