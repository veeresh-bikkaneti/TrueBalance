import { api } from '../../shared/api';

export interface VendorRow {
  id: string;
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxIdLastFour: string | null;
}

export interface VendorInput {
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxId: string | null;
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

export function editVendor(id: string, name: string, issue1099: boolean): Promise<VendorRow> {
  return api<VendorRow>(`/vendors/${id}`, { method: 'PUT', body: { name, issue1099 } });
}

export function replaceTaxId(id: string, taxIdType: string, taxId: string): Promise<VendorRow> {
  return api<VendorRow>(`/vendors/${id}/tax-id`, { method: 'PUT', body: { taxIdType, taxId } });
}

/** How a linked payment was made, as the 1099 summary counts it. */
export type PaidBy = 'BankOrCash' | 'Card' | 'NotKnown';

/** One vendor's row in the 1099 summary. Amounts are what was paid from posted, linked entries. */
export interface Vendor1099Row {
  vendorId: string;
  name: string;
  issue1099: boolean;
  taxIdType: string | null;
  taxIdLastFour: string | null;
  /** Counted toward the year's 1099 limit; card payments are shown but not counted. */
  paidCounted: number;
  /** Paid by card, shown for information only. */
  paidByCard: number;
  /** True when at least one linked payment does not say how it was paid. */
  hasNotKnown: boolean;
}

export interface Vendor1099Summary {
  year: number;
  /** The year's 1099 limit from the tax-year data file, or null when that year has none. */
  limit: number | null;
  /** The IRS source link from the same tax-year data file. Shown as text; the app never fetches it. */
  sourceUrl: string | null;
  rows: Vendor1099Row[];
}

/** One posted, unlinked entry that may belong to the vendor. */
export interface PaymentSuggestion {
  entryId: string;
  date: string;
  description: string;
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
