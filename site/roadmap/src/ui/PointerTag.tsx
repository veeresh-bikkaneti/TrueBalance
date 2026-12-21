import { usePoint } from '../state/hooks';

/** The label for a ticket plate under the pointer. */
export function PointerTag() {
  const pointed = usePoint();
  if (!pointed) return null;
  return (
    <p
      className="tag"
      style={{ left: pointed.x + 14, top: pointed.y + 12 }}
      role="status"
    >
      <span className="tag__id">{pointed.id}</span> {pointed.done ? 'Done' : 'Open'}
      {pointed.gap ? <span className="tag__gap">{pointed.gap}</span> : null}
    </p>
  );
}
