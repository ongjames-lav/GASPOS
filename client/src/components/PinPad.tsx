import { useEffect, useState } from 'react';
import { Keypad } from './Keypad';

const PIN_LENGTH = 4;

/** Masked dots over the shared keypad; submits itself on the fourth digit. */
export function PinPad({
  onSubmit,
  error,
  lockedForSeconds,
}: {
  onSubmit: (pin: string) => Promise<boolean>;
  error: string | null;
  lockedForSeconds: number | null;
}) {
  const [pin, setPin] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [failed, setFailed] = useState(false);
  const [shakeKey, setShakeKey] = useState(0);
  const [lockLeft, setLockLeft] = useState(0);

  useEffect(() => setLockLeft(lockedForSeconds ?? 0), [lockedForSeconds]);

  useEffect(() => {
    if (lockLeft <= 0) return;
    const timer = window.setTimeout(() => setLockLeft((left) => left - 1), 1000);
    return () => window.clearTimeout(timer);
  }, [lockLeft]);

  // Submitted from the key press, not an effect, so a failed PIN is not re-sent while it shakes.
  const submit = async (value: string) => {
    setSubmitting(true);
    const ok = await onSubmit(value);
    if (!ok) {
      setFailed(true);
      setShakeKey((key) => key + 1);
      window.setTimeout(() => setPin(''), 400);
    }
    setSubmitting(false);
  };

  const press = (digit: string) => {
    if (submitting || pin.length >= PIN_LENGTH) return;
    setFailed(false);
    const next = pin + digit;
    setPin(next);
    if (next.length === PIN_LENGTH) void submit(next);
  };

  const locked = lockLeft > 0;
  const message = locked ? `Too many attempts. Try again in ${lockLeft} s.` : failed ? error : null;

  return (
    <div className="flex flex-col items-center">
      <div
        key={shakeKey}
        className={`mb-3 flex items-center justify-center gap-5 ${failed ? 'animate-shake' : ''}`}
        aria-label={`${pin.length} of ${PIN_LENGTH} digits entered`}
      >
        {Array.from({ length: PIN_LENGTH }, (_, index) => (
          <div
            key={index}
            className={`h-4 w-4 rounded-full transition-all duration-150 ${
              failed
                ? 'bg-error ring-4 ring-error-container'
                : index < pin.length
                  ? 'bg-brand ring-4 ring-brand-tint'
                  : 'bg-surface-container-highest'
            }`}
          />
        ))}
      </div>

      <p className="mb-4 h-5 text-[13px] font-medium text-error" role="alert">
        {message}
      </p>

      <Keypad
        onDigit={press}
        onBackspace={() => !submitting && setPin((current) => current.slice(0, -1))}
        onCancel={() => {
          setPin('');
          setFailed(false);
        }}
        disabled={submitting || locked}
      />
    </div>
  );
}
