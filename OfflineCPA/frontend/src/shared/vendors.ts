import { api } from './api';

/** One vendor from the masked list, trimmed to what the pickers on other screens need: id and name only. */
export interface VendorRef {
  id: string;
  name: string;
}

/** The masked vendor list (GET /api/vendors), as id and name only. */
export async function listVendorRefs(): Promise<VendorRef[]> {
  const data = await api<{ vendors: VendorRef[] }>('/vendors');
  return data.vendors;
}

/**
 * The same rule the backend applies: normalized, whole-word overlap between the vendor name and the
 * payee text (both sides already masked). Lowercase, split on non-alphanumerics, share one whole word.
 */
export function vendorMatchesPayee(vendorName: string, payeeText: string): boolean {
  const words = (value: string): string[] => value.toLowerCase().split(/[^a-z0-9]+/).filter(Boolean);
  const vendorWords = new Set(words(vendorName));
  if (vendorWords.size === 0) return false;
  return words(payeeText).some((word) => vendorWords.has(word));
}
