import { useCallback, useEffect, useRef, useState } from 'react';
import { ApiError, api } from '../../shared/api';
import { checkLook } from '../../shared/checkStatus';
import { filterBankOrCardAccounts, type AccountOption } from '../../shared/accounts';
import { isUnimportedPaper } from '../../shared/inboxRule';
import { yearNotice } from '../../shared/postYear';
import { useBookTaxYear } from '../../shared/useBookTaxYear';
import { HeaderRowPicker } from './HeaderRowPicker';
import { SkippedLines, type TypedLine } from './SkippedLines';
import {
  STAGES,
  STAGE_LABELS,
  addPaper,
  correctTemplate,
  getTemplateFix,
  listPapers,
  previewPaper,
  reviewPaper,
  saveTemplate,
  setHeaderRow,
  setKind,
  addSkippedLine,
  removeSkippedLine,
  setPaperLeftOut,
  type FieldMapEntryDto,
  type PaperRow,
  type Preview,
  type Review,
  type Suggestion,
  type TemplateFix,
} from './api';
import { TemplateConfirm } from './TemplateConfirm';
import { uploadPapers } from '../../shared/uploads';
import './papers.css';

/** A date or an amount: digits and their punctuation only. */
const isFigure = (text = '') => /^[\s()$-]*\d[\d\s.,/()$-]*$/.test(text);

type Step = 'inbox' | 'kind' | 'layout' | 'review';

// Mirrors how the trip log reads miles: the miles column, else odometer end minus start.
function milesProblem(values: Record<string, string | undefined>): string | null {
  const read = (text = '') => {
    const t = text.trim().replace(/,/g, '').replace(/^\((.*)\)$/, '-$1');
    return t === '' ? NaN : Number(t);
  };
  let miles = read(values.miles);
  if (Number.isNaN(miles)) miles = read(values.odometerEnd) - read(values.odometerStart);
  if (Number.isNaN(miles)) return null;
  if (miles < 0) return 'Miles cannot be negative.';
  if (miles === 0) return 'Miles must be more than 0.';
  return Math.abs(miles * 100 - Math.round(miles * 100)) > 1e-6
    ? 'Use at most 2 decimal places, like 12.35.'
    : null;
}

const DEFAULT_OPTIONS = { dateStyle: 'Auto', amountLayout: 'Signed' };
type Filter = 'all' | 'Needs you' | 'Ready' | "Can't read";

const FILTERS: Filter[] = ['all', 'Needs you', 'Ready', "Can't read"];
const FORMATS = ['.pdf', '.docx', '.html', '.txt', '.csv', '.ofx', '.qfx'];
const DATE_STYLES = ['Auto', 'yyyy-MM-dd', 'MM/dd/yyyy', 'dd/MM/yyyy'];
const AMOUNT_LAYOUTS = ['Signed', 'SignedReversed', 'DebitCredit', 'Indicator'];
/** What a person reads for each stored layout value. The value sent to the API stays the code name. */
const LAYOUT_LABELS: Record<string, string> = {
  Signed: 'One signed amount',
  SignedReversed: 'One signed amount, signs swapped',
  DebitCredit: 'Separate debit and credit columns',
  Indicator: 'Amount plus a plus or minus sign',
};

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

function stageClass(state: string): string {
  switch (state) {
    case 'done':
      return 'seg done';
    case 'needsYou':
      return 'seg needs';
    case 'failed':
      return 'seg failed';
    default:
      return 'seg idle';
  }
}

function tagClass(format: string): string {
  switch (format) {
    case 'pdf':
      return 'ftag pdf';
    case 'csv':
      return 'ftag csv';
    case 'word':
      return 'ftag docx';
    case 'html':
      return 'ftag html';
    default:
      return 'ftag txt';
  }
}

// BG-151: preview text is masked once, in the backend (the same IPiiMasker rule the rest of
// the app uses, applied when the paper is ingested). No second regex here.

const countOf = (count: number, noun: string) => `${count} ${noun}${count === 1 ? '' : 's'}`;

export function PapersScreen() {
  const [step, setStep] = useState<Step>('inbox');
  const [papers, setPapers] = useState<PaperRow[]>([]);
  const [filter, setFilter] = useState<Filter>('all');
  const [selected, setSelected] = useState<string | null>(null);
  const [preview, setPreview] = useState<Preview | null>(null);
  const [headerBusy, setHeaderBusy] = useState(false);
  const [kind, setKindState] = useState<string>('');
  const [map, setMap] = useState<Record<string, FieldMapEntryDto | null>>({});
  // The kind the column map was filled for, so confirming the same kind keeps hand-made choices.
  const mapKind = useRef('');
  const [options, setOptions] = useState(DEFAULT_OPTIONS);
  const bookYear = useBookTaxYear();
  const [templateName, setTemplateName] = useState('');
  /** BG-216: the saved template being corrected, or null when this paper is mapping a new layout. */
  const [fixing, setFixing] = useState<TemplateFix | null>(null);
  const [review, setReview] = useState<Review | null>(null);
  // BG-241: papers whose template the person has accepted this session. A reload asks again.
  const [accepted, setAccepted] = useState<ReadonlySet<string>>(new Set());
  const [accounts, setAccounts] = useState<AccountOption[]>([]);
  const [accountId, setAccountId] = useState('');
  const [activeField, setActiveField] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const [purposeFixes, setPurposeFixes] = useState<Record<number, string>>({});
  const [leftOut, setLeftOut] = useState<Record<number, boolean>>({});
  /** BG-190: the opened paper was already added, so the review draws read-only. */
  const [addedAlready, setAddedAlready] = useState(false);
  /** F1/BG-202: the owner was told how many rows post to another year and has not answered yet. */
  const [confirmYear, setConfirmYear] = useState(false);
  const fileInput = useRef<HTMLInputElement>(null);
  /** BG-220: while one upload is in flight a second drop or change call is dropped. */
  const uploading = useRef(false);
  /** BG-208: the paper opened last, so a re-open of the same paper keeps its bank-account pick. */
  const lastOpened = useRef<string | null>(null);

  const refresh = useCallback(async () => {
    try {
      setPapers(await listPapers());
      setError('');
    } catch (err) {
      setError(errorText(err));
    }
  }, []);

  /** BG-228: leave a paper out of the books with a short reason, or put it back. */
  const toggleLeftOut = async (row: PaperRow) => {
    setError('');
    setDone('');
    try {
      if (row.leftOutOnPurpose) {
        await setPaperLeftOut(row.id, false);
        setDone('Paper put back in the inbox.');
      } else {
        const reason = window.prompt('Why is this paper left out of the books? (a short reason)');
        if (!reason?.trim()) return;
        await setPaperLeftOut(row.id, true, reason.trim());
        setDone('Paper left out of the books.');
      }
      await refresh();
    } catch (err) {
      setError(errorText(err));
    }
  };

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const backToInbox = useCallback(() => {
    setStep('inbox');
    setSelected(null);
    setPreview(null);
    setReview(null);
    setConfirmYear(false);
    setError('');
    setPurposeFixes({});
    setLeftOut({});
    setAddedAlready(false);
  }, []);

  useEffect(() => {
    if (step === 'inbox') return undefined;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      event.preventDefault();
      backToInbox();
    };
    window.addEventListener('keydown', onKey, true);
    return () => window.removeEventListener('keydown', onKey, true);
  }, [step, backToInbox]);

  const loadAccounts = async () => {
    try {
      const all = await api<AccountOption[]>('/ledger/accounts');
      setAccounts(filterBankOrCardAccounts(all));
    } catch {
      setAccounts([]);
      setError('Could not load your accounts, so the bank list is empty. Pick it again to retry.');
    }
  };

  const openPaper = async (row: PaperRow) => {
    if (
      row.status === "Can't read" &&
      row.identify !== 'needsYou' &&
      row.layout !== 'needsYou' &&
      row.ready !== 'needsYou' &&
      row.ready !== 'done'
    ) {
      setError(row.errorMessage || 'This paper could not be read.');
      return;
    }
    setSelected(row.id);
    setDone('');
    setError('');
    // BG-199: the bank account picked on the previous paper belongs to that paper. Opening
    // a different one starts with nothing picked, so Add stays off until the user picks again.
    // BG-208: re-opening the same paper keeps its pick, so nobody has to pick it twice.
    const keepsPick = lastOpened.current === row.id;
    if (!keepsPick) setAccountId('');
    lastOpened.current = row.id;
    // BG-208 (round 8): the check screen's review asks Add's own bank-account check, so it
    // must be asked about the account the select shows. A kept pick goes with the request;
    // a cleared pick sends nothing, so a fresh paper still refuses Add until one is picked.
    const pickedAccountId = keepsPick ? accountId || undefined : undefined;
    // BG-168: clear the previous paper's review so the layout banner never shows a
    // stale template name from a paper opened earlier.
    setReview(null);
    setFixing(null);
    // One paper's template options must not carry over to the next one.
    setOptions(DEFAULT_OPTIONS);
    setTemplateName('');
    // BG-190: a paper whose ready stage is done was already added; opening it again
    // draws the review read-only instead of offering Add a second time.
    setAddedAlready(row.ready === 'done');
    try {
      const p = await previewPaper(row.id);
      setPreview(p);
      const suggested = p.suggestions.find((s) => s.enabled) ?? p.suggestions[0];
      if (suggested) {
        // BG-211: the kind saved on the paper wins, so a paper reopened with no template still
        // shows the kind the person confirmed instead of an empty pick.
        const chosen = row.kindId ?? row.suggestedKindId ?? suggested.kindId;
        setKindState(chosen);
        fillMap(chosen, p.suggestions.find((s) => s.kindId === chosen)?.guessedMap);
      }
      if (row.identify === 'needsYou') setStep('kind');
      else if (row.layout === 'needsYou') setStep('layout');
      else if (row.ready === 'needsYou' || row.ready === 'done' || row.status === 'Ready') {
        const next = await reviewPaper(row.id, pickedAccountId);
        setReview(next);
        // BG-219: a paper marked added whose rows are gone is recoverable — Add stages
        // the rows again. A refusal can also just mean "pick an account", so only the server's own
        // already-added answer draws the review read-only.
        setAddedAlready(next.alreadyAdded);
        setStep('review');
        void loadAccounts();
      }
    } catch (err) {
      setError(errorText(err));
    }
  };

  const fillMap = (kindId: string, next: Record<string, FieldMapEntryDto | null> | null | undefined) => {
    mapKind.current = kindId;
    setMap(next ?? {});
  };

  /** Opens the column screen on a saved template, with the options it was saved with. */
  const showTemplate = (template: TemplateFix) => {
    setFixing(template);
    setTemplateName(template.name);
    setKindState(template.kindId);
    fillMap(template.kindId, template.fieldMap);
    setOptions({
      dateStyle: template.options?.dateStyle ?? DEFAULT_OPTIONS.dateStyle,
      amountLayout: template.options?.amountLayout ?? DEFAULT_OPTIONS.amountLayout,
    });
    setStep('layout');
  };

  /**
   * BG-216: "Fix columns" on a saved template opens this screen with that template loaded. The
   * template has no paper of its own, so the newest paper in the same layout is the one re-read.
   */
  const openFix = useCallback(
    async (templateId: string) => {
      try {
        const template = await getTemplateFix(templateId);
        const paper = template.papers[0];
        if (!paper) {
          setError('No paper uses this layout yet, so there is nothing to fix.');
          return;
        }
        const rows = await listPapers();
        const row = rows.find((r) => r.id === paper.id);
        if (!row) {
          setError('That paper is no longer in the inbox.');
          return;
        }
        setTemplateName(template.name);
        await openPaper(row);
        showTemplate(template);
      } catch (err) {
        setError(errorText(err));
      }
    },
    // openPaper is redefined every render; the mode is entered once per hash.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [],
  );

  useEffect(() => {
    const query = window.location.hash.split('?')[1] ?? '';
    const templateId = new URLSearchParams(query).get('fix');
    if (templateId) void openFix(templateId);
  }, [openFix]);

  const onFiles = async (files: FileList | File[]) => {
    // BG-220: one drop is one upload. The drop and the file input can both fire for the same
    // files, and a double post made two inbox papers with no duplicate badge. A second call
    // while one upload is in flight is dropped, not posted twice.
    if (uploading.current) return;
    uploading.current = true;
    try {
      await uploadPapers(Array.from(files));
      await refresh();
    } catch (err) {
      setError(errorText(err));
    } finally {
      uploading.current = false;
    }
  };

  const acceptTemplate = () => {
    if (selected) setAccepted((done) => new Set(done).add(selected));
  };

  /** BG-241: "Change the map" opens the column screen on the matched template, the BG-216 fix flow. */
  const changeMap = async (templateId: string) => {
    try {
      showTemplate(await getTemplateFix(templateId));
    } catch (err) {
      setError(errorText(err));
    }
  };

  const confirmKind = async () => {
    if (!selected) return;
    try {
      const result = await setKind(selected, kind);
      if (result.layoutStage === 'done') {
        // BG-208: a pick made before this paper was re-opened still judges the review.
        setReview(await reviewPaper(selected, accountId || undefined));
        setStep('review');
        void loadAccounts();
      } else {
        // BG-280: a receipt's lines become its columns once the kind is known, so the paper is read again.
        setPreview(await previewPaper(selected));
        if (mapKind.current !== kind) fillMap(kind, suggestions.find((s) => s.kindId === kind)?.guessedMap);
        setStep('layout');
      }
    } catch (err) {
      setError(errorText(err));
    }
  };

  /** BG-286: the typed line becomes a row to check, so every check is asked again. */
  const changeByHand = async (change: (id: string) => Promise<unknown>): Promise<boolean> => {
    if (!selected) return false;
    setHeaderBusy(true);
    try {
      await change(selected);
      setReview(await reviewPaper(selected, accountId || undefined));
      return true;
    } catch (err) {
      setError(errorText(err));
      return false;
    } finally {
      setHeaderBusy(false);
    }
  };

  /** BG-283: the paper is cut again at the picked row, so the columns are guessed again from it. */
  const pickHeaderRow = async (line: number) => {
    if (!selected) return;
    setHeaderBusy(true);
    try {
      await setHeaderRow(selected, line);
      const next = await previewPaper(selected);
      setPreview(next);
      fillMap(kind, next.suggestions.find((s) => s.kindId === kind)?.guessedMap);
    } catch (err) {
      setError(errorText(err));
    } finally {
      setHeaderBusy(false);
    }
  };

  const saveAndReview = async () => {
    if (!selected) return;
    try {
      if (fixing) {
        // BG-216: correct the saved template instead of saving a second one, then re-read this paper.
        await correctTemplate(fixing.id, {
          fieldMap: map,
          options: {
            debitsCarryMinus: false,
            balanceMeaning: 'FromAccountType',
            ...fixing.options,
            dateStyle: options.dateStyle === 'Auto' ? null : options.dateStyle,
            amountLayout: options.amountLayout,
          },
        });
        setReview(await reviewPaper(selected, accountId || undefined));
        acceptTemplate();
        setStep('review');
        void loadAccounts();
        return;
      }
      await saveTemplate(selected, {
        name: templateName,
        fieldMap: map,
        options: {
          dateStyle: options.dateStyle === 'Auto' ? null : options.dateStyle,
          amountLayout: options.amountLayout,
          debitsCarryMinus: false,
          balanceMeaning: 'FromAccountType',
        },
      });
      // BG-208: a pick made before this paper was re-opened still judges the review.
      setReview(await reviewPaper(selected, accountId || undefined));
      setStep('review');
      void loadAccounts();
    } catch (err) {
      setError(errorText(err));
    }
  };

  /** BG-186: the sentence Add would refuse this paper with, or null when Add would go ahead. */
  const refusal = review?.refusal ?? null;

  const confirmAdd = async () => {
    if (!selected) return;
    try {
      const leftOutRows = Object.keys(leftOut).filter((k) => leftOut[Number(k)]).map(Number);
      const result = await addPaper(selected, accountId || null, purposeFixes, leftOutRows);
      setDone(
        result.destination === 'import'
          ? `Added ${result.added} to the import batch. Sort and post shows them now.`
          : `Added ${result.added} to ${result.destination === 'mileage-log' ? 'the mileage log' : 'Expenses'}.`,
      );
      setPurposeFixes({});
      setLeftOut({});
      setConfirmYear(false);
      setStep('inbox');
      await refresh();
    } catch (err) {
      setError(errorText(err));
    }
  };

  // The API module hands these over with every list a real array; the locals make each
  // render site total, so a list the wire left out can only empty a panel.
  const lines = preview?.lines ?? [];
  const suggestions = preview?.suggestions ?? [];
  const tables = preview?.tables ?? [];
  const records = review?.records ?? [];
  const checks = review?.checks ?? [];
  // The reader's count of skipped lines goes only when the hand list covers every one of them.
  const handListed = review ? review.handLines.length + review.notRead.filter((l) => l.skippedLine !== null).length : 0;
  // BG-299: each list carries its own count, so a number never disagrees with the lines under it.
  const notReadLists = [
    { title: 'above the header, skipped', lines: addedAlready ? (review?.notRead ?? []).filter((l) => l.skippedLine !== null) : [] },
    { title: 'balance only, not a transaction', lines: (review?.notRead ?? []).filter((l) => l.skippedLine === null && l.reason === 'Balance line') },
    { title: 'not read', lines: (review?.notRead ?? []).filter((l) => l.skippedLine === null && l.reason !== 'Balance line') },
  ].filter((list) => list.lines.length > 0);
  const notChecked = checks.filter((c) => c.status === 'notChecked').length;
  const rowNotes = review?.rowNotes ?? [];
  // F1/BG-202: a row whose date is outside the books' tax year says so before Add, in the same
  // words the journal form and Sort use. One confirm at Add names how many rows are affected.
  const rowNotice = records.map((r) => yearNotice(r.values.date, bookYear));
  const badMiles = records.map((r) => (kind === 'trip-log' ? milesProblem(r.values) : null));
  /** Leaving a row out changes what the checks look at, so they run again without it. */
  const leaveRowOut = (index: number) => {
    const next = { ...leftOut, [index]: !leftOut[index] };
    setLeftOut(next);
    if (!selected) return;
    const rows = Object.keys(next).filter((k) => next[Number(k)]).map(Number);
    reviewPaper(selected, accountId || undefined, rows)
      .then((fresh) => setReview((current) => (current && current.records === review?.records ? { ...current, checks: fresh.checks } : current)))
      .catch(() => undefined); // The row is still left out; Add runs its own checks.
  };

  const badMilesOpen = badMiles.some((m, i) => m !== null && leftOut[i] !== true);
  const yearPhrase = (() => {
    const counts = new Map<number, number>();
    records.forEach((_row, i) => {
      const notice = rowNotice[i];
      if (!notice || leftOut[i] === true) return;
      const year = Number(notice.slice('This posts to '.length));
      counts.set(year, (counts.get(year) ?? 0) + 1);
    });
    return [...counts.entries()]
      .sort((a, b) => a[0] - b[0])
      .map(([year, count]) => `${count} ${count === 1 ? 'row posts' : 'rows post'} to ${year}`)
      .join(', ');
  })();

  // BG-173 + BG-179 (decision 8): the one inbox rule (shared/inboxRule, mirroring the
  // backend InboxRule.IsUnimported) drives the chips and the counter, so every surface
  // agrees on what still needs a person.
  const suggestion: Suggestion | undefined = suggestions.find((s) => s.kindId === kind);
  const visible = papers.filter((p) => {
    if (filter === 'all') return true;
    if (filter === 'Needs you') return isUnimportedPaper(p);
    if (filter === 'Ready') return !isUnimportedPaper(p);
    return p.status === filter;
  });
  const counts = {
    ready: papers.filter((p) => !isUnimportedPaper(p)).length,
    need: papers.filter(isUnimportedPaper).length,
    cant: papers.filter((p) => p.status === "Can't read").length,
  };

  const table = tables[0];
  const sampleRow = table?.rows[1] ?? [];

  return (
    <div className="papers">
      {error && (
        <p role="alert" className="error-line">
          {error}
        </p>
      )}
      {done && <p className="ok-line">{done}</p>}

      {step === 'inbox' && (
        <div className="inbox">
          <div
            className="dropzone"
            onDragOver={(e) => e.preventDefault()}
            onDrop={(e) => {
              e.preventDefault();
              void onFiles(e.dataTransfer.files);
            }}
          >
            <span className="drop-icon" aria-hidden>
              ⇪
            </span>
            <strong>Drop files here</strong>
            <span className="muted">
              Or press Ctrl O. Web links are never opened: save the page to your PC first, then drop the file.
            </span>
            <span className="fmt-chips">
              {FORMATS.map((f) => (
                <code key={f} className="fmt-chip">
                  {f}
                </code>
              ))}
              <code className="fmt-chip dashed">photos, later</code>
            </span>
            <button type="button" className="btn btn-primary" onClick={() => fileInput.current?.click()}>
              Choose files
            </button>
            <input
              ref={fileInput}
              type="file"
              multiple
              accept={FORMATS.join(',')}
              aria-label="Choose paper files"
              hidden
              onChange={(e) => {
                if (e.target.files) void onFiles(e.target.files);
                e.target.value = '';
              }}
            />
          </div>

          <div className="filters" role="group" aria-label="Filter papers">
            {FILTERS.map((f) => {
              const count =
                f === 'all' ? papers.length : f === 'Needs you' ? counts.need : f === 'Ready' ? counts.ready : counts.cant;
              return (
                <button
                  key={f}
                  type="button"
                  className={filter === f ? 'fchip active' : 'fchip'}
                  aria-pressed={filter === f}
                  onClick={() => setFilter(f)}
                >
                  {f === 'all' ? `All (${count})` : `${f} (${count})`}
                </button>
              );
            })}
          </div>

          <div className="inbox-cols">
            <ul className="paper-list">
              {visible.map((p) => (
                <li key={p.id} className={p.status === 'Needs you' ? 'paper-row needsyou' : 'paper-row'}>
                  <span className={tagClass(p.format)}>{p.format.toUpperCase()}</span>
                  <button type="button" className="paper-open" aria-label={`Open ${p.fileName}`} onClick={() => void openPaper(p)}>
                    <span className="mono pname">{p.fileName}</span>
                  </button>
                  <span className={`status-pill ${p.status === 'Ready' ? 'ok' : p.status === "Can't read" ? 'bad' : p.status === 'Left out' ? 'ok' : 'warn'}`}>
                    {p.status}
                  </span>
                  <span className="pmeta">
                    {p.kindId ? `Set as: ${p.kindId}` : p.suggestedKindId ? `Suggested: ${p.suggestedKindId}` : 'Not identified yet'}
                    {p.matchedTemplateName ? ` · ${p.matchedTemplateName}` : ''}
                    {p.errorMessage ? ` · ${p.errorMessage}` : ''}
                    {p.leftOutOnPurpose && p.leftOutReason ? ` · Left out: ${p.leftOutReason}` : ''}
                  </span>
                  <ol className="stagebar" aria-label="Stages">
                    {STAGES.map((s, i) => (
                      <li key={s}>
                        <button type="button" className={stageClass(p[s])} onClick={() => void openPaper(p)}>
                          {STAGE_LABELS[i]}
                        </button>
                      </li>
                    ))}
                  </ol>
                  {!p.leftOutOnPurpose && p.status !== 'Ready' && (
                    <button
                      type="button"
                      className="btn btn-quiet btn-sm"
                      aria-label={`Leave ${p.fileName} out of the books`}
                      onClick={() => void toggleLeftOut(p)}
                    >
                      Leave out
                    </button>
                  )}
                  {p.leftOutOnPurpose && (
                    <button
                      type="button"
                      className="btn btn-quiet btn-sm"
                      aria-label={`Put ${p.fileName} back in the inbox`}
                      onClick={() => void toggleLeftOut(p)}
                    >
                      Put back
                    </button>
                  )}
                </li>
              ))}
              {visible.length === 0 && <li className="muted">No papers here yet.</li>}
            </ul>

            <aside className="batch-col">
              <h2>This batch</h2>
              <p>Ready: {counts.ready}</p>
              <p>Need you: {counts.need}</p>
              <p>Can't read: {counts.cant}</p>
              <h2>Masked before saving</h2>
              <p className="muted">Originals stay in your encrypted books folder. Nothing leaves this PC.</p>
            </aside>
          </div>
        </div>
      )}

      {step !== 'inbox' && (
        <div className="paper-detail-bar">
          <button type="button" className="btn btn-quiet" onClick={backToInbox}>
            Back to inbox
          </button>
        </div>
      )}

      {step === 'kind' && preview && (
        <div className="kind-step">
          <h2>What is it?</h2>
          {preview.warnings.map((w) => (
            <p key={w} className="muted">{w}</p>
          ))}
          <div className="kind-cols">
            <div className="preview-pane">
              {lines.map((l) => (
                <p key={`${l.page}:${l.line}`} className="mono pline">
                  {l.text}
                </p>
              ))}
              {table && (
                <table className="preview-table">
                  <thead>
                    <tr>
                      {table.headers.map((h, i) => (
                        <th key={i}>{h}</th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {table.rows.slice(0, 12).map((row, ri) => (
                      <tr key={ri}>
                        {row.map((c) => (
                          // BG-196: a 700-character description must wrap inside its cell.
                          <td key={c.column} className="preview-cell">{c.text}</td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
              {preview.rowCountNotice && <p className="muted">{preview.rowCountNotice}</p>}
            </div>
            <div
              className="kind-list"
              role="radiogroup"
              aria-label="Kind of paper"
              onKeyDown={(e) => {
                const n = Number(e.key);
                const s = suggestions[n - 1];
                if (s && s.enabled) setKindState(s.kindId);
              }}
            >
              {suggestion && (
                <div className="suggested panel-card">
                  <strong>Suggested: {suggestion.displayName}</strong>
                  <span className="status-pill ok">{suggestion.score}% sure</span>
                  <ul>
                    {suggestion.evidence.map((ev) => (
                      <li key={ev}>{ev}</li>
                    ))}
                  </ul>
                </div>
              )}
              {suggestions.map((s, i) => (
                <button
                  key={s.kindId}
                  type="button"
                  role="radio"
                  aria-checked={s.kindId === kind}
                  className="kind-row"
                  disabled={!s.enabled}
                  onClick={() => setKindState(s.kindId)}
                >
                  <span>
                    {i + 1}. {s.displayName}
                    {!s.enabled && <em> Coming next</em>}
                  </span>
                  <span className="muted">{s.destinationLabel}</span>
                  <span className="confbar">
                    <span style={{ width: `${s.score}%` }} />
                  </span>
                  <span className="mono muted">{s.score}%</span>
                </button>
              ))}
              <button
                type="button"
                className="tax-row"
                disabled
              >
                Tax form — W-2, W-9 and 1099 have their own step.
              </button>
              <button type="button" className="btn btn-primary" onClick={() => void confirmKind()}>
                Confirm: {suggestion?.displayName ?? 'this kind'}
              </button>
            </div>
          </div>
        </div>
      )}

      {step === 'layout' && preview && suggestion && (
        <div className="layout-step">
          <p className="banner accent">
            {fixing
              ? `Fixing the columns for “${fixing.name}”. Saving re-reads this paper; entries already added never change.`
              : review?.matchedTemplate
                ? `Matches “${review.templateName}”.`
                : 'New layout. TrueBalance guessed every column below from the headings. Check them, name it, done.'}
          </p>
          {!fixing && (
            <HeaderRowPicker
              key={`${selected}:${preview.headerLine}`}
              lines={preview.headerLines}
              current={preview.headerLine}
              busy={headerBusy}
              onUse={(line) => void pickHeaderRow(line)}
            />
          )}
          <div className="layout-cols">
            <div className="preview-pane sheet">
              {lines.map((l) => (
                <p key={`${l.page}:${l.line}`} className="mono pline">
                  {l.text}
                </p>
              ))}
              {table && (
                <table className="preview-table">
                  <thead>
                    <tr>
                      {table.headers.map((h, i) => (
                        <th
                          key={i}
                          className={activeField && map[activeField]?.column === i ? 'lit-head' : ''}
                          style={
                            (activeField && map[activeField]?.column === i
                              ? { '--fcol': `var(--f${(i % 7) + 1})` }
                              : undefined) as React.CSSProperties | undefined
                          }
                        >
                          {h}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {table.rows.slice(0, 12).map((row, ri) => (
                      <tr key={ri}>
                        {row.map((c) => (
                          <td
                            key={c.column}
                            className={`preview-cell${isFigure(c.text) ? ' figure' : ''}${activeField && map[activeField]?.column === c.column ? ' lit' : ''}`}
                            style={
                              (activeField && map[activeField]?.column === c.column
                                ? { '--fcol': `var(--f${(c.column % 7) + 1})` }
                                : undefined) as React.CSSProperties | undefined
                            }
                          >
                            {c.text}
                          </td>
                        ))}
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
              {preview.rowCountNotice && <p className="muted">{preview.rowCountNotice}</p>}
            </div>
            <div className="field-list">
              {suggestion.fields.map((f, fi) => (
                <div
                  key={f.name}
                  className="field-row"
                  style={{ '--fcol': `var(--f${(fi % 7) + 1})` } as React.CSSProperties}
                  onMouseEnter={() => setActiveField(f.name)}
                  onFocus={() => setActiveField(f.name)}
                  onMouseLeave={() => setActiveField(null)}
                  onBlur={() => setActiveField(null)}
                >
                  <span className="fcol-sq" />
                  <strong>{f.name}</strong>
                  {f.needed && <span className="status-pill warn">needed</span>}
                  <span className="muted">{f.meaning}</span>
                  <label>
                    Column
                    <select
                      aria-label={`Column for ${f.name}`}
                      value={map[f.name]?.column ?? ''}
                      onChange={(e) =>
                        setMap({
                          ...map,
                          [f.name]: e.target.value === '' ? null : { column: Number(e.target.value) },
                        })
                      }
                    >
                      <option value="">Not on this paper</option>
                      {(table?.headers ?? []).map((h, i) => (
                        <option key={i} value={i}>
                          {i}: {h}
                        </option>
                      ))}
                    </select>
                  </label>
                  <span className="mono muted">e.g. {sampleRow[map[f.name]?.column ?? -1]?.text ?? '—'}</span>
                </div>
              ))}
              <label>
                Date style
                <select
                  aria-label="Date style"
                  value={options.dateStyle}
                  onChange={(e) => setOptions({ ...options, dateStyle: e.target.value })}
                >
                  {DATE_STYLES.map((d) => (
                    <option key={d}>{d}</option>
                  ))}
                </select>
              </label>
              <label>
                Amount layout
                <select
                  aria-label="Amount layout"
                  value={options.amountLayout}
                  onChange={(e) => setOptions({ ...options, amountLayout: e.target.value })}
                >
                  {AMOUNT_LAYOUTS.map((a) => (
                    // BG-245: the option carries the stored code name as its value; without it the
                    // label text was saved and the backend's parse silently fell back to Signed.
                    <option key={a} value={a}>
                      {LAYOUT_LABELS[a] ?? a}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                Template name
                <input
                  aria-label="Template name"
                  placeholder="Your own name for it"
                  value={templateName}
                  onChange={(e) => setTemplateName(e.target.value)}
                />
              </label>
              <span className="muted">Saved on this PC only.</span>
              <button type="button" className="btn btn-primary" onClick={() => void saveAndReview()}>
                {fixing ? 'Save and re-read' : 'Save template and read'}
              </button>
            </div>
          </div>
        </div>
      )}

      {step === 'review' && review && review.matchedTemplate && !addedAlready && !accepted.has(selected ?? '') && (
        <TemplateConfirm
          name={review.templateName}
          columns={review.mappedColumns}
          onUse={acceptTemplate}
          onChange={() => void changeMap(review.templateId ?? '')}
        />
      )}

      {step === 'review' && review && (!review.matchedTemplate || addedAlready || accepted.has(selected ?? '')) && (
        <div className="review-step">
          {preview?.warnings.filter((w) => !/above the header w(as|ere) skipped/.test(w) || parseInt(w, 10) > handListed).map((w) => (
            <p key={w} className="muted">{w}</p>
          ))}
          {!addedAlready && (
            <SkippedLines
              lines={review.notRead.filter((l) => l.skippedLine !== null)}
              typed={review.handLines}
              busy={headerBusy}
              onAdd={(line, typed: TypedLine) => changeByHand((id) => addSkippedLine(id, line, typed))}
              onRemove={(line) => void changeByHand((id) => removeSkippedLine(id, line))}
            />
          )}
          {notReadLists.map((list) => (
            <div key={list.title} className="not-read panel-card">
              <strong>{list.lines.length === 1 ? '1 line' : `${list.lines.length} lines`} {list.title}</strong>
              <ul>
                {list.lines.map((line) => (
                  <li key={`${line.row}:${line.text}`}>
                    <span className="mono muted">Line {line.row}</span> {line.text}
                    <span className="muted"> — {line.reason}</span>
                  </li>
                ))}
              </ul>
            </div>
          ))}
          {notChecked > 0 && (
            <p className="muted">
              {notChecked === 1 ? '1 check' : `${notChecked} checks`} did not run. Look at those yourself.
            </p>
          )}
          <div className="check-cards">
            {checks.map((c) => {
              const look = checkLook(c.status);
              return (
                <div key={c.title} className={`check-card ${look.tone}`}>
                  <strong>{c.title}</strong>
                  <span className={`status-pill ${look.tone}`}>{look.label}</span>
                  <p className="muted">{c.detail}</p>
                </div>
              );
            })}
          </div>
          {(() => {
            // One column per field of the confirmed kind, in the kind's field order.
            const fields = suggestion?.fields ?? [];
            const columns = fields.length > 0 ? fields.map((f) => f.name) : Object.keys(records[0]?.values ?? {});
            return (
              <div className="data-scroll">
              <table className="data-grid">
                <thead>
                  <tr>
                    {columns.map((c) => (
                      <th key={c}>{c}</th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {records.map((r, i) => (
                    <tr key={i}>
                      {columns.map((c, ci) => (
                        <td key={c} className={`mono preview-cell${isFigure(r.values[c]) ? ' figure' : ''}`}>
                          {ci === 0 && rowNotes[i] && (
                            <span className="status-pill warn">{rowNotes[i]}</span>
                          )}
                          {ci === 0 && rowNotice[i] && (
                            <span className="ledger-flag warn">{rowNotice[i]}</span>
                          )}
                          {c === 'purpose' && kind === 'trip-log' ? (
                            <span className="choice-row">
                              <input
                                aria-label={`Purpose for row ${i + 1}`}
                                value={purposeFixes[i] ?? r.values.purpose ?? ''}
                                placeholder="Business purpose"
                                disabled={leftOut[i] === true}
                                onChange={(e) =>
                                  setPurposeFixes({ ...purposeFixes, [i]: e.target.value })
                                }
                              />
                              {badMiles[i] && <span className="ledger-flag warn">{badMiles[i]}</span>}
                              {(!(r.values.purpose ?? '').trim() || badMiles[i]) && (
                                <button
                                  type="button"
                                  className={leftOut[i] ? 'fchip active' : 'fchip'}
                                  aria-pressed={leftOut[i] === true}
                                  onClick={() => leaveRowOut(i)}
                                >
                                  Leave this trip out
                                </button>
                              )}
                            </span>
                          ) : (
                            r.values[c] ?? ''
                          )}
                        </td>
                      ))}
                    </tr>
                  ))}
                </tbody>
                {columns.includes('amount') && (
                  <tfoot>
                    <tr className="total-row">
                      <td colSpan={columns.indexOf('amount')}>Total</td>
                      <td className="mono">
                        {records
                          .reduce((sum, r) => sum + Number(r.values.amount ?? 0), 0)
                          .toFixed(2)}
                      </td>
                      {columns.length - columns.indexOf('amount') - 1 > 0 && <td colSpan={columns.length - columns.indexOf('amount') - 1} />}
                    </tr>
                  </tfoot>
                )}
              </table>
              </div>
            );
          })()}
          {kind === 'statement' && (
            <label>
              Bank account for these lines
              <select
                aria-label="Bank account"
                value={accountId}
                onFocus={() => void loadAccounts()}
                onChange={(e) => {
                  setAccountId(e.target.value);
                  // BG-186: the review runs Add's checks for the account picked, so ask it again
                  // and let its answer, not the screen, decide whether Add is on.
                  if (selected) {
                    void reviewPaper(selected, e.target.value)
                      .then((next) => setReview(next))
                      .catch(() => undefined);
                  }
                }}
              >
                <option value="">Pick the bank account…</option>
                {accounts.map((a) => (
                  <option key={a.accountId} value={a.accountId}>
                    {a.code} {a.name}
                  </option>
                ))}
              </select>
            </label>
          )}
          {/* BG-186 (decision 11): the check Add runs is shown at review, so a paper
              that would fail never looks Ready. Add stays off until the account is picked. */}
          {kind === 'statement' && accountId === '' && !addedAlready && !refusal && (
            <p className="muted">Pick the bank account these lines belong to.</p>
          )}
          {/* BG-186: the server ran Add's own checks, so this is the sentence Add would give. */}
          {refusal && (
            <p className="banner warn" role="status">
              {refusal}
            </p>
          )}
          {/* BG-200: the list is read when the review opens. When that read fails, Add stays off
              until someone retries, so the retry sits here instead of hiding behind the empty list. */}
          {kind === 'statement' && accounts.length === 0 && !addedAlready && (
            <button type="button" className="btn btn-quiet" onClick={() => void loadAccounts()}>
              Load your accounts again
            </button>
          )}
          {confirmYear && yearPhrase && (
            <p className="banner warn" role="status">
              {bookYear === null ? '' : `Your books are on ${bookYear}. `}
              {yearPhrase}. Add anyway?
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => {
                  setConfirmYear(false);
                  void confirmAdd();
                }}
              >
                Add anyway
              </button>
              <button type="button" className="btn btn-quiet" onClick={() => setConfirmYear(false)}>
                Cancel
              </button>
            </p>
          )}
          {addedAlready ? (
            <p className="ok-line">This paper is already in Sort and post. Nothing here adds it again.</p>
          ) : (
            <button
              type="button"
              className="btn btn-primary"
              disabled={(kind === 'statement' && accountId === '') || refusal !== null || badMilesOpen}
              onClick={() => {
                if (yearPhrase && !confirmYear) {
                  setConfirmYear(true);
                  return;
                }
                void confirmAdd();
              }}
            >
              {kind === 'trip-log'
                ? `Add ${countOf(Math.max(0, review.addCount - Object.values(leftOut).filter(Boolean).length), 'trip')} to the mileage log`
                : review.primaryLabel}
            </button>
          )}
        </div>
      )}
    </div>
  );
}
