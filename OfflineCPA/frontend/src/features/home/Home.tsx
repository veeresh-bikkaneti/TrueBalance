import { useEffect, useState } from 'react';

import type { Route } from '../../shared/route';

import { backupStatus, snoozeBackupReminder, type BackupStatus } from '../../shared/backups';

import './home.css';

export function Home({ routes }: { routes: readonly Route[] }) {
  const [status, setStatus] = useState<BackupStatus | null>(null);

  useEffect(() => {
    let active = true;
    backupStatus()
      .then((next) => {
        if (active) setStatus(next);
      })
      .catch(() => {
        // Home still works without the backup status; the banner just stays hidden.
      });
    return () => {
      active = false;
    };
  }, []);

  return (
    <>
      <h2>TrueBalance</h2>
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
      <p>Your screens:</p>
      <ul aria-label="Your screens">
        {routes.map((route) => (
          <li key={route.path}>
            <a href={`#${route.path}`}>{route.label}</a>
          </li>
        ))}
      </ul>
    </>
  );
}
