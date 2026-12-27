import { ApiError, api } from '../../shared/api';

/** Wire enum values (BG-134): every enum on the wire is a camelCase string, see shared/wire-enums.json. */
export type PaperFormat = 'pdf' | 'word' | 'html' | 'text' | 'csv' | 'ofx';
export type PaperStageState = 'notReached' | 'done' | 'needsYou' | 'failed';

export interface PaperRow {
  id: string;
  fileName: string;
  format: PaperFormat;
  read: PaperStageState;
  mask: PaperStageState;
  identify: PaperStageState;
  layout: PaperStageState;
  ready: PaperStageState;
  suggestedKindId: string | null;
  suggestedScore: number;
  matchedTemplateName: string | null;
  status: string;
  errorMessage: string | null;
  /** BG-211: the kind the person confirmed, kept on the paper even when no template was saved. */
  kindId?: string | null;
  /** BG-179/BG-228: the person left this paper out of the books on purpose. */
  leftOutOnPurpose?: boolean;
  /** BG-228: the short reason given when the paper was left out. */
  leftOutReason?: string | null;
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

/** One line of read text, as the wire sends it. */
export interface PaperLineDto {
  text: string;
  page: number;
  line: number;
}

/** One cell of a read table, as the wire sends it. */
export interface PaperCellDto {
  text: string;
  page: number;
  row: number;
  column: number;
}

export interface PaperTableDto {
  headers?: string[];
  rows?: PaperCellDto[][];
}

/** One line of the file while picking the header. A line kept as one piece of text cannot name columns. */
export interface HeaderChoice {
  cells: string[];
  canPick: boolean;
}

export interface PaperTable {
  headers: string[];
  rows: PaperCellDto[][];
}

/** A guess about what the paper is. The wire can leave its lists out, so screens see only `Suggestion`. */
export interface SuggestionDto {
  kindId: string;
  displayName: string;
  enabled: boolean;
  score: number;
  evidence?: string[];
  destinationLabel: string;
  fields?: PaperFieldDto[];
  guessedMap?: Record<string, FieldMapEntryDto | null> | null;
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

/** The read-back a screen draws. Any list can be missing from the wire. */
export interface PreviewDto {
  headerLines?: HeaderChoice[];
  headerLine?: number;
  lines?: PaperLineDto[];
  tables?: PaperTableDto[];
  warnings?: string[];
  suggestions?: SuggestionDto[];
  /** BG-189: when the preview truncates rows, the backend says so here. */
  rowCountNotice?: string | null;
}

/** The read-back with every list a screen reads as a real array. */
export interface Preview {
  headerLines: HeaderChoice[];
  headerLine: number;
  lines: PaperLineDto[];
  tables: PaperTable[];
  warnings: string[];
  suggestions: Suggestion[];
  /** BG-189: "Showing 12 of 13 rows…" when the preview cut rows, null when nothing was cut. */
  rowCountNotice: string | null;
}

export interface ReviewDto {
  templateName?: string;
  matchedTemplate?: boolean;
  templateId?: string | null;
  mappedColumns?: string[] | null;
  records?: { values?: Record<string, string> }[];
  checks?: { title: string; status: string; detail: string }[];
  addCount?: number;
  destinationLabel?: string;
  primaryLabel?: string;
  rowNotes?: (string | null)[];
  /** BG-186: the sentence Add would refuse this paper with, or null when Add would go ahead. */
  refusal?: string | null;
  alreadyAdded?: boolean;
  /** BG-215: rows the kind read but could not turn into records, with their masked text. */
  notRead?: { row?: number; text?: string; reason?: string; skippedLine?: number | null }[] | null;
  handLines?: HandLine[] | null;
}

/** BG-286: a line typed in by hand, until the paper is added. Money out is below zero. */
export interface HandLine {
  line: number;
  date: string;
  description: string;
  amount: number;
}

export interface NotReadLine {
  row: number;
  text: string;
  reason: string;
  /** BG-286: which skipped line this is, when a person can add it by hand; null when not. */
  skippedLine: number | null;
}

/** The check screen's data with every list a screen reads as a real array. */
export interface Review {
  templateName: string;
  matchedTemplate: boolean;
  templateId: string | null;
  mappedColumns: string[];
  records: { values: Record<string, string> }[];
  checks: { title: string; status: string; detail: string }[];
  addCount: number;
  destinationLabel: string;
  primaryLabel: string;
  rowNotes: (string | null)[];
  refusal: string | null;
  /** The server's own answer to "is this paper in the books or waiting to post?" */
  alreadyAdded: boolean;
  notRead: NotReadLine[];
  handLines: HandLine[];
}

/** BG-216: a saved template with what the check screen needs to correct it. */
export interface TemplateFixDto {
  id?: string;
  name?: string;
  kindId?: string;
  format?: string;
  fieldMap?: Record<string, FieldMapEntryDto | null> | null;
  options?: { dateStyle?: string | null; amountLayout?: string | null } | null;
  papers?: { id?: string; fileName?: string; status?: string; layout?: string; ready?: string }[] | null;
  paperId?: string | null;
}

export interface TemplateFix {
  id: string;
  name: string;
  kindId: string;
  format: string;
  fieldMap: Record<string, FieldMapEntryDto | null>;
  /** Every stored option, so a correction can send back the ones this screen does not show. */
  options: { dateStyle: string | null; amountLayout: string | null; [other: string]: unknown } | null;
  papers: { id: string; fileName: string; status: string; layout: string; ready: string }[];
  paperId: string | null;
}

export interface SetKindResult {
  id: string;
  kindId: string | null;
  layoutStage: PaperStageState;
  readyStage: PaperStageState;
  templateId: string | null;
}

export const STAGES = ['read', 'mask', 'identify', 'layout', 'ready'] as const;
export const STAGE_LABELS = ['Read', 'Mask', 'Identify', 'Layout', 'Ready'] as const;

const list = <T,>(value: T[] | null | undefined): T[] => (Array.isArray(value) ? value : []);

function normaliseSuggestion(dto: SuggestionDto): Suggestion {
  return {
    ...dto,
    enabled: dto.enabled === true,
    evidence: list(dto.evidence),
    fields: list(dto.fields),
    guessedMap: dto.guessedMap ?? {},
  };
}

/** A read-back whose every list is a real array, so a screen can draw it without asking. */
export function normalisePreview(dto: PreviewDto | null | undefined): Preview {
  return {
    lines: list(dto?.lines),
    tables: list(dto?.tables).map((t) => ({ headers: list(t?.headers), rows: list(t?.rows) })),
    warnings: list(dto?.warnings),
    suggestions: list(dto?.suggestions).map(normaliseSuggestion),
    rowCountNotice: typeof dto?.rowCountNotice === 'string' ? dto.rowCountNotice : null,
    headerLines: list(dto?.headerLines),
    headerLine: typeof dto?.headerLine === 'number' ? dto.headerLine : -1,
  };
}

/** The check screen's data with every list filled in, so a screen can draw it without asking. */
export function normaliseReview(dto: ReviewDto | null | undefined): Review {
  return {
    templateName: dto?.templateName ?? '',
    matchedTemplate: dto?.matchedTemplate === true,
    templateId: dto?.templateId ?? null,
    mappedColumns: Array.isArray(dto?.mappedColumns) ? dto.mappedColumns : [],
    records: list(dto?.records).map((r) => ({ values: r?.values ?? {} })),
    checks: list(dto?.checks),
    addCount: dto?.addCount ?? 0,
    destinationLabel: dto?.destinationLabel ?? '',
    primaryLabel: dto?.primaryLabel ?? '',
    rowNotes: list(dto?.rowNotes),
    refusal: typeof dto?.refusal === 'string' ? dto.refusal : null,
    alreadyAdded: dto?.alreadyAdded === true,
    handLines: list(dto?.handLines),
    notRead: list(dto?.notRead).map((line) => ({
      row: typeof line?.row === 'number' ? line.row : 0,
      text: line?.text ?? '',
      reason: line?.reason ?? '',
      skippedLine: typeof line?.skippedLine === 'number' ? line.skippedLine : null,
    })),
  };
}

/** A saved template as the correction screen reads it: every list a real array. */
export function normaliseTemplateFix(dto: TemplateFixDto | null | undefined): TemplateFix {
  return {
    id: dto?.id ?? '',
    name: dto?.name ?? '',
    kindId: dto?.kindId ?? '',
    format: dto?.format ?? '',
    fieldMap: dto?.fieldMap ?? {},
    options: {
      ...dto?.options,
      dateStyle: dto?.options?.dateStyle ?? null,
      amountLayout: dto?.options?.amountLayout ?? null,
    },
    papers: list(dto?.papers).map((paper) => ({
      id: paper?.id ?? '',
      fileName: paper?.fileName ?? '',
      status: paper?.status ?? '',
      layout: paper?.layout ?? '',
      ready: paper?.ready ?? '',
    })),
    paperId: dto?.paperId ?? null,
  };
}

export const listPapers = () => api<PaperRow[]>('/papers');
export const previewPaper = async (id: string, rows = 12) =>
  normalisePreview(await api<PreviewDto>(`/papers/${id}/preview?rows=${rows}`));
export const setKind = (id: string, kindId: string) =>
  api<SetKindResult>(`/papers/${id}/kind`, { method: 'POST', body: { kindId } });
export const setHeaderRow = (id: string, line: number) =>
  api<{ id: string }>(`/papers/${id}/header-row`, { method: 'POST', body: { line } });
export const addSkippedLine = (
  id: string,
  line: number,
  body: { date: string; description: string; moneyIn: boolean; amount: number },
) => api<{ id: string }>(`/papers/${id}/skipped-lines/${line}`, { method: 'POST', body });
export const removeSkippedLine = (id: string, line: number) =>
  api<{ id: string }>(`/papers/${id}/skipped-lines/${line}`, { method: 'DELETE' });
export const saveTemplate = (
  id: string,
  body: { templateId?: string; name?: string; fieldMap?: Record<string, FieldMapEntryDto | null>; options?: unknown },
) => api<{ id: string; templateId: string | null }>(`/papers/${id}/template`, { method: 'POST', body });
/**
 * BG-186: the review runs every check Add runs, so the screen passes the bank account it has
 * picked. A refusal sentence means Add would refuse this paper, so it is never shown Ready.
 */
export const reviewPaper = async (id: string, bankAccountId?: string, leftOut: number[] = []) => {
  const query = new URLSearchParams(leftOut.map((row) => ['leftOut', String(row)]));
  if (bankAccountId) query.set('bankAccountId', bankAccountId);
  const text = query.toString();
  return normaliseReview(await api<ReviewDto>(`/papers/${id}/review${text ? `?${text}` : ''}`));
};
/** BG-216: the saved template and the papers in its layout, so the check screen can open one. */
export const getTemplateFix = async (id: string) =>
  normaliseTemplateFix(await api<TemplateFixDto>(`/templates/${id}`));

/** BG-216: the correction goes through the same rule save uses, and never touches a posted entry. */
export const correctTemplate = async (
  id: string,
  body: { name?: string; fieldMap?: Record<string, FieldMapEntryDto | null>; options?: unknown },
) => normaliseTemplateFix(await api<TemplateFixDto>(`/templates/${id}`, { method: 'PUT', body }));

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

/** BG-228: leave a paper out of the books on purpose, with a short reason, or put it back. */
export const setPaperLeftOut = (id: string, leftOut: boolean, reason?: string) =>
  api<{ id: string; leftOutOnPurpose: boolean; leftOutReason: string | null; status: string }>(
    `/papers/${id}/left-out`,
    { method: 'POST', body: { leftOut, reason } },
  );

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
