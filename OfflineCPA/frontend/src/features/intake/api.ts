import { api, ApiError } from '../../shared/api';

export { ApiError };

export interface KindTally {
  found: number;
  masked: number;
}

export interface PrivacyCounts {
  taxIds: KindTally;
  accountNumbers: KindTally;
  addresses: KindTally;
  phoneNumbers: KindTally;
  emails: KindTally;
}

export interface PrivacyPreviewItem {
  kind: string;
  last4: string;
  token: string;
  line: string;
}

export interface PrivacyFileSummary {
  uploadId: string;
  counts: PrivacyCounts;
  preview: PrivacyPreviewItem[];
  note?: string | null;
}

export interface PrivacyCheckSummary {
  files: PrivacyFileSummary[];
  total: { files: number; counts: PrivacyCounts };
}

export function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

/** JSON `api()` cannot send a file. This one call uses the same base and launch token. */
export async function uploadFile(file: File): Promise<{ id: string }> {
  const base = import.meta.env.VITE_API_URL || '/api';
  const token = document.querySelector<HTMLMetaElement>('meta[name="tb-token"]')?.content ?? '';
  const body = new FormData();
  body.append('file', file);
  const headers: Record<string, string> = {};
  if (token) {
    headers['X-TrueBalance-Token'] = token;
  }

  const response = await fetch(`${base}/upload`, { method: 'POST', headers, body });
  const text = await response.text();
  let data: { id?: unknown; error?: unknown } | undefined;
  try {
    data = text ? (JSON.parse(text) as { id?: unknown; error?: unknown }) : undefined;
  } catch {
    data = undefined;
  }

  if (!response.ok || typeof data?.id !== 'string') {
    const message = typeof data?.error === 'string' ? data.error : `Request failed (${response.status})`;
    throw new ApiError(message, response.status);
  }
  return { id: data.id };
}

export function fetchPrivacy(ids: readonly string[]) {
  return api<PrivacyCheckSummary>(`/privacy/checks?uploads=${ids.join(',')}`);
}
