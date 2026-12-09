import { useEffect, useState } from 'react';
import { Keypad } from './Keypad';

const PIN_LENGTH = 4;

/** Enter a PIN, then enter it again; reports the PIN only once both entries match. */
export function PinEntry({ onChange }: { onChange: (pin: string | null) => void }) {
  const [first, setFirst] = useState('');
  const [second, setSecond] = useState('');
  const confirming = first.length === PIN_LENGTH;
  const mismatch = confirming && second.length === PIN_LENGTH && second !== first;

  useEffect(() => {
    onChange(confirming && second === first ? first : null);
  }, [first, second, confirming, onChange]);

  const press = (digit: string) => {
    if (!confirming) setFirst((v) => v + digit);
    else if (second.length < PIN_LENGTH) setSecond((v) => v + digit);
  };
  const back = () => (confirming && second.length > 0 ? setSecond((v) => v.slice(0, -1)) : setFirst((v) => v.slice(0, -1)));
  const reset = () => {
    setFirst('');
    setSecond('');
  };

  return (
    <div className="flex flex-col items-center gap-3">
      <p className="text-[13px] text-outline">
        {!confirming ? 'Enter a 4-digit PIN' : mismatch ? 'PINs differ — clear and try again' : 'Enter it again to confirm'}
      </p>
      <div className="flex gap-4" aria-label={`${(confirming ? second : first).length} of ${PIN_LENGTH} digits entered`}>
        {Array.from({ length: PIN_LENGTH }, (_, i) => (
          <div
            key={i}
            className={`h-4 w-4 rounded-full ${
              mismatch ? 'bg-error' : i < (confirming ? second : first).length ? 'bg-brand' : 'bg-surface-container-highest'
            }`}
          />
        ))}
      </div>
      <Keypad onDigit={press} onBackspace={back} onCancel={reset} />
    </div>
  );
}
