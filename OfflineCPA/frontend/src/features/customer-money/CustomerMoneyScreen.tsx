import { useState } from 'react';

import '../../shared/guided-flow.css';
import { BouncedPaymentFlow } from './BouncedPaymentFlow';
import { ChargebackFlow } from './ChargebackFlow';
import { DepositFlow } from './DepositFlow';
import { RefundFlow } from './RefundFlow';

type Flow = 'bounced' | 'refund' | 'chargeback' | 'deposit';

/*
 * One first choice, then one flow. Nothing posts until the flow's Save.
 * The follow-ups (Won, money returned; Mark as earned) are a status inside their flow, not a fifth choice.
 */
export function CustomerMoneyScreen() {
  const [flow, setFlow] = useState<Flow | null>(null);

  return (
    <section className="guided customer-money" aria-labelledby="customer-money-h">
      <h2 id="customer-money-h">Bounced payments, refunds, chargebacks and deposits</h2>
      <p className="muted">Four common customer cases, each posted from one screen so income is never counted too high.</p>
      <fieldset className="gf-entry">
        <legend>What happened?</legend>
        <label className="gf-check">
          <input type="radio" name="customer-money-flow" checked={flow === 'bounced'} onChange={() => setFlow('bounced')} />
          A customer payment bounced
        </label>
        <label className="gf-check">
          <input type="radio" name="customer-money-flow" checked={flow === 'refund'} onChange={() => setFlow('refund')} />
          I refunded a customer
        </label>
        <label className="gf-check">
          <input type="radio" name="customer-money-flow" checked={flow === 'chargeback'} onChange={() => setFlow('chargeback')} />
          A customer disputed a card charge
        </label>
        <label className="gf-check">
          <input type="radio" name="customer-money-flow" checked={flow === 'deposit'} onChange={() => setFlow('deposit')} />
          A customer paid before I did the work
        </label>
      </fieldset>

      {flow === null && <p className="muted">Pick what happened to see the steps.</p>}
      {flow === 'bounced' && <BouncedPaymentFlow />}
      {flow === 'refund' && <RefundFlow />}
      {flow === 'chargeback' && <ChargebackFlow />}
      {flow === 'deposit' && <DepositFlow />}
    </section>
  );
}
