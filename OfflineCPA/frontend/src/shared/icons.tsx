import type { SVGProps } from 'react';

type IconProps = SVGProps<SVGSVGElement>;

/** Every icon is drawn in-repo: a 24x24 grid, currentColor strokes, no fill, no downloads. */
function base(props: IconProps): SVGProps<SVGSVGElement> {
  return {
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 1.7,
    strokeLinecap: 'round',
    strokeLinejoin: 'round',
    'aria-hidden': true,
    ...props,
  };
}

/** The app mark in the title bar: a rounded square with a tick. */
export function AppMark(props: IconProps) {
  return (
    <svg {...base(props)} className={`appmark${props.className ? ` ${props.className}` : ''}`}>
      <rect x="3" y="3" width="18" height="18" rx="5.5" />
      <path d="M8.2 12.4l2.6 2.6 5-5.8" />
    </svg>
  );
}

export function HomeIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M4 11l8-7 8 7" />
      <path d="M6.2 9.4V20h11.6V9.4" />
      <path d="M10 20v-5h4v5" />
    </svg>
  );
}

export function FolderIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M3.5 7.2a2 2 0 0 1 2-2h4.2l2 2.4h6.8a2 2 0 0 1 2 2v8.2a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z" />
    </svg>
  );
}

export function ShieldIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M12 3.2l6.8 2.7v5.2c0 4.3-2.9 7.2-6.8 8.7-3.9-1.5-6.8-4.4-6.8-8.7V5.9z" />
      <path d="M9.3 12l2 2 3.6-4.2" />
    </svg>
  );
}

/** Chart of accounts: an open book. Used by the Ledger screen, not the import list. */
export function ChartIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M5 4h11a3 3 0 0 1 3 3v13H8a3 3 0 0 1-3-3z" />
      <path d="M5 4v13" />
    </svg>
  );
}

export function LedgerIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M6.5 3.5H20v17H7a2.5 2.5 0 0 1-2.5-2.5v-12A2.5 2.5 0 0 1 6.5 3.5z" />
      <path d="M4.5 18.5A2.5 2.5 0 0 1 7 16h13" />
      <path d="M9 8h7M9 11.5h4.5" />
    </svg>
  );
}

export function VendorsIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <circle cx="9" cy="8.3" r="3.1" />
      <path d="M3.4 19.5c.6-3.2 2.9-4.9 5.6-4.9s5 1.7 5.6 4.9" />
      <path d="M15.4 5.5a3.1 3.1 0 0 1 0 5.7" />
      <path d="M17.3 14.9c1.9.6 3.1 2 3.5 4.1" />
    </svg>
  );
}

export function LockIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <rect x="4.8" y="10.4" width="14.4" height="9.6" rx="2.6" />
      <path d="M8 10.4V7.9a4 4 0 0 1 8 0v2.5" />
      <circle cx="12" cy="15.2" r="1.4" />
    </svg>
  );
}

export function BooksIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M5 4.5h13.5V19H7a2 2 0 0 0-2 2z" />
      <path d="M5 21v-16.5" />
      <path d="M8.5 8.5h6.5M8.5 12h4.5" />
    </svg>
  );
}

export function InboxIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M3.5 13.5 5.6 5.8a2 2 0 0 1 1.9-1.5h9a2 2 0 0 1 1.9 1.5l2.1 7.7" />
      <path d="M3.5 13.5h5l1.3 2.2h4.4l1.3-2.2h5v5a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z" />
    </svg>
  );
}

export function TemplateIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <rect x="4.5" y="3.5" width="15" height="17" rx="2.2" />
      <path d="M8 8h8M8 12h8M8 16h4.5" />
    </svg>
  );
}

/** Mileage log: a car. */
export function MileageIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M4 16.5 5.6 10a2 2 0 0 1 1.9-1.5h9a2 2 0 0 1 1.9 1.5l1.6 6.5" />
      <path d="M4 16.5h16v3h-2.4M4 16.5v3h2.4" />
      <circle cx="7.6" cy="19.5" r="1.6" />
      <circle cx="16.4" cy="19.5" r="1.6" />
    </svg>
  );
}

/** Settings: three slider rows with knobs. */
export function SettingsIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M4 7h16M4 12h16M4 17h16" />
      <circle cx="15" cy="7" r="2.1" />
      <circle cx="8.5" cy="12" r="2.1" />
      <circle cx="16.5" cy="17" r="2.1" />
    </svg>
  );
}

/** Reports: four bars on a baseline. */
export function ReportsIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M4 19V11M9 19V5M14 19v-6M19 19V8" />
      <path d="M3 19h18" />
    </svg>
  );
}

/** Expenses: a receipt. */
export function ExpensesIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M6 3.5h12v17l-2-1.4-2 1.4-2-1.4-2 1.4-2-1.4-2 1.4z" />
      <path d="M9 8.5h6M9 12h6M9 15.5h3.5" />
    </svg>
  );
}

/** The theme button: a circle, half filled. */
export function ThemeIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <circle cx="12" cy="12" r="8" />
      <path d="M12 4a8 8 0 0 1 0 16z" fill="currentColor" />
    </svg>
  );
}

/** Rules and repeating entries: a repeating loop arrow. */
export function RecurringIcon(props: IconProps) {
  return (
    <svg {...base(props)}>
      <path d="M17 2.8l3.2 3.2L17 9.2" />
      <path d="M4 11V9a3 3 0 0 1 3-3h13" />
      <path d="M7 21.2 3.8 18 7 14.8" />
      <path d="M20 13v2a3 3 0 0 1-3 3H4" />
    </svg>
  );
}
