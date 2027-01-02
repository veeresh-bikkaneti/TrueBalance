import { act, render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { PayRunForm } from './PayrollForms';

type Summary = Parameters<typeof PayRunForm>[0]['summary'];
// The form only reads the three account lists, so empty lists are enough here.
const summary = { expenseAccounts: [], bankAccounts: [], payrollAccounts: [] } as unknown as Summary;

describe('PayRunForm example panel', () => {
  it('shows the example, marked as never saved', () => {
    render(<PayRunForm summary={summary} onSaved={() => undefined} />);
    expect(screen.getByText('Example')).toBeTruthy();
    expect(screen.getByText('Never saved, never sent.')).toBeTruthy();
    expect(screen.getByText('Federal taxable wages (box 1)').parentElement?.textContent).toContain('3,800.00');
  });

  it.each([
    ['Box 1 wages ($, blank = gross)', 'w2-b1'],
    ['Box 3 wages ($, blank = gross)', 'w2-b3'],
    ['Box 5 wages ($, blank = gross)', 'w2-b5'],
  ])('lights the sample box for %s while that field has focus', (label, boxId) => {
    const { container } = render(<PayRunForm summary={summary} onSaved={() => undefined} />);
    const box = container.querySelector(`#${boxId}`);
    const field = screen.getByLabelText(label);
    expect(box).toBeTruthy();
    expect(box?.classList.contains('is-lit')).toBe(false);
    act(() => field.focus());
    expect(box?.classList.contains('is-lit')).toBe(true);
    act(() => field.blur());
    expect(box?.classList.contains('is-lit')).toBe(false);
  });
});
