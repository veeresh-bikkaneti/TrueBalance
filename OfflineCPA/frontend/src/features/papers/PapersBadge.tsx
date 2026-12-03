import { useEffect, useState } from 'react';
import { listPapers } from './api';

/** The Paper inbox menu badge: papers that need the person. Renders nothing until a read succeeds. */
export function PapersBadge() {
  const [count, setCount] = useState<number | null>(null);
  useEffect(() => {
    let active = true;
    listPapers()
      .then((papers) => {
        if (active) setCount(papers.filter((p) => p.status === 'Needs you').length);
      })
      .catch(() => {
        if (active) setCount(null);
      });
    return () => {
      active = false;
    };
  }, []);
  if (count === null || count === 0) return null;
  return <span className="badge">{count}</span>;
}
