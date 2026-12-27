import { useEffect, useState, type FormEvent } from 'react';
import type { Route } from '../../shared/route';
import { api, ApiError } from '../../shared/api';
import { StepEyebrow } from '../../shared/StepEyebrow';
import './setup.css';

/** One kind of books the server lists, with its plain-words label and the years its chart has a tax map for. */
export interface BookKind {
  kind: string;
  label: string;
  description: string;
  taxYears: number[];
}

/** The books that already exist, read-only once set up. */
export interface CurrentBooks {
  kind: string;
  chartName: string;
  accountCount: number;
  taxYear: number;
  /** The tax-form map name, or null when the chart has none. */
  taxFormMap: string | null;
  /** The name typed at setup. Empty when it was left out. */
  businessName?: string;
}

export interface BookSettings {
  kinds: BookKind[];
  current: CurrentBooks | null;
}

const errorText = (error: unknown) => (error instanceof ApiError ? error.message : 'Something went wrong. Try again.');

export function SetupScreen({ routes }: { routes: readonly Route[] }) {
  const [settings, setSettings] = useState<BookSettings | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let active = true;
    setLoadError(null);
    // BG-164: on a fresh launch the first read can fail while the books are still
    // opening, so the read retries once before the screen shows an error. A retry
    // that answers clears the error; one that keeps failing leaves the screen
    // usable through the Try again button instead of a dead end.
    const load = (retried: boolean): Promise<void> =>
      api<BookSettings>('/books/settings')
        .then((data) => {
          if (active) setSettings(data);
        })
        .catch((error: unknown) => {
          if (!active) return;
          if (!retried) return load(true);
          setLoadError(errorText(error));
        });
    void load(false);
    return () => {
      active = false;
    };
  }, [attempt]);

  if (loadError) {
    return (
      <section>
        <StepEyebrow routes={routes} path="/setup" />
        <p role="alert" className="setup-error">{loadError}</p>
        <button type="button" onClick={() => setAttempt((n) => n + 1)}>
          Try again
        </button>
      </section>
    );
  }
  if (!settings) {
    return <p>Loading your books…</p>;
  }
  if (settings.current) {
    return <BooksSummary routes={routes} kinds={settings.kinds} current={settings.current} />;
  }
  return <SetupForm routes={routes} kinds={settings.kinds} onSetUp={setSettings} />;
}

function BooksSummary({ routes, kinds, current }: { routes: readonly Route[]; kinds: BookKind[]; current: CurrentBooks }) {
  const forLabel = kinds.find((k) => k.kind === current.kind)?.label ?? current.kind;
  return (
    <section className="setup-summary" aria-labelledby="setup-heading">
      <StepEyebrow routes={routes} path="/setup" />
      <h2 id="setup-heading">Your books are set up</h2>
      <p>These stay fixed once entries are posted. To start over, make new books.</p>
      <dl>
        <dt>Business name</dt>
        <dd>{current.businessName ? current.businessName : 'Not set'}</dd>
        <dt>Books for</dt>
        <dd>{forLabel}</dd>
        <dt>Chart of accounts</dt>
        <dd>
          {current.chartName}, {current.accountCount} accounts
        </dd>
        <dt>Tax year</dt>
        <dd className="num">{current.taxYear}</dd>
        <dt>Tax-form map</dt>
        <dd>{current.taxFormMap ?? 'None'}</dd>
      </dl>
    </section>
  );
}

function SetupForm({ routes, kinds, onSetUp }: { routes: readonly Route[]; kinds: BookKind[]; onSetUp: (next: BookSettings) => void }) {
  const [kind, setKind] = useState<string>(kinds[0]?.kind ?? '');
  const selected = kinds.find((k) => k.kind === kind);
  const years = selected?.taxYears ?? [];
  // The latest year is the default, matching what the server picks with no year.
  const [year, setYear] = useState<number | undefined>(years[years.length - 1]);
  const [businessName, setBusinessName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const pickKind = (next: string) => {
    setKind(next);
    const nextYears = kinds.find((k) => k.kind === next)?.taxYears ?? [];
    setYear(nextYears[nextYears.length - 1]);
  };

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setSaving(true);
    try {
      const name = businessName.trim();
      const body = year === undefined ? { kind, businessName: name } : { kind, taxYear: year, businessName: name };
      await api('/books/setup', { method: 'POST', body });
      window.dispatchEvent(new Event('books-changed'));
      onSetUp(await api<BookSettings>('/books/settings'));
    } catch (failure) {
      setError(errorText(failure));
    } finally {
      setSaving(false);
    }
  };

  return (
    <form className="setup-form" onSubmit={submit} aria-labelledby="setup-heading">
      <StepEyebrow routes={routes} path="/setup" />
      <h2 id="setup-heading">Who are these books for?</h2>
      <p>This picks your starting accounts and the tax form your reports line up with. It's a starting point, not tax advice.</p>

      <fieldset className="setup-kinds">
        <legend>Books for</legend>
        {kinds.map((option) => (
          <label key={option.kind} className="setup-card">
            <input
              type="radio"
              name="books-kind"
              value={option.kind}
              checked={kind === option.kind}
              onChange={() => pickKind(option.kind)}
            />
            <span>
              <b>{option.label}</b>
              <small>{option.description}</small>
            </span>
          </label>
        ))}
      </fieldset>

      <div className="setup-field">
        <label htmlFor="books-name">Business name</label>
        <input
          id="books-name"
          type="text"
          autoComplete="off"
          maxLength={120}
          placeholder="Your business name"
          value={businessName}
          aria-describedby="books-name-hint"
          onChange={(event) => setBusinessName(event.target.value)}
        />
        <p id="books-name-hint" className="setup-hint">
          Optional. Your books summary shows it back to you, and it stays on this PC.
        </p>
      </div>

      {years.length > 0 ? (
        <div className="setup-field">
          <label htmlFor="books-year">Tax year</label>
          <select
            id="books-year"
            value={year ?? ''}
            aria-describedby="books-year-hint"
            onChange={(event) => setYear(Number(event.target.value))}
          >
            {years.map((option) => (
              <option key={option} value={option}>
                {option}
              </option>
            ))}
          </select>
          <p id="books-year-hint" className="setup-hint">
            Only years with a tax-form map are listed.
          </p>
        </div>
      ) : (
        <p className="setup-hint">This kind has no tax-form map, so there is no year to pick.</p>
      )}

      <div className="setup-bar">
        <p>You can't change this after posting, so pick the one your CPA files.</p>
        <button type="submit" disabled={saving}>
          Set up books
        </button>
      </div>
      {error && (
        <p role="alert" className="setup-error">
          {error}
        </p>
      )}
    </form>
  );
}
