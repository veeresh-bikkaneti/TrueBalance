export interface SaveBlobResult {
  ok: boolean;
  cancelled?: boolean;
  message: string;
}

interface WebViewDownloadMessage {
  type?: unknown;
  ok?: unknown;
  folder?: unknown;
  fileName?: unknown;
  cancelled?: unknown;
  error?: unknown;
}

interface WebViewLike {
  addEventListener: (type: 'message', listener: (event: MessageEvent<unknown>) => void) => void;
  removeEventListener: (type: 'message', listener: (event: MessageEvent<unknown>) => void) => void;
}

function getWebView(): WebViewLike | null {
  const chrome = (window as unknown as { chrome?: { webview?: WebViewLike } }).chrome;
  const webview = chrome?.webview;
  if (
    webview &&
    typeof webview.addEventListener === 'function' &&
    typeof webview.removeEventListener === 'function'
  ) {
    return webview;
  }
  return null;
}

function parseDownloadMessage(data: unknown): WebViewDownloadMessage | null {
  if (!data) return null;
  if (typeof data === 'string') {
    try {
      const parsed: unknown = JSON.parse(data);
      return typeof parsed === 'object' && parsed !== null ? (parsed as WebViewDownloadMessage) : null;
    } catch {
      return null;
    }
  }
  return typeof data === 'object' ? (data as WebViewDownloadMessage) : null;
}

/**
 * Triggers a file download from a Blob. In WebView2, waits for the host's
 * `tb-download-result` message before reporting completion; in regular browsers,
 * reports that the download started.
 */
export function saveBlob(blob: Blob, filename: string): Promise<SaveBlobResult> {
  const webview = getWebView();
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;

  if (!webview) {
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
    return Promise.resolve({
      ok: true,
      message: `Download started: ${filename} (check your browser's Downloads folder).`,
    });
  }

  return new Promise<SaveBlobResult>((resolve) => {
    const onMessage = (event: MessageEvent<unknown>) => {
      const msg = parseDownloadMessage(event.data);
      if (!msg || msg.type !== 'tb-download-result') return;
      webview.removeEventListener('message', onMessage);
      if (msg.cancelled === true) {
        resolve({ ok: false, cancelled: true, message: 'Export cancelled — nothing was saved.' });
        return;
      }
      if (msg.ok === true) {
        const savedName = typeof msg.fileName === 'string' && msg.fileName ? msg.fileName : filename;
        const folder = typeof msg.folder === 'string' ? msg.folder : '';
        resolve({
          ok: true,
          message: folder ? `Saved ${savedName} to ${folder}` : `Saved ${savedName}`,
        });
        return;
      }
      const err = typeof msg.error === 'string' && msg.error ? msg.error : 'Could not save the file. Nothing was saved.';
      resolve({ ok: false, message: err });
    };

    webview.addEventListener('message', onMessage);
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
  });
}
