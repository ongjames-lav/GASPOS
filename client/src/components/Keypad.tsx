import { Icon } from './ui';

const KEYS: { digit: string; letters?: string }[] = [
  { digit: '1' },
  { digit: '2', letters: 'ABC' },
  { digit: '3', letters: 'DEF' },
  { digit: '4', letters: 'GHI' },
  { digit: '5', letters: 'JKL' },
  { digit: '6', letters: 'MNO' },
  { digit: '7', letters: 'PQRS' },
  { digit: '8', letters: 'TUV' },
  { digit: '9', letters: 'WXYZ' },
];

/** 72px circular keys, sized for a thumb on a mounted tablet. */
export function Keypad({
  onDigit,
  onBackspace,
  onCancel,
  disabled = false,
}: {
  onDigit: (digit: string) => void;
  onBackspace: () => void;
  onCancel: () => void;
  disabled?: boolean;
}) {
  return (
    <div className="grid grid-cols-3 gap-x-6 gap-y-3" role="group" aria-label="PIN keypad">
      {KEYS.map((key) => (
        <button
          key={key.digit}
          type="button"
          disabled={disabled}
          onClick={() => onDigit(key.digit)}
          className="flex h-[72px] w-[72px] flex-col items-center justify-center rounded-full border border-outline-variant/70 bg-surface text-on-surface shadow-sm transition-all active:scale-90 active:bg-surface-container-highest disabled:opacity-40"
        >
          <span className="text-2xl leading-none font-semibold">{key.digit}</span>
          {key.letters && (
            <span className="mt-0.5 text-[9px] font-bold tracking-widest text-outline">{key.letters}</span>
          )}
        </button>
      ))}

      <div className="flex h-[72px] w-[72px] items-center justify-center">
        <button
          type="button"
          onClick={onCancel}
          className="px-1 py-2 text-[13px] font-semibold text-outline transition-colors hover:text-on-surface active:opacity-60"
        >
          Cancel
        </button>
      </div>

      <button
        type="button"
        disabled={disabled}
        onClick={() => onDigit('0')}
        className="flex h-[72px] w-[72px] flex-col items-center justify-center rounded-full border border-outline-variant/70 bg-surface text-on-surface shadow-sm transition-all active:scale-90 active:bg-surface-container-highest disabled:opacity-40"
      >
        <span className="text-2xl leading-none font-semibold">0</span>
      </button>

      <div className="flex h-[72px] w-[72px] items-center justify-center">
        <button
          type="button"
          onClick={onBackspace}
          disabled={disabled}
          title="Backspace"
          aria-label="Backspace"
          className="flex h-[72px] w-[72px] items-center justify-center rounded-full border border-outline-variant/70 bg-surface text-on-surface shadow-sm transition-all active:scale-95 active:bg-surface-container-highest disabled:opacity-40"
        >
          <Icon name="backspace" className="text-[24px]" />
        </button>
      </div>
    </div>
  );
}
