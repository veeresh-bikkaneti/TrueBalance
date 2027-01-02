import { api } from '../../shared/api';

export interface VendorTax {
  businessType: string;
  paymentKind: string;
  isAttorney: boolean;
  w9ReceivedOn: string | null;
}

export interface VendorRow {
  tax?: VendorTax;
  id: string;
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxIdLastFour: string | null;
  /** Set on a save when another vendor has the same name and last four. */
  warning?: string | null;
}

export interface VendorInput {
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxId: string | null;
  /** Exactly four digits typed by hand for a W-9; the server refuses a full number here. */
  taxIdLastFour?: string | null;
  tax?: VendorTax;
}

/** True when the typed tax ID is exactly four digits: the last four of a W-9, not a full SSN or EIN. */
export function isLastFour(value: string): boolean {
  return /^\d{4}$/.test(value.trim());
}

/** Last four only, in the shape the screen shows. A missing id stays "No W-9 yet". */
export function shownTaxId(type: string | null, lastFour: string | null): string {
  if (!lastFour) return 'No W-9 yet';
  if (type === 'ein') return `**-***${lastFour}`;
  return `***-**-${lastFour}`;
}

/** Tax ID as the 1099 summary shows it: kind and last four only, or "Missing". Never the full id. */
export function summaryTaxId(type: string | null, lastFour: string | null): string {
  if (!lastFour) return 'Missing';
  const kind = type === 'ein' ? 'EIN' : type === 'ssn' ? 'SSN' : 'Tax ID';
  return `${kind} ••-•••${lastFour}`;
}

export async function listVendors(): Promise<VendorRow[]> {
  const data = await api<{ vendors: VendorRow[] }>('/vendors');
  return data.vendors;
}

export function addVendor(input: VendorInput): Promise<VendorRow> {
  return api<VendorRow>('/vendors', { method: 'POST', body: input });
}

export function editVendor(id: string, name: string, issue1099: boolean, tax?: VendorTax): Promise<VendorRow> {
  return api<VendorRow>(`/vendors/${id}`, { method: 'PUT', body: { name, issue1099, tax } });
}

export function replaceTaxId(id: string, taxIdType: string, taxId: string | null, taxIdLastFour: string | null = null): Promise<VendorRow> {
  return api<VendorRow>(`/vendors/${id}/tax-id`, { method: 'PUT', body: { taxIdType, taxId, taxIdLastFour } });
}

/** How a linked payment was made, as the 1099 summary counts it. */
export type PaidBy = 'bankOrCash' | 'card' | 'notKnown';

/** One linked payment inside a vendor's 1099 row: date, amount, how it was paid, reversed flag. */
export interface Vendor1099Payment {
  entryId: string;
  date: string;
  amount: number;
  paidBy: PaidBy;
  reversed: boolean;
}

/** One vendor's row in the 1099 summary. Amounts are what was paid from posted, linked entries. */
export interface Vendor1099Row {
  /** The server's verdict (it knows the business type and attorney rules). */
  status?: string | null;
  vendorId: string;
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxIdLastFour: string | null;
  /** Counted toward the year's 1099 limit; card payments are shown but not counted. */
  countedTotal: number;
  /** Paid by card, shown for information only. */
  cardTotal: number;
  /** True when at least one linked payment does not say how it was paid. */
  hasNotKnown: boolean;
  /** The vendor's linked payments in the year. */
  payments: Vendor1099Payment[];
}

export interface Vendor1099Summary {
  year: number;
  /** The year's 1099 limit from the tax-year data file, or null when that year has none. */
  limit: number | null;
  /** The IRS source link from the same tax-year data file. Shown as text; the app never fetches it. */
  limitSource: string | null;
  vendors: Vendor1099Row[];
}

/** One posted, unlinked entry that may belong to the vendor. */
export interface PaymentSuggestion {
  entryId: string;
  date: string;
  memo: string;
  amount: number;
  paidBy: PaidBy;
  reversed: boolean;
}

/** The 1099 summary for one tax year. */
export function listVendor1099(year: number): Promise<Vendor1099Summary> {
  return api<Vendor1099Summary>(`/vendors/1099?year=${year}`);
}

/** Posted, unlinked entries in the year whose payee text matches the vendor name. Never linked until ticked. */
export async function listPaymentSuggestions(vendorId: string, year: number): Promise<PaymentSuggestion[]> {
  const data = await api<{ suggestions: PaymentSuggestion[] }>(`/vendors/${vendorId}/payment-suggestions?year=${year}`);
  return data.suggestions;
}

/** Links the ticked entries to the vendor, each with how it was paid. */
export function linkPayments(vendorId: string, payments: { entryId: string; paidBy: PaidBy }[]): Promise<{ linked: number }> {
  return api<{ linked: number }>(`/vendors/${vendorId}/payments`, { method: 'POST', body: { payments } });
}

/** Corrects how one linked payment was paid (Bank or cash, Card, Not known). */
export function changePaymentPaidBy(vendorId: string, entryId: string, paidBy: PaidBy): Promise<{ entryId: string; paidBy: PaidBy }> {
  return api<{ entryId: string; paidBy: PaidBy }>(`/vendors/${vendorId}/payments/${entryId}`, { method: 'PUT', body: { paidBy } });
}

/** Removes one link between a payment and the vendor. */
export function unlinkPayment(vendorId: string, entryId: string): Promise<{ unlinked: string }> {
  return api<{ unlinked: string }>(`/vendors/${vendorId}/payments/${entryId}`, { method: 'DELETE' });
}
