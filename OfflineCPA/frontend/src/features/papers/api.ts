import { ApiError, api } from '../../shared/api';

export interface PaperRow {
  id: string;
  fileName: string;
  format: string;
  read: string;
  mask: string;
  identify: string;
  layout: string;
  ready: string;
  suggestedKindId: string | null;
  suggestedScore: number;
  matchedTemplateName: string | null;
  status: string;
  errorMessage: string | null;
}

export interface PaperFieldDto {
  name: string;
  needed: boolean;
  meaning: string;
  type: string;
}

export interface FieldMapEntryDto {
  column?: number;
  header?: string;
  range?: string;
}

export interface Suggestion {
  kindId: string;
  displayName: string;
  enabled: boolean;
  score: number;
  evidence: string[];
  destinationLabel: string;
  fields: PaperFieldDto[];
  guessedMap: Record<string, FieldMapEntryDto | null>;
}

export interface Preview {
  lines: { text: string; page: number; line: number }[];
  tables: { headers: string[]; rows: { text: string; page: number; row: number; column: number }[][] }[];
  warnings: string[];
  suggestions: Suggestion[];
}

export interface Review {
  templateName: string;
  matchedTemplate: boolean;
  records: { values: Record<string, string> }[];
  checks: { title: string; status: string; detail: string }[];
  addCount: number;
  destinationLabel: string;
  primaryLabel: string;
  rowNotes: (string | null)[];
}

export interface SetKindResult {
  id: string;
  kindId: string | null;
  layoutStage: string;
  readyStage: string;
  templateId: string | null;
}

export const STAGES = ['read', 'mask', 'identify', 'layout', 'ready'] as const;
export const STAGE_LABELS = ['Read', 'Mask', 'Identify', 'Layout', 'Ready'] as const;

export const listPapers = () => api<PaperRow[]>('/papers');
export const previewPaper = (id: string, rows = 12) => api<Preview>(`/papers/${id}/preview?rows=${rows}`);
export const setKind = (id: string, kindId: string) =>
  api<SetKindResult>(`/papers/${id}/kind`, { method: 'POST', body: { kindId } });
export const saveTemplate = (
  id: string,
  body: { templateId?: string; name?: string; fieldMap?: Record<string, FieldMapEntryDto | null>; options?: unknown },
) => api<{ id: string; templateId: string | null }>(`/papers/${id}/template`, { method: 'POST', body });
export const reviewPaper = (id: string) => api<Review>(`/papers/${id}/review`);
export const addPaper = (
  id: string,
  bankAccountId: string | null,
  purposeOverrides?: Record<number, string>,
  leftOutRows?: number[],
) =>
  api<{ destination: string; batchId: string; added: number }>(`/papers/${id}/add`, {
    method: 'POST',
    body: { bankAccountId, purposeOverrides, leftOutRows },
  });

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
