import { Fragment, useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';

import { addTrip, deleteTrip, getMileage, updateTrip, type MileageTrip, type MileageYear, type TripType } from './api';

import { useBookTaxYear } from '../../shared/useBookTaxYear';

import './mileage.css';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

const emptyForm = { date: '', purpose: '', miles: '', startOdometer: '', endOdometer: '', destination: '', startingPoint: '', vehicle: '', tripType: 'Business' as TripType };

function parsePositive2Decimals(raw: string): { ok: true; value: number } | { ok: false; reason: 'empty' | 'negative' | 'decimals' | 'invalid' } {
  const trimmed = raw.trim();
  if (!trimmed) return { ok: false, reason: 'empty' };
  const cleaned = trimmed.replace(/,/g, '').replace(/^\u2212/, '-');
  if (/^-\d+(\.\d+)?$/.test(cleaned)) return { ok: false, reason: 'negative' };
  if (/^\d+\.\d{3,}$/.test(cleaned)) return { ok: false, reason: 'decimals' };
  if (!/^\d+(\.\d{1,2})?$/.test(cleaned)) return { ok: false, reason: 'invalid' };
  const value = Number(cleaned);
  if (!Number.isFinite(value) || value <= 0) return { ok: false, reason: 'negative' };
  return { ok: true, value };
}

function parseNonNegative2Decimals(raw: string): { ok: true; value: number } | { ok: false; reason: 'negative' | 'decimals' | 'invalid' } {
  const trimmed = raw.trim();
  const cleaned = trimmed.replace(/,/g, '').replace(/^\u2212/, '-');
  if (/^-\d+(\.\d+)?$/.test(cleaned)) return { ok: false, reason: 'negative' };
  if (/^\d+\.\d{3,}$/.test(cleaned)) return { ok: false, reason: 'decimals' };
  if (!/^\d+(\.\d{1,2})?$/.test(cleaned)) return { ok: false, reason: 'invalid' };
  const value = Number(cleaned);
  if (!Number.isFinite(value) || value < 0) return { ok: false, reason: 'negative' };
  return { ok: true, value };
}

const money = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const shortDay = (iso: string) => new Date(`${iso}T00:00:00`).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });

/** The Mileage log: trips by month for a picked year, totals in total and by vehicle, and a manual "Add a trip" form. */
export function MileageScreen() {
  const [data, setData] = useState<MileageYear | null>(null);
  // The books' tax year first, then a year this reader picks, then the computer's year while no books exist.
  const bookYear = useBookTaxYear();
  const [pickedYear, setPickedYear] = useState<number | null>(null);
  const year = pickedYear ?? bookYear ?? new Date().getFullYear();
  const [error, setError] = useState('');
  const [done, setDone] = useState('');
  const [form, setForm] = useState(emptyForm);
  const [formError, setFormError] = useState('');
  /** BG-197: the trip waiting on a delete confirmation, or null. */
  const [deleting, setDeleting] = useState<MileageTrip | null>(null);

  /** BG-146: the trip the form is changing, or null while it adds a new one. */
  const [editing, setEditing] = useState<MileageTrip | null>(null);

  const startEdit = (t: MileageTrip) => {
    setEditing(t);
    setFormError('');
    setDone('');
    setForm({
      date: t.date, purpose: t.purpose, miles: String(t.miles),
      startOdometer: t.startOdometer ? String(t.startOdometer) : '', endOdometer: t.endOdometer ? String(t.endOdometer) : '',
      destination: t.destination, startingPoint: t.startingPoint, vehicle: t.vehicle, tripType: t.tripType,
    });
  };
  const stopEdit = () => {
    setEditing(null);
    setForm(emptyForm);
    setFormError('');
  };

  const load = useCallback(async (y: number) => {
    try {
      setData(await getMileage(y));
      setError('');
    } catch (err) {
      setError(errorText(err));
    }
  }, []);

  useEffect(() => {
    void load(year);
  }, [load, year]);

  /**
   * BG-197: a trip leaves the log only after the user confirms, and only when the year is open.
   * The server owns the lock rule and its sentence, so a refusal is shown as it comes back.
   */
  const onDelete = async (trip: NonNullable<MileageYear['trips']>[number]) => {
    setError('');
    setDone('');
    try {
      await deleteTrip(trip.id);
      setDeleting(null);
      setDone('Trip deleted from the log.');
      await load(year);
    } catch (err) {
      setDeleting(null);
      setError(errorText(err));
    }
  };

  const onAdd = async () => {
    setFormError('');
    const parsedMiles = parsePositive2Decimals(form.miles);
    if (!parsedMiles.ok) {
      if (parsedMiles.reason === 'decimals') {
        setFormError('Miles can have at most 2 decimal places.');
      } else if (parsedMiles.reason === 'negative') {
        setFormError('Miles must be greater than 0.');
      } else {
        setFormError('Enter miles as a positive number (up to 2 decimal places).');
      }
      return;
    }

    const startText = form.startOdometer.trim();
    const endText = form.endOdometer.trim();
    const hasStart = startText !== '';
    const hasEnd = endText !== '';
    if (hasStart !== hasEnd) {
      setFormError('Enter both odometer start and odometer end, or leave both blank.');
      return;
    }

    let odometerFields: { startOdometer: number; endOdometer: number } | undefined;
    if (hasStart && hasEnd) {
      const parsedStart = parseNonNegative2Decimals(startText);
      const parsedEnd = parseNonNegative2Decimals(endText);
      if (!parsedStart.ok || !parsedEnd.ok) {
        setFormError('Odometer readings must be 0 or greater with at most 2 decimal places.');
        return;
      }
      if (parsedEnd.value < parsedStart.value || Math.abs((parsedEnd.value - parsedStart.value) - parsedMiles.value) > 0.05) {
        setFormError('Odometer end minus start must match miles.');
        return;
      }
      odometerFields = { startOdometer: parsedStart.value, endOdometer: parsedEnd.value };
    }

    try {
      const trip = {
        date: form.date,
        purpose: form.purpose,
        miles: parsedMiles.value,
        ...odometerFields,
        destination: form.destination,
        startingPoint: form.startingPoint,
        vehicle: form.vehicle,
        tripType: form.tripType,
      };
      if (editing) await updateTrip(editing.id, trip);
      else await addTrip(trip);
      setDone(editing ? 'Trip changed.' : 'Trip added to the log.');
      stopEdit();
      await load(year);
    } catch (err) {
      setFormError(errorText(err));
    }
  };

  const byMonth = new Map<string, NonNullable<typeof data>['trips']>();
  if (data) {
    for (const t of data.trips) {
      const key = t.date.slice(0, 7);
      const list = byMonth.get(key) ?? [];
      list.push(t);
      byMonth.set(key, list);
    }
  }

  return (
    <div className="mileage">
      {error && <p role="alert" className="error-line">{error}</p>}
      {done && <p className="ok-line">{done}</p>}

      <div className="row-bar">
        <label>
          Year
          <input
            aria-label="Year"
            type="number"
            value={year}
            onChange={(e) => setPickedYear(Number(e.target.value))}
          />
        </label>
        <p className="muted">
          {data
            ? `${data.totalBusinessMiles.toFixed(1)} business miles · ${data.totalMiles.toFixed(1)} total miles in ${data.year}`
            : ''}
        </p>
      </div>

      {data && data.byVehicle.length > 0 && (
        <div className="vehicle-totals">
          {data.byVehicle.map((v) => (
            <span key={v.vehicle} className="status-pill ok">
              {v.vehicle}: {v.businessMiles.toFixed(1)} business / {v.totalMiles.toFixed(1)} total mi
            </span>
          ))}
        </div>
      )}

      {data && (
        <div className="mileage-table-wrap">
          <table className="data-grid mileage-table">
            <thead>
              <tr>
                <th>Date</th>
                <th>Destination</th>
                <th>Purpose</th>
                <th>Trip type</th>
                <th>Miles</th>
                <th>Vehicle</th>
                <th>Source</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {[...byMonth.entries()].sort().map(([month, trips]) => (
                <Fragment key={month}>
                  <tr className="month-row">
                    <td colSpan={8}>{month}</td>
                  </tr>
                  {trips.map((t) => (
                    <tr key={t.id} className={t.tripType === 'Business' ? '' : 'personal-row'}>
                      <td className="mono">{t.date}</td>
                      <td className="mileage-wrap">{t.destination}</td>
                      <td className="mileage-purpose">{t.purpose}</td>
                      <td>{t.tripType === 'Business' ? 'Business' : <span className="status-pill warn">{t.tripType}</span>}</td>
                      <td className="mono">{t.tripType === 'Business' ? t.miles.toFixed(1) : '—'}</td>
                      <td>{t.vehicle}</td>
                      <td className="muted">{t.sourcePaperId ? 'paper inbox' : 'typed'}</td>
                      <td>
                        <button type="button" className="btn btn-quiet btn-sm" aria-label={`Edit trip on ${t.date}`} onClick={() => startEdit(t)}>
                          Edit
                        </button>
                        <button
                          type="button"
                          className="btn btn-quiet btn-sm"
                          aria-label={`Delete trip on ${t.date}`}
                          onClick={() => setDeleting(t)}
                        >
                          Delete
                        </button>
                      </td>
                    </tr>
                  ))}
                </Fragment>
              ))}
              {data.trips.length === 0 && (
                <tr><td colSpan={8} className="muted">No trips this year. Add one below or drop a trip log into the Paper inbox.</td></tr>
              )}
            </tbody>
            <tfoot>
              <tr className="total-row">
                <td colSpan={4}>Total business miles</td>
                <td className="mono">{data.totalBusinessMiles.toFixed(1)}</td>
                <td colSpan={3} />
              </tr>
              <tr className="total-row">
                <td colSpan={4}>Total miles for the year</td>
                <td className="mono">{data.totalMiles.toFixed(1)}</td>
                <td colSpan={3} />
              </tr>
            </tfoot>
          </table>
        </div>
      )}

      {data && data.windows.length > 0 && (
        <div className="mileage-table-wrap">
          <h3>Business miles by rate window</h3>
          <table className="data-grid">
            <thead><tr><th>Window</th><th>Miles</th><th>Rate</th><th>Amount</th></tr></thead>
            <tbody>
              {data.windows.map((w) => (
                <tr key={w.from}>
                  <td>{shortDay(w.from)} to {shortDay(w.to)}</td>
                  <td className="mono">{w.miles.toFixed(1)}</td>
                  <td className="mono">${w.rate}</td>
                  <td className="mono">${money(w.amount)}</td>
                </tr>
              ))}
            </tbody>
            <tfoot><tr className="total-row"><td>Total</td><td className="mono">{data.totalBusinessMiles.toFixed(1)}</td><td /><td className="mono">${money(data.mileageAmount)}</td></tr></tfoot>
          </table>
          <p className="muted">Business parking and tolls are added on top. Recordkeeping only, not tax advice.</p>
          <a className="btn btn-quiet" href="https://www.irs.gov/tax-professionals/standard-mileage-rates" target="_blank" rel="noreferrer">IRS rates [Moderate 2/2]</a>
        </div>
      )}

      {deleting && (
        <div className="mileage-box confirm-box" role="group" aria-label="Confirm delete">
          <p>
            Delete this trip? {deleting.date} · {deleting.destination} · {deleting.miles.toFixed(1)} miles
            in the {deleting.vehicle}. The trip leaves the log and an audit row records the delete.
          </p>
          <div className="row-bar">
            <button type="button" className="btn btn-quiet" onClick={() => setDeleting(null)}>
              Keep it
            </button>
            <button type="button" className="btn btn-primary" onClick={() => void onDelete(deleting)}>
              Delete trip
            </button>
          </div>
        </div>
      )}

      <details className="add-trip" open={editing ? true : undefined}>
        <summary>{editing ? `Edit trip on ${editing.date}` : 'Add a trip'}</summary>
        {formError && <p role="alert" className="error-line">{formError}</p>}
        <div className="form-grid">
          <label>Date<input aria-label="Date" type="date" value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value })} /></label>
          <label>Trip type<select aria-label="Trip type" value={form.tripType} onChange={(e) => setForm({ ...form, tripType: e.target.value as TripType })}><option>Business</option><option>Commuting</option><option>Personal</option></select></label>
          <label>Destination<input aria-label="Destination" value={form.destination} onChange={(e) => setForm({ ...form, destination: e.target.value })} /></label>
          <label>Business purpose<input aria-label="Business purpose" value={form.purpose} onChange={(e) => setForm({ ...form, purpose: e.target.value })} /></label>
          <label>Miles<input aria-label="Miles" type="text" inputMode="decimal" value={form.miles} onChange={(e) => setForm({ ...form, miles: e.target.value })} /></label>
          <label>Odometer start<input aria-label="Odometer start" type="text" inputMode="decimal" placeholder="Optional" value={form.startOdometer} onChange={(e) => setForm({ ...form, startOdometer: e.target.value })} /></label>
          <label>Odometer end<input aria-label="Odometer end" type="text" inputMode="decimal" placeholder="Optional" value={form.endOdometer} onChange={(e) => setForm({ ...form, endOdometer: e.target.value })} /></label>
          <label>Starting point<input aria-label="Starting point" value={form.startingPoint} onChange={(e) => setForm({ ...form, startingPoint: e.target.value })} /></label>
          <label>Vehicle<input aria-label="Vehicle" value={form.vehicle} onChange={(e) => setForm({ ...form, vehicle: e.target.value })} /></label>
        </div>
        <button type="button" className="btn btn-primary" onClick={() => void onAdd()}>{editing ? 'Save changes' : 'Add trip'}</button>
        {editing && <button type="button" className="btn btn-quiet" onClick={stopEdit}>Cancel</button>}
      </details>
    </div>
  );
}
