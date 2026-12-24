/** BG-241: a saved-template match is offered, not applied. Nothing is added until the person says yes. */
export function TemplateConfirm({
  name,
  columns,
  onUse,
  onChange,
}: {
  name: string;
  columns: string[];
  onUse: () => void;
  onChange: () => void;
}) {
  return (
    <div className="template-confirm">
      <p className="banner accent">Read with template {name}?</p>
      <ul>
        {columns.map((c) => (
          <li key={c}>{c}</li>
        ))}
      </ul>
      <button type="button" className="btn btn-primary" onClick={onUse}>
        Use this template
      </button>
      <button type="button" className="btn btn-quiet" onClick={onChange}>
        Change the map
      </button>
    </div>
  );
}
