/** The bank line or entry a refusal points at. */
export type MatchedLine = { date: string; amount: number; memo: string };

const matchedLine = (value: unknown): MatchedLine | undefined => {
  const line = value as Partial<MatchedLine> | null | undefined;
  return typeof line?.date === 'string' && typeof line.amount === 'number' && typeof line.memo === 'string'
    ? { date: line.date, amount: line.amount, memo: line.memo }
    : undefined;
};

/**
 * A failed call. `message` is the server's `error` text when it sent one. `code`, `matchedLineId` and `matched` come
 * from the server's refusal body when it sends them (for example a possible duplicate). `field` names the form field the error is about (for example `taxId`).
 */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly code?: string,
    readonly matchedLineId?: string,
    readonly matched?: MatchedLine,
    readonly field?: string,
  ) {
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
    const body = data as { error?: unknown; code?: unknown; matchedLineId?: unknown; matched?: unknown; field?: unknown } | null | undefined;
    throw new ApiError(
      typeof body?.error === 'string' ? body.error : `Request failed (${response.status})`,
      response.status,
      typeof body?.code === 'string' ? body.code : undefined,
      typeof body?.matchedLineId === 'string' ? body.matchedLineId : undefined,
      matchedLine(body?.matched),
      typeof body?.field === 'string' ? body.field : undefined,
    );
  }
  return data as T;
}
