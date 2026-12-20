/**
 * The JSON the export routes return once the backend has written the file to
 * disk itself: the full path it saved to and the file name.
 */
export interface ExportResult {
  savedTo: string;
  fileName: string;
}

interface WebViewHost {
  postMessage: (message: unknown) => void;
}

function getWebViewHost(): WebViewHost | null {
  const chrome = (window as unknown as { chrome?: { webview?: WebViewHost } }).chrome;
  const webview = chrome?.webview;
  return webview && typeof webview.postMessage === 'function' ? webview : null;
}

/**
 * Asks the desktop host to open the folder that holds an exported file, with the
 * file selected. In a plain dev browser there is no host, so the path goes to the
 * clipboard instead.
 */
export function openContainingFolder(path: string): void {
  const webview = getWebViewHost();
  if (webview) {
    webview.postMessage({ type: 'tb-open-folder', path });
    return;
  }
  if (typeof navigator.clipboard?.writeText === 'function') {
    void navigator.clipboard.writeText(path).catch(() => {
      // The clipboard can be refused; the path is already on screen next to the button.
    });
  }
}
