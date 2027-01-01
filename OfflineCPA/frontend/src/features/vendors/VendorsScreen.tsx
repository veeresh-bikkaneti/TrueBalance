import { useEffect, useState, useSyncExternalStore, type FormEvent } from 'react';

import { ApiError } from '../../shared/api';

import type { Route } from '../../shared/route';

import { getVaultStatus, loadVaultStatus, subscribeVaultStatus } from '../../shared/vaultStatus';

import { useBookTaxYear } from '../../shared/useBookTaxYear';

import { StepEyebrow } from '../../shared/StepEyebrow';

import {
  addVendor,
  type VendorTax,
  changePaymentPaidBy,
  editVendor,
  linkPayments,
  listPaymentSuggestions,
  listVendor1099,
  listVendors,
  isLastFour,
  replaceTaxId,
  shownTaxId,
  summaryTaxId,
  unlinkPayment,
  type PaidBy,
  type PaymentSuggestion,
  type Vendor1099Row,
  type Vendor1099Summary,
  type VendorRow,
} from './api';

import './vendors.css';
import { appDate } from '../../shared/dates';

function errorText(error: unknown): string {
  return error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
}

type VendorTab = 'list' | 'summary';

const VENDOR_TABS: { id: VendorTab; label: string }[] = [
  { id: 'list', label: 'List' },
  { id: 'summary', label: '1099 summary' },
];

/** Step 6. A full tax ID is typed into a password field, never shown again, and only its last four are saved. */
export function VendorsScreen({ routes }: { routes: readonly Route[] }) {
  const status = useSyncExternalStore(subscribeVaultStatus, getVaultStatus, getVaultStatus);

  useEffect(() => {
    void loadVaultStatus();
  }, []);

  if (!status.unlocked) {
    return <Locked routes={routes} />;
  }
  return <Open routes={routes} />;
}

function Locked({ routes }: { routes: readonly Route[] }) {
  const step2 = routes.find((item) => item.path === '/vault');
  const href = step2 ? `#${step2.path}` : '#/vault';
  return (
    <section>
      <StepEyebrow routes={routes} path="/vendors" />
      <h2>Open your books to save a tax ID</h2>
      <p>Vendors are kept in your locked books, so they can only be saved while the books are open. Nothing was saved.</p>
      <p><a className="vendor-open-books" href={href}>Open my books</a></p>
    </section>
  );
}

function Open({ routes }: { routes: readonly Route[] }) {
  const [tab, setTab] = useState<VendorTab>('list');

  return (
    <section className="vendor-open">
      <StepEyebrow routes={routes} path="/vendors" />
      <h2>Vendors</h2>
      <p>Contractors you may need to send a 1099. TrueBalance adds up what you paid each one this year from your posted books.</p>

      <div className="vendor-tabs" role="tablist" aria-label="Vendor tabs">
        {VENDOR_TABS.map((item) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            id={`vendor-tab-${item.id}`}
            aria-selected={tab === item.id}
            aria-controls={`vendor-panel-${item.id}`}
            className={tab === item.id ? 'vendor-tab active' : 'vendor-tab'}
            onClick={() => setTab(item.id)}
          >
            {item.label}
          </button>
        ))}
      </div>

      {tab === 'list' ? <ListTab /> : <SummaryTab />}
    </section>
  );
}

function ListTab() {
  const [rows, setRows] = useState<VendorRow[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [editing, setEditing] = useState<string | null>(null);
  const [warning, setWarning] = useState<string | null>(null);

  async function reload(saved?: VendorRow) {
    setWarning(saved?.warning ?? null);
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
    <div className="vendor-list" role="tabpanel" id="vendor-panel-list" aria-labelledby="vendor-tab-list">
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
              <th scope="col">W-9 received</th>
              <th scope="col">Edit</th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 && (
              <tr>
                <td colSpan={5}>No vendors yet.</td>
              </tr>
            )}
            {rows.map((row) => (
              <tr key={row.id}>
                <td>{row.name}</td>
                <td>{row.issue1099 ? 'Yes' : 'No'}</td>
                <td className="mono">{shownTaxId(row.taxIdType, row.taxIdLastFour)}</td>
                <td>{row.tax?.w9ReceivedOn ? appDate(row.tax.w9ReceivedOn) : 'No date yet'}</td>
                <td>
                  <button type="button" onClick={() => setEditing(row.id)}>Edit</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {warning && <p role="status" className="vendor-error">{warning}</p>}
      <p className="vendor-note">A full tax ID is never shown on screen, in a log, or in any export.</p>
      <p className="vendor-note">
        Only the last four digits and the W-9 date are saved. The full number stays on the paper W-9: keep it, your 1099
        preparer needs it.
      </p>
      <AddForm onSaved={reload} />
      {editing && rows && (
        <EditForm
          row={rows.find((item) => item.id === editing) ?? null}
          onClose={() => setEditing(null)}
          onSaved={async (saved) => {
            await reload(saved);
            setEditing(null);
          }}
        />
      )}
    </div>
  );
}

/** The 1099 pill for one vendor row. At exactly the limit the vendor needs a 1099. */
const NO_TAX: VendorTax = { businessType: 'notKnown', paymentKind: 'services', isAttorney: false, w9ReceivedOn: null };
const BUSINESS_TYPES = [
  ['individual', 'Individual or sole proprietor'], ['partnership', 'Partnership'], ['llcPartnership', 'LLC taxed as partnership'],
  ['singleOwnerLlc', 'Single-owner LLC'], ['llcCorporation', 'LLC taxed as a corporation'], ['cCorporation', 'C corporation'],
  ['sCorporation', 'S corporation'], ['notKnown', 'Not known yet'],
];
const PAYMENT_KINDS = [['services', 'Services'], ['rent', 'Rent'], ['legalFees', 'Legal fees'], ['goodsOnly', 'Goods only'], ['other', 'Other']];

function statusPill(row: Vendor1099Row, limit: number | null) {
  if (!row.issue1099) return <span className="status-pill">Not marked for 1099</span>;
  if (row.countedTotal === 0 && row.cardTotal > 0) return <span className="status-pill">Card only</span>;
  if (row.status === 'Exempt: corporation' || row.status === 'Goods only') return <span className="status-pill">{row.status}</span>;
  if (limit === null) return <span className="muted">—</span>;
  if (row.countedTotal >= limit) return <span className="status-pill warn">Needs a 1099</span>;
  return <span className="status-pill">Under the limit</span>;
}

function SummaryTab() {
  // The books' tax year first, so the 1099 summary follows the books and not the computer clock.
  const bookYear = useBookTaxYear();
  const thisYear = bookYear ?? new Date().getFullYear();
  const years = [thisYear, thisYear - 1];
  const [pickedYear, setPickedYear] = useState<number | null>(null);
  const year = pickedYear ?? thisYear;
  const [data, setData] = useState<Vendor1099Summary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [linkFor, setLinkFor] = useState<Vendor1099Row | null>(null);
  const [paymentsFor, setPaymentsFor] = useState<Vendor1099Row | null>(null);

  const load = async (y: number) => {
    try {
      setData(await listVendor1099(y));
      setError(null);
    } catch (caught: unknown) {
      setError(errorText(caught));
    }
  };

  useEffect(() => {
    void load(year);
  }, [year]);

  return (
    <div className="vendor-summary" role="tabpanel" id="vendor-panel-summary" aria-labelledby="vendor-tab-summary">
      <div className="vendor-years" role="group" aria-label="Tax year">
        {years.map((y) => (
          <button
            key={y}
            type="button"
            className={y === year ? 'vendor-tab active' : 'vendor-tab'}
            aria-pressed={y === year}
            onClick={() => setPickedYear(y)}
          >
            {y}
          </button>
        ))}
      </div>

      {error && <p role="alert" className="vendor-error">{error}</p>}
      {data === null && !error && <p>Loading the 1099 summary…</p>}

      {data !== null && (
        <div className="vendor-1099-wrap">
          <table className="vendor-table">
            <caption className="vendor-hint">What was paid each vendor in {year}, from posted books</caption>
            <thead>
              <tr>
                <th scope="col">Vendor</th>
                <th scope="col">Tax ID</th>
                <th scope="col" className="num">Paid in {year}</th>
                <th scope="col" className="num">Paid by card</th>
                <th scope="col">1099</th>
                <th scope="col"><span className="vendor-sr">Link payments</span></th>
              </tr>
            </thead>
            <tbody>
              {data.vendors.length === 0 && (
                <tr>
                  <td colSpan={6}>No payments are linked to a vendor for {year} yet.</td>
                </tr>
              )}
              {data.vendors.map((row) => {
                const cardOnly = row.issue1099 && row.countedTotal === 0 && row.cardTotal > 0;
                return (
                  <tr key={row.vendorId} className={cardOnly ? 'vendor-dim' : undefined}>
                    <td>{row.name}</td>
                    <td className="mono">{summaryTaxId(row.taxIdType, row.taxIdLastFour)}</td>
                    <td className="num">{row.countedTotal.toFixed(2)}</td>
                    <td className="num">{row.cardTotal.toFixed(2)}</td>
                    <td>
                      {statusPill(row, data.limit)}
                      {row.hasNotKnown && <div className="vendor-hint">Some payments don't say how they were paid</div>}
                    </td>
                    <td>
                      <button type="button" onClick={() => setLinkFor(row)}>Link payments</button>{' '}
                      <button type="button" onClick={() => setPaymentsFor(row)}>Linked payments</button>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>

          <aside className="vendor-side" aria-label="How this is counted">
            <h3>How this is counted</h3>
            {data.limit !== null ? (
              <>
                <p>1099 limit for {year}: ${data.limit.toFixed(2)}</p>
                <p>Your tax-year data file, with its IRS link:</p>
                <p className="mono vendor-source">{data.limitSource ?? 'Data not available.'}</p>
              </>
            ) : (
              <p>No 1099 limit in the tax-year data for this year</p>
            )}
            <p>Card payments are shown but not counted: the card company reports those.</p>
            <p>Missing tax ID: add it on the List tab before you file</p>
            <p>The full number stays on the paper W-9.</p>
          </aside>
        </div>
      )}

      {linkFor && (
        <LinkPaymentsPanel
          vendor={linkFor}
          year={year}
          onClose={async () => {
            setLinkFor(null);
            await load(year);
          }}
        />
      )}

      {paymentsFor && (
        <LinkedPaymentsPanel
          vendor={paymentsFor}
          onClose={async () => {
            setPaymentsFor(null);
            await load(year);
          }}
        />
      )}
    </div>
  );
}

/** The linked payments for one vendor: date, amount, a "How paid" picker that corrects the link, and Unlink. */
function LinkedPaymentsPanel({ vendor, onClose }: { vendor: Vendor1099Row; onClose: () => void | Promise<void> }) {
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const changePaidBy = async (entryId: string, paidBy: PaidBy) => {
    setBusy(entryId);
    setError(null);
    try {
      await changePaymentPaidBy(vendor.vendorId, entryId, paidBy);
      await onClose();
    } catch (caught: unknown) {
      setError(errorText(caught));
    } finally {
      setBusy(null);
    }
  };

  const unlink = async (entryId: string) => {
    setBusy(entryId);
    setError(null);
    try {
      await unlinkPayment(vendor.vendorId, entryId);
      await onClose();
    } catch (caught: unknown) {
      setError(errorText(caught));
    } finally {
      setBusy(null);
    }
  };

  return (
    <section className="vendor-link" aria-labelledby="vendor-payments-heading">
      <h3 id="vendor-payments-heading">Linked payments for {vendor.name}</h3>
      <p>Each linked payment, with how it was paid. Change "How paid" to correct what counts toward the 1099.</p>
      {error && <p role="alert" className="vendor-error">{error}</p>}
      {vendor.payments.length === 0 && <p>No payments are linked to this vendor yet.</p>}
      {vendor.payments.length > 0 && (
        <table className="vendor-table">
          <thead>
            <tr>
              <th scope="col">Date</th>
              <th scope="col" className="num">Amount</th>
              <th scope="col">How paid</th>
              <th scope="col"><span className="vendor-sr">Unlink</span></th>
            </tr>
          </thead>
          <tbody>
            {vendor.payments.map((item) => (
              <tr key={item.entryId}>
                <td>{appDate(String(item.date))}{item.reversed ? ' (Reversed)' : ''}</td>
                <td className="num">{item.amount.toFixed(2)}</td>
                <td>
                  <select
                    aria-label={`How paid for payment on ${String(item.date).slice(0, 10)}`}
                    value={item.paidBy}
                    disabled={busy === item.entryId || item.reversed}
                    onChange={(event) => void changePaidBy(item.entryId, event.target.value as PaidBy)}
                  >
                    <option value="bankOrCash">Bank or cash</option>
                    <option value="card">Card</option>
                    <option value="notKnown">Not known</option>
                  </select>
                </td>
                <td>
                  <button type="button" disabled={busy === item.entryId} onClick={() => void unlink(item.entryId)}>Unlink</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <div className="vendor-actions">
        <button type="button" className="vendor-quiet" onClick={() => void onClose()}>Close</button>
      </div>
    </section>
  );
}

/** The link list for one vendor: posted, unlinked entries that may belong to them. Nothing links until ticked. */
function LinkPaymentsPanel({ vendor, year, onClose }: { vendor: Vendor1099Row; year: number; onClose: () => void | Promise<void> }) {
  const [suggestions, setSuggestions] = useState<PaymentSuggestion[] | null>(null);
  const [checked, setChecked] = useState<Record<string, boolean>>({});
  const [paidBy, setPaidBy] = useState<Record<string, PaidBy>>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;
    listPaymentSuggestions(vendor.vendorId, year)
      .then((list) => {
        if (!active) return;
        setSuggestions(list);
        const initial: Record<string, PaidBy> = {};
        for (const item of list) initial[item.entryId] = item.paidBy;
        setPaidBy(initial);
      })
      .catch((caught: unknown) => {
        if (active) setError(errorText(caught));
      });
    return () => {
      active = false;
    };
  }, [vendor.vendorId, year]);

  const selected = (suggestions ?? []).filter((item) => checked[item.entryId] && !item.reversed);

  const link = async () => {
    setBusy(true);
    setError(null);
    try {
      await linkPayments(
        vendor.vendorId,
        selected.map((item) => ({ entryId: item.entryId, paidBy: paidBy[item.entryId] ?? 'notKnown' })),
      );
      await onClose();
    } catch (caught: unknown) {
      setError(errorText(caught));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="vendor-link" aria-labelledby="vendor-link-heading">
      <h3 id="vendor-link-heading">Link payments for {vendor.name}</h3>
      <p>Tick the posted payments that belong to this vendor for {year}. Nothing is linked until you tick it.</p>
      {error && <p role="alert" className="vendor-error">{error}</p>}
      {suggestions === null && !error && <p>Loading suggestions…</p>}
      {suggestions !== null && suggestions.length === 0 && <p>No unlinked posted payments match this vendor for {year}.</p>}
      {suggestions !== null && suggestions.length > 0 && (
        <table className="vendor-table">
          <thead>
            <tr>
              <th scope="col"><span className="vendor-sr">Link</span></th>
              <th scope="col">Date</th>
              <th scope="col">Payee</th>
              <th scope="col" className="num">Amount</th>
              <th scope="col">Paid from</th>
            </tr>
          </thead>
          <tbody>
            {suggestions.map((item) => (
              <tr key={item.entryId}>
                <td>
                  <input
                    type="checkbox"
                    aria-label={`Link payment on ${String(item.date).slice(0, 10)} to ${item.memo}`}
                    checked={Boolean(checked[item.entryId])}
                    disabled={item.reversed}
                    onChange={(event) => setChecked((current) => ({ ...current, [item.entryId]: event.target.checked }))}
                  />
                </td>
                <td>{appDate(String(item.date))}</td>
                <td>{item.reversed ? 'Reversed' : item.memo}</td>
                <td className="num">{item.amount.toFixed(2)}</td>
                <td>
                  {item.reversed ? (
                    <span className="vendor-hint">Reversed</span>
                  ) : (
                    <select
                      aria-label={`Paid from for ${item.memo}`}
                      value={paidBy[item.entryId] ?? 'notKnown'}
                      onChange={(event) => setPaidBy((current) => ({ ...current, [item.entryId]: event.target.value as PaidBy }))}
                    >
                      <option value="bankOrCash">Bank or cash</option>
                      <option value="card">Card</option>
                      <option value="notKnown">Not known</option>
                    </select>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <div className="vendor-actions">
        <button type="button" className="vendor-quiet" onClick={() => void onClose()}>Cancel</button>
        <button type="button" disabled={busy || selected.length === 0} onClick={() => void link()}>
          Link {selected.length} payments
        </button>
      </div>
    </section>
  );
}

function AddForm({ onSaved }: { onSaved: (saved: VendorRow) => Promise<void> }) {
  const [name, setName] = useState('');
  const [issue1099, setIssue1099] = useState(false);
  const [taxIdType, setTaxIdType] = useState('');
  const [taxId, setTaxId] = useState('');
  const [w9ReceivedOn, setW9ReceivedOn] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [taxIdInvalid, setTaxIdInvalid] = useState(false);
  const [busy, setBusy] = useState(false);

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if ((taxId.trim() && !taxIdType) || (!taxId.trim() && taxIdType)) {
      setError('Choose SSN or EIN and enter the tax ID, or leave both blank.');
      setTaxIdInvalid(true);
      return;
    }
    setBusy(true);
    setError(null);
    setTaxIdInvalid(false);
    try {
      const lastFour = isLastFour(taxId);
      const saved = await addVendor({
        name,
        issue1099,
        taxIdType: taxId.trim() ? taxIdType : null,
        taxId: taxId.trim() && !lastFour ? taxId : null,
        taxIdLastFour: lastFour ? taxId.trim() : null,
        tax: w9ReceivedOn ? { ...NO_TAX, w9ReceivedOn } : undefined,
      });
      setName('');
      setIssue1099(false);
      setTaxIdType('');
      setTaxId('');
      setW9ReceivedOn('');
      await onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiError && caught.field === 'taxId') setTaxIdInvalid(true);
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
        <select id="vendor-type" value={taxIdType} onChange={(event) => setTaxIdType(event.target.value)} aria-invalid={taxIdInvalid && !taxIdType ? true : undefined} aria-describedby={taxIdInvalid && !taxIdType ? 'vendor-add-error' : undefined}>
          <option value="">No W-9 yet</option>
          <option value="ssn">SSN</option>
          <option value="ein">EIN</option>
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-tax-id">Tax ID (full number or last four)</label>
        <input
          id="vendor-tax-id"
          type="password"
          autoComplete="off"
          spellCheck={false}
          value={taxId}
          onChange={(event) => setTaxId(event.target.value)}
          aria-invalid={taxIdInvalid ? true : undefined}
          aria-describedby={taxIdInvalid ? 'vendor-add-error' : undefined}
        />
      </div>
      <p className="vendor-hint">The full number stays on the paper W-9.</p>
      <p id="vendor-tax-id-hint" className="vendor-hint">
        Type the full number, or only the last four digits for a W-9 typed by hand.
      </p>
      <div className="vendor-field">
        <label htmlFor="vendor-w9">W-9 received</label>
        <input id="vendor-w9" type="date" value={w9ReceivedOn} onChange={(event) => setW9ReceivedOn(event.target.value)} />
      </div>
      {error && <p id="vendor-add-error" role="alert" className="vendor-error">{error}</p>}
      <button type="submit" disabled={busy}>Add a vendor</button>
    </form>
  );
}

function EditForm({ row, onClose, onSaved }: { row: VendorRow | null; onClose: () => void; onSaved: (saved: VendorRow) => Promise<void> }) {
  const [name, setName] = useState(row?.name ?? '');
  const [issue1099, setIssue1099] = useState(row?.issue1099 ?? false);
  const [taxIdType, setTaxIdType] = useState(row?.taxIdType ?? '');
  const [tax, setTax] = useState<VendorTax>(row?.tax ?? NO_TAX);
  const [taxId, setTaxId] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [taxIdInvalid, setTaxIdInvalid] = useState(false);
  const [busy, setBusy] = useState(false);

  if (!row) return null;

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (!row) return;
    if ((taxId.trim() && !taxIdType) || (!taxId.trim() && taxIdType && !row.taxIdLastFour)) {
      setError('Choose SSN or EIN and enter the tax ID, or leave the new tax ID blank.');
      setTaxIdInvalid(true);
      return;
    }
    setBusy(true);
    setError(null);
    setTaxIdInvalid(false);
    try {
      let saved = await editVendor(row.id, name, issue1099, tax);
      if (taxId.trim()) {
        saved = isLastFour(taxId)
          ? await replaceTaxId(row.id, taxIdType, null, taxId.trim())
          : await replaceTaxId(row.id, taxIdType, taxId);
      }
      setTaxId('');
      await onSaved(saved);
    } catch (caught) {
      if (caught instanceof ApiError && caught.field === 'taxId') setTaxIdInvalid(true);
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
        <label htmlFor="vendor-edit-business">Business type</label>
        <select id="vendor-edit-business" value={tax.businessType} onChange={(event) => setTax({ ...tax, businessType: event.target.value })}>
          {BUSINESS_TYPES.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-kind">Payment kind</label>
        <select id="vendor-edit-kind" value={tax.paymentKind} onChange={(event) => setTax({ ...tax, paymentKind: event.target.value })}>
          {PAYMENT_KINDS.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-w9">W-9 received</label>
        <input id="vendor-edit-w9" type="date" value={tax.w9ReceivedOn ?? ''} onChange={(event) => setTax({ ...tax, w9ReceivedOn: event.target.value || null })} />
      </div>
      <label className="vendor-tick">
        <input type="checkbox" checked={tax.isAttorney} onChange={(event) => setTax({ ...tax, isAttorney: event.target.checked })} />
        This vendor is an attorney or law firm
      </label>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-type">Tax ID type</label>
        <select id="vendor-edit-type" value={taxIdType} onChange={(event) => setTaxIdType(event.target.value)} aria-invalid={taxIdInvalid && !taxIdType ? true : undefined} aria-describedby={taxIdInvalid && !taxIdType ? 'vendor-edit-error' : undefined}>
          <option value="">No W-9 yet</option>
          <option value="ssn">SSN</option>
          <option value="ein">EIN</option>
        </select>
      </div>
      <div className="vendor-field">
        <label htmlFor="vendor-edit-tax-id">Tax ID (full number or last four)</label>
        <input
          id="vendor-edit-tax-id"
          type="password"
          autoComplete="off"
          spellCheck={false}
          value={taxId}
          onChange={(event) => setTaxId(event.target.value)}
          placeholder="Leave blank to keep the saved one"
          aria-invalid={taxIdInvalid ? true : undefined}
          aria-describedby={taxIdInvalid ? 'vendor-edit-error' : undefined}
        />
      </div>
      <p className="vendor-hint">The full number stays on the paper W-9.</p>
      {error && <p id="vendor-edit-error" role="alert" className="vendor-error">{error}</p>}
      <div className="vendor-actions">
        <button type="submit" disabled={busy}>Save</button>
        <button type="button" className="vendor-quiet" onClick={onClose}>Cancel</button>
      </div>
    </form>
  );
}
