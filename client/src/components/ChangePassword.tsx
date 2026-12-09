import { useState } from 'react';
import { api, ApiError, errorMessage } from '../api';
import { Banner } from './ui';

const field = 'h-12 rounded-xl border border-outline-variant bg-white px-3 text-[15px] text-on-surface outline-none focus:border-brand';

/** The API's answer to a wrong secret carries the attempts left; show both sentences. */
function problem(error: unknown): string {
  if (error instanceof ApiError) {
    const message = (error.payload as { message?: string } | null)?.message;
    return message ? `${error.message} ${message}` : error.message;
  }
  return errorMessage(error);
}

/**
 * Current password (or, for an account that has none yet, its PIN), then the new one twice.
 * Used from the account menu and, right after a first sign-in, as the step that sets the first password.
 */
export function ChangePassword({
  firstTime = false,
  onDone,
}: {
  /** The account has no password yet: it signed in with its PIN, which is the "current" secret. */
  firstTime?: boolean;
  onDone: () => void;
}) {
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const [again, setAgain] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const tooShort = next.length > 0 && next.length < 4;
  const mismatch = again.length > 0 && again !== next;
  const ready = current !== '' && next.length >= 4 && next === again && !busy;

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await api.changePassword(current, next);
      onDone();
    } catch (caught) {
      setError(problem(caught));
      setCurrent('');
    } finally {
      setBusy(false);
    }
  };

  return (
    <form
      className="flex w-full flex-col gap-3"
      onSubmit={(event) => {
        event.preventDefault();
        if (ready) void submit();
      }}
    >
      {error && <Banner icon="error">{error}</Banner>}
      <label className="flex flex-col gap-1 text-[12px] text-outline">
        {firstTime ? 'Your PIN (what you signed in with)' : 'Current password'}
        <input
          type="password"
          autoComplete="current-password"
          inputMode={firstTime ? 'numeric' : undefined}
          value={current}
          onChange={(event) => setCurrent(event.target.value)}
          className={field}
        />
      </label>
      <label className="flex flex-col gap-1 text-[12px] text-outline">
        New password
        <input type="password" autoComplete="new-password" value={next} onChange={(event) => setNext(event.target.value)} className={field} />
        {tooShort && <span className="text-error">At least 4 characters.</span>}
      </label>
      <label className="flex flex-col gap-1 text-[12px] text-outline">
        Repeat the new password
        <input type="password" autoComplete="new-password" value={again} onChange={(event) => setAgain(event.target.value)} className={field} />
        {mismatch && <span className="text-error">The two do not match.</span>}
      </label>
      <button type="submit" disabled={!ready} className="h-[52px] rounded-xl bg-brand text-[15px] font-semibold text-white disabled:opacity-50">
        Set password
      </button>
    </form>
  );
}
