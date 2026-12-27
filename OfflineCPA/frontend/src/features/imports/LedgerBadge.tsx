import { useEffect, useState } from 'react';

import { isBatchWaiting } from '../../shared/inboxRule';
import { listBatches } from './api';

/** Menu badge: how many batches are waiting in the ledger. Hidden until a read works. */
export function LedgerBadge() {
  const [count, setCount] = useState<number | null>(null);
  useEffect(() => {
    let active = true;
    listBatches()
      .then((batches) => {
        if (active) setCount(batches.filter(isBatchWaiting).length);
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
