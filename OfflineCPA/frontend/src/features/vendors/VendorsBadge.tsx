import { useEffect, useState } from 'react';

import { listVendors } from './api';

/** Menu badge: how many 1099 vendors are on file. Hidden until a read works. */
export function VendorsBadge() {
  const [count, setCount] = useState<number | null>(null);
  useEffect(() => {
    let active = true;
    listVendors()
      .then((vendors) => {
        if (active) setCount(vendors.length);
      })
      .catch(() => {
        // No badge until a read works.
      });
    return () => {
      active = false;
    };
  }, []);
  if (count === null || count === 0) return null;
  return <span className="badge">{count}</span>;
}
