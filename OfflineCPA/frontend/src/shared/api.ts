/** A failed call. `message` is the server's `error` text when it sent one. */
export class ApiError extends Error {
  constructor(message: string, readonly status: number) {
    super(message);
    this.name = 'ApiError';
  }
}

const TOKEN_HEADER = 'X-TrueBalance-Token';
let launchToken: string | undefined;

/** Reads the launch token from the served page once. Empty when the page has none (dev server). */
function readLaunchToken(): string {
  if (launchToken === undefined) {
    launchToken = document.querySelector<HTMLMetaElement>('meta[name="tb-token"]')?.content ?? '';
  }
  return launchToken;
}

/**
 * The only place the app calls `fetch`. JSON goes in, JSON comes out.
 * `path` starts with a slash and hangs off `VITE_API_URL` (default `/api`).
 * Every call sends the launch token the server wrote into the page.
 */
export async function api<T>(path: string, options: { method?: string; body?: unknown } = {}): Promise<T> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const hasBody = options.body !== undefined;
  const headers: Record<string, string> = hasBody ? { 'Content-Type': 'application/json' } : {};
  const token = readLaunchToken();
  if (token) {
    headers[TOKEN_HEADER] = token;
  }

  const response = await fetch(`${base}${path}`, {
    method: options.method ?? 'GET',
    headers,
    body: hasBody ? JSON.stringify(options.body) : undefined,
  });
  const text = await response.text();

  let data: unknown;
  let isJson = true;
  try {
    data = text ? JSON.parse(text) : undefined;
  } catch {
    isJson = false;
  }

  if (!response.ok || !isJson) {
    const serverText = (data as { error?: unknown } | null | undefined)?.error;
    throw new ApiError(
      typeof serverText === 'string' ? serverText : `Request failed (${response.status})`,
      response.status,
    );
  }
  return data as T;
}

/**
 * The same guarded call as `api`, but for file downloads (reports, calendar
 * files, CSV lists): returns the raw bytes as a Blob instead of parsing JSON.
 * `body` is for a download that is a POST, such as the CPA packet.
 */
export async function apiFile(path: string, options: { method?: string; body?: unknown } = {}): Promise<Blob> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const headers: Record<string, string> = {};
  const token = readLaunchToken();
  if (token) {
    headers[TOKEN_HEADER] = token;
  }
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(`${base}${path}`, {
    method: options.method ?? 'GET',
    headers,
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined,
  });
  if (!response.ok) {
    let message = `Request failed (${response.status})`;
    try {
      const data = (await response.json()) as { error?: unknown } | null;
      if (typeof data?.error === 'string') message = data.error;
    } catch {
      // keep the status-based message
    }
    throw new ApiError(message, response.status);
  }
  return response.blob();
}
