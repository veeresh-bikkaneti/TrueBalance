import { useState } from 'react';

import '../../shared/guided-flow.css';
import { CardInterestForm, CardPaymentForm } from './CardForms';
import { LoanForm } from './LoanForm';

type Kind = 'loan' | 'card' | 'interest';

/** One first choice, then one form. A card payment is never split. Nothing posts until the form's Save. */
export function LoanPaymentScreen() {
  const [kind, setKind] = useState<Kind | null>(null);

  return (
    <section className="guided loan-payment" aria-labelledby="loan-payment-h">
      <h2 id="loan-payment-h">Record a loan or card payment</h2>
      <p className="muted">Pick what you are recording. A loan payment is split into interest and principal. A card payment is never split.</p>
      <fieldset className="gf-entry">
        <legend>What are you recording?</legend>
        <label className="gf-check">
          <input type="radio" name="loan-payment-kind" checked={kind === 'loan'} onChange={() => setKind('loan')} />
          Loan payment: split into principal and interest
        </label>
        <label className="gf-check">
          <input type="radio" name="loan-payment-kind" checked={kind === 'card'} onChange={() => setKind('card')} />
          Card payment: the whole amount
        </label>
        <label className="gf-check">
          <input type="radio" name="loan-payment-kind" checked={kind === 'interest'} onChange={() => setKind('interest')} />
          Card interest charge: from a statement
        </label>
      </fieldset>

      {kind === null && <p className="muted">Pick what you are recording to see the form.</p>}
      {kind === 'loan' && <LoanForm />}
      {kind === 'card' && <CardPaymentForm />}
      {kind === 'interest' && <CardInterestForm />}
    </section>
  );
}
