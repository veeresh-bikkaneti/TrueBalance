import { useEffect, useState } from 'react';
import { api } from '../../shared/api';

interface Check {
  total: number;
  rows: { paidTo: string; amount: number; status: string }[];
}

const NEEDS_A_LOOK = ['No vendor linked', 'Not marked for 1099'];
const money = (value: number) => '$' + value.toLocaleString('en-US', { minimumFractionDigits: 2 });

/** TD-085: who the line 11 (contract labor) money went to, checked against the 1099 summary. */
export function ContractLabor({ year }: { year: number }) {
  const [data, setData] = useState<Check | null>(null);

  useEffect(() => {
    let live = true;
    api<Check>('/vendors/contract-labor?year=' + year)
      .then((result) => live && setData(result))
      .catch(() => live && setData(null));
    return () => {
      live = false;
    };
  }, [year]);

  if (!data?.rows?.length) return null;
  const open = data.rows.filter((row) => NEEDS_A_LOOK.includes(row.status)).length;

  return (
    <div role="group" aria-labelledby="scm-labor-heading">
      <h3 id="scm-labor-heading">Line 11 · Contract labor: {money(data.total)}</h3>
      <table>
        <thead>
          <tr><th>Paid to</th><th>On line 11</th><th>1099 summary</th></tr>
        </thead>
        <tbody>
          {data.rows.map((row, index) => (
            <tr key={index}><td>{row.paidTo}</td><td>{money(row.amount)}</td><td>{row.status}</td></tr>
          ))}
        </tbody>
      </table>
      <p className="reports-note">
        {open === 0
          ? 'All ' + money(data.total) + ' on line 11 is matched to vendors in the 1099 summary.'
          : open + ' amount(s) on line 11 need a look before your CPA.'}
      </p>
    </div>
  );
}
