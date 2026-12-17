import { useState } from 'react';
import type { Route } from '../../shared/route';
import { StepEyebrow } from '../../shared/StepEyebrow';
import { errorText, uploadFile } from './api';
import { rememberUploads } from './handoff';
import './intake.css';

// showDirectoryPicker is the File System Access API
// (https://developer.mozilla.org/en-US/docs/Web/API/Window/showDirectoryPicker).
// WebView2 can carry a DOM FileSystemHandle
// (https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/overview-features-apis)
// but no primary page says the directory picker itself is switched on. Data not available.
// The file input works either way. [Moderate 1/2]

const READABLE = new Set(['csv', 'ofx', 'qfx', 'pdf']);

interface PickedEntry {
  kind: string;
  getFile: () => Promise<File>;
}

interface PickedDirectory {
  name: string;
  values: () => AsyncIterable<PickedEntry>;
}

type DirectoryPicker = (options?: { mode?: 'read' | 'readwrite' }) => Promise<PickedDirectory>;

interface Paper {
  key: string;
  name: string;
  typeLabel: string;
  readable: boolean;
  ticked: boolean;
  error: string | null;
  file: File;
}

function directoryPicker(): DirectoryPicker | undefined {
  return (window as Window & { showDirectoryPicker?: DirectoryPicker }).showDirectoryPicker;
}

function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.');
  return dot < 0 || dot === name.length - 1 ? '' : name.slice(dot + 1).toLowerCase();
}

let paperKey = 0;

function toPapers(files: readonly File[]): Paper[] {
  return files.map((file) => {
    const ext = extensionOf(file.name);
    const readable = READABLE.has(ext);
    paperKey += 1;
    return {
      key: String(paperKey),
      name: file.name,
      typeLabel: ext ? ext.toUpperCase() : 'FILE',
      readable,
      ticked: readable,
      error: null,
      file,
    };
  });
}

function LockedHint({ message, routes }: { message: string; routes: readonly Route[] }) {
  const step2 = routes.find((route) => route.path === '/vault');
  if (!message.includes('Unlock the books first.')) {
    return <span role="alert">{message}</span>;
  }
  return (
    <span role="alert">
      {message}{' '}
      {step2 ? <a href={`#${step2.path}`}>Go to {step2.label}</a> : 'Use the next screen on the path above.'}
    </span>
  );
}

export function FolderScreen({ routes }: { routes: readonly Route[] }) {
  const [mode, setMode] = useState<'folder' | 'files'>(() =>
    typeof directoryPicker() === 'function' ? 'folder' : 'files');
  const [folderName, setFolderName] = useState<string | null>(null);
  const [papers, setPapers] = useState<Paper[]>([]);
  const [busy, setBusy] = useState(false);
  const [brought, setBrought] = useState(0);

  const readableCount = papers.filter((paper) => paper.readable).length;
  const chosen = papers.filter((paper) => paper.readable && paper.ticked);

  const chooseFolder = async () => {
    const picker = directoryPicker();
    if (typeof picker !== 'function') {
      setMode('files');
      return;
    }
    try {
      const directory = await picker({ mode: 'read' });
      const files: File[] = [];
      for await (const entry of directory.values()) {
        if (entry.kind === 'file') {
          files.push(await entry.getFile());
        }
      }
      setMode('folder');
      setFolderName(directory.name);
      setPapers(toPapers(files));
      setBrought(0);
    } catch (error) {
      if (error instanceof DOMException && error.name === 'AbortError') {
        return;
      }
      setMode('files');
    }
  };

  const onFiles = (list: FileList | null) => {
    setPapers(toPapers(list ? Array.from(list) : []));
    setBrought(0);
  };

  const toggle = (key: string) => {
    setPapers((current) =>
      current.map((paper) =>
        paper.key === key && paper.readable ? { ...paper, ticked: !paper.ticked } : paper));
  };

  const run = async () => {
    setBusy(true);
    const next: Paper[] = papers.map((paper) => ({ ...paper, error: null }));
    const ids: string[] = [];
    for (const paper of next) {
      if (!paper.readable || !paper.ticked) {
        continue;
      }
      try {
        const uploaded = await uploadFile(paper.file);
        ids.push(uploaded.id);
      } catch (error) {
        paper.error = errorText(error);
      }
    }
    setPapers(next);
    rememberUploads(ids);
    setBrought(ids.length);
    setBusy(false);
    if (ids.length > 0 && next.every((paper) => paper.error === null)) {
      window.location.hash = '#/privacy';
    }
  };

  const filesMode = mode === 'files';
  const folderChosen = mode === 'folder' && folderName !== null;

  return (
    <section className="intake" aria-labelledby="intake-heading">
      <StepEyebrow routes={routes} path="/intake" />
      {filesMode ? (
        <>
          <h2 id="intake-heading">Pick your files</h2>
          <p>The folder picker didn't open, so pick the files instead. TrueBalance keeps an encrypted copy of each in your books.</p>
        </>
      ) : folderChosen ? (
        <>
          <h2 id="intake-heading">TrueBalance can read this folder</h2>
          <p>Tick what to bring in. Next comes the privacy check, before anything is saved.</p>
        </>
      ) : (
        <>
          <h2 id="intake-heading">Choose the folder where your papers are</h2>
          <p>
            Put your bank and card statements in one folder. Windows will ask you to pick it. Nothing is uploaded
            anywhere: the files are read right here on your PC.
          </p>
        </>
      )}

      <div className="intake-box">
        {filesMode ? (
          <>
            <p>{papers.length === 0 ? 'No files picked yet' : `${papers.length} files picked`}</p>
            <p>Chosen with the Windows file picker.</p>
            <label className="intake-file">
              Pick again
              <input
                aria-label="Pick again"
                type="file"
                multiple
                onChange={(event) => onFiles(event.target.files)}
              />
            </label>
          </>
        ) : folderChosen ? (
          <>
            <p>{folderName}</p>
            <p>Read only. TrueBalance never changes, moves or deletes these files.</p>
            <button type="button" onClick={() => void chooseFolder()}>Choose another folder</button>
          </>
        ) : (
          <>
            <p>No folder chosen yet</p>
            <p>TrueBalance can read only the folder you pick, and only while TrueBalance is open.</p>
            <button type="button" onClick={() => void chooseFolder()}>Choose a folder</button>
          </>
        )}
      </div>

      {!filesMode && !folderChosen && (
        <p className="intake-note">Reads CSV, OFX and QFX statements, and PDF statements.</p>
      )}

      {papers.length > 0 && (
        <>
          <p>{readableCount} of {papers.length} files can be read.</p>
          <ul className="intake-files">
            {papers.map((paper) => (
              <li key={paper.key}>
                <label>
                  <input
                    type="checkbox"
                    checked={paper.readable && paper.ticked}
                    disabled={!paper.readable}
                    aria-label={paper.readable ? `Bring in ${paper.name}` : `${paper.name} skipped`}
                    onChange={() => toggle(paper.key)}
                  />
                  <span>{paper.name}</span>
                  <span className="mono">{paper.typeLabel}</span>
                  {!paper.readable && <span>skipped</span>}
                </label>
                {paper.error && <LockedHint message={paper.error} routes={routes} />}
              </li>
            ))}
          </ul>
          <button type="button" disabled={busy || chosen.length === 0} onClick={() => void run()}>
            Run the privacy check on {chosen.length} {chosen.length === 1 ? 'file' : 'files'}
          </button>
          {brought > 0 && papers.some((paper) => paper.error) && (
            <p><a href="#/privacy">Continue to the privacy check</a></p>
          )}
        </>
      )}
    </section>
  );
}
