import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { SkippedLines } from './SkippedLines';
import { wordsOf } from './skippedWords';

const lines = [
  { row: 1, text: 'Carried in deposit 2025-12-31 250.00', reason: 'Above the column header.', skippedLine: 0 },
  { row: 2, text: 'Available credit 5,000.00', reason: 'Above the column header.', skippedLine: 1 },
];
const input = (name: string) => screen.getByLabelText<HTMLInputElement>(name);

describe('SkippedLines (BG-286)', () => {
  afterEach(cleanup);

  it('fills in the words only, and adds what the person typed', async () => {
    const onAdd = vi.fn().mockResolvedValue(true);
    render(<SkippedLines lines={lines} busy={false} onAdd={onAdd} typed={[]} onRemove={vi.fn()} />);
    expect(screen.getByText('2 lines above the header were skipped.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /Add by hand: Carried in/ }));

    expect(input('Description').value).toBe('Carried in deposit');
    expect(input('Date').value).toBe('');
    expect(input('Amount').value).toBe('');
    expect(input('Money in or out').value).toBe('');
    const add = screen.getByRole<HTMLButtonElement>('button', { name: 'Add this row' });
    expect(add.disabled).toBe(true);

    fireEvent.change(input('Date'), { target: { value: '2025-12-31' } });
    fireEvent.change(input('Money in or out'), { target: { value: 'in' } });
    fireEvent.change(input('Amount'), { target: { value: '250.00' } });
    expect(add.disabled).toBe(false);
    fireEvent.click(add);
    expect(onAdd).toHaveBeenCalledWith(0, { date: '2025-12-31', description: 'Carried in deposit', moneyIn: true, amount: 250 });
    await vi.waitFor(() => expect(screen.queryByLabelText('Amount')).toBeNull());
  });

  it('lists what was typed, and takes it back', () => {
    const onRemove = vi.fn();
    const typed = [{ line: 3, date: '2025-12-31', description: 'Carried in deposit', amount: -2500 }];
    render(<SkippedLines lines={[]} busy={false} onAdd={vi.fn()} typed={typed} onRemove={onRemove} />);
    expect(screen.queryByText(/above the header/)).toBeNull();
    expect(screen.getByText(/2025-12-31 Carried in deposit, money out 2,?500\.00/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /^Remove typed line, Dec 31 \d{4}, 2500.00$/ }));
    expect(onRemove).toHaveBeenCalledWith(3);
  });

  it('keeps mask tokens in the words', () => {
    expect(wordsOf('Paid [NAME_1] $1,250.00 12/31/2025')).toBe('Paid [NAME_1]');
  });
});
