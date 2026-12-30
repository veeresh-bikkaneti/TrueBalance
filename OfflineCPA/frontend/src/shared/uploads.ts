import { ApiError } from './api';

/** JSON `api()` cannot send files. This one call uses the same base and launch token. */
export async function uploadPapers(files: File[]): Promise<{ ids: string[] }> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const token = document.querySelector<HTMLMetaElement>('meta[name="tb-token"]')?.content ?? '';
  const body = new FormData();
  for (const file of files) body.append('files', file);
  const headers: Record<string, string> = {};
  if (token) headers['X-TrueBalance-Token'] = token;
  const response = await fetch(`${base}/papers`, { method: 'POST', headers, body });
  const text = await response.text();
  let data: { ids?: unknown; error?: unknown } | undefined;
  try {
    data = text ? JSON.parse(text) : undefined;
  } catch {
    data = undefined;
  }
  if (!response.ok || !Array.isArray(data?.ids)) {
    const message = typeof data?.error === 'string' ? data.error : `Request failed (${response.status})`;
    throw new ApiError(message, response.status);
  }
  return { ids: data.ids as string[] };
}
