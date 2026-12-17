import { useEffect, useState } from 'react';
import type { Route } from '../../shared/route';
import { StepEyebrow } from '../../shared/StepEyebrow';
import { errorText, fetchPrivacy, type PrivacyCheckSummary, type PrivacyCounts, type PrivacyPreviewItem } from './api';
import { rememberedUploads } from './handoff';
import './intake.css';

type Phase = 'ready' | 'running' | 'done';

const PHASES: readonly [string, string][] = [
  ['1. Read', 'Files read on this computer'],
  ['2. Find', 'Look for personal details'],
  ['3. Mask', 'Hide each one'],
  ['4. You check', 'Look before saving'],
];

function wantsReducedMotion(): boolean {
  try {
    return typeof window.matchMedia !== 'function'
      || window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  } catch {
    return true;
  }
}

function scale(counts: PrivacyCounts, factor: number): PrivacyCounts {
  const one = (found: number, masked: number) => ({
    found: Math.round(found * factor),
    masked: Math.round(masked * factor),
  });
  return {
    taxIds: one(counts.taxIds.found, counts.taxIds.masked),
    accountNumbers: one(counts.accountNumbers.found, counts.accountNumbers.masked),
    addresses: one(counts.addresses.found, counts.addresses.masked),
    phoneNumbers: one(counts.phoneNumbers.found, counts.phoneNumbers.masked),
    emails: one(counts.emails.found, counts.emails.masked),
  };
}

function sum(counts: PrivacyCounts, field: 'found' | 'masked'): number {
  return counts.taxIds[field] + counts.accountNumbers[field] + counts.addresses[field]
    + counts.phoneNumbers[field] + counts.emails[field];
}

function partlyHidden(item: PrivacyPreviewItem): string {
  if (item.kind === 'Tax ID' && item.last4) return `Tax ID •••-••-${item.last4}`;
  if (item.kind === 'Account number' && item.last4) return `Account ••••••••${item.last4}`;
  if (item.kind === 'Phone number') return 'Phone •••-•••-••••';
  if (item.kind === 'Email address') return 'Email •••••••@•••••••.com';
  if (item.kind === 'Address') return 'Address ••• •••••••';
  return item.kind;
}

export function PrivacyScreen({ routes }: { routes: readonly Route[] }) {
  const [reduced] = useState(wantsReducedMotion);
  const [phase, setPhase] = useState<Phase>('ready');
  const [step, setStep] = useState(1);
  const [summary, setSummary] = useState<PrivacyCheckSummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [looked, setLooked] = useState(false);
  const ids = rememberedUploads();
  const step3 = routes.find((route) => route.path === '/intake');
  const step5 = routes.find((route) => route.path === '/imports');
  const step2 = routes.find((route) => route.path === '/vault');

  const load = async () => {
    if (ids.length === 0) return;
    setLoading(true);
    setError(null);
    try {
      const next = await fetchPrivacy(ids);
      setSummary(next);
      if (reduced) setPhase('done');
    } catch (failure) {
      setError(errorText(failure));
      setPhase('ready');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (!reduced) return undefined;
    const current = rememberedUploads();
    if (current.length === 0) return undefined;
    let active = true;
    setLoading(true);
    fetchPrivacy(current)
      .then((next) => {
        if (!active) return;
        setSummary(next);
        setPhase('done');
      })
      .catch((failure: unknown) => {
        if (active) setError(errorText(failure));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reduced]);

  useEffect(() => {
    if (reduced || phase !== 'running' || !summary) return undefined;
    const timers = [1, 2, 3].map((index) => window.setTimeout(() => {
      const next = index + 1;
      setStep(next);
      if (next === 4) setPhase('done');
    }, index * 450));
    return () => {
      timers.forEach((timer) => window.clearTimeout(timer));
    };
  }, [phase, reduced, summary]);

  const start = async () => {
    setStep(1);
    setPhase('running');
    if (!summary) await load();
  };

  const skip = () => {
    setStep(4);
    setPhase('done');
  };

  const replay = () => {
    if (reduced) return;
    setStep(1);
    setPhase('running');
  };

  if (ids.length === 0) {
    return (
      <section className="intake" aria-labelledby="privacy-heading">
        <StepEyebrow routes={routes} path="/privacy" />
        <h2 id="privacy-heading">Privacy check</h2>
        <p>Choose a folder first. Nothing is checked until you bring files in.</p>
        <a href={`#${step3?.path ?? '/intake'}`}>Go to {step3?.label ?? 'the folder step'}</a>
      </section>
    );
  }

  const counts = summary ? scale(summary.total.counts, reduced || phase === 'done' ? 1 : step <= 1 ? 0 : step === 2 ? 0.34 : step === 3 ? 0.67 : 1) : null;
  const found = counts ? sum(counts, 'found') : 0;
  const masked = counts ? sum(counts, 'masked') : 0;
  const current = phase === 'done' ? 4 : phase === 'running' ? step : 0;
  const items = summary?.files.flatMap((file) => file.preview) ?? [];
  const ready = looked && phase === 'done';

  return (
    <section className="intake" aria-labelledby="privacy-heading">
      <StepEyebrow routes={routes} path="/privacy" />
      <h2 id="privacy-heading">Privacy check</h2>
      <p>
        Before anything is saved, TrueBalance looks for tax IDs, account numbers, addresses, phone numbers and emails,
        and hides each one. This all happens on this computer, and personal details never show in full on screen. Watch
        it work, then check it.
      </p>

      <ol className="intake-phases">
        {PHASES.map(([title, detail], index) => (
          <li key={title} aria-current={current === index + 1 ? 'step' : undefined}>
            <b>{title}</b>
            <small>{detail}</small>
          </li>
        ))}
      </ol>

      {error && (
        <p role="alert" className="intake-error">
          {error}{' '}
          {error.includes('Unlock the books first.') && (
            step2 ? <a href={`#${step2.path}`}>Go to {step2.label}</a> : 'Use the next screen on the path above.'
          )}
        </p>
      )}

      {phase === 'ready' && !reduced && (
        <>
          <p>Takes a few seconds per file.</p>
          <button type="button" onClick={() => void start()}>Start the privacy check</button>
        </>
      )}

      {(loading || phase === 'running') && <p>Reading files…</p>}
      {phase === 'running' && summary && !reduced && (
        <button type="button" onClick={skip}>Skip to the result</button>
      )}
      {phase === 'running' && !reduced && <div className="intake-scan" aria-hidden="true" />}

      {summary && counts && (
        <>
          <div className="intake-doc mono" aria-label="Masked preview">
            {items.map((item, index) => (
              <p key={`${item.token}-${index}`}>
                {phase === 'done' || step >= 3 ? (
                  <>
                    <span className="intake-strike">{partlyHidden(item)}</span> {item.token}
                  </>
                ) : step >= 2 ? (
                  <span className="intake-found">{partlyHidden(item)}</span>
                ) : (
                  partlyHidden(item)
                )}
              </p>
            ))}
            {summary.files.map((file) => file.note && (
              <p key={file.uploadId} role="alert">{file.note}</p>
            ))}
          </div>

          <table className="intake-tally">
            <caption className="intake-note">What was found and hidden</caption>
            <thead>
              <tr>
                <th scope="col">Kind</th>
                <th scope="col">Found</th>
                <th scope="col">Masked</th>
              </tr>
            </thead>
            <tbody>
              {(
                [
                  ['Tax IDs', counts.taxIds],
                  ['Account numbers', counts.accountNumbers],
                  ['Addresses', counts.addresses],
                  ['Phone numbers', counts.phoneNumbers],
                  ['Email addresses', counts.emails],
                ] as const
              ).map(([label, tally]) => (
                <tr key={label}>
                  <th scope="row">{label}</th>
                  <td className="num">{tally.found}</td>
                  <td className="num">{tally.masked}</td>
                </tr>
              ))}
              <tr>
                <th scope="row">Total, {summary.total.files} files</th>
                <td className="num">{found}</td>
                <td className="num">{masked}</td>
              </tr>
            </tbody>
          </table>
        </>
      )}

      {phase === 'done' && summary && (
        <>
          <h3>{found} found, {masked} hidden. Here is where each one goes.</h3>
          <ul>
            <li>Tax IDs: Locked in your books with the passphrase. Screens show only the last 4.</li>
            <li>Account numbers: Only the last 4 are kept.</li>
            <li>Addresses, phones, emails: Replaced with a short tag, so the same one is still recognized next time.</li>
            <li>The original files: Stay in your folder, untouched. Nothing is copied out.</li>
          </ul>
          <label>
            <input
              type="checkbox"
              checked={looked}
              onChange={(event) => setLooked(event.target.checked)}
            />
            I looked over what was found and hidden
          </label>
          <p>
            <button type="button" disabled>Something was missed? Hide it yourself</button>
          </p>
          <p className="intake-note">You can hide a missed detail yourself later. That step is not here yet.</p>
          <div className="intake-bar">
            <button type="button" onClick={replay} disabled={reduced}>Watch again</button>
            <button
              type="button"
              disabled={!ready}
              onClick={() => {
                window.location.hash = `#${step5?.path ?? '/imports'}`;
              }}
            >
              Next: sort and post
            </button>
          </div>
        </>
      )}
    </section>
  );
}
