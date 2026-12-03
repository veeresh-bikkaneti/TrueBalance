import { useEffect, useState, useSyncExternalStore, type FormEvent } from 'react';
import { ApiError } from '../../shared/api';
import type { Route } from '../../shared/route';
import { getVaultStatus, loadVaultStatus, subscribeVaultStatus } from '../../shared/vaultStatus';
import { addVendor, editVendor, listVendors, replaceTaxId, shownTaxId, type VendorRow } from './api';
import './vendors.css';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

/** Step 6. A full tax ID is typed into a password field and never shown again. */
export function VendorsScreen({ routes }: { routes: readonly Route[] }) {
  const status = useSyncExternalStore(subscribeVaultStatus, getVaultStatus, getVaultStatus);

  useEffect(() => {
    void loadVaultStatus();
  }, []);

  if (!status.unlocked) {
    return <Locked routes={routes} />;
  }
  return <Open />;
}

function Locked({ routes }: { routes: readonly Route[] }) {
  const step2 = routes.find((item) => item.path === '/vault');
  const href = step2 ? `#${step2.path}` : '#/vault';
  return (
    <section>
      <p className="eyebrow">Step 6 of 6</p>
      <h2>Open your books to save a tax ID</h2>
      <p>Tax IDs are locked with your passphrase, so they can only be saved while the books are open. Nothing was saved.</p>
      <p><a href={href}>Open my books</a></p>
    </section>
  );
}

function Open() {
  const [rows, setRows] = useState<VendorRow[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [editing, setEditing] = useState<string | null>(null);

  async function reload() {
    const next = await listVendors();
    setRows(next);
  }

  useEffect(() => {
    let active = true;
    listVendors()
      .then((next) => {
        if (active) setRows(next);
      })
      .catch((error: unknown) => {
        if (active) setLoadError(errorText(error));
      });
    return () => {
      active = false;
    };
  }, []);

  return (
    <section className="vendor-open">
      <p className="eyebrow">Step 6 of 6</p>
      <h2>1099 vendors</h2>
      <p>Contractors you paid for work. Mark the ones who may need a 1099-NEC. Your CPA confirms the yearly threshold.</p>
      {loadError && <p role="alert" className="vendor-error">{loadError}</p>}
      {rows === null && !loadError && <p>Loading vendors…</p>}
      {rows !== null && (
        <table className="vendor-table">
          <caption className="vendor-hint">Vendors saved on this PC</caption>
          <thead>
            <tr>
              <th scope="col">Vendor</th>
              <th scope="col">1099</th>
              <th scope="col">Tax ID</th>
              <th scope="col">Edit</th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 && (
              <tr>
                <td colSpan={4}>No vendors yet.</td>
              </tr>
            )}
            {rows.map((row) => (
              <tr key={row.id}>
                <td>{row.name}</td>
                <td>{row.issue1099 ? 'Yes' : 'No'}</td>
                <td className="mono">{shownTaxId(row.taxIdType, row.taxIdLastFour)}</td>
                <td>
                  <button type="button" onClick={() => setEditing(row.id)}>Edit</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="vendor-note">A full tax ID is never shown on screen, in a log, or in any export.</p>
      <AddForm onSaved={reload} />
      {editing && rows && (
        <EditForm
          row={rows.find((item) => item.id === editing) ?? null}
          onClose={() => setEditing(null)}
          onSaved={async () => {
            await reload();
            setEditing(null);
          }}
        />
      )}
    </section>
  );
}

function AddForm({ onSaved }: { onSaved: () => Promise<void> }) {
  const [name, setName] = useState('');
  const [issue1099, setIssue1099] = useState(false);
  const [taxIdType, setTaxIdType] = useState('');
  const [taxId, setTaxId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if ((taxId.trim() && !taxIdType) || (!taxId.trim() && taxIdType)) {
      setError('Choose SSN or EIN and enter the tax ID, or leave both blank.');
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await addVendor({
        name,
        issue1099,
        taxIdType: taxId.trim() ? taxIdType : null,
        taxId: taxId.trim() ? taxId : null,
      });
      setName('');
      setIssue1099(false);
      setTaxIdType('');
      setTaxId('');
      await onSaved();
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="vendor-form" onSubmit={onSubmit}>
      <h3>Add a vendor</h3>
      <div className="vendor-field">
        <label htmlFor="vendor-name">Name</label>
        <input id="vendor-name" value={name} onChange={(event) => setName(event.target.value)} autoComplete="off" />
      </div>
      <label className="vendor-tick">
        <input type="checkbox" checked={issue1099} onChange={(event) => setIssue1099(event.target.checked)} />
        May need a 1099
      </label>
      <div className="vendor-field">
        <label htmlFor="vendor-type">Tax ID type</label>
        <select id="vendor-type" value={taxIdType} onChange={(event) => setTaxIdType(event.target.value)}>
          <option value="">No W-9 yet</option>
          <option value="ssn">SSN</option>
          <option value="ein">EIN</option>
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-tax-id">Tax ID</label>
        <input
          id="vendor-tax-id"
          type="password"
          autoComplete="off"
          spellCheck={false}
          value={taxId}
          onChange={(event) => setTaxId(event.target.value)}
        />
      </div>
      {error && <p role="alert" className="vendor-error">{error}</p>}
      <button type="submit" disabled={busy}>Add a vendor</button>
    </form>
  );
}

function EditForm({ row, onClose, onSaved }: { row: VendorRow | null; onClose: () => void; onSaved: () => Promise<void> }) {
  const [name, setName] = useState(row?.name ?? '');
  const [issue1099, setIssue1099] = useState(row?.issue1099 ?? false);
  const [taxIdType, setTaxIdType] = useState(row?.taxIdType ?? '');
  const [taxId, setTaxId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  if (!row) return null;

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (!row) return;
    if ((taxId.trim() && !taxIdType) || (!taxId.trim() && taxIdType && !row.taxIdLastFour)) {
      setError('Choose SSN or EIN and enter the tax ID, or leave the new tax ID blank.');
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await editVendor(row.id, name, issue1099);
      if (taxId.trim()) {
        await replaceTaxId(row.id, taxIdType, taxId);
      }
      setTaxId('');
      await onSaved();
    } catch (caught) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="vendor-edit" onSubmit={onSubmit}>
      <h3>Edit {row.name}</h3>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-name">Name</label>
        <input id="vendor-edit-name" value={name} onChange={(event) => setName(event.target.value)} autoComplete="off" />
      </div>
      <label className="vendor-tick">
        <input type="checkbox" checked={issue1099} onChange={(event) => setIssue1099(event.target.checked)} />
        May need a 1099
      </label>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-type">Tax ID type</label>
        <select id="vendor-edit-type" value={taxIdType} onChange={(event) => setTaxIdType(event.target.value)}>
          <option value="">No W-9 yet</option>
          <option value="ssn">SSN</option>
          <option value="ein">EIN</option>
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-tax-id">Tax ID</label>
        <input
          id="vendor-edit-tax-id"
          type="password"
          autoComplete="off"
          spellCheck={false}
          value={taxId}
          onChange={(event) => setTaxId(event.target.value)}
          placeholder="Leave blank to keep the saved one"
        />
      </div>
      {error && <p role="alert" className="vendor-error">{error}</p>}
      <div className="vendor-actions">
        <button type="submit" disabled={busy}>Save</button>
        <button type="button" className="vendor-quiet" onClick={onClose}>Cancel</button>
      </div>
    </form>
  );
}
