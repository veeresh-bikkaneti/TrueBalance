import { Fragment, useCallback, useEffect, useState } from 'react';

import { ApiError } from '../../shared/api';

import { addTrip, getMileage, type MileageYear } from './api';

import { useBookTaxYear } from '../../shared/useBookTaxYear';

import './mileage.css';

const errorText = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';

const emptyForm = { date: '', purpose: '', miles: '', startOdometer: '', endOdometer: '', destination: '', startingPoint: '', vehicle: '' };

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

  const onAdd = async () => {
    setFormError('');
    try {
      await addTrip({
        date: form.date,
        purpose: form.purpose,
        miles: Number(form.miles),
        startOdometer: Number(form.startOdometer || 0),
        endOdometer: Number(form.endOdometer || 0),
        destination: form.destination,
        startingPoint: form.startingPoint,
        vehicle: form.vehicle,
      });
      setDone('Trip added to the log.');
      setForm(emptyForm);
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
        <table className="data-grid">
          <thead>
            <tr>
              <th>Date</th>
              <th>Destination</th>
              <th>Purpose</th>
              <th>Miles</th>
              <th>Vehicle</th>
              <th>Source</th>
            </tr>
          </thead>
          <tbody>
            {[...byMonth.entries()].sort().map(([month, trips]) => (
              <Fragment key={month}>
                <tr className="month-row">
                  <td colSpan={6}>{month}</td>
                </tr>
                {trips.map((t) => (
                  <tr key={t.id} className={t.isPersonal ? 'personal-row' : ''}>
                    <td className="mono">{t.date}</td>
                    <td>{t.destination}</td>
                    <td>{t.purpose}{t.isPersonal && <span className="status-pill warn"> Personal</span>}</td>
                    <td className="mono">{t.isPersonal ? '—' : t.miles.toFixed(1)}</td>
                    <td>{t.vehicle}</td>
                    <td className="muted">{t.sourcePaperId ? 'paper inbox' : 'typed'}</td>
                  </tr>
                ))}
              </Fragment>
            ))}
            {data.trips.length === 0 && (
              <tr><td colSpan={6} className="muted">No trips this year. Add one below or drop a trip log into the Paper inbox.</td></tr>
            )}
          </tbody>
          <tfoot>
            <tr className="total-row">
              <td colSpan={3}>Total business miles</td>
              <td className="mono">{data.totalBusinessMiles.toFixed(1)}</td>
              <td colSpan={2} />
            </tr>
            <tr className="total-row">
              <td colSpan={3}>Total miles for the year</td>
              <td className="mono">{data.totalMiles.toFixed(1)}</td>
              <td colSpan={2} />
            </tr>
          </tfoot>
        </table>
      )}

      <details className="add-trip">
        <summary>Add a trip</summary>
        {formError && <p role="alert" className="error-line">{formError}</p>}
        <div className="form-grid">
          <label>Date<input aria-label="Date" type="date" value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value })} /></label>
          <label>Destination<input aria-label="Destination" value={form.destination} onChange={(e) => setForm({ ...form, destination: e.target.value })} /></label>
          <label>Business purpose<input aria-label="Business purpose" value={form.purpose} onChange={(e) => setForm({ ...form, purpose: e.target.value })} /></label>
          <label>Miles<input aria-label="Miles" type="number" step="0.1" value={form.miles} onChange={(e) => setForm({ ...form, miles: e.target.value })} /></label>
          <label>Odometer start<input aria-label="Odometer start" type="number" step="0.1" value={form.startOdometer} onChange={(e) => setForm({ ...form, startOdometer: e.target.value })} /></label>
          <label>Odometer end<input aria-label="Odometer end" type="number" step="0.1" value={form.endOdometer} onChange={(e) => setForm({ ...form, endOdometer: e.target.value })} /></label>
          <label>Starting point<input aria-label="Starting point" value={form.startingPoint} onChange={(e) => setForm({ ...form, startingPoint: e.target.value })} /></label>
          <label>Vehicle<input aria-label="Vehicle" value={form.vehicle} onChange={(e) => setForm({ ...form, vehicle: e.target.value })} /></label>
        </div>
        <button type="button" className="btn btn-primary" onClick={() => void onAdd()}>Add trip</button>
      </details>
    </div>
  );
}
