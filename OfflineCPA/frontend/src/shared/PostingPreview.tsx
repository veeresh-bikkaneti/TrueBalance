import { money } from './splits';

/** One line of a guided flow's preview. `willBeAdded` marks an account the save will add to the chart. */
export interface PreviewLine {
  accountId: string;
  code: string;
  name: string;
  willBeAdded: boolean;
  memo: string | null;
  debit: number;
  credit: number;
}

/** The Dr/Cr table every guided money flow shows before Save. Debits are listed first. Nothing posts until Save. */
export function PostingPreview({ lines, debit, credit, balances }: {
  lines: PreviewLine[];
  debit: number;
  credit: number;
  balances: boolean;
}) {
  return (
    <div className="pv">
      <table>
        <caption>
          Entry preview. Nothing posts until you press Save.{' '}
          <span className={balances ? 'pill ok' : 'pill bad'}>{balances ? 'Balances' : 'Does not balance'}</span>
        </caption>
        <thead>
          <tr>
            <th scope="col">Account</th>
            <th scope="col">Memo</th>
            <th scope="col" className="num">Debit</th>
            <th scope="col" className="num">Credit</th>
          </tr>
        </thead>
        <tbody>
          {lines.map((line, index) => (
            <tr key={`${line.accountId}-${index}`}>
              <td data-label="Account">
                {line.code} {line.name}
                {line.willBeAdded && <span className="muted"> (will be added)</span>}
              </td>
              <td data-label="Memo">{line.memo ?? ''}</td>
              <td data-label="Debit" className="num">{line.debit ? money(line.debit) : ''}</td>
              <td data-label="Credit" className="num">{line.credit ? money(line.credit) : ''}</td>
            </tr>
          ))}
          <tr className="tot">
            <th scope="row" colSpan={2}>Totals</th>
            <td data-label="Debit" className="num"><strong>{money(debit)}</strong></td>
            <td data-label="Credit" className="num"><strong>{money(credit)}</strong></td>
          </tr>
        </tbody>
      </table>
    </div>
  );
}
