import { useEffect, useState } from 'react';

import { ApiError, api } from '../../shared/api';

interface VehicleInfo {
  year: number;
  placedInService: string | null;
  businessMiles: number;
  commutingMiles: number;
  otherMiles: number;
  totalMiles: number;
  personalUse: boolean | null;
  otherVehicle: boolean | null;
  evidence: boolean | null;
  writtenEvidence: boolean | null;
  vehicles?: string[];
}

type Answer = 'personalUse' | 'otherVehicle' | 'evidence' | 'writtenEvidence';

const QUESTIONS: { key: Answer; text: string }[] = [
  { key: 'personalUse', text: 'Line 45 · Was the vehicle available for personal use during off-duty hours?' },
  { key: 'otherVehicle', text: 'Line 46 · Do you (or your spouse) have another vehicle available for personal use?' },
  { key: 'evidence', text: 'Line 47a · Do you have evidence to support your deduction?' },
  { key: 'writtenEvidence', text: 'Line 47b · If yes, is the evidence written?' },
];

const target = { display: 'inline-flex', alignItems: 'center', gap: 8, minHeight: 44, minWidth: 44 } as const;
const miles = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 1, maximumFractionDigits: 2 });

/** Schedule C Part IV: miles come from the trip log, the answers are typed and saved per tax year. */
export function VehiclePartFour({ year }: { year: number }) {
  const [info, setInfo] = useState<VehicleInfo | null>(null);
  const [status, setStatus] = useState('');

  useEffect(() => {
    let active = true;
    setInfo(null);
    setStatus('');
    api<VehicleInfo>(`/mileage/vehicle?year=${year}`)
      .then((data) => {
        if (active && typeof data.businessMiles === 'number') setInfo(data);
      })
      .catch((error: unknown) => {
        if (active) setStatus(error instanceof ApiError ? error.message : 'Part IV could not be loaded.');
      });
    return () => {
      active = false;
    };
  }, [year]);

  if (info === null) return status === '' ? null : <p aria-live="polite">{status}</p>;

  const save = () => {
    setStatus('');
    api(`/mileage/vehicle?year=${year}`, {
      method: 'PUT',
      body: {
        placedInService: info.placedInService,
        personalUse: info.personalUse,
        otherVehicle: info.otherVehicle,
        evidence: info.evidence,
        writtenEvidence: info.writtenEvidence,
      },
    })
      .then(() => setStatus('Part IV saved.'))
      .catch((error: unknown) => setStatus(error instanceof ApiError ? error.message : 'Part IV was not saved.'));
  };

  return (
    <div role="group" aria-labelledby="scm-part4-heading">
      <h3 id="scm-part4-heading">Part IV · Information on your vehicle</h3>
      {(info.vehicles?.length ?? 0) > 1 ? (
        <p role="alert">
          Your trip log names {info.vehicles!.length} vehicles ({info.vehicles!.join(', ')}). The miles below add them together;
          the form asks about each vehicle separately, so ask your CPA to split them.
        </p>
      ) : null}
      <p className="reports-note">
        Fill this in only if you claim car or truck expenses on line 9 and don&apos;t have to file Form 4562. Miles
        cover all vehicles in your trip log together.
      </p>
      <a href="https://www.irs.gov/pub/irs-pdf/f1040sc.pdf" target="_blank" rel="noreferrer" style={target}>
        Schedule C [Moderate 1/1]
      </a>
      <label style={target}>
        Line 43 · Date placed in service for business
        <input
          type="date"
          value={info.placedInService ?? ''}
          onChange={(e) => setInfo({ ...info, placedInService: e.target.value === '' ? null : e.target.value })}
        />
      </label>
      <p className="reports-note">Line 44a · Business miles from your log: {miles(info.businessMiles)}</p>
      <p className="reports-note">Line 44b · Commuting miles from your log: {miles(info.commutingMiles)}</p>
      <p className="reports-note">Line 44c · Other miles (Personal trips in your log): {miles(info.otherMiles)}</p>
      <p className="reports-note">Total miles from the log: {miles(info.totalMiles)} (not a form line).</p>
      {QUESTIONS.map((question) => (
        <fieldset key={question.key}>
          <legend>{question.text}</legend>
          {[true, false].map((value) => (
            <label key={String(value)} style={target}>
              <input
                type="radio"
                name={question.key}
                checked={info[question.key] === value}
                onChange={() => setInfo({ ...info, [question.key]: value })}
              />
              {value ? 'Yes' : 'No'}
            </label>
          ))}
        </fieldset>
      ))}
      <button type="button" className="btn" onClick={save}>
        Save Part IV
      </button>
      {status !== '' && <p aria-live="polite">{status}</p>}
    </div>
  );
}
