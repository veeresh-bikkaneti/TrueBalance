import { useEffect, useSyncExternalStore } from 'react';
import '../shared/theme.css';
import type { Route } from '../shared/route';
import { getVaultStatus, loadVaultStatus, subscribeVaultStatus } from '../shared/vaultStatus';
import { NotFound } from './NotFound';
import { PATH_STEPS } from './steps';
import { useHashPath } from './useHashPath';
import { usePrefersMotion } from './useMotion';

/** Layout, the six-step path and the sheet. It knows nothing about any particular screen. */
export function Shell({ routes }: { routes: readonly Route[] }) {
  const path = useHashPath();
  const motion = usePrefersMotion();
  const books = useSyncExternalStore(subscribeVaultStatus, getVaultStatus, getVaultStatus);
  useEffect(() => {
    void loadVaultStatus();
  }, []);
  const sorted = [...routes].sort((a, b) => a.order - b.order);
  const current = sorted.find((route) => route.path === path);
  const Screen = current?.component;
  const currentStep = current?.step;

  return (
    <div className={motion ? 'wrap load-in' : 'wrap'}>
      <header className="masthead">
        <div>
          <h1>TrueBalance</h1>
          <p className="lede">
            Bookkeeping that stays on this computer. TrueBalance is a Windows app on your PC. No account, no uploads,
            no AI, and it works with the internet off.
          </p>
        </div>
        <div className="seal" role="group" aria-label="Status">
          <span>Windows app, this PC</span>
          <span>Internet: not used</span>
          <span className={books.unlocked ? undefined : 'lock'}>{books.unlocked ? 'Books: open' : 'Books: locked'}</span>
        </div>
      </header>

      <nav aria-label="Setup path">
        <ol className="path">
          {PATH_STEPS.map((step) => {
            const feature = sorted.find((route) => route.step === step.n);
            const isCurrent = feature !== undefined && feature.path === path;
            const done = currentStep !== undefined && step.n < currentStep;
            const inner = (
              <>
                <span className="n">{step.n}</span>
                <b>{feature?.label ?? step.label}</b>
                <small>{feature ? step.small : 'Not available yet'}</small>
              </>
            );
            return (
              <li key={step.n}>
                {feature ? (
                  <a
                    href={`#${feature.path}`}
                    className={done ? 'done' : undefined}
                    aria-current={isCurrent ? 'step' : undefined}
                  >
                    {inner}
                  </a>
                ) : (
                  <span className="na" aria-disabled="true">
                    {inner}
                  </span>
                )}
              </li>
            );
          })}
        </ol>
      </nav>

      <section className="sheet" aria-label="Screen">
        <main>{Screen ? <Screen routes={sorted} /> : <NotFound />}</main>
        {current?.footer && (
          <footer className="sheet-foot">
            <span>Stored: this PC, encrypted</span>
            {current.footer.networkCalls !== undefined && <span>Network calls: {current.footer.networkCalls}</span>}
            {current.footer.note && <span>{current.footer.note}</span>}
          </footer>
        )}
      </section>
    </div>
  );
}
