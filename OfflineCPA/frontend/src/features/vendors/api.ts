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
