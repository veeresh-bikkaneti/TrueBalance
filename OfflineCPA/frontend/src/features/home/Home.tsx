import { useEffect, useState } from 'react';

import type { Route } from '../../shared/route';

import { backupStatus, snoozeBackupReminder, type BackupStatus } from '../../shared/backups';

import { countWaiting, type Waiting } from './counts';

import './home.css';

const GO_TO = ['/ledger', '/expenses', '/mileage', '/vendors', '/reports', '/settings'];

export function Home({ routes }: { routes: readonly Route[] }) {
  const [status, setStatus] = useState<BackupStatus | null>(null);
  const [waiting, setWaiting] = useState<Waiting | null>(null);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let active = true;
    setFailed(false);
    countWaiting()
      .then((next) => {
        if (active) setWaiting(next);
      })
      .catch(() => {
        if (active) setFailed(true);
      });
    return () => {
      active = false;
    };
  }, [attempt]);

  useEffect(() => {
    let active = true;
    const load = () => {
      backupStatus()
        .then((next) => {
          if (active) setStatus(next);
        })
        .catch(() => {
          // Home still works without the backup status; the banner just stays hidden.
        });
    };
    load();
    // A lock or reopen happens on another screen (Reports > Close the year). Refetch when the
    // window regains focus or the route hash changes, so the banner never shows a stale lock.
    window.addEventListener('focus', load);
    window.addEventListener('hashchange', load);
    return () => {
      active = false;
      window.removeEventListener('focus', load);
      window.removeEventListener('hashchange', load);
    };
  }, []);

  return (
    <>
      {status?.reminderDue && (
        <p role="status" className="home-banner">
          No backup for {status.daysSinceBackup} days. A backup keeps your books safe if something goes wrong.
          <a className="btn btn-primary" href="#/settings">
            Make a backup
          </a>
          <button
            type="button"
            className="btn btn-quiet"
            onClick={() => {
              snoozeBackupReminder()
                .then(() => backupStatus())
                .then(setStatus)
                .catch(() => undefined);
            }}
          >
            Remind me tomorrow
          </button>
        </p>
      )}
      {status?.lockedPeriodPending && (
        <p role="status" className="home-banner">
          You locked {status.lockedPeriodPending}. Make a backup now to keep a copy of the closed period.
          <a className="btn btn-primary" href="#/settings">
            Make a backup
          </a>
        </p>
      )}
      {failed && (
        <p role="alert" className="home-banner bad">
          Could not count what is waiting. Your books are unchanged.
          <button type="button" className="btn btn-quiet" onClick={() => setAttempt((n) => n + 1)}>
            Try again
          </button>
        </p>
      )}
      {!failed && !waiting && <p>Counting what is waiting.</p>}
      {!failed && waiting && <StartHere waiting={waiting} />}
      {!failed && waiting && <NeedsYou waiting={waiting} />}
      <section className="home-card">
        <h2>Go to</h2>
        <nav aria-label="Go to" className="home-goto">
          {GO_TO.map((path) => routes.find((route) => route.path === path))
            .filter((route): route is Route => route !== undefined)
            .map((route) => (
              <a key={route.path} className="btn btn-quiet" href={`#${route.path}`}>
                {route.label}
              </a>
            ))}
        </nav>
      </section>
    </>
  );
}

/** The first-run list. Home only shows once books are unlocked, so step 2 is done. */
function StartHere({ waiting }: { waiting: Waiting }) {
  if (waiting.booksSetUp && waiting.hasOpeningBalances && waiting.hasStatement) return null;
  const steps = [
    { done: waiting.booksSetUp, text: 'Set up your books (business type and tax year)', href: '#/setup', go: 'Set up books' },
    { done: true, text: 'Set a passphrase so the books are locked when you are away' },
    { done: waiting.hasOpeningBalances, text: 'Enter what each account held when your books start', href: '#/ledger', go: 'Opening balances' },
    { done: waiting.hasStatement, text: 'Bring in your first bank statement', href: '#/papers', go: 'Add a statement' },
  ];
  return (
    <section className="home-card">
      <h2>Start here: 4 steps</h2>
      <ol className="home-list">
        {steps.map((step, index) => (
          <li key={step.text}>
            <b className={step.done ? 'home-count done' : 'home-count'} aria-label={step.done ? 'Done' : `Step ${index + 1}`}>
              {step.done ? '✓' : index + 1}
            </b>
            <span>{step.text}</span>
            {!step.done && step.href && (
              <a className="btn btn-quiet" href={step.href}>
                {step.go}
              </a>
            )}
          </li>
        ))}
      </ol>
      <p>Your first statement teaches TrueBalance its layout, so there is no step for templates.</p>
      <p>You can skip a step and come back. Home keeps the list until all four are done.</p>
    </section>
  );
}

/** BG-201: one paper reads "1 paper waiting", two read "2 papers waiting". */
const plural = (count: number, one: string, many: string) => (count === 1 ? one : many);

function NeedsYou({ waiting }: { waiting: Waiting }) {
  const items = [
    {
      count: waiting.lines,
      text: plural(waiting.lines, 'statement line waiting to be posted', 'statement lines waiting to be posted'),
      href: '#/imports',
      go: 'Sort and post',
    },
    { count: waiting.expenses, text: 'expenses missing a purpose, a category, how they were paid or the account they came out of', href: '#/expenses', go: 'Finish expenses' },
    {
      count: waiting.papers,
      text: plural(waiting.papers, 'paper waiting for you to check', 'papers waiting for you to check'),
      href: '#/papers',
      go: 'Open Paper inbox',
    },
  ].filter((item) => item.count > 0);
  return (
    <section className="home-card">
      <h2>Needs you</h2>
      {items.length === 0 && <p>All caught up. Nothing is waiting.</p>}
      <ul className="home-list">
        {items.map((item) => (
          <li key={item.href + item.go}>
            <b className="home-count">{item.count}</b>
            <span>{item.text}</span>
            <a className="btn btn-quiet" href={item.href}>
              {item.go}
            </a>
          </li>
        ))}
      </ul>
    </section>
  );
}
